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
        [FormerlySerializedAs("chunkBudgetPerFrame")]
        [SerializeField, Min(1)] private int digBudgetPerFrame = 2;
        [SerializeField] private Material surfaceMaterial;
        [SerializeField] private bool shadeByDepth;
        // Authored surface and lowest allowed height per sample (mm, local), written by the scene builder.
        [SerializeField, HideInInspector] private int[] baseHeightsMm;
        [SerializeField, HideInInspector] private int[] floorHeightsMm;

        private Chunk[] chunks;
        private readonly HashSet<string> exposed = new();
        private readonly List<int> rebuildBatch = new(4);
        private int[] triangles;
        private Material depthMaterial;
        private Texture2D depthRamp;
        private readonly Stopwatch watch = new();

        private sealed class Chunk
        {
            public Mesh Mesh;
            public MeshCollider Collider;
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public Vector2[] DepthUv;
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
        public bool HasPendingRebuilds => State != null && State.Grid.DirtyCount > 0;

        internal void ResetRebuildTimings()
        {
            LastRebuildMs = TotalRebuildMs = MaxRebuildMs = 0;
            RebuildCount = 0;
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
            long capacityGrams, Material material, int[] baseMm, int[] floorMm, bool depthShading = false)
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
        }

        private void Awake() => Initialize();

        // Also called by editor tools (benchmark) where Awake does not run.
        public void Initialize()
        {
            if (State != null)
                return;
            instance = this;
            try
            {
                var grid = new ExcavationGrid(chunksX, chunksZ, spacingMm, baseHeightsMm, floorHeightsMm);
                State = new ExcavationState(regionId, gridVersion, grid, densityKgPerM3);
            }
            catch (ArgumentException error)
            {
                Debug.LogError($"ExcavationSite has no valid authored surface: {error.Message}", this);
                enabled = false;
                return;
            }
            Stock = new SedimentStock(sedimentCapacityGrams);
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
                if (chunk.Mesh != null)
                    Destroy(chunk.Mesh);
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

        public DigOutcome Dig(Vector3 world, ExcavationToolDefinition definition)
        {
            Vector3 local = ToLocal(world);
            return Dig(world, definition.Brush(local.x, local.z), 0);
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
            PublishDigs(digBudgetPerFrame);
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

        public bool IsValidSave(ExcavationSaveData data) => State != null && State.IsValid(data);

        public void Restore(ExcavationSaveData data)
        {
            if (State == null)
                return;
            if (!State.Restore(data, Stock))
                Debug.LogWarning("Excavation save belongs to another region layout; it is kept and digging is locked.", this);
            // Uncovered objects stay takeable even when the dug ground itself could not be applied.
            if (!ExcavationState.IsEmpty(data))
                exposed.UnionWith(data.exposed);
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
                depthRamp.SetPixel(i, 0, Color.Lerp(Color.white, new Color(0.74f, 0.68f, 0.6f),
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
                var mesh = new Mesh { name = go.name };
                var chunk = new Chunk
                {
                    Mesh = mesh,
                    Vertices = new Vector3[n * n],
                    Normals = new Vector3[n * n],
                    DepthUv = depthMaterial != null ? new Vector2[n * n] : null
                };
                for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                    chunk.Vertices[z * n + x] = new Vector3(x * grid.Spacing, 0f, z * grid.Spacing);
                mesh.vertices = chunk.Vertices;
                mesh.triangles = triangles;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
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
            float spacing = grid.Spacing;
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int gx = ox + x, gz = oz + z;
                int k = z * n + x;
                int height = grid.HeightMm(gx, gz);
                chunk.Vertices[k].y = height / 1000f;
                if (chunk.DepthUv != null)
                    chunk.DepthUv[k] = new Vector2(Mathf.Sqrt(Mathf.Clamp01((grid.BaseMm(gx, gz) - height) / 180f)), 0.5f);
                // Normals from the shared grid (central differences), so neighbouring chunks shade without seams.
                float left = grid.HeightMm(Mathf.Max(0, gx - 1), gz), right = grid.HeightMm(Mathf.Min(grid.CellsX, gx + 1), gz);
                float down = grid.HeightMm(gx, Mathf.Max(0, gz - 1)), up = grid.HeightMm(gx, Mathf.Min(grid.CellsZ, gz + 1));
                chunk.Normals[k] = new Vector3((left - right) / 1000f, 2f * spacing, (down - up) / 1000f).normalized;
            }
            chunk.Mesh.vertices = chunk.Vertices;
            chunk.Mesh.normals = chunk.Normals;
            if (chunk.DepthUv != null)
                chunk.Mesh.uv = chunk.DepthUv;
            chunk.Mesh.RecalculateBounds();
            // Reassigning forces PhysX to cook the new shape now, in the same frame as the visual change.
            chunk.Collider.sharedMesh = null;
            chunk.Collider.sharedMesh = chunk.Mesh;
            chunk.BuiltRevision = revision;
            watch.Stop();
            LastRebuildMs = watch.Elapsed.TotalMilliseconds;
            TotalRebuildMs += LastRebuildMs;
            MaxRebuildMs = Math.Max(MaxRebuildMs, LastRebuildMs);
            RebuildCount++;
        }
    }
}
