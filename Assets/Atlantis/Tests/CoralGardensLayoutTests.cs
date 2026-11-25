using System.Collections.Generic;
using System.Linq;
using Atlantis.Creatures;
using Atlantis.Player;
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
            Assert.That(terrain.size, Is.EqualTo(new Vector3(1000f, 165f, 1000f)));
            Assert.That(terrain.terrainLayers.Length, Is.EqualTo(3));
            foreach (TerrainLayer layer in terrain.terrainLayers)
                Assert.That(AssetDatabase.GetAssetPath(layer.diffuseTexture), Does.StartWith(World));

            float Height(float x, float z) => terrain.GetInterpolatedHeight((x + 500f) / 1000f, (z + 500f) / 1000f) - 155f;
            Assert.That(Height(-36f, -62f), Is.InRange(-18f, -12f));
            Assert.That(Height(10f, 19f), Is.LessThan(-23f));
            Assert.That(Height(0f, 180f), Is.InRange(-155f, -145f));
        }

        [Test]
        public void CliffUsesStoneAndReefUsesDistinctTextureScales()
        {
            var terrain = AssetDatabase.LoadAssetAtPath<TerrainData>(World + "CoralGardens_Terrain.asset");
            Assert.That(terrain, Is.Not.Null);
            float Weight(float x, float z, int layer)
            {
                int column = Mathf.RoundToInt((x + 500f) / 1000f * (terrain.alphamapWidth - 1));
                int row = Mathf.RoundToInt((z + 500f) / 1000f * (terrain.alphamapHeight - 1));
                return terrain.GetAlphamaps(column, row, 1, 1)[0, 0, layer];
            }

            Assert.That(Weight(0f, 133f, 1), Is.GreaterThan(0.85f));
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
