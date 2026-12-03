using System;
using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using Atlantis.Persistence;
using Atlantis.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Atlantis.Player.Editor
{
    public static class EquipmentPlaygroundSceneBuilder
    {
        public const string ScenePath = "Assets/Atlantis/Scenes/" + EquipmentPlayground.SceneName + ".unity";
        private const string Data = "Assets/Atlantis/Content/Data/";
        private const string Materials = "Assets/Atlantis/Content/Models/Materials/";
        private const float FloorY = EquipmentPlayground.FloorY;

        private static readonly string[] Signs =
        {
            "Kazıcı Yengeç\nGömülü sikke\nSol tık / RT · kumu kaz, sikkeyi açığa çıkar",
            "Emici Salyangoz\nKum tümseği ve sandık\nSol tık / RT tut · tümseğin kumunu em",
            "SU JETİ\nTortulu heykel\nSol tık / RT tut · başı ve omuzları yıka",
            "MATKAP\nKaya kaplı geçit\nSol tık / RT tut · kayaları kır",
            "METAL DEDEKTÖRÜ\nGizli metal parçalar\nAleti seç · hızlanan bip sesini izle",
            "ZEMİN TARAYICI\nBüyük gömülü nesne\nSol tık / RT · tara, boyutu ve derinliği oku",
            "MANYETİK TOPLAYICI\nAçıkta hurda metal\nSol tık / RT tut · üç parçayı kendine çek",
            "METAL KESİCİ\nMetal kapı\nSol tık / RT tut · kapıyı kes ve içeri yüz",
            "HALATLI ÇEKİCİ\nAğır çapa\nSol tık / RT · halatı bağla ve geri yüz"
        };

        [MenuItem("Atlantis/Build Equipment_Playground Scene")]
        private static void BuildFromMenu() => Build(confirm: true);

        public static void Build(bool confirm)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Build Equipment_Playground in Edit Mode with Prefab Mode closed.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save open scene changes before building Equipment_Playground.");
            if (confirm && AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
                !EditorUtility.DisplayDialog("Build Equipment_Playground", "Replace the playground scene?", "Rebuild", "Cancel"))
                return;

            CreatureToolSetup.RequirePrefabs();
            AtlanteanCharacterSetup.RequirePrefabs();
            GameObject prefab = Load<GameObject>("Assets/Atlantis/Player/Player.prefab");
            Material sand = Load<Material>(Materials + "Visual_Sand.mat");
            Material iron = Load<Material>(Materials + "Visual_Iron.mat");
            Material signal = Load<Material>(Materials + "Visual_SafetyYellow.mat");
            Material text = Load<Material>(Materials + "Visual_LabelText.mat");
            ExcavationProfile profile = Load<ExcavationProfile>(Data + "Excavation/Profile_C_SimpleArcade.asset");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var stations = new GameObject("Equipment Stations").transform;
            new GameObject("Salvage World").AddComponent<SalvageWorld>();
            var buried = new List<BuriedExcavationObject>();
            ExcavationSite home = null;
            for (int slot = 0; slot < EquipmentPlayground.StationCount; slot++)
            {
                var station = new GameObject($"Station {slot + 1:00}").transform;
                station.SetParent(stations, false);
                station.position = EquipmentPlayground.StationPosition(slot);
                station.rotation = Quaternion.LookRotation(new Vector3(station.position.x, 0f, station.position.z));
                ExcavationSite site = BuildPatch(station, slot, sand, profile);
                home ??= site;
                Box(station, "Station Sign", new Vector3(0f, 2.05f, 1.96f), new Vector3(3.35f, 1.06f, 0.12f), iron, false);
                Label(station, Signs[slot], new Vector3(0f, 2.05f, 1.88f), text, 0.018f);
                GameObject pad = Box(station, "Reset Button", new Vector3(1.53f, 0.82f, -1.42f),
                    new Vector3(0.4f, 0.33f, 0.25f), signal);
                pad.GetComponent<BoxCollider>().isTrigger = true;
                Label(station, "Sıfırla · E / A", new Vector3(1.53f, 1.16f, -1.56f), text, 0.018f);
                Box(station, "Reset Pedestal", new Vector3(1.53f, 0.3f, -1.42f),
                    new Vector3(0.12f, 0.6f, 0.12f), iron, false);
                Vector3 origin = station.position;
                var targets = new List<SalvageObject>(3);
                CuttableBarrier door = null;
                switch (slot)
                {
                    case 0:
                        Bury("GoldCoin", origin, -0.19f);
                        break;
                    case 1:
                        Bury("SmallChest", origin, -0.03f);
                        break;
                    case 2:
                        BuildStatue(station, site, iron);
                        break;
                    case 3:
                        BuildGate(station, iron);
                        for (int i = -1; i <= 1; i++)
                        {
                            GameObject rock = ModelKit.Place("Decor_ReefRock", site.transform, Vector3.zero,
                                new Vector3(0f, 25f + i * 28f, 0f), 0.73f);
                            rock.transform.position = station.TransformPoint(new Vector3(i * 0.66f, 0f, 0f));
                            FitCollider(rock);
                            rock.AddComponent<ExcavationRock>().Configure($"rock.practice.entrance.{i + 2}", 9);
                        }
                        break;
                    case 4:
                        Bury("GoldCoin", station.TransformPoint(new Vector3(-0.65f, 0f, -0.16f)), -0.18f);
                        Bury("ScrapMetal", station.TransformPoint(new Vector3(0.82f, 0f, 0.61f)), -0.22f);
                        break;
                    case 5:
                        Bury("AncientStatue", origin, -0.42f);
                        break;
                    case 6:
                        for (int i = -1; i <= 1; i++)
                            targets.Add(Item(station, slot, targets.Count, "ScrapMetal", "ScrapMetal",
                                station.TransformPoint(new Vector3(i * 1.14f, 0f, i == 0 ? -0.85f : 0.35f)), 0.03f));
                        break;
                    case 7:
                        BuildGate(station, iron);
                        door = new GameObject("Metal Door").AddComponent<CuttableBarrier>();
                        door.transform.SetParent(station, false);
                        door.transform.localPosition = new Vector3(0f, 0.97f, 0f);
                        var panel = Box(door.transform, "Steel Panel", Vector3.zero, new Vector3(1.75f, 1.94f, 0.16f), iron);
                        Box(panel.transform, "Cut Line", new Vector3(0f, 0f, -0.53f), new Vector3(0.045f, 0.97f, 0.10f), signal, false);
                        door.Configure("barrier.practice.door", panel);
                        SalvageObject reward = Item(station, slot, 0, "GoldCoin", "GoldCoin",
                            station.TransformPoint(new Vector3(0f, 0f, 1.2f)), 0.05f);
                        reward.SealBehind(door);
                        targets.Add(reward);
                        break;
                    case 8:
                        // The tow uses world-aligned bounds, which are wider than the rotated anchor.
                        BuildGate(station, iron, halfOpening: 1.55f);
                        SalvageObject anchor = Item(station, slot, 0, "HeavyMetal", "TowAnchor", origin, 0.04f);
                        anchor.SetTowable();
                        targets.Add(anchor);
                        break;
                }
                pad.AddComponent<EquipmentPracticeStation>().Configure(slot, site, door, targets.ToArray());

                void Bury(string model, Vector3 point, float top)
                {
                    SalvageObject item = Item(station, slot, targets.Count, model, model, point, top, buriedItem: true);
                    item.enabled = false;
                    var burial = item.gameObject.AddComponent<BuriedExcavationObject>();
                    burial.Configure(site);
                    buried.Add(burial);
                    targets.Add(item);
                }
            }

            var ground = new GameObject("Playground Floor").transform;
            Box(ground, "Seabed", new Vector3(0f, FloorY - 1.65f, 0f), new Vector3(29f, 0.5f, 29f), iron);
            Material spawnMarker = Load<Material>(Materials + "Visual_Bronze.mat");
            var camp = TestTraversalSceneBuilder.BuildRefillStation("Playground Spawn", EquipmentPlayground.Spawn,
                spawnMarker, isCamp: true);
            Label(ground, "EKİPMAN PARKURU\nZ / D-pad ↓ · Alet çarkı\nR / RS · Sonraki alet",
                new Vector3(0f, -5.75f, 3.6f), text, 0.028f);
            GameObject player = TestTraversalSceneBuilder.SpawnPlayer(prefab, scene, camp.RespawnPoint, EquipmentPlayground.Spawn);
            player.AddComponent<EquipmentPlayground>();
            player.AddComponent<SalvageCarrier>();
            player.AddComponent<DiverInstruments>();
            player.AddComponent<DiverEquipment>();
            var tool = player.AddComponent<ExcavationTool>();
            tool.Configure(home, player.GetComponentInChildren<Camera>().transform, Tool("Shovel"), Tool("Vacuum"),
                Tool("Jet"), Tool("Drill"));
            player.AddComponent<ExcavationHud>();
            player.GetComponent<InventoryHud>().HideGoal();
            PrototypeCoralGardensBuilder.AddEquipmentVisuals(player, buried.ToArray());
            using (var manager = new SerializedObject(new GameObject("Save Manager").AddComponent<SaveManager>()))
            {
                manager.FindProperty("worldId").stringValue = EquipmentPlayground.WorldId;
                manager.ApplyModifiedPropertiesWithoutUndo();
            }

            Light sun = new GameObject("Directional Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(52f, -25f, 0f);
            sun.intensity = 1.25f;
            RenderSettings.sun = sun;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(0.045f, 0.24f, 0.29f);
            RenderSettings.fogDensity = 0.034f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.32f, 0.48f, 0.52f);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException($"Could not save {ScenePath}.");
            if (!EditorBuildSettings.scenes.Any(entry => entry.path == ScenePath && entry.enabled))
                EditorBuildSettings.scenes = EditorBuildSettings.scenes.Where(entry => entry.path != ScenePath)
                    .Append(new EditorBuildSettingsScene(ScenePath, true)).ToArray();
            Debug.Log($"Built {ScenePath}.");
        }

        private static ExcavationSite BuildPatch(Transform station, int slot, Material sand, ExcavationProfile profile)
        {
            const int chunks = 1, spacing = 125, side = chunks * ExcavationGrid.ChunkCells;
            const float half = side * spacing / 2000f;
            var surface = new int[(side + 1) * (side + 1)];
            var floor = new int[surface.Length];
            for (int z = 1; z < side; z++)
            for (int x = 1; x < side; x++)
            {
                int index = z * (side + 1) + x;
                float distance = new Vector2(x - side * 0.5f, z - side * 0.5f).magnitude * spacing / 1000f;
                if (slot == 1)
                    surface[index] = Mathf.RoundToInt(500f * Mathf.SmoothStep(1f, 0f, distance / 1.45f));
                if (slot is 0 or 1 or 2 or 4 or 5)
                    floor[index] = slot == 2 ? -40 : -1100;
            }
            var patch = new GameObject($"Practice Patch {slot + 1}").AddComponent<ExcavationSite>();
            patch.transform.SetParent(station, true);
            patch.transform.SetPositionAndRotation(station.position - new Vector3(half, 0f, half), Quaternion.identity);
            patch.Configure($"excavation.practice.{slot + 1:00}", 1, chunks, chunks, spacing, 1000,
                EquipmentPlayground.SedimentCapacity, sand, surface, floor, depthShading: true);
            patch.ConfigureProfiles(null, null, profile);
            return patch;
        }

        private static ExcavationToolDefinition Tool(string asset) =>
            Load<ExcavationToolDefinition>(Data + $"Excavation/Tool_{asset}.asset");

        private static void BuildStatue(Transform parent, ExcavationSite site, Material stone)
        {
            Transform statue = new GameObject("Sediment-coated Statue").transform;
            statue.SetParent(parent, false);
            GameObject head = Shape(statue, PrimitiveType.Sphere, "Head", new Vector3(0f, 0.93f, 0.22f),
                new Vector3(0.46f, 0.61f, 0.44f), stone);
            GameObject left = Shape(statue, PrimitiveType.Cube, "Left Shoulder", new Vector3(-0.45f, 0.38f, -0.07f),
                new Vector3(0.55f, 0.62f, 0.55f), stone);
            GameObject right = Shape(statue, PrimitiveType.Cube, "Right Shoulder", new Vector3(0.45f, 0.38f, -0.07f),
                new Vector3(0.55f, 0.62f, 0.55f), stone);
            Box(statue, "Plinth", new Vector3(0f, 0.12f, 0f), new Vector3(1.60f, 0.24f, 0.83f), stone);
            statue.gameObject.AddComponent<EquipmentPracticeStatue>().Configure(site,
                new[] { head.GetComponent<Renderer>(), left.GetComponent<Renderer>(), right.GetComponent<Renderer>() });
        }

        private static void BuildGate(Transform station, Material frame, float halfOpening = 0.93f)
        {
            foreach (float side in new[] { -1f, 1f })
                Box(station, "Passage Wall", new Vector3(side * (halfOpening + 0.15f), 0.98f, 0.65f),
                    new Vector3(0.3f, 1.96f, 1.95f), frame);
            Box(station, "Passage Roof", new Vector3(0f, 2.2f, 0.65f),
                new Vector3(2f * halfOpening + 0.6f, 0.24f, 1.95f), frame);
        }

        private static SalvageObject Item(Transform station, int slot, int index, string definition, string model,
            Vector3 ground, float offset, bool buriedItem = false)
        {
            Transform root = new GameObject(model).transform;
            root.SetParent(station, false);
            GameObject visual = ModelKit.Place($"Loot_{model}", root, Vector3.zero, Vector3.zero);
            Bounds bounds = visual.GetComponent<MeshFilter>().sharedMesh.bounds;
            root.position = ground + Vector3.up * (offset - (buriedItem ? bounds.max.y : bounds.min.y));
            BoxCollider collider = root.gameObject.AddComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            var salvage = root.gameObject.AddComponent<SalvageObject>();
            salvage.Configure(Load<SalvageDefinition>(Data + $"Salvage/Salvage_{definition}.asset"),
                $"salvage.practice.{slot + 1:00}.{index + 1:00}", 0f);
            return salvage;
        }

        private static void FitCollider(GameObject model)
        {
            Bounds bounds = model.GetComponent<MeshFilter>().sharedMesh.bounds;
            var collider = model.AddComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
        }

        private static void Label(Transform parent, string caption, Vector3 offset, Material material, float size)
        {
            var text = new GameObject("Sign Text").AddComponent<TextMesh>();
            text.transform.SetParent(parent, false);
            text.transform.localPosition = offset;
            text.text = caption;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 64;
            text.characterSize = size;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = new Color(0.8f, 1f, 0.95f);
            text.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static GameObject Box(Transform parent, string name, Vector3 offset, Vector3 size, Material material,
            bool solid = true)
        {
            GameObject box = Shape(parent, PrimitiveType.Cube, name, offset, size, material);
            if (!solid)
                Object.DestroyImmediate(box.GetComponent<Collider>());
            return box;
        }

        private static GameObject Shape(Transform parent, PrimitiveType shape, string name, Vector3 offset, Vector3 size,
            Material material)
        {
            GameObject part = GameObject.CreatePrimitive(shape);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = offset;
            part.transform.localScale = size;
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part;
        }

        private static T Load<T>(string path) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException($"Missing asset at {path}.");
    }
}
