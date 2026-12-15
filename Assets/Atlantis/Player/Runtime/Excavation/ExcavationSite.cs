using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Atlantis.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using Debug = UnityEngine.Debug;

namespace Atlantis.Player
{
    // One diggable region rendered as chunk meshes with matching MeshColliders. The transform is the
    // region's minimum corner; heights are local Y. Colliders publish the final grid snapshot atomically.
    // Profile C settles the sand above that snapshot using a shared visual height per sample.
    [DefaultExecutionOrder(-50)]
    public sealed class ExcavationSite : MonoBehaviour
    {
        // C's tile-aligned hard band changes the authored layout. Earlier C data stays pending.
        private const int ArcadeGridVersion = 3;
        private const float MaxSandGap = 0.18f; // One full shovel bite, even when several digs publish together.
        private const double LargeDigPreparationBudgetMs = 1.5d;
        private const int SamplesPerChunkSide = ExcavationGrid.ChunkCells + 1;
        private static readonly VertexAttributeDescriptor[] SandLayout =
        {
            new(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2)
        };
        public const string LargeDigRegionId = "excavation.coral_gardens.large_dig";
        public const int LargeDigDepthMm = 4000;

        private static SceneHandle loadedSceneHandle;
        private static long sceneLoadedAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void TrackSceneLoad()
        {
            SceneManager.sceneLoaded -= MarkSceneLoaded;
            SceneManager.sceneLoaded += MarkSceneLoaded;
        }

        private static void MarkSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            loadedSceneHandle = scene.handle;
            sceneLoadedAt = Stopwatch.GetTimestamp();
        }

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
        [SerializeField] private ExcavationProfile simpleArcadeProfile;
        [SerializeField] private GameObject simpleArcadeTestPoints;
        [SerializeField] private Rect simpleArcadeHardGround;
        [SerializeField] private Terrain oceanTerrain;
        [SerializeField] private Rect oceanUvBounds;
        [FormerlySerializedAs("chunkBudgetPerFrame")]
        [SerializeField, Min(1)] private int digBudgetPerFrame = 2;
        [SerializeField, Min(1)] private int colliderCookBudgetPerFrame = 4;
        [SerializeField] private bool discardOverflow;
        [SerializeField] private Material surfaceMaterial;
        [SerializeField] private bool shadeByDepth;
        // Authored surface and lowest allowed height per sample (mm, local), written by the scene builder.
        [SerializeField, HideInInspector] private int[] baseHeightsMm;
        [SerializeField, HideInInspector] private int[] floorHeightsMm;
        [SerializeField, HideInInspector] private int[] hardTopsMm;

        private Chunk[] chunks;
        private readonly HashSet<string> exposed = new();
        private readonly List<int> rebuildBatch = new(4);
        private int bakedInBatch;
        private int preparedRenderCount;
        private int[] publishedLargeHeights, stagedLargeHeights;
        private List<int> stagedRenderBatch;
        private bool[] stagedRenderFlags;
        private bool[] publishedThisPass;
        private bool scopedRefresh;
        private int[] triangles;
        private SandSample[] sand;
        private List<int> settlingSamples, renderUpdates;
        private Material depthMaterial;
        private Texture2D depthRamp;
        private LineRenderer drillCrack;
        private Material crackMaterial;
        private Vector2? activeDrillCentre;
        private ExcavationRock activeDrillRock;

        public ExcavationProfile Profile { get; private set; }
        public DigProfileChoice ProfileChoice { get; private set; }
        public bool UsesArcadeMasks => Profile != null && ProfileChoice == DigProfileChoice.C;
        public int VisibleDrillStage { get; private set; }

        private sealed class Chunk
        {
            public Mesh CollisionMesh, StagedCollisionMesh, RenderMesh, StagedRenderMesh;
            public MeshCollider Collider;
            public MeshFilter Filter;
            public Vector3[] Samples, RenderVertices, RenderNormals;
            public Vector2[] SampleDepthUv, RenderDepthUv;
            public SandVertex[] SandVertices;
            public int BuiltRevision = -1;
            public int StagedRevision;
            public bool HasAlternateTopology;
            public int RenderMinX = SamplesPerChunkSide, RenderMinZ = SamplesPerChunkSide;
            public int RenderMaxX, RenderMaxZ;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SandVertex
        {
            public Vector3 Position, Normal;
            public Vector2 DepthUv;
        }

        private struct SandSample
        {
            public float Height, Start, Target;
            public double Started;
            public bool Settling;
        }

        public ExcavationState State { get; private set; }
        public bool IsLocked => State?.IsLockedFor(Stock) == true;
        public SedimentStock Stock { get; private set; }
        public string RegionId => regionId;
        public bool IsOceanPatch => oceanTerrain != null;
        public bool DiscardsOverflow => discardOverflow;
        public bool IsLargeDig => regionId == LargeDigRegionId;
        private bool UsesStagedSand => UsesArcadeMasks && IsLargeDig;
        private bool HasTestProfiles => gameObject.scene.name == DigProfileArgument.SceneName &&
            balancedProfile != null && arcadeProfile != null;
        internal long ConfiguredCapacityGrams =>
            UsePlaygroundProfile ? EquipmentPlayground.SedimentCapacity :
            (IsOceanPatch ? simpleArcadeProfile : HasTestProfiles ? ProfileFor(DigProfileArgument.Selected) : null)
                ?.CapacityGrams ?? sedimentCapacityGrams;
        private bool UsePlaygroundProfile => EquipmentPlayground.IsPlayground(gameObject.scene) && simpleArcadeProfile != null;
        public int DigBudgetPerFrame { get => digBudgetPerFrame; set => digBudgetPerFrame = Mathf.Max(1, value); }
        public int ColliderCookBudgetPerFrame
        {
            get => Mathf.Max(1, colliderCookBudgetPerFrame);
            set => colliderCookBudgetPerFrame = Mathf.Max(1, value);
        }
        // Rebuild cost of the last processed chunk and running totals, for the performance report.
        public double LastRebuildMs { get; private set; }
        public double TotalRebuildMs { get; private set; }
        public int RebuildCount { get; private set; }
        public double MaxRebuildMs { get; private set; }
        public double MaxFrameRebuildMs { get; private set; }
        public double MaxPublishFrameMs { get; private set; }
        public double MaxPublishSwapMs { get; private set; }
        public int MaxRenderMeshesPreparedPerFrame { get; private set; }
        public int MaxChunksPerFrame { get; private set; }
        public bool HasPendingRebuilds => State != null && (chunks == null || rebuildBatch.Count > 0 || State.Grid.DirtyCount > 0);
        public double FirstSurfaceSceneMs { get; private set; }
        public bool IsSandSettling => settlingSamples?.Count > 0;
        public int ColliderCookCount { get; private set; }
        public int MaxColliderCooksPerFrame { get; private set; }
        public double TotalColliderMs { get; private set; }
        public double MaxColliderMs { get; private set; }
        public int RenderMeshUpdateCount { get; private set; }
        public double TotalRenderMeshMs { get; private set; }
        public double MaxRenderMeshMs { get; private set; }
        public int SandInterpolationFrames { get; private set; }
        public double TotalSandInterpolationMs { get; private set; }
        public double MaxSandInterpolationMs { get; private set; }
        public int MaxSandVerticesPerFrame { get; private set; }

        internal void ResetRebuildTimings()
        {
            LastRebuildMs = TotalRebuildMs = MaxRebuildMs = MaxFrameRebuildMs = 0;
            MaxPublishFrameMs = MaxPublishSwapMs = 0;
            MaxRenderMeshesPreparedPerFrame = 0;
            RebuildCount = MaxChunksPerFrame = 0;
            ColliderCookCount = MaxColliderCooksPerFrame = SandInterpolationFrames = MaxSandVerticesPerFrame = RenderMeshUpdateCount = 0;
            TotalColliderMs = MaxColliderMs = TotalSandInterpolationMs = MaxSandInterpolationMs = 0;
            TotalRenderMeshMs = MaxRenderMeshMs = 0;
        }

        public event Action<DigOutcome, Vector3> Dug;
        public event Action ChunksRebuilt;

        public void Configure(string region, int version, int chunkCountX, int chunkCountZ, int spacing, int density,
            long capacityGrams, Material material, int[] baseMm, int[] floorMm, bool depthShading = false,
            int[] hardMm = null, bool overflow = false)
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
            discardOverflow = overflow;
        }

        private void Awake() => Initialize();

        public void ConfigureProfiles(ExcavationProfile balanced, ExcavationProfile arcade,
            ExcavationProfile simpleArcade = null, GameObject testPoints = null, Rect hardGround = default)
        {
            balancedProfile = balanced;
            arcadeProfile = arcade;
            simpleArcadeProfile = simpleArcade;
            simpleArcadeTestPoints = testPoints;
            simpleArcadeHardGround = hardGround;
        }

        public void ConfigureOcean(Terrain terrain, ExcavationProfile profile, Rect hardGround,
            Rect uvBounds)
        {
            oceanTerrain = terrain;
            oceanUvBounds = uvBounds;
            ConfigureProfiles(null, null, profile, hardGround: hardGround);
        }

        internal ExcavationState CreateState()
        {
            // An authored ocean patch also uses C when read in Edit Mode before Initialize.
            var profile = Profile != null ? Profile : IsOceanPatch ? simpleArcadeProfile : null;
            var choice = Profile == null && IsOceanPatch ? DigProfileChoice.C : ProfileChoice;
            bool arcade = profile != null && choice == DigProfileChoice.C;
            int[] floors = floorHeightsMm;
            int[] hard = hardTopsMm?.Length > 0 ? hardTopsMm : null;
            if (arcade)
            {
                int cellsX = chunksX * ExcavationGrid.ChunkCells, cellsZ = chunksZ * ExcavationGrid.ChunkCells;
                int width = cellsX + 1, count = width * (cellsZ + 1);
                if (floors?.Length != count || baseHeightsMm?.Length != count || (hard != null && hard.Length != count))
                    throw new ArgumentException("One base and floor height per arcade sample are required.");
                if (spacingMm <= 0 || ExcavationState.HardTileSizeMm % spacingMm != 0)
                    throw new ArgumentException("Arcade grid spacing must divide the hard tile size.");

                int[] legacyHard = hard;
                floors = (int[])floors.Clone();
                hard = (int[])floors.Clone();
                int side = ExcavationState.HardTileSizeMm / spacingMm;
                float spacing = spacingMm / 1000f;
                // Classify the tile by its centre, then author its entire half-open footprint.
                for (int z0 = side; z0 + side <= cellsZ; z0 += side)
                for (int x0 = side; x0 + side <= cellsX; x0 += side)
                {
                    int centre = (z0 + side / 2) * width + x0 + side / 2;
                    var point = new Vector2((x0 + side * 0.5f) * spacing, (z0 + side * 0.5f) * spacing);
                    if ((legacyHard == null || legacyHard[centre] <= floorHeightsMm[centre]) &&
                        !simpleArcadeHardGround.Contains(point))
                        continue;
                    bool protectedTile = false;
                    if (IsOceanPatch)
                        for (int z = z0; z < z0 + side; z++)
                        for (int x = x0; x < x0 + side; x++)
                            protectedTile |= floors[z * width + x] == baseHeightsMm[z * width + x];
                    if (protectedTile)
                        continue;
                    for (int z = z0; z < z0 + side; z++)
                    for (int x = x0; x < x0 + side; x++)
                    {
                        int i = z * width + x;
                        hard[i] = baseHeightsMm[i];
                        floors[i] = Mathf.Max(floors[i], hard[i] - profile.HardBandDepthMm);
                    }
                }
            }
            var grid = new ExcavationGrid(chunksX, chunksZ, spacingMm, baseHeightsMm, floors, hard);
            return profile == null ? new ExcavationState(regionId, gridVersion, grid, densityKgPerM3,
                    discardOverflow: discardOverflow) :
                new ExcavationState(regionId, arcade && !IsOceanPatch ? ArcadeGridVersion : gridVersion,
                    grid, profile.DensityKgPerM3, choice.ToString(), profile.SlopePercent, discardOverflow);
        }

        // Also called by editor tools (benchmark) where Awake does not run.
        public void Initialize()
        {
            if (State != null)
                return;
            try
            {
                if (IsOceanPatch || HasTestProfiles || UsePlaygroundProfile)
                {
                    ProfileChoice = IsOceanPatch || UsePlaygroundProfile ? DigProfileChoice.C : DigProfileArgument.Selected;
                    Profile = ProfileFor(ProfileChoice);
                    if (Profile == null)
                        throw new ArgumentException("The excavation profile is missing. Regenerate the scene.");
                }
                Stock = ResolveStock();
                State = CreateState();
                Stock.RegisterRegion(regionId);
            }
            catch (ArgumentException error)
            {
                Debug.LogError($"ExcavationSite initialization failed: {error.Message}", this);
                enabled = false;
                return;
            }
            // SaveManager restores the ocean grids in Start before publishing them for player placement.
            // Scenes without a save publish on their first LateUpdate.
            if (!IsOceanPatch || !Application.isPlaying)
                BuildInitialSurface();
            if (UsesArcadeMasks && simpleArcadeTestPoints != null)
                simpleArcadeTestPoints.SetActive(true);
        }

        private void BuildInitialSurface()
        {
            if (shadeByDepth && surfaceMaterial != null)
                CreateDepthMaterial();
            BuildChunkObjects();
            while (State.Grid.TryTakeDirty(out _, out _)) { }
            if (loadedSceneHandle == gameObject.scene.handle && sceneLoadedAt != 0)
                FirstSurfaceSceneMs = ElapsedMs(sceneLoadedAt);
        }

        private ExcavationProfile ProfileFor(DigProfileChoice choice) => choice switch
        {
            DigProfileChoice.A => balancedProfile,
            DigProfileChoice.B => arcadeProfile,
            _ => simpleArcadeProfile
        };

        private SedimentStock ResolveStock()
        {
            // The standalone editor benchmark has no player and never persists its stock.
            long capacity = ConfiguredCapacityGrams;
            if (!Application.isPlaying)
                return new SedimentStock(capacity);

            ExcavationTool owner = null;
            foreach (var tool in FindObjectsByType<ExcavationTool>(FindObjectsSortMode.None))
                if (tool.gameObject.scene == gameObject.scene)
                {
                    if (owner != null)
                        throw new ArgumentException("The scene must have one player excavation tool.");
                    owner = tool;
                }
            if (owner == null)
                throw new ArgumentException("The scene has no player excavation tool to own the sediment stock.");
            return owner.GetSharedStock(capacity);
        }

        private void OnDisable() => ResetDrill();

        private void OnDestroy()
        {
            if (depthMaterial != null)
                Destroy(depthMaterial);
            if (depthRamp != null)
                Destroy(depthRamp);
            if (crackMaterial != null)
                Destroy(crackMaterial);
            if (chunks == null)
                return;
            // Detach before destroying: a MeshCollider must never outlive its mesh (seen as a release-build
            // crash on quit after many re-cooks).
            foreach (Chunk chunk in chunks)
            {
                if (chunk.Collider != null)
                    chunk.Collider.sharedMesh = null;
                DestroyMesh(chunk.CollisionMesh);
                DestroyMesh(chunk.StagedCollisionMesh);
                DestroyMesh(chunk.RenderMesh);
                if (chunk.StagedRenderMesh != null)
                    DestroyMesh(chunk.StagedRenderMesh);
            }
        }

        private static void DestroyMesh(Mesh mesh)
        {
            if (Application.isPlaying)
                Destroy(mesh);
            else
                DestroyImmediate(mesh);
        }

        public Vector3 ToLocal(Vector3 world) => world - transform.position;

        public static ExcavationSite OwnerOf(Collider collider)
        {
            if (collider is not MeshCollider || collider.transform.parent == null ||
                !collider.transform.parent.TryGetComponent(out ExcavationSite owner) || owner.chunks == null)
                return null;
            var grid = owner.State.Grid;
            float edge = grid.Spacing * ExcavationGrid.ChunkCells;
            Vector3 local = collider.transform.localPosition;
            int x = Mathf.RoundToInt(local.x / edge), z = Mathf.RoundToInt(local.z / edge);
            return x >= 0 && x < grid.ChunksX && z >= 0 && z < grid.ChunksZ &&
                owner.chunks[grid.ChunkIndex(x, z)]?.Collider == collider ? owner : null;
        }

        public bool TryPublishedGroundHeight(Ray ray, out float y)
        {
            y = default;
            if (!Contains(ray.origin) || chunks == null)
                return false;
            var grid = State.Grid;
            Vector3 local = ToLocal(ray.origin);
            float edge = grid.Spacing * ExcavationGrid.ChunkCells;
            int x = Mathf.Min((int)(local.x / edge), grid.ChunksX - 1);
            int z = Mathf.Min((int)(local.z / edge), grid.ChunksZ - 1);
            // Include the neighbouring chunk on exact shared edges where PhysX can reject either face.
            int firstX = local.x - x * edge < 0.001f ? Mathf.Max(0, x - 1) : x;
            int firstZ = local.z - z * edge < 0.001f ? Mathf.Max(0, z - 1) : z;
            for (int cz = z; cz >= firstZ; cz--)
            for (int cx = x; cx >= firstX; cx--)
                if (chunks[grid.ChunkIndex(cx, cz)].Collider.Raycast(ray, out RaycastHit hit, Mathf.Infinity))
                {
                    y = hit.point.y;
                    return true;
                }
            return false;
        }

        public bool Contains(Vector3 world)
        {
            if (State == null)
                return false;
            Vector3 local = ToLocal(world);
            float sizeX = State.Grid.CellsX * State.Grid.Spacing, sizeZ = State.Grid.CellsZ * State.Grid.Spacing;
            return local.x >= 0f && local.z >= 0f && local.x <= sizeX && local.z <= sizeZ;
        }

        public bool ContainsRectangle(float x, float z, float sizeX, float sizeZ) =>
            Contains(new Vector3(x - sizeX * 0.5f, 0f, z - sizeZ * 0.5f)) &&
            Contains(new Vector3(x + sizeX * 0.5f, 0f, z + sizeZ * 0.5f));

        private bool Overlaps(Bounds footprint)
        {
            Vector3 min = ToLocal(footprint.min), max = ToLocal(footprint.max);
            return max.x >= 0f && max.z >= 0f &&
                min.x <= State.Grid.CellsX * State.Grid.Spacing && min.z <= State.Grid.CellsZ * State.Grid.Spacing;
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

        public DigOutcome DigWide(Vector3 world)
        {
            Vector3 local = ToLocal(world);
            // Limit each new cut against the previous surface. The rim recedes as subsequent ticks lower it.
            var brush = IsLargeDig
                ? new DigBrush(local.x, local.z, 2.5f, 0.3f, mask: DigMask.Disc, falloffWidth: 0.75f, wallSlopePercent: 170)
                : new DigBrush(local.x, local.z, 3f, 0.3f, mask: DigMask.Disc, falloffWidth: 0.25f);
            return Dig(world, brush, 0);
        }

        public DigOutcome Dig(Vector3 world, ExcavationToolDefinition definition, Vector3 direction = default) =>
            Dig(world, definition, direction, destination: null);

        internal DigOutcome Dig(Vector3 world, ExcavationToolDefinition definition, Vector3 direction,
            SedimentStock destination)
        {
            if (State == null || !enabled)
                return new DigOutcome(DigResult.NothingToDig);
            if (IsLocked)
                return new DigOutcome(DigResult.Locked);
            DigBrush brush = BrushAt(world, definition, direction);
            if (brush.Disperses && ProtectsSalvage(brush))
            {
                if (brush.Mask == DigMask.HardTile)
                    ResetDrill();
                return new DigOutcome(DigResult.Protected);
            }
            if (brush.Mask == DigMask.HardTile)
            {
                DigOutcome hit = State.DrillTile(State.NextCommandId, brush, Stock, definition.ArcadeTicksPerStage);
                ShowDrillStage(State.DrillStage, brush.X, brush.Z, brush.Radius, null);
                if (hit.Result == DigResult.Dug)
                    Dug?.Invoke(hit, world);
                return hit;
            }
            DigOutcome outcome = Dig(world, brush, 0, destination);
            // A short vacuum tick can report Dug while its grams are still in the sub-gram remainder.
            if (!GameplayRules.LegacySystems && outcome.Result == DigResult.Dug &&
                SalvageWorld.Find(gameObject.scene) is { } operation)
            {
                if (!operation.Goals.IsDone("dig"))
                    operation.Goals.Mark("dig");
                if (definition.kind == ExcavationToolKind.Vacuum && !operation.Goals.IsDone("dig_snail"))
                    operation.Goals.Mark("dig_snail");
            }
            return outcome;
        }

        internal DigResult Preview(Vector3 world, ExcavationToolDefinition definition, Vector3 direction,
            SedimentStock destination = null)
        {
            if (IsLocked)
                return DigResult.Locked;
            DigBrush brush = BrushAt(world, definition, direction);
            return brush.Disperses && ProtectsSalvage(brush) ? DigResult.Protected : State.Preview(brush, destination ?? Stock);
        }

        private DigBrush BrushAt(Vector3 world, ExcavationToolDefinition definition, Vector3 direction)
        {
            Vector3 local = ToLocal(world);
            return Brush(definition, local.x, local.z, direction);
        }

        private bool ProtectsSalvage(DigBrush brush)
        {
            SalvageWorld salvage = SalvageWorld.Find(gameObject.scene);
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
                    (bounds.extents.x * absZ + bounds.extents.z * absX + margin));
                bool overlaps = brush.Mask is DigMask.Strip or DigMask.HardTile
                    ? along <= brush.OuterRadius && across <= brush.OuterHalfWidth
                    : along * along + (across / brush.Aspect) * (across / brush.Aspect) <= brush.OuterRadius * brush.OuterRadius;
                if (overlaps)
                    return true;
            }
            return false;
        }

        internal DigBrush Brush(ExcavationToolDefinition definition, float x, float z, Vector3 direction = default)
        {
            if (!UsesArcadeMasks && Profile != null && definition.CollectsSediment)
                return Profile.Brush(definition.mode, x, z, definition.Growth);
            var axis = new Vector2(direction.x, direction.z).normalized;
            if (axis == Vector2.zero)
                axis = Vector2.up;
            return UsesArcadeMasks ? definition.ArcadeBrush(x, z, axis.x, axis.y,
                IsLargeDig && definition.CollectsSediment ? LargeDigDepthMm : null) :
                definition.Brush(x, z, State.DensityKgPerM3, axis.x, axis.y);
        }

        public float IntervalSeconds(ExcavationToolDefinition definition) =>
            UsesArcadeMasks ? definition.ArcadeIntervalSeconds :
                Profile != null && definition.CollectsSediment ? Profile.Balance(definition.mode).intervalSeconds /
                    (definition.kind == ExcavationToolKind.Shovel ? definition.Growth?.speed ?? 1f : 1f) :
                definition.intervalSeconds;

        internal bool TrackDrillTarget(Vector3 world, ExcavationToolDefinition definition, ExcavationRock rock)
        {
            DigBrush brush = BrushAt(world, definition, default);
            Vector2? centre = rock == null ? new Vector2(brush.X, brush.Z) : null;
            if (activeDrillCentre == centre && activeDrillRock == rock)
                return false;
            ResetDrill();
            activeDrillCentre = centre;
            activeDrillRock = rock;
            return true;
        }

        internal void ResetDrill()
        {
            State?.ResetDrill();
            activeDrillCentre = null;
            activeDrillRock = null;
            ShowDrillStage(0, 0f, 0f, 0f, null);
        }

        internal DigOutcome DrillRock(ExcavationRock rock)
        {
            if (IsLocked)
                return new DigOutcome(DigResult.Locked);
            if (!State.HitRock(rock.Id, rock.HitPoints))
                return new DigOutcome(State.Locked ? DigResult.Locked : DigResult.NothingToDig);
            if (State.IsRockBroken(rock.Id))
            {
                ResetDrill();
                rock.gameObject.SetActive(false);
                ChunksRebuilt?.Invoke();
            }
            else if (UsesArcadeMasks)
            {
                Bounds bounds = rock.GetComponent<Collider>().bounds;
                Vector3 centre = ToLocal(bounds.center);
                int stage = State.HitsOnRock(rock.Id) * 3 / rock.HitPoints;
                ShowDrillStage(stage, centre.x, centre.z, Mathf.Min(bounds.extents.x, bounds.extents.z),
                    bounds.max.y - transform.position.y);
                return new DigOutcome(DigResult.Drilling);
            }
            return new DigOutcome(DigResult.RockHit);
        }

        private static readonly Vector2[] CrackPoints =
        {
            new(-0.85f, -0.42f), new(-0.32f, -0.32f), new(0.02f, 0.12f), new(0.72f, 0.68f),
            new(0.02f, 0.12f), new(0.43f, -0.28f), new(0.83f, -0.65f)
        };

        private void ShowDrillStage(int stage, float x, float z, float radius, float? rockTop)
        {
            VisibleDrillStage = stage;
            if (stage == 0 || surfaceMaterial == null)
            {
                if (drillCrack != null)
                    drillCrack.enabled = false;
                return;
            }

            if (drillCrack == null)
            {
                var overlay = new GameObject("Excavation Drill Crack");
                overlay.transform.SetParent(transform, false);
                drillCrack = overlay.AddComponent<LineRenderer>();
                drillCrack.useWorldSpace = false;
                drillCrack.generateLightingData = true;
                drillCrack.receiveShadows = false;
                drillCrack.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                crackMaterial = new Material(surfaceMaterial);
                drillCrack.sharedMaterial = crackMaterial;
            }
            crackMaterial.color = stage == 1 ? new Color(0.16f, 0.08f, 0.04f) : new Color(0.65f, 0.28f, 0.08f);
            drillCrack.widthMultiplier = stage == 1 ? 0.024f : 0.038f;
            drillCrack.positionCount = stage == 1 ? 4 : CrackPoints.Length;
            for (int i = 0; i < drillCrack.positionCount; i++)
            {
                float px = x + CrackPoints[i].x * radius, pz = z + CrackPoints[i].y * radius;
                float y = rockTop ?? State.Grid.SampleHeight(px, pz);
                drillCrack.SetPosition(i, new Vector3(px, y + 0.012f, pz));
            }
            drillCrack.enabled = true;
        }

        private DigOutcome Dig(Vector3 world, DigBrush brush, long commandId, SedimentStock destination = null)
        {
            if (State == null || !enabled)
                return new DigOutcome(DigResult.NothingToDig);
            if (IsLocked)
                return new DigOutcome(DigResult.Locked);
            long id = commandId > 0 ? commandId : State.NextCommandId;
            SedimentStock stock = destination ?? Stock;
            DigOutcome outcome = State.Dig(id, brush, stock);
#if UNITY_EDITOR || ATLANTIS_DEV
            if (!brush.Disperses && outcome.VolumeLitres > 0d)
                stock.RecordDeveloperDig(Time.timeAsDouble, outcome.VolumeLitres);
#endif
            if (outcome.Result == DigResult.Dug && outcome.ChangedSamples > 0)
                Dug?.Invoke(outcome, world);
            return outcome;
        }

        public int BuiltRevision(int chunk) => chunks != null && chunk >= 0 && chunk < chunks.Length ? chunks[chunk].BuiltRevision : -1;

        // True once the collider of every chunk under the footprint reflects the latest dig.
        public bool IsPublished(Bounds worldFootprint)
        {
            if (chunks == null)
                return false;
            return CheckFootprint(worldFootprint, changedOnly: false);
        }

        internal bool WasPublishedInCurrentRefresh(Bounds worldFootprint) =>
            !scopedRefresh || CheckFootprint(worldFootprint, changedOnly: true);

        private bool CheckFootprint(Bounds worldFootprint, bool changedOnly)
        {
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
                if (changedOnly && publishedThisPass[chunk])
                    return true;
                if (!changedOnly && chunks[chunk].BuiltRevision != State.Grid.Revision(chunk))
                    return false;
            }
            return !changedOnly;
        }

        public float ExposedFraction(Bounds worldFootprint, float worldTopY)
        {
            Vector3 min = ToLocal(worldFootprint.min), max = ToLocal(worldFootprint.max);
            int topMm = Mathf.RoundToInt((worldTopY - transform.position.y) * 1000f);
            return State?.Grid.ExposedFraction(min.x, min.z, max.x, max.z, topMm) ?? 0f;
        }

        private void LateUpdate()
        {
            if (State != null && chunks == null)
            {
                BuildInitialSurface();
                RefreshPublishedWorld();
                return;
            }
            bool publishing = HasPendingRebuilds, settling = IsSandSettling;
            if (!publishing && !settling)
                return;

            double now = Time.unscaledTimeAsDouble;
            float duration = UsesArcadeMasks ? Profile.SandTransitionSeconds : 0f;
            long frameStarted = Stopwatch.GetTimestamp();
            if (settling)
                AdvanceSand(now, duration);
            double sandMs = ElapsedMs(frameStarted);

            bool published = false;
            if (publishing)
            {
                int chunksBefore = RebuildCount;
                int cooksBefore = ColliderCookCount;
                double msBefore = TotalRebuildMs;
                published = PublishDigs(digBudgetPerFrame, ColliderCookBudgetPerFrame, now, duration);
                MaxColliderCooksPerFrame = Math.Max(MaxColliderCooksPerFrame, ColliderCookCount - cooksBefore);
                MaxChunksPerFrame = Math.Max(MaxChunksPerFrame, RebuildCount - chunksBefore);
                MaxFrameRebuildMs = Math.Max(MaxFrameRebuildMs, TotalRebuildMs - msBefore);
            }

            long start = Stopwatch.GetTimestamp();
            if (renderUpdates?.Count > 0)
                MaxSandVerticesPerFrame = Math.Max(MaxSandVerticesPerFrame, UploadSandMeshes());
            if (settling || IsSandSettling)
            {
                sandMs += ElapsedMs(start);
                SandInterpolationFrames++;
                TotalSandInterpolationMs += sandMs;
                MaxSandInterpolationMs = Math.Max(MaxSandInterpolationMs, sandMs);
            }
            if (published)
                RefreshChangedFootprints();
            MaxPublishFrameMs = Math.Max(MaxPublishFrameMs, ElapsedMs(frameStarted));
        }

        private bool PublishDigs(int groupBudget, int cookBudget, double now, float duration)
        {
            if (UsesStagedSand)
                return PublishLargeDigs(groupBudget, cookBudget);
            ExcavationGrid grid = State.Grid;
            bool published = false;
            while (groupBudget > 0 && cookBudget > 0)
            {
                if (rebuildBatch.Count == 0)
                {
                    if (!grid.TryTakeDirtyBatch(rebuildBatch))
                        break;
                    // Freeze all border owners together. Later digs form a new group, even if they touch this one.
                    foreach (int chunk in rebuildBatch)
                        SnapshotChunk(chunk, grid);
                }
                while (bakedInBatch < rebuildBatch.Count && cookBudget > 0)
                {
                    BakeChunk(chunks[rebuildBatch[bakedInBatch++]]);
                    cookBudget--;
                }
                if (bakedInBatch != rebuildBatch.Count)
                    break;

                foreach (int index in rebuildBatch)
                    PublishChunk(index, now, duration);
                rebuildBatch.Clear();
                bakedInBatch = 0;
                groupBudget--;
                published = true;
            }
            return published;
        }

        private bool PublishLargeDigs(int groupBudget, int cookBudget)
        {
            var grid = State.Grid;
            long started = Stopwatch.GetTimestamp();
            bool unlimited = cookBudget == int.MaxValue;
            int prepared = 0, rendersThisFrame = 0;
            int renderBudget = unlimited ? int.MaxValue : cookBudget;
            bool published = false;
            while (groupBudget > 0 && HasTime())
            {
                if (rebuildBatch.Count == 0)
                {
                    if (!grid.TryTakeDirtyBatch(rebuildBatch))
                        break;
                    // Copy packed rows so later commands can continue editing the authority while the group cooks.
                    Array.Copy(publishedLargeHeights, stagedLargeHeights, publishedLargeHeights.Length);
                    foreach (int index in rebuildBatch)
                    {
                        grid.CopyChunkHeightsTo(index, stagedLargeHeights);
                        chunks[index].StagedRevision = grid.Revision(index);
                        QueueStagedRender(index);
                    }
                }

                while (HasTime())
                {
                    bool canCook = cookBudget > 0 && bakedInBatch < rebuildBatch.Count;
                    // Upload alongside cooking. Normal-only neighbours can follow the geometry owners.
                    if (rendersThisFrame < renderBudget && preparedRenderCount < stagedRenderBatch.Count &&
                        (!canCook || preparedRenderCount < bakedInBatch))
                    {
                        int index = stagedRenderBatch[preparedRenderCount++];
                        PrepareLargeRender(index, stagedLargeHeights, chunks[index].StagedRenderMesh);
                        rendersThisFrame++;
                    }
                    else if (canCook)
                    {
                        int index = rebuildBatch[bakedInBatch++];
                        ReadChunkHeights(index, grid, stagedLargeHeights);
                        QueueStagedNormalNeighbours(index, grid);
                        BakeChunk(chunks[index]);
                        cookBudget--;
                    }
                    else
                        break;
                    prepared++;
                }
                if (bakedInBatch != rebuildBatch.Count || preparedRenderCount != stagedRenderBatch.Count || !HasTime())
                    break;

                long swapStarted = Stopwatch.GetTimestamp();
                foreach (int index in rebuildBatch)
                {
                    long startedSwap = Stopwatch.GetTimestamp();
                    SwapCollider(index);
                    RecordRebuild(startedSwap);
                }
                foreach (int index in stagedRenderBatch)
                {
                    Chunk chunk = chunks[index];
                    (chunk.RenderMesh, chunk.StagedRenderMesh) = (chunk.StagedRenderMesh, chunk.RenderMesh);
                    chunk.Filter.sharedMesh = chunk.RenderMesh;
                    stagedRenderFlags[index] = false;
                }
                (publishedLargeHeights, stagedLargeHeights) = (stagedLargeHeights, publishedLargeHeights);
                MaxPublishSwapMs = Math.Max(MaxPublishSwapMs, ElapsedMs(swapStarted));
                stagedRenderBatch.Clear();
                rebuildBatch.Clear();
                bakedInBatch = preparedRenderCount = 0;
                groupBudget--;
                published = true;
                if (cookBudget == 0)
                    break;
            }
            MaxRenderMeshesPreparedPerFrame = Math.Max(MaxRenderMeshesPreparedPerFrame, rendersThisFrame);
            return published;

            bool HasTime() => unlimited || prepared == 0 || ElapsedMs(started) < LargeDigPreparationBudgetMs;
        }

        private void QueueStagedRender(int index)
        {
            if (stagedRenderFlags[index])
                return;
            stagedRenderFlags[index] = true;
            stagedRenderBatch.Add(index);
        }

        private void QueueStagedNormalNeighbours(int index, ExcavationGrid grid)
        {
            const int cells = ExcavationGrid.ChunkCells;
            int cx = index % grid.ChunksX, cz = index / grid.ChunksX;
            int x = cx * cells, z = cz * cells;
            if (cx > 0 && LineChanged(grid.Index(x + 1, z), grid.SamplesX)) QueueStagedRender(index - 1);
            if (cx < grid.ChunksX - 1 && LineChanged(grid.Index(x + cells - 1, z), grid.SamplesX)) QueueStagedRender(index + 1);
            if (cz > 0 && LineChanged(grid.Index(x, z + 1), 1)) QueueStagedRender(index - grid.ChunksX);
            if (cz < grid.ChunksZ - 1 && LineChanged(grid.Index(x, z + cells - 1), 1)) QueueStagedRender(index + grid.ChunksX);

            bool LineChanged(int start, int stride)
            {
                for (int i = 0; i <= cells; i++, start += stride)
                    if (publishedLargeHeights[start] != stagedLargeHeights[start])
                        return true;
                return false;
            }
        }

        private void RefreshChangedFootprints()
        {
            scopedRefresh = true;
            try { RefreshPublishedWorld(); }
            finally
            {
                scopedRefresh = false;
                Array.Clear(publishedThisPass, 0, publishedThisPass.Length);
            }
        }

        public void RefreshPublishedWorld()
        {
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            if (world != null)
                foreach (SalvageObject item in world.Objects)
                    if (item != null && item.isActiveAndEnabled)
                    {
                        Bounds footprint = item.Footprint;
                        if (Overlaps(footprint) && WasPublishedInCurrentRefresh(footprint))
                            item.ResetGroundRest();
                    }
            ChunksRebuilt?.Invoke();
        }

        // Applies every pending change now (load, tests).
        public void RebuildAll(bool notify = true)
        {
            if (State == null)
                return;
            if (chunks == null)
                BuildInitialSurface();
            else
                PublishDigs(int.MaxValue, int.MaxValue, 0d, 0f);
            if (sand != null)
            {
                AdvanceSand(0d, 0f);
                UploadSandMeshes();
            }
            if (notify)
                RefreshPublishedWorld();
            Array.Clear(publishedThisPass, 0, publishedThisPass.Length);
        }

        // Buried objects uncovered far enough to be taken; persisted so a reload does not bury them again.
        public bool IsExposed(string id) => exposed.Contains(id);
        public void MarkExposed(string id) => exposed.Add(id);

        internal void ResetPracticePatch(CreatureCompanionCommands companions = null)
        {
            if (!UsePlaygroundProfile || State == null || IsLocked)
                return;
            ResetPatch(companions);
        }

#if UNITY_EDITOR || ATLANTIS_DEV
        internal void ResetDeveloperPatch()
        {
            if (State == null || IsLocked)
                return;
            ResetPatch();
        }
#endif

        private void ResetPatch(CreatureCompanionCommands companions = null)
        {
            ExcavationState replacement = CreateState();
            long companionDiscarded = companions?.ResetPracticeSediment(this) ?? 0;
#if UNITY_EDITOR || ATLANTIS_DEV
            replacement.PreserveDeveloperSedimentOnReset(State, Stock, companionDiscarded);
#endif
            Stock.ReplaceResetRegion(State, replacement);
            ResetDrill();
            exposed.Clear();
            rebuildBatch.Clear();
            bakedInBatch = 0;
            State = replacement;
            foreach (ExcavationRock rock in GetComponentsInChildren<ExcavationRock>(true))
                rock.gameObject.SetActive(true);
            State.Grid.MarkAllDirty();
            RebuildAll(notify: false);
        }

        public ExcavationSaveData Capture(bool shared = false) => State?.Capture(Stock, exposed, shared);

        public bool IsValidSave(ExcavationSaveData data, bool shared = false) =>
            State != null && State.IsValid(data, shared) && MatchesAuthoredObjects(data, shared);

        private bool MatchesAuthoredObjects(ExcavationSaveData data, bool validateExposedIds)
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
                    if (item.Site == this)
                    {
                        if (!item.MatchesSavedCovers(exposedIds, broken))
                            return false;
                        if (validateExposedIds)
                            exposedIds.Remove(item.GetComponent<SalvageObject>().SalvageId);
                    }
                foreach (var entrance in GetComponentsInChildren<ExcavatedEntrance>(true))
                    if (entrance.Site == this)
                        exposedIds.Remove(entrance.Id);
                if (validateExposedIds && exposedIds.Count > 0)
                    return false;
            }
            return true;
        }

        public void Restore(ExcavationSaveData data, bool shared = false, bool publish = true)
        {
            if (State == null)
                return;
            if (!MatchesAuthoredObjects(data, shared))
                throw new ArgumentException("Excavation save conflicts with authored rocks or buried loot.", nameof(data));
            if (!State.Restore(data, Stock, shared))
                Debug.LogWarning("Excavation save belongs to another region layout; it is kept and digging is locked.", this);
            ResetDrill();
            // Uncovered objects stay takeable even when the dug ground itself could not be applied.
            if (!ExcavationState.IsEmpty(data))
            {
                exposed.UnionWith(data.exposed);
                foreach (ExcavationRock rock in GetComponentsInChildren<ExcavationRock>(true))
                    if (State.IsRockBroken(rock.Id) || (State.Locked &&
                        Array.IndexOf(data.brokenRocks ?? Array.Empty<string>(), rock.Id) >= 0))
                        rock.gameObject.SetActive(false);
            }
            if (publish)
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
                filterMode = UsesArcadeMasks ? FilterMode.Point : FilterMode.Bilinear
            };
            Color disturbed = UsesArcadeMasks ? new Color(0.66f, 0.56f, 0.45f) : new Color(0.84f, 0.79f, 0.72f);
            for (int i = 0; i < rampSize; i++)
                depthRamp.SetPixel(i, 0, Color.Lerp(Color.white, disturbed,
                    i / (float)(rampSize - 1)));
            depthRamp.Apply(false, true);
            depthMaterial = new Material(surfaceMaterial) { mainTexture = depthRamp };
        }

        private void BuildChunkObjects()
        {
            const int n = SamplesPerChunkSide;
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
            bool smooth = UsesArcadeMasks;
            chunks = new Chunk[grid.ChunksX * grid.ChunksZ];
            publishedThisPass = new bool[chunks.Length];
            rebuildBatch.Capacity = chunks.Length;
            int[] renderIndices = null;
            ushort[] sandIndices = null;
            if (smooth)
            {
                if (UsesStagedSand)
                {
                    publishedLargeHeights = new int[grid.SamplesX * grid.SamplesZ];
                    stagedLargeHeights = new int[publishedLargeHeights.Length];
                    grid.CopyHeightsTo(publishedLargeHeights);
                    stagedRenderBatch = new List<int>(chunks.Length);
                    stagedRenderFlags = new bool[chunks.Length];
                }
                else
                {
                    sand = new SandSample[grid.SamplesX * grid.SamplesZ];
                    for (int z = 0; z < grid.SamplesZ; z++)
                    for (int x = 0; x < grid.SamplesX; x++)
                        sand[grid.Index(x, z)].Height = sand[grid.Index(x, z)].Target = grid.HeightMm(x, z) / 1000f;
                    settlingSamples = new List<int>(sand.Length);
                    renderUpdates = new List<int>(chunks.Length);
                }
                sandIndices = new ushort[triangles.Length];
                for (int i = 0; i < sandIndices.Length; i++)
                    sandIndices[i] = (ushort)triangles[i];
            }
            else
            {
                // Faceted profiles have three private render vertices per face.
                renderIndices = new int[triangles.Length];
                for (int i = 0; i < renderIndices.Length; i++)
                    renderIndices[i] = i;
            }
            for (int cz = 0; cz < grid.ChunksZ; cz++)
            for (int cx = 0; cx < grid.ChunksX; cx++)
            {
                long start = Stopwatch.GetTimestamp();
                int index = grid.ChunkIndex(cx, cz);
                var go = new GameObject($"Excavation Chunk {cx},{cz}");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(cx * ExcavationGrid.ChunkCells * grid.Spacing, 0f,
                    cz * ExcavationGrid.ChunkCells * grid.Spacing);
                go.isStatic = false;
                int ox = cx * ExcavationGrid.ChunkCells, oz = cz * ExcavationGrid.ChunkCells;
                // Not MarkDynamic: dynamic vertex buffers on D3D12 led to a driver crash on quit after digging.
                var chunk = new Chunk
                {
                    CollisionMesh = new Mesh { name = go.name + " Collision" },
                    StagedCollisionMesh = new Mesh { name = go.name + " Staged Collision" },
                    RenderMesh = new Mesh { name = go.name + " Surface" },
                    Samples = new Vector3[n * n],
                    BuiltRevision = grid.Revision(index),
                };
                for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                    chunk.Samples[z * n + x] = new Vector3(x * grid.Spacing,
                        grid.HeightMm(ox + x, oz + z) / 1000f, z * grid.Spacing);
                chunk.CollisionMesh.SetVertices(chunk.Samples);
                chunk.CollisionMesh.triangles = triangles;
                if (smooth)
                    InitializeSandMesh(chunk, grid, ox, oz, sandIndices);
                else
                {
                    chunk.RenderVertices = new Vector3[triangles.Length];
                    chunk.RenderNormals = new Vector3[triangles.Length];
                    if (depthMaterial != null)
                    {
                        chunk.SampleDepthUv = new Vector2[n * n];
                        chunk.RenderDepthUv = new Vector2[triangles.Length];
                    }
                    chunk.RenderMesh.vertices = chunk.RenderVertices;
                    chunk.RenderMesh.triangles = renderIndices;
                    SetDepthUvs(chunk, grid, ox, oz);
                    UploadFacetedMesh(chunk);
                }
                // MeshCollider takes an existing MeshFilter's mesh on creation. Add it first and let
                // the initial publish assign the separate collision mesh explicitly.
                chunk.Collider = go.AddComponent<MeshCollider>();
                // Large dig vertices are unique in XZ and every triangle has a fixed positive XZ area.
                if (UsesStagedSand)
                    chunk.Collider.cookingOptions &= ~(MeshColliderCookingOptions.EnableMeshCleaning |
                        MeshColliderCookingOptions.WeldColocatedVertices);
                long colliderStart = Stopwatch.GetTimestamp();
                chunk.Collider.sharedMesh = chunk.CollisionMesh;
                RecordColliderCook(colliderStart);
                chunk.Filter = go.AddComponent<MeshFilter>();
                chunk.Filter.sharedMesh = chunk.RenderMesh;
                MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = depthMaterial != null ? depthMaterial : surfaceMaterial;
                if (IsOceanPatch)
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                chunks[index] = chunk;
                if (UsesStagedSand)
                {
                    chunk.StagedRenderMesh = new Mesh { name = go.name + " Staged Surface" };
                    ConfigureSandMesh(chunk.StagedRenderMesh, sandIndices, chunk.RenderMesh.bounds);
                    PrepareLargeRender(index, publishedLargeHeights, chunk.RenderMesh);
                }
                else if (smooth)
                    QueueSandMesh(index, 0, 0, n - 1, n - 1);
                RecordRebuild(start);
            }
            if (sand != null)
                UploadSandMeshes();
        }

        private void InitializeSandMesh(Chunk chunk, ExcavationGrid grid, int ox, int oz, ushort[] indices)
        {
            const int n = SamplesPerChunkSide;
            chunk.SandVertices = new SandVertex[n * n];
            int minMm = int.MaxValue, maxMm = int.MinValue;
            TerrainData terrainData = IsOceanPatch ? oceanTerrain.terrainData : null;
            Vector3 terrainOrigin = IsOceanPatch ? oceanTerrain.transform.position : default;
            Vector3 terrainSize = terrainData != null ? terrainData.size : default;
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int vertex = z * n + x;
                int gx = ox + x, gz = oz + z;
                ref SandVertex render = ref chunk.SandVertices[vertex];
                render.Position = chunk.Samples[vertex];
                render.Normal = Vector3.up;
                if (terrainData != null)
                {
                    Vector3 world = transform.position + new Vector3(gx * grid.Spacing, 0f, gz * grid.Spacing);
                    render.DepthUv = new Vector2((world.x - oceanUvBounds.xMin) / oceanUvBounds.width,
                        (world.z - oceanUvBounds.yMin) / oceanUvBounds.height);
                    if (gx == 0 || gz == 0 || gx == grid.CellsX || gz == grid.CellsZ)
                    {
                        Vector3 local = world - terrainOrigin;
                        render.Normal = terrainData.GetInterpolatedNormal(local.x / terrainSize.x, local.z / terrainSize.z);
                    }
                }
                minMm = Math.Min(minMm, grid.FloorMm(gx, gz));
                maxMm = Math.Max(maxMm, grid.BaseMm(gx, gz));
            }
            // Each transition stays inside the authored floor/base envelope. Set it once for render culling.
            float edge = ExcavationGrid.ChunkCells * grid.Spacing;
            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(0f, minMm / 1000f, 0f), new Vector3(edge, maxMm / 1000f, edge));
            ConfigureSandMesh(chunk.RenderMesh, indices, bounds);
        }

        private static void ConfigureSandMesh(Mesh mesh, ushort[] indices, Bounds bounds)
        {
            const int n = SamplesPerChunkSide;
            mesh.SetVertexBufferParams(n * n, SandLayout);
            mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(indices, 0, 0, indices.Length);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length)
            {
                bounds = bounds,
                vertexCount = n * n
            }, MeshUpdateFlags.DontRecalculateBounds);
            mesh.bounds = bounds;
        }

        private void SnapshotChunk(int index, ExcavationGrid grid)
        {
            const int n = SamplesPerChunkSide;
            int ox = index % grid.ChunksX * ExcavationGrid.ChunkCells;
            int oz = index / grid.ChunksX * ExcavationGrid.ChunkCells;
            Chunk chunk = chunks[index];
            chunk.StagedRevision = grid.Revision(index);
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
                chunk.Samples[z * n + x].y = grid.HeightMm(ox + x, oz + z) / 1000f;
        }

        private void ReadChunkHeights(int index, ExcavationGrid grid, int[] heights)
        {
            const int n = SamplesPerChunkSide;
            int ox = index % grid.ChunksX * ExcavationGrid.ChunkCells;
            int oz = index / grid.ChunksX * ExcavationGrid.ChunkCells;
            Vector3[] vertices = chunks[index].Samples;
            for (int z = 0; z < n; z++)
            {
                int row = grid.Index(ox, oz + z);
                for (int x = 0; x < n; x++)
                    vertices[z * n + x].y = heights[row + x] / 1000f;
            }
        }

        private void PrepareLargeRender(int index, int[] heights, Mesh mesh)
        {
            long started = Stopwatch.GetTimestamp();
            var grid = State.Grid;
            const int n = SamplesPerChunkSide;
            int ox = index % grid.ChunksX * ExcavationGrid.ChunkCells;
            int oz = index / grid.ChunksX * ExcavationGrid.ChunkCells;
            int stride = grid.SamplesX;
            float normalScale = 0.0005f / grid.Spacing;
            SandVertex[] vertices = chunks[index].SandVertices;
            for (int z = 0; z < n; z++)
            {
                int gz = oz + z;
                int row = grid.Index(ox, gz);
                bool outerRow = gz == 0 || gz == grid.CellsZ;
                for (int x = 0; x < n; x++)
                {
                    int gx = ox + x, sample = row + x;
                    ref SandVertex vertex = ref vertices[z * n + x];
                    vertex.Position.y = heights[sample] / 1000f;
                    if (outerRow || gx == 0 || gx == grid.CellsX)
                        continue; // Preserve the terrain normal where the patch meets the seam strip.
                    vertex.Normal = new Vector3((heights[sample - 1] - heights[sample + 1]) * normalScale,
                        1f, (heights[sample - stride] - heights[sample + stride]) * normalScale).normalized;
                }
            }
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Length, flags: MeshUpdateFlags.DontNotifyMeshUsers);
            RecordRenderMeshUpdate(started);
        }

        private void BakeChunk(Chunk chunk)
        {
            long colliderStart = Stopwatch.GetTimestamp();
            Mesh mesh = chunk.StagedCollisionMesh;
            mesh.SetVertices(chunk.Samples);
            if (!chunk.HasAlternateTopology)
            {
                mesh.SetTriangles(triangles, 0, calculateBounds: false);
                chunk.HasAlternateTopology = true;
            }
            mesh.RecalculateBounds();
            // Both meshes use the collider's options and the chunk transform has unit scale, so
            // binding the baked mesh can reuse this cook when the whole group is ready.
            Physics.BakeMesh(mesh.GetEntityId(), false, chunk.Collider.cookingOptions);
            RecordColliderCook(colliderStart);
        }

        private void RecordColliderCook(long colliderStart)
        {
            ColliderCookCount++;
            double colliderMs = ElapsedMs(colliderStart);
            TotalColliderMs += colliderMs;
            MaxColliderMs = Math.Max(MaxColliderMs, colliderMs);
        }

        private void PublishChunk(int index, double now, float duration)
        {
            long start = Stopwatch.GetTimestamp();
            Chunk chunk = SwapCollider(index);
            var grid = State.Grid;
            int ox = index % grid.ChunksX * ExcavationGrid.ChunkCells;
            int oz = index / grid.ChunksX * ExcavationGrid.ChunkCells;
            const int n = SamplesPerChunkSide;
            if (sand == null)
            {
                SetDepthUvs(chunk, grid, ox, oz);
                UploadFacetedMesh(chunk);
            }
            else
                for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                    RetargetSand(ox + x, oz + z, chunk.Samples[z * n + x].y, now, duration);

            RecordRebuild(start);
        }

        private Chunk SwapCollider(int index)
        {
            Chunk chunk = chunks[index];
            (chunk.CollisionMesh, chunk.StagedCollisionMesh) = (chunk.StagedCollisionMesh, chunk.CollisionMesh);
            chunk.Collider.sharedMesh = chunk.CollisionMesh;
            chunk.BuiltRevision = chunk.StagedRevision;
            publishedThisPass[index] = true;
            return chunk;
        }

        private void RecordRebuild(long start)
        {
            LastRebuildMs = ElapsedMs(start);
            TotalRebuildMs += LastRebuildMs;
            MaxRebuildMs = Math.Max(MaxRebuildMs, LastRebuildMs);
            RebuildCount++;
        }

        private static void SetDepthUvs(Chunk chunk, ExcavationGrid grid, int ox, int oz)
        {
            if (chunk.SampleDepthUv == null)
                return;
            const int n = SamplesPerChunkSide;
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int k = z * n + x;
                float drop = grid.BaseMm(ox + x, oz + z) - chunk.Samples[k].y * 1000f;
                chunk.SampleDepthUv[k] = new Vector2(Mathf.Clamp01((drop - 12f) / 420f), 0.5f);
            }
        }

        private void UploadFacetedMesh(Chunk chunk)
        {
            long started = Stopwatch.GetTimestamp();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                Vector3 v0 = chunk.Samples[a], v1 = chunk.Samples[b], v2 = chunk.Samples[c];
                chunk.RenderVertices[i] = v0;
                chunk.RenderVertices[i + 1] = v1;
                chunk.RenderVertices[i + 2] = v2;
                chunk.RenderNormals[i] = chunk.RenderNormals[i + 1] = chunk.RenderNormals[i + 2] =
                    Vector3.Cross(v1 - v0, v2 - v0).normalized;
                if (chunk.RenderDepthUv != null)
                {
                    chunk.RenderDepthUv[i] = chunk.SampleDepthUv[a];
                    chunk.RenderDepthUv[i + 1] = chunk.SampleDepthUv[b];
                    chunk.RenderDepthUv[i + 2] = chunk.SampleDepthUv[c];
                }
            }

            chunk.RenderMesh.vertices = chunk.RenderVertices;
            chunk.RenderMesh.normals = chunk.RenderNormals;
            if (chunk.RenderDepthUv != null)
                chunk.RenderMesh.uv = chunk.RenderDepthUv;
            chunk.RenderMesh.bounds = chunk.CollisionMesh.bounds;
            RecordRenderMeshUpdate(started);
        }

        private void RetargetSand(int x, int z, float height, double now, float duration)
        {
            ExcavationGrid grid = State.Grid;
            int index = grid.Index(x, z);
            ref SandSample sample = ref sand[index];
            if (sample.Target == height)
                return;

            sample.Target = height;
            if (duration <= 0f || height >= sample.Height || grid.HardTopMm(x, z) > grid.FloorMm(x, z))
            {
                // Load, raised heights and hard tile breaks take effect immediately.
                SetSandHeight(x, z, ref sample, height);
                return;
            }

            sample.Start = Mathf.Min(sample.Height, height + MaxSandGap);
            sample.Started = now;
            SetSandHeight(x, z, ref sample, sample.Start);
            if (!sample.Settling)
            {
                sample.Settling = true;
                settlingSamples.Add(index);
            }
        }

        private void AdvanceSand(double now, float duration)
        {
            int stride = State.Grid.SamplesX;
            for (int i = settlingSamples.Count - 1; i >= 0; i--)
            {
                int index = settlingSamples[i];
                ref SandSample sample = ref sand[index];
                float t = duration > 0f && sample.Height != sample.Target
                    ? Mathf.Clamp01((float)((now - sample.Started) / duration)) : 1f;
                float height = t < 1f ? Mathf.SmoothStep(sample.Start, sample.Target, t) : sample.Target;
                SetSandHeight(index % stride, index / stride, ref sample, height);
                if (t >= 1f)
                {
                    sample.Settling = false;
                    int last = settlingSamples.Count - 1;
                    settlingSamples[i] = settlingSamples[last];
                    settlingSamples.RemoveAt(last);
                }
            }
        }

        private void SetSandHeight(int x, int z, ref SandSample sample, float height)
        {
            if (sample.Height == height)
                return;
            sample.Height = height;

            // Owners of this sample and of the four normals that read it (one sample across an edge).
            const int side = ExcavationGrid.ChunkCells;
            ExcavationGrid grid = State.Grid;
            int x0 = Math.Max(0, (x - 1) / side), x1 = Math.Min(grid.ChunksX - 1, x / side);
            int z0 = Math.Max(0, (z - 1) / side), z1 = Math.Min(grid.ChunksZ - 1, z / side);
            int nx0 = Math.Max(0, (x - 2) / side), nx1 = Math.Min(grid.ChunksX - 1, (x + 1) / side);
            int nz0 = Math.Max(0, (z - 2) / side), nz1 = Math.Min(grid.ChunksZ - 1, (z + 1) / side);
            for (int cz = z0; cz <= z1; cz++)
            for (int cx = nx0; cx <= nx1; cx++)
                TouchSandMesh(grid, cx, cz, x, z);
            for (int cx = x0; cx <= x1; cx++)
            {
                if (nz0 < z0)
                    TouchSandMesh(grid, cx, nz0, x, z);
                if (nz1 > z1)
                    TouchSandMesh(grid, cx, nz1, x, z);
            }
        }

        private void TouchSandMesh(ExcavationGrid grid, int cx, int cz, int x, int z)
        {
            const int side = ExcavationGrid.ChunkCells;
            int localX = x - cx * side, localZ = z - cz * side;
            QueueSandMesh(grid.ChunkIndex(cx, cz), Math.Max(0, localX - 1), Math.Max(0, localZ - 1),
                Math.Min(side, localX + 1), Math.Min(side, localZ + 1));
        }

        private void QueueSandMesh(int index, int x0, int z0, int x1, int z1)
        {
            Chunk chunk = chunks[index];
            if (chunk.RenderMinX == SamplesPerChunkSide)
                renderUpdates.Add(index);
            chunk.RenderMinX = Math.Min(chunk.RenderMinX, x0);
            chunk.RenderMinZ = Math.Min(chunk.RenderMinZ, z0);
            chunk.RenderMaxX = Math.Max(chunk.RenderMaxX, x1);
            chunk.RenderMaxZ = Math.Max(chunk.RenderMaxZ, z1);
        }

        private int UploadSandMeshes()
        {
            ExcavationGrid grid = State.Grid;
            bool ocean = IsOceanPatch;
            const int n = SamplesPerChunkSide;
            int stride = grid.SamplesX;
            float inverseSpacing = 1f / grid.Spacing;
            int verticesRecomputed = 0;
            foreach (int index in renderUpdates)
            {
                long started = Stopwatch.GetTimestamp();
                Chunk chunk = chunks[index];
                int ox = index % grid.ChunksX * ExcavationGrid.ChunkCells;
                int oz = index / grid.ChunksX * ExcavationGrid.ChunkCells;
                for (int z = chunk.RenderMinZ; z <= chunk.RenderMaxZ; z++)
                {
                    int gz = oz + z, row = gz * stride;
                    int northRow = gz == grid.CellsZ ? row : row + stride;
                    int southRow = gz == 0 ? row : row - stride;
                    float zScale = gz == 0 || gz == grid.CellsZ ? inverseSpacing : inverseSpacing * 0.5f;
                    for (int x = chunk.RenderMinX; x <= chunk.RenderMaxX; x++)
                    {
                        int gx = ox + x, sample = row + gx, vertex = z * n + x;
                        int west = gx == 0 ? sample : sample - 1;
                        int east = gx == grid.CellsX ? sample : sample + 1;
                        float xScale = gx == 0 || gx == grid.CellsX ? inverseSpacing : inverseSpacing * 0.5f;
                        float height = sand[sample].Height;
                        ref SandVertex render = ref chunk.SandVertices[vertex];
                        render.Position.y = height;
                        // The pinned ocean edge keeps its authored Terrain normal across all publishes.
                        if (ocean && (gx == 0 || gz == 0 || gx == grid.CellsX || gz == grid.CellsZ))
                            continue;
                        // Central differences in the region's shared visual heightfield, one-sided at its perimeter.
                        render.Normal = new Vector3((sand[west].Height - sand[east].Height) * xScale,
                            1f, (sand[southRow + gx].Height - sand[northRow + gx].Height) * zScale).normalized;
                        if (!ocean && depthMaterial != null)
                            render.DepthUv = new Vector2(
                                Mathf.Clamp01((grid.BaseMm(gx, gz) - height * 1000f) / 32f), 0.5f);
                    }
                }
                verticesRecomputed += (chunk.RenderMaxZ - chunk.RenderMinZ + 1) * (chunk.RenderMaxX - chunk.RenderMinX + 1);
                // One upload per chunk. Unchanged vertices between covered rows already hold current values.
                int first = chunk.RenderMinZ * n + chunk.RenderMinX;
                int last = chunk.RenderMaxZ * n + chunk.RenderMaxX;
                chunk.RenderMesh.SetVertexBufferData(chunk.SandVertices, first, first, last - first + 1,
                    flags: MeshUpdateFlags.DontNotifyMeshUsers);
                chunk.RenderMinX = chunk.RenderMinZ = n;
                chunk.RenderMaxX = chunk.RenderMaxZ = 0;
                RecordRenderMeshUpdate(started);
            }
            renderUpdates.Clear();
            return verticesRecomputed;
        }

        private void RecordRenderMeshUpdate(long started)
        {
            double elapsed = ElapsedMs(started);
            RenderMeshUpdateCount++;
            TotalRenderMeshMs += elapsed;
            MaxRenderMeshMs = Math.Max(MaxRenderMeshMs, elapsed);
        }

        private static double ElapsedMs(long started) => (Stopwatch.GetTimestamp() - started) * (1000d / Stopwatch.Frequency);
    }
}
