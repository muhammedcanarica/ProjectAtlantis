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

        internal static ExcavationSite Build(Transform reef, Terrain terrain, GameObject player, Transform boatArea,
            WorldBoundary boundary, Shader lit, GameContent content)
        {
            var profile = Require<ExcavationProfile>(ToolPath + "Profile_C_SimpleArcade.asset");
            Rect hole = HoleBounds(terrain, HoleCells);
            Mesh strip = AssetDatabase.LoadAssetAtPath<Mesh>(TransitionPath);
            RectInt previous = strip == null ? default : MaskFromBounds(terrain, strip.bounds);

            Physics.SyncTransforms();
            var structures = new List<Bounds>();
            foreach (var collider in reef.GetComponentsInChildren<Collider>())
                if (!collider.isTrigger && collider.enabled && collider is not CharacterController &&
                    collider.GetComponentInParent<SalvageObject>() == null &&
                    collider.GetComponentInParent<CluePickup>() == null)
                {
                    Bounds footprint = collider.bounds;
                    if (footprint.min.x <= Patch.xMax && footprint.max.x >= Patch.xMin &&
                        footprint.min.z <= Patch.yMax && footprint.max.z >= Patch.yMin)
                        structures.Add(footprint);
                }
            CreateHeights(terrain, structures, out int[] heights, out int[] floors);
            Material material = BuildMaterial(terrain, hole, lit);
            var patch = new GameObject("West Cache Excavation").AddComponent<ExcavationSite>();
            patch.transform.SetParent(reef, false);
            patch.transform.position = new Vector3(Patch.xMin, 0f, Patch.yMin);
            patch.Configure(RegionId, LayoutRevision, Chunks, Chunks, SpacingMm, profile.DensityKgPerM3,
                profile.CapacityGrams, material, heights, floors);

            var tool = player.AddComponent<ExcavationTool>();
            tool.Configure(patch, player.GetComponentInChildren<Camera>().transform,
                Tool("Shovel"), Tool("Vacuum"), Tool("Jet"), Tool("Drill"));
            tool.ConfigureVacuumUpgrade(content.FindUpgrade(UpgradeStat.Vacuum) ??
                throw new InvalidOperationException("Coral Gardens requires the Vacuum shop upgrade."));
            patch.ConfigureOcean(terrain, profile, HardGround, hole);
            var hud = player.AddComponent<ExcavationHud>();

            strip = BuildStrip(terrain, hole, heights, strip);
            var transition = new GameObject("West Cache Seabed Transition");
            transition.transform.SetParent(reef, false);
            var collision = transition.AddComponent<MeshCollider>();
            collision.sharedMesh = strip;
            transition.AddComponent<MeshFilter>().sharedMesh = strip;
            var renderer = transition.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            var ground = reef.gameObject.AddComponent<Seabed>();
            ground.Configure(terrain, new Seabed.Region { patch = patch, hole = hole, transition = collision });
            boundary.ConfigureSeabed(ground);
            boatArea.GetComponent<SalvageWorld>().ConfigureSeabed(ground);
            BoatSedimentProcessor processor = BuildProcessing(boatArea, patch, player.GetComponent<PlayerInventory>(), content);
            hud.ConfigureSediment(processor);
            BuildDeposit(boatArea, patch, processor);
            WriteHole(terrain.terrainData, previous, HoleCells);
            return patch;
        }

        private static BoatSedimentProcessor BuildProcessing(Transform boatArea, ExcavationSite patch,
            PlayerInventory player, GameContent content)
        {
            var settings = Require<BoatSedimentDefinition>(ToolPath + "Boat_Sediment.asset");
            if (settings.defaultRegion.regionId != patch.RegionId || settings.equipment != content.FindUpgrade(UpgradeStat.SedimentProcessing))
                throw new InvalidOperationException("The sediment region and equipment must match Coral Gardens content.");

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

        internal static void CreateHeights(Terrain terrain, IReadOnlyList<Bounds> structures, out int[] heights, out int[] floors)
        {
            heights = new int[(Cells + 1) * (Cells + 1)];
            floors = new int[heights.Length];
            for (int z = 0; z <= Cells; z++)
            for (int x = 0; x <= Cells; x++)
            {
                float wx = Patch.xMin + x * Spacing, wz = Patch.yMin + z * Spacing;
                int index = z * (Cells + 1) + x;
                heights[index] = Mathf.RoundToInt(1000f * SalvageTestAreaBuilder.Ground(terrain, new Vector2(wx, wz)));
                int inset = Mathf.Min(Mathf.Min(x, Cells - x), Mathf.Min(z, Cells - z));
                int depth = Mathf.Min(1100, inset * 100);
                foreach (Bounds footprint in structures)
                    if (wx >= footprint.min.x - Spacing && wx <= footprint.max.x + Spacing &&
                        wz >= footprint.min.z - Spacing && wz <= footprint.max.z + Spacing)
                    {
                        depth = 0; // Protect the structure and the triangles directly supporting it.
                        break;
                    }
                floors[index] = heights[index] - depth;
            }
        }

        private static Mesh BuildStrip(Terrain terrain, Rect hole, int[] heights, Mesh mesh)
        {
            bool created = mesh == null;
            mesh ??= new Mesh { name = "West Cache Transition" };
            mesh.Clear();
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            Vector2[] corners = { new(0, 0), new(0, 1), new(1, 1), new(1, 0) };
            for (int side = 0; side < corners.Length; side++)
            {
                Vector2 a = corners[side], b = corners[(side + 1) % corners.Length];
                int steps = a.x == b.x ? HoleCells.height : HoleCells.width;
                int outer = vertices.Count;
                for (int i = 0; i <= steps; i++)
                {
                    Vector2 p = Vector2.Lerp(a, b, i / (float)steps);
                    Vector2 world = hole.min + Vector2.Scale(p, hole.size);
                    AddVertex(world, SalvageTestAreaBuilder.Ground(terrain, world));
                }
                int inner = vertices.Count;
                for (int i = 0; i <= Cells; i++)
                {
                    Vector2 p = Vector2.Lerp(a, b, i / (float)Cells);
                    Vector2 world = Patch.min + Vector2.Scale(p, Patch.size);
                    int index = Mathf.RoundToInt(p.y * Cells) * (Cells + 1) + Mathf.RoundToInt(p.x * Cells);
                    AddVertex(world, heights[index] / 1000f);
                }

                int o = 0, n = 0;
                while (o < steps || n < Cells)
                {
                    triangles.Add(outer + o);
                    if (o < steps && (n == Cells || (o + 1) * Cells <= (n + 1) * steps))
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
            SaveAsset(mesh, TransitionPath, created);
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

        private static Material BuildMaterial(Terrain terrain, Rect hole, Shader lit)
        {
            const int resolution = 512;
            string texturePath = AssetPath + "Surface.asset";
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

            string materialPath = AssetPath + "Sand.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            bool newMaterial = material == null;
            material ??= new Material(lit);
            material.SetTexture("_BaseMap", texture);
            material.SetFloat("_Smoothness", CoralGardensGeometry.TerrainSmoothness);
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
