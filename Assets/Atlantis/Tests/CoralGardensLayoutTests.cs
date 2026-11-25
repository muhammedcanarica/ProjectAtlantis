using System.Collections.Generic;
using System.Linq;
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
        public void PrototypeIsFirstEnabledBuildScene()
        {
            string[] enabled = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            Assert.That(enabled, Is.Not.Empty);
            Assert.That(enabled[0], Is.EqualTo(Scenes + "Prototype_CoralGardens.unity"));
            int traversal = System.Array.IndexOf(enabled, Scenes + "Test_Traversal.unity");
            if (traversal >= 0)
                Assert.That(traversal, Is.EqualTo(1));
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
