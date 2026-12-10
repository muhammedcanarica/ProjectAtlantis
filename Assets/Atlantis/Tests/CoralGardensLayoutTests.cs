using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using Atlantis.Creatures;
using Atlantis.Player;
using Atlantis.Player.Editor;
using Atlantis.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Atlantis.Tests.EditMode
{
    public sealed class CoralGardensLayoutTests
    {
        private const string World = "Assets/Atlantis/Content/World/";
        private const string Scenes = "Assets/Atlantis/Scenes/";

        [TestCase(16)]
        [TestCase(32)]
        [TestCase(64)]
        public void LargeDigVariantsShareCenterAndSmoothFourMetreDepth(int edge)
        {
            Rect footprint = CoralGardensExcavationBuilder.LargeDigBounds(edge);
            Assert.That(footprint.center, Is.EqualTo(new Vector2(-76f, 7f)));
            Assert.That(footprint.width, Is.EqualTo(edge));
            Assert.That(footprint.height, Is.EqualTo(edge));
            Assert.That(footprint.Overlaps(CoralGardensExcavationBuilder.Patch), Is.False);
            Assert.That(CoralGardensExcavationBuilder.LargeDigDepthMm(0), Is.Zero);
            Assert.That(CoralGardensExcavationBuilder.LargeDigDepthMm(1), Is.LessThan(10));
            Assert.That(CoralGardensExcavationBuilder.LargeDigDepthMm(32), Is.EqualTo(2000));
            Assert.That(CoralGardensExcavationBuilder.LargeDigDepthMm(64), Is.EqualTo(4000));
            Assert.That(CoralGardensExcavationBuilder.LargeDigDepthMm(96), Is.EqualTo(4000));
        }

        [Test]
        public void WestCacheHoleUsesWholeTerrainCellsAndItsPatchBorderIsPinned()
        {
            var data = new TerrainData { heightmapResolution = 1025, size = new Vector3(2000f, 165f, 2000f) };
            var floor = Terrain.CreateTerrainGameObject(data);
            try
            {
                floor.transform.position = new Vector3(-1000f, -155f, -1000f);
                Terrain terrain = floor.GetComponent<Terrain>();
                var cells = CoralGardensExcavationBuilder.HoleCells;
                Rect hole = CoralGardensExcavationBuilder.HoleBounds(terrain, cells);
                Rect patch = CoralGardensExcavationBuilder.Patch;
                Assert.That(hole.width / cells.width, Is.EqualTo(1.953125f));
                Assert.That(hole.min, Is.EqualTo(new Vector2(-93.75f, -48.828125f)));
                Assert.That(hole.Contains(patch.min) && hole.Contains(patch.max), Is.True);
                Assert.That(patch.size, Is.EqualTo(new Vector2(16f, 16f)));
                var heights = new float[2, 2] { { 0.77f, 0.78f }, { 0.78f, 0.79f } };
                data.SetHeights(cells.x, cells.y, heights);
                CoralGardensExcavationBuilder.CreateHeights(terrain, new[]
                {
                    new Bounds(new Vector3(-86f, -22f, -42f), new Vector3(2f, 2f, 2f))
                }, out int[] surface, out int[] baseFloor);
                const int side = CoralGardensExcavationBuilder.Cells;
                for (int z = 0; z <= side; z++)
                for (int x = 0; x <= side; x++)
                {
                    int index = z * (side + 1) + x;
                    Vector3 point = new(patch.xMin + x * 0.125f, 0f, patch.yMin + z * 0.125f);
                    if (x == 0 || x == side || z == 0 || z == side)
                    {
                        Assert.That(surface[index] / 1000f, Is.EqualTo(terrain.SampleHeight(point) - 155f).Within(0.00051f));
                        Assert.That(baseFloor[index], Is.EqualTo(surface[index]));
                    }
                    if (Mathf.Abs(point.x + 86f) <= 1f && Mathf.Abs(point.z + 42f) <= 1f)
                        Assert.That(baseFloor[index], Is.EqualTo(surface[index]));
                }
                Assert.That(baseFloor[32 * (side + 1) + 32], Is.LessThan(surface[32 * (side + 1) + 32]));
            }
            finally
            {
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(data);
            }
        }

        [TestCase(CoralGardensExcavationBuilder.CannonId, 2, 2, 1)]
        [TestCase(CoralGardensExcavationBuilder.StatueId, 3, 3, 2)]
        [TestCase(CoralGardensExcavationBuilder.ShipPartId, 3, 4, 1)]
        [TestCase(CoralGardensExcavationBuilder.CargoCrateId, 3, 4, 2)]
        [TestCase(CoralGardensExcavationBuilder.CargoBellId, 3, 4, 2)]
        [TestCase("salvage.large_dig.hoard.01", 16, 16, 2)]
        public void OperationFootprintStartsBuriedAndCanMeetExposureThreshold(string id, int chunksX, int chunksZ, int sockets)
        {
            string path = Scenes + "Prototype_CoralGardens.unity";
            Scene scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened)
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                SalvageObject load = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<SalvageObject>())
                    .Single(item => item.SalvageId == id);
                var burial = load.GetComponent<BuriedExcavationObject>();
                Assert.That(burial, Is.Not.Null, "Rebuild Prototype_CoralGardens to author the operation.");
                Assert.That(load.Definition.liftSockets.Length, Is.EqualTo(sockets));
                using var burialData = new SerializedObject(burial);
                using var siteData = new SerializedObject(burial.Site);
                Assert.That(siteData.FindProperty("chunksX").intValue, Is.EqualTo(chunksX));
                Assert.That(siteData.FindProperty("chunksZ").intValue, Is.EqualTo(chunksZ));
                Assert.That(siteData.FindProperty("spacingMm").intValue, Is.EqualTo(125));
                int[] heights = Samples(siteData, "baseHeightsMm"), floors = Samples(siteData, "floorHeightsMm");
                Bounds footprint = burialData.FindProperty("liftFootprint").boundsValue;
                Vector3 min = load.transform.TransformPoint(footprint.min) - burial.Site.transform.position;
                Vector3 max = load.transform.TransformPoint(footprint.max) - burial.Site.transform.position;
                int top = Mathf.RoundToInt(max.y * 1000f);
                Assert.That(new ExcavationGrid(chunksX, chunksZ, 125, heights, floors)
                    .ExposedFraction(min.x, min.z, max.x, max.z, top), Is.LessThan(0.6f));
                float required = burialData.FindProperty("requireFullClearance").boolValue ? 1f : 0.6f;
                Assert.That(new ExcavationGrid(chunksX, chunksZ, 125, floors, floors)
                    .ExposedFraction(min.x, min.z, max.x, max.z, top), Is.GreaterThanOrEqualTo(required));

                if (burial.Site.RegionId == CoralGardensExcavationBuilder.CargoRegionId)
                {
                    var hull = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MeshCollider>())
                        .Single(collider => collider.sharedMesh != null && collider.sharedMesh.name == MerchantWreckSite.HullModel);
                    Physics.SyncTransforms();
                    Bounds body = load.GetComponent<Collider>().bounds;
                    Vector3 start = new(body.center.x, body.max.y + 0.05f, body.center.z);
                    var hits = Physics.BoxCastAll(start, new Vector3(body.extents.x, 0.03f, body.extents.z),
                        Vector3.up, Quaternion.identity, -start.y + 1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    Assert.That(hits.Any(hit => hit.collider == hull), Is.False, "Cargo must rise beside the hull.");
                }
            }
            finally
            {
                if (opened)
                    EditorSceneManager.CloseScene(scene, removeScene: true);
            }
        }

        [Test]
        public void AnnexEntranceFootprintStartsClosedAndCanBeClearedFully()
        {
            string path = Scenes + "Prototype_CoralGardens.unity";
            Scene scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened)
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var entrance = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<ExcavatedEntrance>()).Single();
                Assert.That(entrance.Id, Is.EqualTo(CoralGardensExcavationBuilder.AnnexEntranceId));
                Assert.That(entrance.GetComponentInChildren<BoxCollider>().size.y, Is.GreaterThan(1.8f));
                using var siteData = new SerializedObject(entrance.Site);
                Assert.That(siteData.FindProperty("chunksX").intValue, Is.EqualTo(2));
                Assert.That(siteData.FindProperty("chunksZ").intValue, Is.EqualTo(2));
                int[] heights = Samples(siteData, "baseHeightsMm"), floors = Samples(siteData, "floorHeightsMm");
                Vector3 min = entrance.Footprint.min - entrance.Site.transform.position;
                Vector3 max = entrance.Footprint.max - entrance.Site.transform.position;
                int threshold = Mathf.RoundToInt(max.y * 1000f);
                Assert.That(new ExcavationGrid(2, 2, 125, heights, floors)
                    .ExposedFraction(min.x, min.z, max.x, max.z, threshold), Is.LessThan(1f));
                Assert.That(new ExcavationGrid(2, 2, 125, floors, floors)
                    .ExposedFraction(min.x, min.z, max.x, max.z, threshold), Is.EqualTo(1f));
            }
            finally
            {
                if (opened)
                    EditorSceneManager.CloseScene(scene, removeScene: true);
            }
        }

        private static int[] Samples(SerializedObject data, string property)
        {
            SerializedProperty array = data.FindProperty(property);
            var samples = new int[array.arraySize];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = array.GetArrayElementAtIndex(i).intValue;
            return samples;
        }

        [Test]
        public void MovingHoleClosesOnlyItsOldCellsAndRegenerationIsIdempotent()
        {
            var data = new TerrainData { heightmapResolution = 33 };
            try
            {
                var oldHole = new RectInt(3, 5, 3, 4);
                var newHole = new RectInt(5, 7, 2, 3);
                data.SetHoles(20, 20, new[,] { { false } });
                CoralGardensExcavationBuilder.WriteHole(data, default, oldHole);
                CoralGardensExcavationBuilder.WriteHole(data, oldHole, newHole);
                var mask = data.GetHoles(0, 0, 32, 32);
                CoralGardensExcavationBuilder.WriteHole(data, newHole, newHole);
                CollectionAssert.AreEqual(mask, data.GetHoles(0, 0, 32, 32));
                Assert.That(data.IsHole(3, 5), Is.False);
                Assert.That(data.IsHole(5, 7), Is.True);
                Assert.That(data.IsHole(20, 20), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void SeabedUsesTheStripInsideItsHoleAndTerrainOutside()
        {
            var data = new TerrainData { heightmapResolution = 33, size = new Vector3(20f, 10f, 20f) };
            GameObject terrain = Terrain.CreateTerrainGameObject(data);
            GameObject patchRoot = new("Unpublished patch");
            GameObject strip = GameObject.CreatePrimitive(PrimitiveType.Plane);
            try
            {
                strip.transform.position = new Vector3(5f, -2f, 5f);
                var ground = terrain.AddComponent<Seabed>();
                ground.Configure(terrain.GetComponent<Terrain>(), new Seabed.Region
                {
                    patch = patchRoot.AddComponent<ExcavationSite>(),
                    transition = strip.GetComponent<MeshCollider>(),
                    hole = new Rect(3f, 3f, 4f, 4f)
                });
                Physics.SyncTransforms();
                Assert.That(ground.TryGetSeabedHeight(new Vector3(5f, 1f, 5f), out float inHole), Is.True);
                Assert.That(inHole, Is.EqualTo(-2f).Within(0.001f));
                Assert.That(ground.TryGetSeabedHeight(new Vector3(8f, 1f, 8f), out float outside), Is.True);
                Assert.That(outside, Is.EqualTo(0f).Within(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(strip);
                Object.DestroyImmediate(patchRoot);
                Object.DestroyImmediate(terrain);
                Object.DestroyImmediate(data);
            }
        }

        [TestCase("Sand")]
        [TestCase("Stone")]
        [TestCase("Reef")]
        public void TerrainAlbedoAlphaKeepsSeabedMatte(string layer)
        {
            // Without a mask map URP Terrain Lit uses albedo alpha as smoothness.
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{World}CoralGardens_{layer}Texture.asset");
            Assert.That(texture, Is.Not.Null);
            foreach (Color32 pixel in texture.GetPixels32())
                Assert.That(pixel.a / 255f, Is.EqualTo(CoralGardensGeometry.TerrainSmoothness).Within(0.01f));
        }

        [Test]
        public void GeneratedWaterNormalIsPeriodicAndDeterministic()
        {
            for (int i = 0; i <= 16; i++)
            {
                float t = i / 16f;
                Color u = UnderwaterAtmosphereSetup.WaveNormalPixel(0f, t);
                Color v = UnderwaterAtmosphereSetup.WaveNormalPixel(t, 0f);
                Assert.That(Vector4.Distance(u, UnderwaterAtmosphereSetup.WaveNormalPixel(1f, t)), Is.LessThan(0.00001f));
                Assert.That(Vector4.Distance(v, UnderwaterAtmosphereSetup.WaveNormalPixel(t, 1f)), Is.LessThan(0.00001f));
                Assert.That(u, Is.EqualTo(UnderwaterAtmosphereSetup.WaveNormalPixel(0f, t)));
            }
            Assert.That(UnderwaterAtmosphereSetup.WaveNormalPixel(0f, 0f),
                Is.Not.EqualTo(UnderwaterAtmosphereSetup.WaveNormalPixel(0.1f, 0.2f)));
        }

        [Test]
        public void WaterGridHasOneOuterBoundaryAndNoSeams()
        {
            var mesh = new Mesh();
            var repeat = new Mesh();
            try
            {
                UnderwaterAtmosphereSetup.FillSurfaceMesh(mesh);
                UnderwaterAtmosphereSetup.FillSurfaceMesh(repeat);
                Vector3[] vertices = mesh.vertices;
                int[] triangles = mesh.triangles;
                Assert.That(repeat.vertices, Is.EqualTo(vertices));
                Assert.That(repeat.triangles, Is.EqualTo(triangles));
                Assert.That(vertices.Distinct().Count(), Is.EqualTo(vertices.Length));
                var edges = new Dictionary<(int, int), int>();
                void AddEdge(int a, int b)
                {
                    var key = (Mathf.Min(a, b), Mathf.Max(a, b));
                    edges.TryGetValue(key, out int count);
                    edges[key] = count + 1;
                }

                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    Assert.That(Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).y, Is.Positive);
                    AddEdge(a, b);
                    AddEdge(b, c);
                    AddEdge(c, a);
                }
                float edge = mesh.bounds.extents.x;
                Assert.That(edge, Is.GreaterThan(600f));
                bool IsOuter(Vector3 point) => Mathf.Max(Mathf.Abs(point.x), Mathf.Abs(point.z)) == edge;
                foreach (var entry in edges)
                    Assert.That(entry.Value, Is.EqualTo(IsOuter(vertices[entry.Key.Item1]) &&
                        IsOuter(vertices[entry.Key.Item2]) ? 1 : 2));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(repeat);
            }
        }

        [Test]
        public void DistantSilhouettesAndRequiredPlacementsRespectTheWarningBand()
        {
            string path = Scenes + "Prototype_CoralGardens.unity";
            Scene scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened)
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                T[] Components<T>() where T : Component =>
                    scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();
                var boundary = Components<WorldBoundary>().Single();
                var silhouettes = Components<MeshRenderer>()
                    .Where(renderer => renderer.transform.parent != null &&
                        renderer.transform.parent.name == "Distant Ocean Silhouettes").ToArray();
                Assert.That(silhouettes.Length, Is.GreaterThanOrEqualTo(5));
                foreach (MeshRenderer renderer in silhouettes)
                {
                    Bounds bounds = renderer.bounds;
                    Vector3 nearest = bounds.ClosestPoint(Vector3.zero);
                    Assert.That(boundary.Contains(nearest, -boundary.WarningDistance), Is.False, renderer.name);
                    Assert.That(renderer.gameObject.isStatic, Is.True, renderer.name);
                    Assert.That(renderer.GetComponent<Collider>(), Is.Null, renderer.name);
                }

                var required = Components<ResourceNode>().Cast<Component>().Concat(Components<RefillZone>())
                    .Concat(Components<CampWorkbench>()).Concat(Components<ExplorationSite>())
                    .Concat(Components<PlanPickup>()).Concat(Components<TabletPickup>())
                    .Concat(Components<SonarSignal>()).Select(item => item.transform)
                    .Concat(Components<WaypointRoute>().SelectMany(route => route.points));
                foreach (Transform point in required)
                    Assert.That(boundary.Contains(point.position, boundary.WarningDistance), Is.True, point.name);
            }
            finally
            {
                if (opened)
                    EditorSceneManager.CloseScene(scene, removeScene: true);
            }
        }

        [Test]
        public void CharacterSelectionBootsBeforeCoralGardens()
        {
            string[] enabled = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            Assert.That(enabled.Length, Is.GreaterThanOrEqualTo(2));
            Assert.That(enabled[0], Is.EqualTo(Scenes + "CharacterSelection.unity"));
            Assert.That(enabled[1], Is.EqualTo(Scenes + "Prototype_CoralGardens.unity"));
            int traversal = System.Array.IndexOf(enabled, Scenes + "Test_Traversal.unity");
            if (traversal >= 0)
                Assert.That(traversal, Is.EqualTo(2));
        }

        [Test]
        public void GeneratedTerrainKeepsTheReefShelfAndNorthernTrench()
        {
            var terrain = AssetDatabase.LoadAssetAtPath<TerrainData>(World + "CoralGardens_Terrain.asset");
            Assert.That(terrain, Is.Not.Null, "Build Prototype_CoralGardens from the Atlantis menu first.");
            Assert.That(terrain.size, Is.EqualTo(new Vector3(2000f, 165f, 2000f)));
            Assert.That(terrain.heightmapScale.x, Is.EqualTo(1000f / 512f));
            Assert.That(terrain.terrainLayers.Length, Is.EqualTo(3));
            foreach (TerrainLayer layer in terrain.terrainLayers)
                Assert.That(AssetDatabase.GetAssetPath(layer.diffuseTexture), Does.StartWith(World));

            float Height(float x, float z) => terrain.GetInterpolatedHeight(
                0.5f + x / terrain.size.x, 0.5f + z / terrain.size.z) - 155f;
            Assert.That(Height(-36f, -62f), Is.InRange(-18f, -12f));
            Assert.That(Height(10f, 19f), Is.LessThan(-23f));
            Assert.That(Height(0f, 180f), Is.InRange(-155f, -145f));
            Assert.That(Height(0f, -123f) - Height(0f, -100f), Is.GreaterThan(7f));
            Assert.That(Height(145f, 30f) - Height(105f, 30f), Is.LessThan(-18f));
        }

        [Test]
        public void TerrainAndWarningBandStayTwoMetersBelowMeanSeaLevel()
        {
            var terrain = AssetDatabase.LoadAssetAtPath<TerrainData>(World + "CoralGardens_Terrain.asset");
            Assert.That(terrain, Is.Not.Null);
            float maxWorldHeight = float.NegativeInfinity;
            int resolution = terrain.heightmapResolution;
            foreach (float normalized in terrain.GetHeights(0, 0, resolution, resolution))
                maxWorldHeight = Mathf.Max(maxWorldHeight, normalized * terrain.size.y - 155f);
            Assert.That(maxWorldHeight, Is.LessThanOrEqualTo(-2f + 0.003f), "Includes all four warning bands and the outer terrain.");
        }

        [TestCase(0f)]
        [TestCase(0.5f)]
        [TestCase(12f)]
        [TestCase(30f)]
        public void NorthernTrenchFloorFromItsLipTransmitsAtMostOnePercent(float cameraDepth)
        {
            var terrain = AssetDatabase.LoadAssetAtPath<TerrainData>(World + "CoralGardens_Terrain.asset");
            Assert.That(terrain, Is.Not.Null);
            float Height(float x, float z) => terrain.GetInterpolatedHeight(
                0.5f + x / terrain.size.x, 0.5f + z / terrain.size.z) - 155f;
            var lip = new Vector3(0f, -cameraDepth, 108f);
            foreach (float x in new[] { -30f, 0f, 32f })
            foreach (float z in new[] { 170f, 185f, 202f })
            {
                var floor = new Vector3(x, Height(x, z), z);
                Vector3 sightline = floor - lip;
                float planeFraction = (-UnderwaterAtmosphere.AbyssFogStartDepth - lip.y) / sightline.y;
                Assert.That(floor.y, Is.LessThan(-143f));
                Assert.That(planeFraction, Is.InRange(0f, 1f), $"The sightline {lip} → {floor} crosses the fog layer.");
                Assert.That(UnderwaterAtmosphere.AbyssFogTransmission(cameraDepth, -floor.y),
                    Is.LessThanOrEqualTo(0.01f), $"Abyss fog alone, before camera-distance fog, at {floor}.");
            }
        }

        [Test]
        public void CliffUsesStoneAndReefUsesDistinctTextureScales()
        {
            var terrain = AssetDatabase.LoadAssetAtPath<TerrainData>(World + "CoralGardens_Terrain.asset");
            Assert.That(terrain, Is.Not.Null);
            float Weight(float x, float z, int layer)
            {
                int column = Mathf.RoundToInt((0.5f + x / terrain.size.x) * (terrain.alphamapWidth - 1));
                int row = Mathf.RoundToInt((0.5f + z / terrain.size.z) * (terrain.alphamapHeight - 1));
                return terrain.GetAlphamaps(column, row, 1, 1)[0, 0, layer];
            }

            Assert.That(Weight(0f, 133f, 1), Is.GreaterThan(0.85f));
            Assert.That(Weight(0f, -122f, 1), Is.GreaterThan(0.85f));
            Assert.That(Weight(-36f, -62f, 0) + Weight(-36f, -62f, 2), Is.GreaterThan(0.6f));
            Assert.That(terrain.terrainLayers[0].tileSize, Is.Not.EqualTo(terrain.terrainLayers[2].tileSize));
        }

        [Test]
        public void GeneratedPlacementPreservesTraversalIdsAndStocksWithinStarterDepth()
        {
            var traversal = ReadPlacements(Scenes + "Test_Traversal.unity");
            var prototype = ReadPlacements(Scenes + "Prototype_CoralGardens.unity");
            Assert.That(prototype.Select(item => (item.Id, item.Stock)),
                Is.EquivalentTo(traversal.Select(item => (item.Id, item.Stock))));
            foreach (var placement in prototype)
                Assert.That(placement.Y, Is.InRange(-30f, 0f), placement.Id);
        }

        private static List<(string Id, int Stock, float Y)> ReadPlacements(string path)
        {
            Scene scene = SceneManager.GetSceneByPath(path);
            bool openedHere = !scene.isLoaded;
            if (openedHere)
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                T[] Components<T>() where T : Component =>
                    scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();
                var placements = Components<ResourceNode>()
                    .Select(node => (Id: node.NodeId, Stock: node.Stock, Y: node.transform.position.y)).ToList();
                void Add(Component owner, string id) => placements.Add((id, 0, owner.transform.position.y));
                void AddSerialized(Component owner, string field)
                {
                    using var serialized = new SerializedObject(owner);
                    Add(owner, serialized.FindProperty(field).stringValue);
                }

                foreach (MantaCreature manta in Components<MantaCreature>())
                    AddSerialized(manta, "creatureId");
                foreach (SharkCreature shark in Components<SharkCreature>())
                    AddSerialized(shark, "creatureId");
                foreach (PlanPickup plan in Components<PlanPickup>())
                    AddSerialized(plan, "planId");
                foreach (SonarSignal signal in Components<SonarSignal>())
                    Add(signal, signal.signalId);
                foreach (ExplorationSite site in Components<ExplorationSite>())
                {
                    Add(site, site.LocationId);
                    Add(site, site.JournalEntryId);
                }
                foreach (TabletPickup tablet in Components<TabletPickup>())
                {
                    Add(tablet, tablet.FindingId);
                    Add(tablet, tablet.JournalEntryId);
                }
                return placements;
            }
            finally
            {
                if (openedHere)
                    EditorSceneManager.CloseScene(scene, removeScene: true);
            }
        }
    }
}
