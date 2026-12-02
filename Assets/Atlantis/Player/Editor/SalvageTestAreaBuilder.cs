using System;
using System.Collections.Generic;
using Atlantis.Core;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Atlantis.Player.Editor
{
    // P1/P2 salvage test area next to the Coral Gardens camp. Definitions are created once and never overwritten,
    // so values tuned in the Inspector survive scene rebuilds.
    internal static class SalvageTestAreaBuilder
    {
        private const string DataFolder = "Assets/Atlantis/Content/Data";
        private const string SalvageFolder = DataFolder + "/Salvage";
        private const string UpgradeFolder = DataFolder + "/Upgrades";
        private const float RespawnSeconds = 90f;
        internal const string CoinItemId = "item.gold_coin";
        internal static readonly Vector3 BoatPosition = new(-30f, 0.25f, -76f);

        // Layout relative to the world, all inside the playable area and above the 30 m safe depth.
        private static readonly (string id, string file, Vector2 xz)[] Placements =
        {
            ("salvage.gold_coin.01", "GoldCoin", new Vector2(-40f, -68f)),
            ("salvage.gold_coin.02", "GoldCoin", new Vector2(-43f, -72f)),
            ("salvage.gold_coin.03", "GoldCoin", new Vector2(-30f, -86f)),
            ("salvage.gold_coin.04", "GoldCoin", new Vector2(-52f, -58f)),
            ("salvage.scrap_metal.01", "ScrapMetal", new Vector2(-46f, -64f)),
            ("salvage.scrap_metal.02", "ScrapMetal", new Vector2(-26f, -82f)),
            ("salvage.treasure_chest.01", "TreasureChest", new Vector2(-38f, -74f)),
            ("salvage.treasure_chest.02", "TreasureChest", new Vector2(-50f, -80f)),
            ("salvage.treasure_chest.03", "TreasureChest", new Vector2(-10f, -30f)),
            ("salvage.heavy_metal.01", "HeavyMetal", new Vector2(-45f, -86f)),
            ("salvage.heavy_metal.02", "HeavyMetal", new Vector2(-10f, -40f)),
            ("salvage.ancient_statue.01", "AncientStatue", new Vector2(0f, -80f)),
        };

        // Renewable ordinary loot (never story items) so income never runs dry once the fixed loot is gone.
        private static readonly (string id, string file, Vector2 xz)[] SpawnPoints =
        {
            ("spawn.boat.01", "GoldCoin", new Vector2(-36f, -80f)),
            ("spawn.boat.02", "ScrapMetal", new Vector2(-24f, -72f)),
            ("spawn.gold_coin.01", "GoldCoin", new Vector2(-48f, -70f)),
            ("spawn.gold_coin.02", "GoldCoin", new Vector2(-20f, -60f)),
            ("spawn.scrap_metal.01", "ScrapMetal", new Vector2(-40f, -90f)),
            ("spawn.scrap_metal.02", "ScrapMetal", new Vector2(-56f, -66f)),
            ("spawn.treasure_chest.01", "TreasureChest", new Vector2(-22f, -90f)),
            ("spawn.treasure_chest.02", "TreasureChest", new Vector2(-44f, -56f)),
            ("spawn.heavy_metal.01", "HeavyMetal", new Vector2(-52f, -88f)),
        };

        internal static (Transform Area, Dictionary<string, SalvageDefinition> Definitions, RefillZone Refill)
            Build(Transform parent, Terrain terrain, GameContent content, Material refillMarker)
        {
            EnsureFolder();
            EnsureCoinItem(content);
            var definitions = new Dictionary<string, SalvageDefinition>
            {
                ["GoldCoin"] = Definition("GoldCoin", "salvage.def.gold_coin", "Altın sikke",
                    "Eski bir ticaret gemisinden kalmış küçük altın sikke.", 0.1f, SalvageWeightClass.Small, 25, 0f,
                    SalvageTransport.Inventory, CoinItemId),
                ["ScrapMetal"] = Definition("ScrapMetal", "salvage.def.scrap_metal", "Hurda metal",
                    "Satılabilir paslı metal parçası.", 5f, SalvageWeightClass.Small, 10, 0f,
                    SalvageTransport.Inventory, "item.scrap"),
                ["TreasureChest"] = Definition("TreasureChest", "salvage.def.treasure_chest", "Hazine sandığı",
                    "Kilitli, ağır bir sandık. Elle tekneye taşınabilir.", 30f, SalvageWeightClass.Medium, 120, 30f,
                    SalvageTransport.Carry, null),
                ["HeavyMetal"] = Definition("HeavyMetal", "salvage.def.heavy_metal", "Ağır metal parçası",
                    "Bir batıktan kopmuş kalın gövde parçası.", 80f, SalvageWeightClass.Heavy, 220, 80f,
                    SalvageTransport.CoopCarry | SalvageTransport.Balloon, null),
                ["AncientStatue"] = Definition("AncientStatue", "salvage.def.ancient_statue", "Antik heykel",
                    "Bilinmeyen bir medeniyete ait taş heykel.", 400f, SalvageWeightClass.Massive, 700, 400f,
                    SalvageTransport.Balloon, null),
            };

            Transform area = new GameObject("Salvage Test Area").transform;
            area.SetParent(parent, false);
            // The area doubles as the camp loot field point of interest, so it sits at the field's centre.
            area.position = new Vector3(-32f, -14f, -72f);
            area.gameObject.AddComponent<SalvageWorld>();

            SalvageDefinition starterStatue = Definition("OperationStatue", "salvage.def.operation_statue", "Antik heykel",
                "Kaideni kumdan çıkar ve iki uçtan balon bağla.", 400f, SalvageWeightClass.Massive, 1100, 400f,
                SalvageTransport.Balloon, null);
            foreach ((string id, string file, Vector2 xz) in Placements)
            {
                bool operationStatue = id == CoralGardensExcavationBuilder.StatueId;
                Place(area, terrain, operationStatue ? starterStatue : definitions[file],
                    operationStatue ? "OperationStatue" : file, id, xz);
            }
            foreach ((string id, string file, Vector2 xz) in SpawnPoints)
                SpawnPoint(area, terrain, definitions, file, id, xz);

            EnsureContentLists(content, definitions.Values, Upgrades());
            EnsureContentLists(content, new[] { starterStatue }, Array.Empty<EquipmentUpgradeDefinition>());
            return (area, definitions, Boat(area, refillMarker));
        }

        private static EquipmentUpgradeDefinition[] Upgrades()
        {
            if (!AssetDatabase.IsValidFolder(UpgradeFolder))
                AssetDatabase.CreateFolder(DataFolder, "Upgrades");

            // Level 1 is the starting gear; bag and oxygen level 1 match the existing starting values (12, 120 s).
            return new[]
            {
                Upgrade("Carry", "upgrade.carry", "Taşıma ekipmanı", "Tek başına taşıyabileceğin yük.",
                    UpgradeStat.CarryCapacity, ("Taşıma ekipmanı I", 0, 50f), ("Taşıma ekipmanı II", 200, 100f),
                    ("Taşıma ekipmanı III", 600, 200f)),
                Upgrade("Balloon", "upgrade.balloon", "Kaldırma balonu", "Teknedeki raftan alınan balonun kapasitesi.",
                    UpgradeStat.BalloonCapacity, ("Kaldırma balonu I", 0, 150f), ("Kaldırma balonu II", 350, 500f),
                    ("Kaldırma balonu III", 1000, 1000f)),
                Upgrade("Fins", "upgrade.fins", "Palet", "Daha hızlı yüzme.", UpgradeStat.SwimSpeed,
                    ("Palet I", 0, 1f), ("Palet II", 200, 1.25f)),
                Upgrade("Oxygen", "upgrade.oxygen", "Oksijen tüpü", "Daha uzun dalış.", UpgradeStat.OxygenCapacity,
                    ("Oksijen tüpü I", 0, 120f), ("Oksijen tüpü II", 250, 160f)),
                Upgrade("Bag", "upgrade.bag", "Envanter", "Çantada daha fazla yuva.", UpgradeStat.BagCapacity,
                    ("Envanter I", 0, 12f), ("Envanter II", 150, 24f)),
            };
        }

        // Created once; prices and values tuned in the Inspector survive rebuilds.
        internal static EquipmentUpgradeDefinition Upgrade(string file, string id, string name, string description,
            UpgradeStat stat, params (string name, int price, float value)[] levels)
        {
            string path = $"{UpgradeFolder}/Upgrade_{file}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<EquipmentUpgradeDefinition>(path);
            if (existing != null)
                return existing;

            var upgrade = ScriptableObject.CreateInstance<EquipmentUpgradeDefinition>();
            upgrade.id = id;
            upgrade.displayName = name;
            upgrade.description = description;
            upgrade.stat = stat;
            upgrade.levels = Array.ConvertAll(levels, level => new UpgradeLevel
            {
                name = level.name, price = level.price, value = level.value
            });
            AssetDatabase.CreateAsset(upgrade, path);
            return upgrade;
        }

        internal static void EnsureContentLists(GameContent content, IEnumerable<SalvageDefinition> salvage,
            EquipmentUpgradeDefinition[] upgrades)
        {
            var allSalvage = new List<SalvageDefinition>(content.salvage ?? Array.Empty<SalvageDefinition>());
            foreach (SalvageDefinition definition in salvage)
                if (!allSalvage.Contains(definition))
                    allSalvage.Add(definition);
            var allUpgrades = new List<EquipmentUpgradeDefinition>(content.upgrades ?? Array.Empty<EquipmentUpgradeDefinition>());
            foreach (EquipmentUpgradeDefinition upgrade in upgrades)
                if (!allUpgrades.Contains(upgrade))
                    allUpgrades.Add(upgrade);
            if (content.salvage != null && content.upgrades != null &&
                allSalvage.Count == content.salvage.Length && allUpgrades.Count == content.upgrades.Length)
                return;

            content.salvage = allSalvage.ToArray();
            content.upgrades = allUpgrades.ToArray();
            EditorUtility.SetDirty(content);
            AssetDatabase.SaveAssets();
        }

        private static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder(SalvageFolder))
                AssetDatabase.CreateFolder(DataFolder, "Salvage");
        }

        private static void EnsureCoinItem(GameContent content)
        {
            string path = $"{DataFolder}/Item_GoldCoin.asset";
            var coin = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
            if (coin == null)
            {
                coin = ScriptableObject.CreateInstance<ItemDefinition>();
                coin.id = CoinItemId;
                coin.displayName = "Altın sikke";
                coin.kind = ItemKind.Resource;
                AssetDatabase.CreateAsset(coin, path);
            }

            if (Array.Exists(content.items, item => item != null && item.id == CoinItemId))
                return;

            var items = new List<ItemDefinition>(content.items) { coin };
            content.items = items.ToArray();
            EditorUtility.SetDirty(content);
            AssetDatabase.SaveAssets();
        }

        internal static SalvageDefinition Definition(string file, string id, string name, string description, float weight,
            SalvageWeightClass weightClass, int value, float lift, SalvageTransport methods, string itemId)
        {
            string path = $"{SalvageFolder}/Salvage_{file}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<SalvageDefinition>(path);
            if (existing != null)
                return existing;

            var definition = ScriptableObject.CreateInstance<SalvageDefinition>();
            definition.id = id;
            definition.displayName = name;
            definition.description = description;
            definition.weightKg = weight;
            definition.weightClass = weightClass;
            definition.baseValue = value;
            definition.requiredLiftKg = lift;
            definition.methods = methods;
            definition.inventoryItemId = itemId;
            AssetDatabase.CreateAsset(definition, path);
            return definition;
        }

        private static void Place(Transform area, Terrain terrain, SalvageDefinition definition, string kind, string id, Vector2 xz)
        {
            GameObject item = Visual(area, terrain, kind, xz);
            item.name = $"{definition.displayName} ({id})";
            SetupLoot(item.AddComponent<SalvageObject>(), definition, id);
        }

        // Balloon loads hang under the surface with their bag on top instead of poking out of the water.
        internal static void SetupLoot(SalvageObject salvage, SalvageDefinition definition, string id)
        {
            salvage.Configure(definition, id, 0f);
            if ((definition.methods & SalvageTransport.Balloon) == 0)
                return;
            float height = salvage.GetComponent<BoxCollider>().size.y;
            using var serialized = new SerializedObject(salvage);
            serialized.FindProperty("balloonPrefab").objectReferenceValue = ModelKit.Prefab("Gear_LiftBalloon");
            serialized.FindProperty("floatDepth").floatValue = height + 1.6f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // Gameplay root (collider + components) with the model as a child, so art can change without touching
        // ids, weights or interaction. Small finds get a generous collider so they are easy to aim at.
        internal static GameObject Visual(Transform parent, Terrain terrain, string kind, Vector2 xz, float? authoredYaw = null)
        {
            var root = new GameObject(kind);
            root.transform.SetParent(parent, false);
            root.transform.position = new Vector3(xz.x, Ground(terrain, xz) + 0.02f, xz.y);
            float yaw = authoredYaw ?? Mathf.Abs(xz.x * 37.1f + xz.y * 11.3f) % 360f;
            float scale = kind == "BronzeCannon" ? VisualModels.BronzeCannonScale : 1f;
            GameObject model = ModelKit.Place("Loot_" + kind, root.transform, Vector3.zero, new Vector3(0f, yaw, 0f), scale);
            model.name = "Model";
            // World bounds of the rotated model, expressed in the (unrotated) root's space for the collider.
            Bounds bounds = model.GetComponent<Renderer>().bounds;
            Vector3 center = root.transform.InverseTransformPoint(bounds.center);
            var box = root.AddComponent<BoxCollider>();
            Vector3 size = new(Mathf.Max(bounds.size.x, 0.5f), Mathf.Max(bounds.size.y, 0.3f), Mathf.Max(bounds.size.z, 0.5f));
            box.size = size;
            box.center = new Vector3(center.x, size.y * 0.5f, center.z);
            return root;
        }

        private static void SpawnPoint(Transform area, Terrain terrain, Dictionary<string, SalvageDefinition> definitions,
            string kind, string id, Vector2 xz)
        {
            var point = new GameObject($"Salvage Spawn ({id})");
            point.transform.SetParent(area, false);
            GameObject template = Visual(point.transform, terrain, kind, xz);
            template.name = "Template";
            Vector3 position = template.transform.position;
            point.transform.position = position;
            template.transform.position = position;
            template.SetActive(false);
            var spawn = point.AddComponent<SalvageSpawnPoint>();
            spawn.Configure(id, definitions[kind], template, RespawnSeconds, 0f);
            if (kind is "GoldCoin" or "ScrapMetal")
            {
                string alternate = kind == "GoldCoin" ? "ScrapMetal" : "GoldCoin";
                GameObject alternateTemplate = Visual(point.transform, terrain, alternate, xz);
                alternateTemplate.name = "Alternate Template";
                alternateTemplate.SetActive(false);
                spawn.ConfigureAlternative(definitions[alternate], alternateTemplate);
            }
        }

        private static RefillZone Boat(Transform area, Material refillMarker)
        {
            // The boat is scenery: divers surface next to it, so it must not trap them under the waterline.
            GameObject boat = ModelKit.Place("Boat_Salvage", area, Vector3.zero, Vector3.zero);
            boat.name = "Salvage Boat";
            boat.transform.position = new Vector3(BoatPosition.x, 0f, BoatPosition.z);

            var zone = new GameObject("Salvage Delivery Zone");
            zone.transform.SetParent(area, false);
            zone.transform.position = BoatPosition + new Vector3(0f, -2.5f, 0f);
            BoxCollider box = zone.AddComponent<BoxCollider>();
            box.size = new Vector3(10f, 6f, 12f);
            box.isTrigger = true;
            zone.AddComponent<SalvageDeliveryZone>();
            // Hanging cargo cradle marks the drop zone; its beacons flash on delivery.
            GameObject cradle = ModelKit.Place("Station_DeliveryCradle", zone.transform, Vector3.zero, Vector3.zero);
            cradle.name = "Delivery Cradle";
            cradle.transform.position = new Vector3(BoatPosition.x, -4.9f, BoatPosition.z);
            ModelKit.Label(cradle.transform, "TESLİMAT ↓", new Vector3(0f, 0.9f, 5.5f), 180f, new Color(1f, 0.85f, 0.2f), 0.5f);

            // Operation platform under the hull: oxygen refill and safe checkpoint, cargo sales, shop, balloons.
            const float deck = -2.21f;
            GameObject platform = ModelKit.Place("Station_Platform", area, Vector3.zero, Vector3.zero);
            platform.name = "Operation Platform";
            platform.transform.position = new Vector3(BoatPosition.x, deck - 0.04f, BoatPosition.z);

            RefillZone refill = TestTraversalSceneBuilder.BuildRefillStation("Boat Refill", BoatPosition + new Vector3(0f, -2.6f, 0f),
                refillMarker, area);
            // The keel is ~1.1 m above the platform here: keep the plate low and toward the open side.
            DressRefill(refill, "OKSİJEN", deck, new Vector3(0.9f, 0.8f, 0f));

            Vector3 Base(float x, float z) => new(BoatPosition.x + x, deck, BoatPosition.z + z);
            Station(area, "Satış terminali", "Station_Sales", Base(2.1f, 1.6f), 90f, new Vector3(0.8f, 1.45f, 0.7f),
                "SATIŞ", new Color(0.35f, 1f, 0.5f)).AddComponent<BoatTerminal>().Configure(BoatTerminalKind.Sales);
            Station(area, "Ekipman mağazası", "Station_Shop", Base(2.1f, -1.6f), 90f, new Vector3(1.4f, 1.6f, 0.5f),
                "MAĞAZA", new Color(1f, 0.6f, 0.2f)).AddComponent<BoatTerminal>().Configure(BoatTerminalKind.Shop);
            GameObject rack = Station(area, "Kaldırma balonu rafı", "Station_BalloonRack", Base(-2.1f, 0f), -90f,
                new Vector3(1.2f, 1.45f, 0.5f), "BALON", new Color(1f, 0.65f, 0.25f));
            rack.AddComponent<LiftBalloonRack>().Configure("Kaldırma balonu", 0f);
            var tiers = new GameObject[3];
            for (int i = 0; i < tiers.Length; i++)
            {
                tiers[i] = ModelKit.Place("Gear_FoldedBalloon", rack.transform.GetChild(0), new Vector3(-0.36f + i * 0.36f, 0.88f, 0.05f),
                    Vector3.zero, 0.7f + i * 0.2f);
                tiers[i].name = $"Balloon Tier {i + 1}";
            }
            rack.AddComponent<Atlantis.Presentation.BalloonRackVisual>().Configure(tiers);
            return refill;
        }

        // Replaces the generic refill marker with the oxygen station model and a label.
        internal static void DressRefill(RefillZone refill, string label, float floorY, Vector3? labelOffset = null)
        {
            Transform marker = refill.transform.Find("Refill Station Marker");
            if (marker != null)
                Object.DestroyImmediate(marker.gameObject);
            GameObject station = ModelKit.Place("Station_Oxygen", refill.transform, Vector3.zero, Vector3.zero);
            station.name = "Oxygen Station";
            station.transform.position = new Vector3(refill.transform.position.x, floorY, refill.transform.position.z);
            ModelKit.Label(station.transform, label, labelOffset ?? new Vector3(0f, 1.5f, 0f), 0f, new Color(0.45f, 0.8f, 1f), 0.4f);
        }

        // Station root: gameplay collider and component, the model as a child, a short name above it.
        private static GameObject Station(Transform area, string name, string model, Vector3 basePosition, float yaw,
            Vector3 colliderSize, string label, Color labelColor)
        {
            var station = new GameObject(name);
            station.transform.SetParent(area, false);
            station.transform.position = basePosition;
            station.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            ModelKit.Place(model, station.transform, Vector3.zero, Vector3.zero).name = "Model";
            var box = station.AddComponent<BoxCollider>();
            box.size = colliderSize;
            box.center = new Vector3(0f, colliderSize.y * 0.5f, 0f);
            ModelKit.Label(station.transform, label, new Vector3(0f, colliderSize.y + 0.35f, 0f), 180f, labelColor, 0.4f);
            return station;
        }

        internal static float Ground(Terrain terrain, Vector2 xz) =>
            terrain.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + terrain.transform.position.y;
    }
}
