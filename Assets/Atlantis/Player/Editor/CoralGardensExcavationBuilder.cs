using System;
using System.Collections.Generic;
using Atlantis.Core;
using Atlantis.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atlantis.Player.Editor
{
    internal static class CoralGardensExcavationBuilder
    {
        internal const string RegionId = "excavation.coral_gardens.west_cache";
        internal const int LayoutRevision = 1;
        internal const int Chunks = 4;
        internal const int SpacingMm = 125;
        internal const int Cells = Chunks * ExcavationGrid.ChunkCells;
        internal const float Spacing = SpacingMm / 1000f;
        internal static readonly Rect Patch = new(-92f, -47f, Cells * Spacing, Cells * Spacing);
        internal static readonly RectInt HoleCells = new(464, 487, 10, 10);
        private static readonly Rect HardGround = new(13f, 10f, 1f, 1f);
        private const string ToolPath = "Assets/Atlantis/Content/Data/Excavation/";
        private const string AssetPath = "Assets/Atlantis/Content/World/Excavation_WestCache_";
        internal const string TransitionPath = AssetPath + "Transition.asset";
        internal const string CannonId = "salvage.wreck.bronze_cannon.01";
        internal const string StatueId = "salvage.ancient_statue.01";
        internal const string ShipPartId = "salvage.wreck.ship_part.01";
        internal const string CargoCrateId = "salvage.wreck.bound_cargo_crate.01";
        internal const string CargoBellId = "salvage.wreck.bronze_bell.01";
        internal const string AnnexEntranceId = "entrance.ruin.ancient_annex";
        internal const string AnnexMaskId = "salvage.ruin.golden_mask.01";
        internal const string AnnexIdolId = "salvage.ruin.jeweled_idol.01";
        internal const string CargoRegionId = "excavation.coral_gardens.wreck_cargo";
        internal const string AnnexRegionId = "excavation.coral_gardens.ancient_annex";
        private const string CargoAssets = "Assets/Atlantis/Content/World/Excavation_WreckCargo_";
        private const string AnnexAssets = "Assets/Atlantis/Content/World/Excavation_AncientAnnex_";
        private const string LargeDigAssets = "Assets/Atlantis/Content/World/Excavation_LargeDig_";
        internal const int DefaultLargeDigEdge = 64;
        internal static readonly Vector2 LargeDigCenter = new(-76f, 7f);
        internal static Rect LargeDigBounds(int edge) => new(LargeDigCenter - Vector2.one * (edge / 2f), Vector2.one * edge);
        internal static readonly Vector2 CargoCenter = new(55f, -70f);
        internal static readonly Vector2 ShipPartCenter = new(52.8f, -74.1f);
        internal static readonly Vector2 CargoCrateCenter = new(55.9f, -65.4f);
        internal static readonly Vector2 CargoBellCenter = new(57.8f, -71.7f);
        private static readonly (Vector2 Center, float Radius, float Height)[] CargoPockets =
        {
            (ShipPartCenter, 1.5f, 0.12f), (CargoCrateCenter, 1.55f, 0.14f), (CargoBellCenter, 1.75f, 0.17f)
        };

        private static readonly (string Name, string RegionId, string AssetPrefix, string LoadId,
            int Revision, int Chunks, float Burial)[] Operations =
        {
            ("Cannon", "excavation.coral_gardens.cannon", "Assets/Atlantis/Content/World/Excavation_Cannon_", CannonId, 1, 2, 0.89f),
            ("Statue", "excavation.coral_gardens.statue", "Assets/Atlantis/Content/World/Excavation_Statue_", StatueId, 1, 3, 0.74f),
        };

        internal static IEnumerable<string> TransitionPaths
        {
            get
            {
                yield return TransitionPath;
                foreach (var operation in Operations)
                    yield return operation.AssetPrefix + "Transition.asset";
                yield return CargoAssets + "Transition.asset";
                yield return AnnexAssets + "Transition.asset";
                yield return LargeDigAssets + "Transition.asset";
            }
        }

        internal static ExcavationSite Build(Transform reef, Terrain terrain, GameObject player, Transform boatArea,
            WorldBoundary boundary, Shader lit, GameContent content, Transform merchantHull,
            Dictionary<string, SalvageDefinition> definitions, int largeDigEdge = DefaultLargeDigEdge)
        {
            if (largeDigEdge is not (16 or 32 or 64))
                throw new ArgumentOutOfRangeException(nameof(largeDigEdge));
            var profile = Require<ExcavationProfile>(ToolPath + "Profile_C_SimpleArcade.asset");
            Physics.SyncTransforms();
            var structures = new List<Bounds>();
            var largeDigFootings = new List<Bounds>();
            Rect largeBounds = LargeDigBounds(largeDigEdge);
            foreach (var collider in reef.GetComponentsInChildren<Collider>())
                if (!collider.isTrigger && collider.enabled && collider is not CharacterController &&
                    collider.GetComponentInParent<SalvageObject>() == null &&
                    collider.GetComponentInParent<CluePickup>() == null)
                {
                    Bounds footprint = collider.bounds;
                    if (footprint.min.x <= Patch.xMax && footprint.max.x >= Patch.xMin &&
                        footprint.min.z <= Patch.yMax && footprint.max.z >= Patch.yMin)
                        structures.Add(footprint);
                    if (footprint.min.x <= largeBounds.xMax && footprint.max.x >= largeBounds.xMin &&
                        footprint.min.z <= largeBounds.yMax && footprint.max.z >= largeBounds.yMin)
                        largeDigFootings.Add(footprint);
                }
            var kelp = new List<Vector2>();
            foreach (Transform detail in reef.Find("Seabed Details"))
                if (detail.name == OceanLifeModels.TallKelp)
                    kelp.Add(new Vector2(detail.position.x, detail.position.z));
            var regions = new List<Seabed.Region>
            {
                BuildPatch("West Cache", RegionId, AssetPath, Patch, HoleCells, LayoutRevision, HardGround,
                    (x, z) => InFootprints(structures, x, z))
            };
            ExcavationSite patch = regions[0].patch;
            var loads = new Dictionary<string, SalvageObject>(StringComparer.Ordinal);
            foreach (SalvageObject load in reef.GetComponentsInChildren<SalvageObject>())
                loads.Add(load.SalvageId, load);

            foreach (var operation in Operations)
            {
                SalvageObject load = loads[operation.LoadId];
                Vector3 origin = load.transform.position;
                bool cannon = operation.LoadId == CannonId;
                float size = operation.Chunks * ExcavationGrid.ChunkCells * Spacing;
                Rect bounds = new(origin.x - size * 0.5f, origin.z - size * 0.5f, size, size);
                var region = BuildPatch(operation.Name, operation.RegionId, operation.AssetPrefix, bounds,
                    HoleForPatch(terrain, bounds), operation.Revision, default,
                    cannon ? ProtectMerchantFooting : null);
                regions.Add(region);
                if (cannon)
                {
                    // Move the wider load away from the hull while preserving the saved grid and keel footing.
                    Vector3 port = -Vector3.ProjectOnPlane(merchantHull.right, Vector3.up).normalized;
                    Vector3 position = origin + port * 1.25f;
                    position.y = SalvageTestAreaBuilder.Ground(terrain, new Vector2(position.x, position.z)) + 0.02f;
                    load.transform.position = position;
                }
                ExpeditionAreaBuilder.AddHeavyOperation(load, region.patch, boundary, operation.Burial);
            }

            Vector3 merchantStatue = loads["salvage.wreck.ancient_statue.01"].transform.position;
            Rect cargoBounds = new(CargoCenter.x - 6f, CargoCenter.y - 8f, 12f, 16f);
            var cargo = BuildPatch("Wreck Cargo", CargoRegionId, CargoAssets, cargoBounds,
                HoleForPatch(terrain, cargoBounds), 1, default, ProtectCargoFooting, FillCargoSand);
            regions.Add(cargo);
            ExpeditionAreaBuilder.AddWreckCargoOperation(terrain, cargo.patch, boundary, merchantHull.parent,
                loads[ShipPartId], definitions);

            Vector3 annexOrigin = RuinSite.AnnexOrigin(terrain);
            Rect annexBounds = new(annexOrigin.x - 4f, annexOrigin.z - 4f, 8f, 8f);
            var annex = BuildPatch("Ancient Annex", AnnexRegionId, AnnexAssets, annexBounds,
                HoleForPatch(terrain, annexBounds), 1, default, ProtectAnnexFooting, FillAnnexSand);
            regions.Add(annex);
            ExpeditionAreaBuilder.AddAncientAnnex(terrain, annex.patch, annexOrigin, definitions);

            const string largeId = ExcavationSite.LargeDigRegionId;
            // Each scale has a distinct grid version. A save for a different footprint stays pending.
            var large = BuildPatch("Large Dig", largeId, LargeDigAssets, largeBounds,
                HoleForPatch(terrain, largeBounds), largeDigEdge, default, ProtectLargeDigFooting, largeDig: true);
            regions.Add(large);
            ExpeditionAreaBuilder.AddLargeDig(terrain, large.patch, LargeDigCenter, boundary, definitions);

            var tool = player.AddComponent<ExcavationTool>();
            tool.Configure(patch, player.GetComponentInChildren<Camera>().transform,
                Tool("Shovel"), Tool("Vacuum"), Tool("Jet"), Tool("Drill"));
            tool.ConfigureVacuumUpgrade(content.FindUpgrade(UpgradeStat.Vacuum) ??
                throw new InvalidOperationException("Coral Gardens requires the Vacuum shop upgrade."));
            var hud = player.AddComponent<ExcavationHud>();
            var ground = reef.gameObject.AddComponent<Seabed>();
            ground.Configure(terrain, regions.ToArray());
            boundary.ConfigureSeabed(ground);
            boatArea.GetComponent<SalvageWorld>().ConfigureSeabed(ground);
            BoatSedimentProcessor processor = BuildProcessing(boatArea, patch, player.GetComponent<PlayerInventory>(), content);
            hud.ConfigureSediment(processor);
            BuildDeposit(boatArea, patch, processor);
            return patch;

            bool ProtectLargeDigFooting(float x, float z)
            {
                float radius = SeabedDetails.KelpFootprint + Spacing;
                var sample = new Vector2(x, z);
                foreach (Vector2 root in kelp)
                    if ((root - sample).sqrMagnitude <= radius * radius)
                        return true;
                return InFootprints(largeDigFootings, x, z);
            }

            bool ProtectMerchantFooting(float x, float z)
            {
                Vector3 local = merchantHull.InverseTransformPoint(new Vector3(x, merchantHull.position.y, z));
                // Hull-frame footprint along its buried keel and bottom planks.
                return Mathf.Abs(local.x) <= 3.25f + Spacing && local.z >= -10f - Spacing && local.z <= 13.6f + Spacing;
            }

            bool ProtectCargoFooting(float x, float z) => ProtectMerchantFooting(x, z) ||
                (Mathf.Abs(x - merchantStatue.x) <= 0.86f && Mathf.Abs(z - merchantStatue.z) <= 0.86f);

            bool ProtectAnnexFooting(float x, float z)
            {
                float across = Mathf.Abs(x - annexOrigin.x), forward = z - annexOrigin.z;
                return across <= 2.73f && (forward >= 0.5f || (across >= 0.96f && forward >= -0.3f));
            }

            float FillAnnexSand(float x, float z, float groundY)
            {
                float across = Mathf.Abs(x - annexOrigin.x), forward = z - annexOrigin.z;
                float width = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.86f, 1.82f, across));
                float front = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-1.9f, -0.55f, forward));
                float back = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.10f, 0.46f, forward));
                return Mathf.Lerp(groundY, Mathf.Max(groundY, annexOrigin.y + 0.64f), width * front * back);
            }

            Seabed.Region BuildPatch(string name, string id, string assetPrefix, Rect bounds, RectInt holeCells,
                int revision, Rect hardGround, Func<float, float, bool> protectedFooting,
                Func<float, float, float, float> shapeSurface = null, bool largeDig = false)
            {
                Rect hole = HoleBounds(terrain, holeCells);
                string stripPath = assetPrefix + "Transition.asset";
                Mesh strip = AssetDatabase.LoadAssetAtPath<Mesh>(stripPath);
                RectInt previous = strip == null ? default : MaskFromBounds(terrain, strip.bounds);
                int cellsX = Mathf.RoundToInt(bounds.width / Spacing), cellsZ = Mathf.RoundToInt(bounds.height / Spacing);
                CreateHeights(terrain, bounds, cellsX, cellsZ, protectedFooting, shapeSurface,
                    out int[] heights, out int[] floors, largeDig);
                Material material = BuildMaterial(terrain, hole, lit, assetPrefix);
                var site = new GameObject(name + " Excavation").AddComponent<ExcavationSite>();
                site.transform.SetParent(reef, false);
                site.transform.position = new Vector3(bounds.xMin, 0f, bounds.yMin);
                site.Configure(id, revision, cellsX / ExcavationGrid.ChunkCells, cellsZ / ExcavationGrid.ChunkCells,
                    SpacingMm, profile.DensityKgPerM3,
                    profile.CapacityGrams, material, heights, floors, overflow: largeDig);
                site.ConfigureOcean(terrain, profile, hardGround, hole);
                strip = BuildStrip(terrain, hole, bounds, holeCells, cellsX, cellsZ, heights, strip, stripPath, name);
                var transition = new GameObject(name + " Seabed Transition");
                transition.transform.SetParent(reef, false);
                var collision = transition.AddComponent<MeshCollider>();
                collision.sharedMesh = strip;
                transition.AddComponent<MeshFilter>().sharedMesh = strip;
                var renderer = transition.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                WriteHole(terrain.terrainData, previous, holeCells);
                return new Seabed.Region { patch = site, hole = hole, transition = collision };
            }
        }

        private static float FillCargoSand(float x, float z, float groundY)
        {
            float sand = 0f;
            Vector2 point = new(x, z);
            foreach (var pocket in CargoPockets)
            {
                float distance = (point - pocket.Center).magnitude / pocket.Radius;
                sand = Mathf.Max(sand, pocket.Height * (1f - Mathf.SmoothStep(0f, 1f, distance)));
            }
            return groundY + sand;
        }

        private static BoatSedimentProcessor BuildProcessing(Transform boatArea, ExcavationSite patch,
            PlayerInventory player, GameContent content)
        {
            var settings = Require<BoatSedimentDefinition>(ToolPath + "Boat_Sediment.asset");
            if (settings.defaultRegion.regionId != patch.RegionId || settings.equipment != content.FindUpgrade(UpgradeStat.SedimentProcessing))
                throw new InvalidOperationException("The sediment region and equipment must match Coral Gardens content.");
            AddLargeDigDistribution(settings);

            VisualModels.BuildSedimentModels();
            var processor = boatArea.gameObject.AddComponent<BoatSedimentProcessor>();
            processor.Configure(settings, patch, player);
            foreach (var terminal in boatArea.GetComponentsInChildren<BoatTerminal>())
                if (terminal.Kind == BoatTerminalKind.Shop)
                    terminal.ConfigureSedimentShop(processor);

            BuildStation(SedimentStation.Manual, new Vector3(-1.98f, -2.46f, 1.95f), 0f);
            BuildStation(SedimentStation.Sluice, new Vector3(-1.8f, -2.46f, -1.55f), 90f);
            return processor;

            void BuildStation(SedimentStation kind, Vector3 offset, float yaw)
            {
                bool sluice = kind == SedimentStation.Sluice;
                var root = new GameObject(sluice ? "Washing Sluice" : "Manual Sieve");
                root.transform.SetParent(boatArea, false);
                root.transform.SetPositionAndRotation(SalvageTestAreaBuilder.BoatPosition + offset,
                    Quaternion.Euler(0f, yaw, 0f));
                var collider = root.AddComponent<BoxCollider>();
                collider.center = new Vector3(0f, sluice ? 0.78f : 0.58f, 0f);
                collider.size = new Vector3(0.94f, sluice ? 0.86f : 0.57f, sluice ? 1.85f : 0.75f);
                collider.isTrigger = true;
                var station = root.AddComponent<SedimentProcessingStation>();
                station.Configure(processor, kind);

                ModelKit.Place(sluice ? "Station_Sluice" : "Station_SieveStand", root.transform, Vector3.zero, Vector3.zero);
                Transform tray = ModelKit.Place(sluice ? "Station_SluiceBox" : "Station_SieveTray", root.transform,
                    sluice ? new Vector3(0f, 0.71f, 0.77f) : Vector3.up * 0.76f, Vector3.zero).transform;
                ModelKit.Label(root.transform, sluice ? "YIKAMA" : "ELEK",
                    Vector3.up * (sluice ? 1.2f : 1.02f), 180f,
                    sluice ? new Color(0.43f, 0.85f, 1f) : new Color(1f, 0.83f, 0.49f), 0.33f);

                var sand = Flow(root.transform, "Sand flow", sluice ? new Vector3(0f, 1.01f, 0.26f) : Vector3.up * 0.72f,
                    sluice ? new Vector3(0f, -0.2f, 0.9f) : Vector3.down, false);
                var water = sluice ? Flow(root.transform, "Water flow", new Vector3(0f, 1.02f, -0.46f),
                    new Vector3(0f, -0.25f, 1f), true) : null;
                root.AddComponent<SedimentStationEffects>().Configure(sluice ? null : tray, tray, sand, water,
                    ModelKit.Prefab("Mineral_Nugget"), ModelKit.Prefab("Mineral_Gem"), ModelKit.Prefab("Mineral_Coin"), content);
            }
        }

        private static void AddLargeDigDistribution(BoatSedimentDefinition settings)
        {
            const string path = ToolPath + "Distribution_LargeDig.asset";
            var distribution = AssetDatabase.LoadAssetAtPath<SedimentRegionDefinition>(path);
            if (distribution == null)
            {
                distribution = ScriptableObject.CreateInstance<SedimentRegionDefinition>();
                distribution.regionId = ExcavationSite.LargeDigRegionId;
                distribution.profile = settings.defaultRegion.profile;
                distribution.wastePermille = 850;
                distribution.yields = new[] { Yield("Copper", 220), Yield("Silver", 115), Yield("Gold", 45),
                    Yield("Ruby", 12), Yield("OldCoin", 10) };
                AssetDatabase.CreateAsset(distribution, path);
            }
            var regions = new List<SedimentRegionDefinition>(settings.otherRegions ?? Array.Empty<SedimentRegionDefinition>());
            if (!regions.Contains(distribution))
            {
                regions.Add(distribution);
                settings.otherRegions = regions.ToArray();
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssetIfDirty(settings);
            }

            static SedimentRegionDefinition.Entry Yield(string name, int rate) => new()
            {
                mineral = Require<SedimentMineralDefinition>(ToolPath + "Mineral_" + name + ".asset"),
                unitsPerKiloLitre = rate
            };
        }

        private static ParticleSystem Flow(Transform parent, string name, Vector3 position, Vector3 direction, bool water)
        {
            var flow = new GameObject(name).AddComponent<ParticleSystem>();
            flow.transform.SetParent(parent, false);
            flow.transform.localPosition = position;
            flow.transform.localRotation = Quaternion.LookRotation(direction, water ? Vector3.up : Vector3.forward);
            var main = flow.main;
            main.playOnAwake = false;
            main.startLifetime = water ? 0.45f : 0.55f;
            main.startSpeed = water ? 2.4f : 0.7f;
            main.startSize = water ? 0.085f : 0.035f;
            main.maxParticles = 160;
            var emission = flow.emission;
            emission.rateOverTime = water ? 145f : 80f;
            var shape = flow.shape;
            shape.shapeType = ParticleSystemShapeType.Rectangle;
            shape.scale = new Vector3(water ? 0.46f : 0.4f, 0.13f, 1f);
            Material material = ModelKit.FxMaterial(
                water ? "SluiceWater" : "SievedSand",
                water ? new Color(0.35f, 0.85f, 1f, 0.65f) : new Color(0.96f, 0.78f, 0.46f, 0.85f));
            flow.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            AssetDatabase.SaveAssetIfDirty(material);
            return flow;
        }

        private static void BuildDeposit(Transform boatArea, ExcavationSite patch, BoatSedimentProcessor processor)
        {
            var station = GameObject.CreatePrimitive(PrimitiveType.Cube);
            station.name = "Sediment Deposit";
            station.transform.SetParent(boatArea, false);
            // Mount on the outboard side of the 5.8 m operation platform, away from the stations.
            station.transform.position = SalvageTestAreaBuilder.BoatPosition + new Vector3(-3.37f, -2.50f, 1.6f);
            station.transform.localScale = new Vector3(0.8f, 0.7f, 0.8f);
            station.GetComponent<Renderer>().sharedMaterial =
                Require<Material>("Assets/Atlantis/Content/Models/Materials/Visual_Sand.mat");
            station.AddComponent<SedimentDepositZone>().Configure(patch, processor);
            ModelKit.Label(boatArea, "TORTU", station.transform.localPosition + Vector3.up * 0.55f, 180f,
                new Color(1f, 0.83f, 0.49f), 0.35f);
        }

        private static ExcavationToolDefinition Tool(string name) =>
            Require<ExcavationToolDefinition>(ToolPath + $"Tool_{name}.asset");

        private static T Require<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException($"Missing asset at {path}.");

        internal static Rect HoleBounds(Terrain terrain, RectInt cells)
        {
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size / terrain.terrainData.holesResolution;
            return new Rect(origin.x + cells.x * size.x, origin.z + cells.y * size.z,
                cells.width * size.x, cells.height * size.z);
        }

        private static RectInt MaskFromBounds(Terrain terrain, Bounds bounds)
        {
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size / terrain.terrainData.holesResolution;
            return new RectInt(Mathf.RoundToInt((bounds.min.x - origin.x) / size.x),
                Mathf.RoundToInt((bounds.min.z - origin.z) / size.z), Mathf.RoundToInt(bounds.size.x / size.x),
                Mathf.RoundToInt(bounds.size.z / size.z));
        }

        private static RectInt HoleForPatch(Terrain terrain, Rect patch)
        {
            Vector3 origin = terrain.transform.position;
            Vector3 cell = terrain.terrainData.size / terrain.terrainData.holesResolution;
            int x = Mathf.FloorToInt((patch.xMin - origin.x - Spacing) / cell.x);
            int z = Mathf.FloorToInt((patch.yMin - origin.z - Spacing) / cell.z);
            int endX = Mathf.CeilToInt((patch.xMax - origin.x + Spacing) / cell.x);
            int endZ = Mathf.CeilToInt((patch.yMax - origin.z + Spacing) / cell.z);
            return new RectInt(x, z, endX - x, endZ - z);
        }

        internal static void WriteHole(TerrainData data, RectInt previous, RectInt hole)
        {
            if (previous.width > 0 && previous.height > 0 && previous != hole)
                SetHoleCells(data, previous, true);
            SetHoleCells(data, hole, false);
            AssetDatabase.SaveAssetIfDirty(data);
        }

        private static void SetHoleCells(TerrainData data, RectInt area, bool solid)
        {
            var mask = data.GetHoles(area.x, area.y, area.width, area.height);
            bool changed = false;
            for (int z = 0; z < area.height; z++)
            for (int x = 0; x < area.width; x++)
            {
                changed |= mask[z, x] != solid;
                mask[z, x] = solid;
            }
            if (changed)
                data.SetHoles(area.x, area.y, mask);
        }

        internal static void CreateHeights(Terrain terrain, IReadOnlyList<Bounds> structures, out int[] heights, out int[] floors) =>
            CreateHeights(terrain, Patch, Cells, Cells, (x, z) => InFootprints(structures, x, z), null, out heights, out floors);

        private static bool InFootprints(IReadOnlyList<Bounds> structures, float x, float z)
        {
            foreach (Bounds footprint in structures)
                if (x >= footprint.min.x - Spacing && x <= footprint.max.x + Spacing &&
                    z >= footprint.min.z - Spacing && z <= footprint.max.z + Spacing)
                    return true;
            return false;
        }

        private static void CreateHeights(Terrain terrain, Rect patch, int cellsX, int cellsZ,
            Func<float, float, bool> protectedFooting, Func<float, float, float, float> shapeSurface,
            out int[] heights, out int[] floors, bool largeDig = false)
        {
            heights = new int[(cellsX + 1) * (cellsZ + 1)];
            floors = new int[heights.Length];
            for (int z = 0; z <= cellsZ; z++)
            for (int x = 0; x <= cellsX; x++)
            {
                float wx = patch.xMin + x * Spacing, wz = patch.yMin + z * Spacing;
                int index = z * (cellsX + 1) + x;
                int inset = Mathf.Min(Mathf.Min(x, cellsX - x), Mathf.Min(z, cellsZ - z));
                bool pinned = protectedFooting?.Invoke(wx, wz) == true;
                float height = SalvageTestAreaBuilder.Ground(terrain, new Vector2(wx, wz));
                if (!pinned && inset > 0 && shapeSurface != null)
                    height = shapeSurface(wx, wz, height);
                heights[index] = Mathf.RoundToInt(1000f * height);
                int depth = pinned ? 0 : largeDig ? LargeDigDepthMm(inset) : Mathf.Min(1100, inset * 100);
                floors[index] = heights[index] - depth;
            }
        }

        internal static int LargeDigDepthMm(int inset) =>
            Mathf.RoundToInt(Mathf.SmoothStep(0f, ExcavationSite.LargeDigDepthMm, inset * Spacing / 8f));

        private static Mesh BuildStrip(Terrain terrain, Rect hole, Rect patch, RectInt holeCells, int cellsX, int cellsZ, int[] heights,
            Mesh mesh, string path, string name)
        {
            bool created = mesh == null;
            mesh ??= new Mesh { name = name + " Transition" };
            mesh.Clear();
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            Vector2[] corners = { new(0, 0), new(0, 1), new(1, 1), new(1, 0) };
            for (int side = 0; side < corners.Length; side++)
            {
                Vector2 a = corners[side], b = corners[(side + 1) % corners.Length];
                int steps = a.x == b.x ? holeCells.height : holeCells.width;
                int cells = a.x == b.x ? cellsZ : cellsX;
                int outer = vertices.Count;
                for (int i = 0; i <= steps; i++)
                {
                    Vector2 p = Vector2.Lerp(a, b, i / (float)steps);
                    Vector2 world = hole.min + Vector2.Scale(p, hole.size);
                    AddVertex(world, SalvageTestAreaBuilder.Ground(terrain, world));
                }
                int inner = vertices.Count;
                for (int i = 0; i <= cells; i++)
                {
                    Vector2 p = Vector2.Lerp(a, b, i / (float)cells);
                    Vector2 world = patch.min + Vector2.Scale(p, patch.size);
                    int index = Mathf.RoundToInt(p.y * cellsZ) * (cellsX + 1) + Mathf.RoundToInt(p.x * cellsX);
                    AddVertex(world, heights[index] / 1000f);
                }

                int o = 0, n = 0;
                while (o < steps || n < cells)
                {
                    triangles.Add(outer + o);
                    if (o < steps && (n == cells || (o + 1) * cells <= (n + 1) * steps))
                    {
                        triangles.Add(outer + ++o);
                        triangles.Add(inner + n);
                    }
                    else
                    {
                        triangles.Add(inner + n + 1);
                        triangles.Add(inner + n++);
                    }
                }
            }
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            SaveAsset(mesh, path, created);
            return mesh;

            void AddVertex(Vector2 world, float y)
            {
                vertices.Add(new Vector3(world.x, y, world.y));
                Vector3 origin = terrain.transform.position, size = terrain.terrainData.size;
                normals.Add(terrain.terrainData.GetInterpolatedNormal((world.x - origin.x) / size.x,
                    (world.y - origin.z) / size.z));
                uvs.Add(new Vector2((world.x - hole.xMin) / hole.width, (world.y - hole.yMin) / hole.height));
            }
        }

        private static Material BuildMaterial(Terrain terrain, Rect hole, Shader lit, string assetPrefix)
        {
            const int resolution = 512;
            string texturePath = assetPrefix + "Surface.asset";
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            bool newTexture = texture == null;
            texture ??= new Texture2D(resolution, resolution, TextureFormat.RGBA32, true);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Trilinear;
            TerrainData data = terrain.terrainData;
            TerrainLayer[] layers = data.terrainLayers;
            int mapWidth = data.alphamapWidth, mapHeight = data.alphamapHeight;
            float[,,] control = data.GetAlphamaps(0, 0, mapWidth, mapHeight);
            var pixels = new Color32[resolution * resolution];
            Vector3 origin = terrain.transform.position;
            for (int z = 0; z < resolution; z++)
            for (int x = 0; x < resolution; x++)
            {
                float tx = hole.xMin + (x + 0.5f) * hole.width / resolution - origin.x;
                float tz = hole.yMin + (z + 0.5f) * hole.height / resolution - origin.z;
                float u = Mathf.Clamp(tx / data.size.x * (mapWidth - 1), 0f, mapWidth - 1);
                float v = Mathf.Clamp(tz / data.size.z * (mapHeight - 1), 0f, mapHeight - 1);
                int x0 = (int)u, z0 = (int)v, x1 = Mathf.Min(x0 + 1, mapWidth - 1), z1 = Mathf.Min(z0 + 1, mapHeight - 1);
                Color color = Color.clear;
                for (int i = 0; i < layers.Length; i++)
                {
                    TerrainLayer layer = layers[i];
                    Color sample = layer.diffuseTexture.GetPixelBilinear(
                        (tx + layer.tileOffset.x) / layer.tileSize.x, (tz + layer.tileOffset.y) / layer.tileSize.y);
                    float weight = Mathf.Lerp(Mathf.Lerp(control[z0, x0, i], control[z0, x1, i], u - x0),
                        Mathf.Lerp(control[z1, x0, i], control[z1, x1, i], u - x0), v - z0);
                    color += sample.linear * weight;
                }
                color = color.gamma;
                color.a = 1f;
                pixels[z * resolution + x] = color;
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            SaveAsset(texture, texturePath, newTexture);

            string materialPath = assetPrefix + "Sand.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            bool newMaterial = material == null;
            material ??= new Material(lit);
            material.SetTexture("_BaseMap", texture);
            material.SetFloat("_Smoothness", CoralGardensGeometry.TerrainSmoothness);
            if (assetPrefix != AssetPath && assetPrefix != AnnexAssets)
            {
                material.SetFloat("_SpecularHighlights", 0f);
                material.SetFloat("_EnvironmentReflections", 0f);
                material.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            }
            SaveAsset(material, materialPath, newMaterial);
            return material;
        }

        private static void SaveAsset(UnityEngine.Object asset, string path, bool created)
        {
            if (created)
                AssetDatabase.CreateAsset(asset, path);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }
    }
}
