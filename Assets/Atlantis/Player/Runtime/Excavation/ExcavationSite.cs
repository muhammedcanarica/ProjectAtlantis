using System;
using System.Collections.Generic;
using System.Diagnostics;
using Atlantis.Core;
using UnityEngine;
using UnityEngine.Serialization;
using Debug = UnityEngine.Debug;

namespace Atlantis.Player
{
    // One diggable region rendered as chunk meshes with matching MeshColliders. The transform is the
    // region's minimum corner; heights are local Y. The visual mesh and the collider of a chunk are always
    // rebuilt together from the same grid snapshot, so both show the same revision.
    [DefaultExecutionOrder(-50)]
    public sealed class ExcavationSite : MonoBehaviour
    {
        private static ExcavationSite instance;

        [SerializeField] private string regionId = "excavation.test";
        [SerializeField] private int gridVersion = 1;
        [SerializeField, Min(1)] private int chunksX = 2;
        [SerializeField, Min(1)] private int chunksZ = 1;
        [SerializeField, Min(50)] private int spacingMm = 500;
        [SerializeField, Min(1)] private int densityKgPerM3 = 1600;
        [Tooltip("Prototype value: sediment the diver can carry before digging is clipped.")]
        [SerializeField, Min(0)] private long sedimentCapacityGrams = 60_000;
        [SerializeField] private ExcavationProfile balancedProfile;
        [SerializeField] private ExcavationProfile arcadeProfile;
        [FormerlySerializedAs("chunkBudgetPerFrame")]
        [SerializeField, Min(1)] private int digBudgetPerFrame = 2;
        [SerializeField] private Material surfaceMaterial;
        [SerializeField] private bool shadeByDepth;
        // Authored surface and lowest allowed height per sample (mm, local), written by the scene builder.
        [SerializeField, HideInInspector] private int[] baseHeightsMm;
        [SerializeField, HideInInspector] private int[] floorHeightsMm;
        [SerializeField, HideInInspector] private int[] hardTopsMm;

        private Chunk[] chunks;
        private readonly HashSet<string> exposed = new();
        private readonly List<int> rebuildBatch = new(4);
        private int[] triangles;
        private Material depthMaterial;
        private Texture2D depthRamp;
        private readonly Stopwatch watch = new();

        public ExcavationProfile Profile { get; private set; }
        public DigProfileChoice ProfileChoice { get; private set; }

        private sealed class Chunk
        {
            public Mesh CollisionMesh, RenderMesh;
            public MeshCollider Collider;
            public Vector3[] Samples, FaceVertices, FaceNormals;
            public Vector2[] SampleDepthUv, FaceDepthUv;
            public int BuiltRevision = -1;
        }

        public ExcavationState State { get; private set; }
        public SedimentStock Stock { get; private set; }
        public string RegionId => regionId;
        public int DigBudgetPerFrame { get => digBudgetPerFrame; set => digBudgetPerFrame = Mathf.Max(1, value); }
        // Rebuild cost of the last processed chunk and running totals, for the performance report.
        public double LastRebuildMs { get; private set; }
        public double TotalRebuildMs { get; private set; }
        public int RebuildCount { get; private set; }
        public double MaxRebuildMs { get; private set; }
        public double MaxFrameRebuildMs { get; private set; }
        public int MaxChunksPerFrame { get; private set; }
        public bool HasPendingRebuilds => State != null && State.Grid.DirtyCount > 0;

        internal void ResetRebuildTimings()
        {
            LastRebuildMs = TotalRebuildMs = MaxRebuildMs = MaxFrameRebuildMs = 0;
            RebuildCount = MaxChunksPerFrame = 0;
        }

        public event Action<DigOutcome, Vector3> Dug;
        public event Action ChunksRebuilt;

        public static ExcavationSite Find()
        {
            if (instance == null)
                instance = FindFirstObjectByType<ExcavationSite>();
            return instance;
        }

        public void Configure(string region, int version, int chunkCountX, int chunkCountZ, int spacing, int density,
            long capacityGrams, Material material, int[] baseMm, int[] floorMm, bool depthShading = false,
            int[] hardMm = null)
        {
            regionId = region;
            gridVersion = version;
            chunksX = chunkCountX;
            chunksZ = chunkCountZ;
            spacingMm = spacing;
            densityKgPerM3 = density;
            sedimentCapacityGrams = capacityGrams;
            surfaceMaterial = material;
            shadeByDepth = depthShading;
            baseHeightsMm = baseMm;
            floorHeightsMm = floorMm;
            hardTopsMm = hardMm;
        }

        private void Awake() => Initialize();

        public void ConfigureProfiles(ExcavationProfile balanced, ExcavationProfile arcade)
        {
            balancedProfile = balanced;
            arcadeProfile = arcade;
        }

        internal ExcavationState CreateState()
        {
            var grid = new ExcavationGrid(chunksX, chunksZ, spacingMm, baseHeightsMm, floorHeightsMm,
                hardTopsMm?.Length > 0 ? hardTopsMm : null);
            return Profile == null ? new ExcavationState(regionId, gridVersion, grid, densityKgPerM3) :
                new ExcavationState(regionId, gridVersion, grid, Profile.DensityKgPerM3, ProfileChoice.ToString(),
                    Profile.SlopePercent);
        }

        // Also called by editor tools (benchmark) where Awake does not run.
        public void Initialize()
        {
            if (State != null)
                return;
            instance = this;
            try
            {
                if (gameObject.scene.name == DigProfileArgument.SceneName && balancedProfile != null && arcadeProfile != null)
                {
                    ProfileChoice = DigProfileArgument.Selected;
                    Profile = ProfileChoice == DigProfileChoice.A ? balancedProfile : arcadeProfile;
                }
                State = CreateState();
            }
            catch (ArgumentException error)
            {
                Debug.LogError($"ExcavationSite has no valid authored surface: {error.Message}", this);
                enabled = false;
                return;
            }
            Stock = new SedimentStock(Profile != null ? Profile.CapacityGrams : sedimentCapacityGrams);
            if (shadeByDepth && surfaceMaterial != null)
                CreateDepthMaterial();
            BuildChunkObjects();
            State.Grid.MarkAllDirty();
            RebuildAll();
        }

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;
            if (depthMaterial != null)
                Destroy(depthMaterial);
            if (depthRamp != null)
                Destroy(depthRamp);
            if (chunks == null)
                return;
            // Detach before destroying: a MeshCollider must never outlive its mesh (seen as a release-build
            // crash on quit after many re-cooks).
            foreach (Chunk chunk in chunks)
            {
                if (chunk.Collider != null)
                    chunk.Collider.sharedMesh = null;
                Destroy(chunk.CollisionMesh);
                Destroy(chunk.RenderMesh);
            }
        }

        public Vector3 ToLocal(Vector3 world) => world - transform.position;

        public bool Contains(Vector3 world)
        {
            if (State == null)
                return false;
            Vector3 local = ToLocal(world);
            float sizeX = State.Grid.CellsX * State.Grid.Spacing, sizeZ = State.Grid.CellsZ * State.Grid.Spacing;
            return local.x >= 0f && local.z >= 0f && local.x <= sizeX && local.z <= sizeZ;
        }

        // Ground height at a world XZ from the authority grid (the same triangles the mesh and collider use).
        public bool TryGroundHeight(Vector3 world, out float y)
        {
            y = 0f;
            if (!Contains(world))
                return false;
            Vector3 local = ToLocal(world);
            y = transform.position.y + State.Grid.SampleHeight(local.x, local.z);
            return true;
        }

        // Digs at a world point. Repeated command ids are rejected by the authority.
        public DigOutcome Dig(Vector3 world, float radius, float depth, long commandId = 0)
        {
            Vector3 local = ToLocal(world);
            return Dig(world, new DigBrush(local.x, local.z, radius, depth), commandId);
        }

        public DigOutcome Dig(Vector3 world, ExcavationToolDefinition definition, Vector3 direction = default)
        {
            if (State == null || !enabled)
                return new DigOutcome(DigResult.NothingToDig);
            if (State.Locked)
                return new DigOutcome(DigResult.Locked);
            DigBrush brush = BrushAt(world, definition, direction);
            if (brush.Disperses && ProtectsSalvage(brush))
                return new DigOutcome(DigResult.Protected);
            return Dig(world, brush, 0);
        }

        internal DigResult Preview(Vector3 world, ExcavationToolDefinition definition, Vector3 direction)
        {
            if (State.Locked)
                return DigResult.Locked;
            DigBrush brush = BrushAt(world, definition, direction);
            return brush.Disperses && ProtectsSalvage(brush) ? DigResult.Protected : State.Preview(brush, Stock);
        }

        private DigBrush BrushAt(Vector3 world, ExcavationToolDefinition definition, Vector3 direction)
        {
            Vector3 local = ToLocal(world);
            return Brush(definition, local.x, local.z, direction);
        }

        private bool ProtectsSalvage(DigBrush brush)
        {
            SalvageWorld salvage = SalvageWorld.Find();
            if (salvage == null)
                return false;
            // Include one cell around the load so none of the triangles supporting its footprint is cut.
            float margin = State.Grid.Spacing * 1.415f;
            float axisX = brush.AxisX, axisZ = brush.AxisZ;
            float absX = Mathf.Abs(axisX), absZ = Mathf.Abs(axisZ);
            foreach (SalvageObject item in salvage.Objects)
            {
                if (item == null || !item.isActiveAndEnabled || !Contains(item.transform.position))
                    continue;
                Bounds bounds = item.GetComponent<Collider>().bounds;
                // Only loads resting on the ground need support; a carried load must not lock the seabed below it.
                if (TryGroundHeight(bounds.center, out float groundY) && bounds.min.y - groundY > 0.3f)
                    continue;
                Vector3 center = ToLocal(bounds.center);
                // shortcut: world AABB in brush axes over-protects rotated loads at diagonal angles (refuses some
                // safe cuts, never allows an unsafe one); use circle-to-oriented-box distance if players hit it.
                float x = center.x - brush.X, z = center.z - brush.Z;
                // Bound the supporting triangles in brush coordinates, including the jet's offset and aspect.
                float along = Mathf.Max(0f, Mathf.Abs(x * axisX + z * axisZ) -
                    (bounds.extents.x * absX + bounds.extents.z * absZ + margin));
                float across = Mathf.Max(0f, Mathf.Abs(x * axisZ - z * axisX) -
                    (bounds.extents.x * absZ + bounds.extents.z * absX + margin)) / brush.Aspect;
                if (along * along + across * across <= brush.Radius * brush.Radius)
                    return true;
            }
            return false;
        }

        internal DigBrush Brush(ExcavationToolDefinition definition, float x, float z, Vector3 direction = default)
        {
            if (Profile != null && definition.CollectsSediment)
                return Profile.Brush(definition.mode, x, z);
            var axis = new Vector2(direction.x, direction.z).normalized;
            if (axis == Vector2.zero)
                axis = Vector2.up;
            return definition.Brush(x, z, State.DensityKgPerM3, axis.x, axis.y);
        }

        public float IntervalSeconds(ExcavationToolDefinition definition) =>
            Profile != null && definition.CollectsSediment ? Profile.Balance(definition.mode).intervalSeconds :
                definition.intervalSeconds;

        internal DigOutcome DrillRock(ExcavationRock rock)
        {
            if (!State.HitRock(rock.Id, rock.HitPoints))
                return new DigOutcome(State.Locked ? DigResult.Locked : DigResult.NothingToDig);
            if (State.IsRockBroken(rock.Id))
            {
                rock.gameObject.SetActive(false);
                ChunksRebuilt?.Invoke();
            }
            return new DigOutcome(DigResult.RockHit);
        }

        private DigOutcome Dig(Vector3 world, DigBrush brush, long commandId)
        {
            if (State == null || !enabled)
                return new DigOutcome(DigResult.NothingToDig);
            long id = commandId > 0 ? commandId : State.NextCommandId;
            DigOutcome outcome = State.Dig(id, brush, Stock);
            if (outcome.Result == DigResult.Dug)
                Dug?.Invoke(outcome, world);
            return outcome;
        }

        public int BuiltRevision(int chunk) => chunks != null && chunk >= 0 && chunk < chunks.Length ? chunks[chunk].BuiltRevision : -1;

        // True once the collider of every chunk under the footprint reflects the latest dig.
        public bool IsPublished(Bounds worldFootprint)
        {
            if (State == null)
                return false;
            Vector3 min = ToLocal(worldFootprint.min), max = ToLocal(worldFootprint.max);
            float chunkSize = ExcavationGrid.ChunkCells * State.Grid.Spacing;
            int cx0 = Mathf.Clamp(Mathf.FloorToInt(min.x / chunkSize), 0, State.Grid.ChunksX - 1);
            int cx1 = Mathf.Clamp(Mathf.FloorToInt(max.x / chunkSize), 0, State.Grid.ChunksX - 1);
            int cz0 = Mathf.Clamp(Mathf.FloorToInt(min.z / chunkSize), 0, State.Grid.ChunksZ - 1);
            int cz1 = Mathf.Clamp(Mathf.FloorToInt(max.z / chunkSize), 0, State.Grid.ChunksZ - 1);
            for (int cz = cz0; cz <= cz1; cz++)
            for (int cx = cx0; cx <= cx1; cx++)
            {
                int chunk = State.Grid.ChunkIndex(cx, cz);
                if (chunks[chunk].BuiltRevision != State.Grid.Revision(chunk))
                    return false;
            }
            return true;
        }

        public float ExposedFraction(Bounds worldFootprint, float worldTopY)
        {
            Vector3 min = ToLocal(worldFootprint.min), max = ToLocal(worldFootprint.max);
            int topMm = Mathf.RoundToInt((worldTopY - transform.position.y) * 1000f);
            return State?.Grid.ExposedFraction(min.x, min.z, max.x, max.z, topMm) ?? 0f;
        }

        private void LateUpdate()
        {
            if (State == null || State.Grid.DirtyCount == 0)
                return;
            int chunksBefore = RebuildCount;
            double msBefore = TotalRebuildMs;
            PublishDigs(digBudgetPerFrame);
            MaxChunksPerFrame = Math.Max(MaxChunksPerFrame, RebuildCount - chunksBefore);
            MaxFrameRebuildMs = Math.Max(MaxFrameRebuildMs, TotalRebuildMs - msBefore);
            OnChunksRebuilt();
        }

        private void PublishDigs(int budget)
        {
            ExcavationGrid grid = State.Grid;
            while (budget-- > 0 && grid.TryTakeDirtyBatch(rebuildBatch))
                foreach (int chunk in rebuildBatch)
                    Rebuild(chunk, grid.Revision(chunk));
        }

        private void OnChunksRebuilt()
        {
            SalvageWorld world = SalvageWorld.Find();
            if (world != null)
                foreach (SalvageObject item in world.Objects)
                    if (item != null && Contains(item.transform.position))
                        item.ResetGroundRest();
            ChunksRebuilt?.Invoke();
        }

        // Applies every pending change now (load, tests).
        public void RebuildAll()
        {
            if (State == null)
                return;
            PublishDigs(int.MaxValue);
            OnChunksRebuilt();
        }

        // Buried objects uncovered far enough to be taken; persisted so a reload does not bury them again.
        public bool IsExposed(string id) => exposed.Contains(id);
        public void MarkExposed(string id) => exposed.Add(id);

        public ExcavationSaveData Capture() => State?.Capture(Stock, exposed);

        public bool IsValidSave(ExcavationSaveData data) =>
            State != null && State.IsValid(data) && MatchesAuthoredRocks(data);

        private bool MatchesAuthoredRocks(ExcavationSaveData data)
        {
            // The core retains mismatched layouts as pending. Authored IDs and HP apply to this layout only.
            if (data == null || data.regionId != State.RegionId || data.gridVersion != State.GridVersion)
                return true;

            var authored = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (ExcavationRock rock in GetComponentsInChildren<ExcavationRock>(true))
                if (string.IsNullOrWhiteSpace(rock.Id) || !authored.TryAdd(rock.Id, rock.HitPoints))
                    return false;
            var broken = new HashSet<string>(StringComparer.Ordinal);
            if (data.brokenRocks != null)
                foreach (string id in data.brokenRocks)
                {
                    if (string.IsNullOrEmpty(id) || !authored.ContainsKey(id))
                        return false;
                    broken.Add(id);
                }
            if (data.damagedRocks != null)
                foreach (var entry in data.damagedRocks)
                    if (entry == null || string.IsNullOrEmpty(entry.id) ||
                        !authored.TryGetValue(entry.id, out int hitPoints) || entry.hits >= hitPoints)
                        return false;

            if (data.exposed?.Length > 0)
            {
                var exposedIds = new HashSet<string>(data.exposed, StringComparer.Ordinal);
                foreach (var item in FindObjectsByType<BuriedExcavationObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (item.Site == this && !item.MatchesSavedCovers(exposedIds, broken))
                        return false;
            }
            return true;
        }

        public void Restore(ExcavationSaveData data)
        {
            if (State == null)
                return;
            if (!MatchesAuthoredRocks(data))
                throw new ArgumentException("Excavation save conflicts with authored rock covers.", nameof(data));
            if (!State.Restore(data, Stock))
                Debug.LogWarning("Excavation save belongs to another region layout; it is kept and digging is locked.", this);
            // Uncovered objects stay takeable even when the dug ground itself could not be applied.
            if (!ExcavationState.IsEmpty(data))
            {
                exposed.UnionWith(data.exposed);
                foreach (ExcavationRock rock in GetComponentsInChildren<ExcavationRock>(true))
                    if (State.IsRockBroken(rock.Id) || (State.Locked &&
                        Array.IndexOf(data.brokenRocks ?? Array.Empty<string>(), rock.Id) >= 0))
                        rock.gameObject.SetActive(false);
            }
            RebuildAll();
        }

        private void CreateDepthMaterial()
        {
            // Sample a small albedo ramp with per-vertex depth UVs on the existing URP Lit material.
            const int rampSize = 32;
            depthRamp = new Texture2D(rampSize, 1, TextureFormat.RGBA32, false, true)
            {
                name = "Excavation Depth Tint",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            for (int i = 0; i < rampSize; i++)
                depthRamp.SetPixel(i, 0, Color.Lerp(Color.white, new Color(0.84f, 0.79f, 0.72f),
                    i / (float)(rampSize - 1)));
            depthRamp.Apply(false, true);
            depthMaterial = new Material(surfaceMaterial) { mainTexture = depthRamp };
        }

        private void BuildChunkObjects()
        {
            const int n = ExcavationGrid.ChunkCells + 1;
            triangles = new int[ExcavationGrid.ChunkCells * ExcavationGrid.ChunkCells * 6];
            int t = 0;
            for (int j = 0; j < ExcavationGrid.ChunkCells; j++)
            for (int i = 0; i < ExcavationGrid.ChunkCells; i++)
            {
                int a = j * n + i, b = a + 1, c = a + n, d = c + 1;
                // Same split as ExcavationGrid: (a, c, d) and (a, d, b), clockwise seen from above.
                triangles[t++] = a; triangles[t++] = c; triangles[t++] = d;
                triangles[t++] = a; triangles[t++] = d; triangles[t++] = b;
            }
            // The renderer has three private vertices per face. The collider keeps the shared grid indices.
            var renderIndices = new int[triangles.Length];
            for (int i = 0; i < renderIndices.Length; i++)
                renderIndices[i] = i;

            ExcavationGrid grid = State.Grid;
            chunks = new Chunk[grid.ChunksX * grid.ChunksZ];
            for (int cz = 0; cz < grid.ChunksZ; cz++)
            for (int cx = 0; cx < grid.ChunksX; cx++)
            {
                var go = new GameObject($"Excavation Chunk {cx},{cz}");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(cx * ExcavationGrid.ChunkCells * grid.Spacing, 0f,
                    cz * ExcavationGrid.ChunkCells * grid.Spacing);
                go.isStatic = false;
                // Not MarkDynamic: dynamic vertex buffers on D3D12 led to a driver crash on quit after digging.
                var chunk = new Chunk
                {
                    CollisionMesh = new Mesh { name = go.name + " Collision" },
                    RenderMesh = new Mesh { name = go.name + " Surface" },
                    Samples = new Vector3[n * n],
                    FaceVertices = new Vector3[triangles.Length],
                    FaceNormals = new Vector3[triangles.Length],
                    SampleDepthUv = depthMaterial != null ? new Vector2[n * n] : null,
                    FaceDepthUv = depthMaterial != null ? new Vector2[triangles.Length] : null
                };
                for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                    chunk.Samples[z * n + x] = new Vector3(x * grid.Spacing, 0f, z * grid.Spacing);
                for (int i = 0; i < triangles.Length; i++)
                    chunk.FaceVertices[i] = chunk.Samples[triangles[i]];
                chunk.CollisionMesh.vertices = chunk.Samples;
                chunk.CollisionMesh.triangles = triangles;
                chunk.RenderMesh.vertices = chunk.FaceVertices;
                chunk.RenderMesh.triangles = renderIndices;
                go.AddComponent<MeshFilter>().sharedMesh = chunk.RenderMesh;
                MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = depthMaterial != null ? depthMaterial : surfaceMaterial;
                chunk.Collider = go.AddComponent<MeshCollider>();
                chunks[grid.ChunkIndex(cx, cz)] = chunk;
            }
        }

        private void Rebuild(int index, int revision)
        {
            watch.Restart();
            ExcavationGrid grid = State.Grid;
            const int n = ExcavationGrid.ChunkCells + 1;
            int cx = index % grid.ChunksX, cz = index / grid.ChunksX;
            int ox = cx * ExcavationGrid.ChunkCells, oz = cz * ExcavationGrid.ChunkCells;
            Chunk chunk = chunks[index];
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int gx = ox + x, gz = oz + z;
                int k = z * n + x;
                int height = grid.HeightMm(gx, gz);
                chunk.Samples[k].y = height / 1000f;
                if (chunk.SampleDepthUv != null)
                {
                    // Keep the shallow rim the same colour as the undisturbed sand.
                    float tint = Mathf.Clamp01((grid.BaseMm(gx, gz) - height - 12f) / 420f);
                    chunk.SampleDepthUv[k] = new Vector2(tint, 0.5f);
                }
            }

            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                Vector3 v0 = chunk.Samples[a], v1 = chunk.Samples[b], v2 = chunk.Samples[c];
                chunk.FaceVertices[i] = v0;
                chunk.FaceVertices[i + 1] = v1;
                chunk.FaceVertices[i + 2] = v2;
                chunk.FaceNormals[i] = chunk.FaceNormals[i + 1] = chunk.FaceNormals[i + 2] =
                    Vector3.Cross(v1 - v0, v2 - v0).normalized;
                if (chunk.FaceDepthUv != null)
                {
                    chunk.FaceDepthUv[i] = chunk.SampleDepthUv[a];
                    chunk.FaceDepthUv[i + 1] = chunk.SampleDepthUv[b];
                    chunk.FaceDepthUv[i + 2] = chunk.SampleDepthUv[c];
                }
            }

            chunk.CollisionMesh.vertices = chunk.Samples;
            chunk.CollisionMesh.RecalculateBounds();
            chunk.RenderMesh.vertices = chunk.FaceVertices;
            chunk.RenderMesh.normals = chunk.FaceNormals;
            if (chunk.FaceDepthUv != null)
                chunk.RenderMesh.uv = chunk.FaceDepthUv;
            chunk.RenderMesh.bounds = chunk.CollisionMesh.bounds;
            // Reassigning forces PhysX to cook the new shape now, in the same frame as the visual change.
            chunk.Collider.sharedMesh = null;
            chunk.Collider.sharedMesh = chunk.CollisionMesh;
            chunk.BuiltRevision = revision;
            watch.Stop();
            LastRebuildMs = watch.Elapsed.TotalMilliseconds;
            TotalRebuildMs += LastRebuildMs;
            MaxRebuildMs = Math.Max(MaxRebuildMs, LastRebuildMs);
            RebuildCount++;
        }
    }
}
