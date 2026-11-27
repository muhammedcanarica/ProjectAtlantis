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
            ("spawn.gold_coin.01", "GoldCoin", new Vector2(-48f, -70f)),
            ("spawn.gold_coin.02", "GoldCoin", new Vector2(-20f, -60f)),
            ("spawn.scrap_metal.01", "ScrapMetal", new Vector2(-40f, -90f)),
            ("spawn.scrap_metal.02", "ScrapMetal", new Vector2(-56f, -66f)),
            ("spawn.treasure_chest.01", "TreasureChest", new Vector2(-22f, -90f)),
            ("spawn.treasure_chest.02", "TreasureChest", new Vector2(-44f, -56f)),
            ("spawn.heavy_metal.01", "HeavyMetal", new Vector2(-52f, -88f)),
        };

        internal static (Transform Area, Dictionary<string, SalvageDefinition> Definitions, Dictionary<string, Material> Materials)
            Build(Transform parent, Terrain terrain, GameContent content, Shader lit, Material refillMarker)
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
                    SalvageTransport.CoopCarry, null),
                ["AncientStatue"] = Definition("AncientStatue", "salvage.def.ancient_statue", "Antik heykel",
                    "Bilinmeyen bir medeniyete ait taş heykel.", 400f, SalvageWeightClass.Massive, 700, 400f,
                    SalvageTransport.Balloon, null),
            };

            Transform area = new GameObject("Salvage Test Area").transform;
            area.SetParent(parent, false);
            // The area doubles as the camp loot field point of interest, so it sits at the field's centre.
            area.position = new Vector3(-32f, -14f, -72f);
            area.gameObject.AddComponent<SalvageWorld>();

            var materials = new Dictionary<string, Material>
            {
                ["GoldCoin"] = CoralGardensGeometry.RockMaterial("SalvageGold", lit, new Color(0.95f, 0.76f, 0.2f), 0.6f),
                ["ScrapMetal"] = CoralGardensGeometry.RockMaterial("SalvageRust", lit, new Color(0.55f, 0.32f, 0.2f)),
                ["TreasureChest"] = CoralGardensGeometry.RockMaterial("SalvageWood", lit, new Color(0.45f, 0.29f, 0.14f)),
                ["HeavyMetal"] = CoralGardensGeometry.RockMaterial("SalvageSteel", lit, new Color(0.42f, 0.45f, 0.48f), 0.3f),
                ["AncientStatue"] = CoralGardensGeometry.RockMaterial("SalvageStatue", lit, new Color(0.78f, 0.74f, 0.62f)),
            };

            foreach ((string id, string file, Vector2 xz) in Placements)
                Place(area, terrain, definitions[file], materials[file], file, id, xz);
            foreach ((string id, string file, Vector2 xz) in SpawnPoints)
                SpawnPoint(area, terrain, definitions[file], materials[file], file, id, xz);

            EnsureContentLists(content, definitions.Values, Upgrades());
            Boat(area, CoralGardensGeometry.RockMaterial("SalvageBoat", lit, new Color(0.82f, 0.84f, 0.86f)),
                CoralGardensGeometry.RockMaterial("SalvageBalloon", lit, new Color(0.95f, 0.62f, 0.12f)),
                CoralGardensGeometry.RockMaterial("SalvageTerminal", lit, new Color(0.2f, 0.55f, 0.75f)), refillMarker);
            return (area, definitions, materials);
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

        private static void Place(Transform area, Terrain terrain, SalvageDefinition definition, Material material,
            string kind, string id, Vector2 xz)
        {
            GameObject item = Visual(area, terrain, material, kind, xz);
            item.name = $"{definition.displayName} ({id})";
            item.AddComponent<SalvageObject>().Configure(definition, id, 0f);
        }

        internal static GameObject Visual(Transform parent, Terrain terrain, Material material, string kind, Vector2 xz)
        {
            (PrimitiveType shape, Vector3 scale) = kind switch
            {
                "GoldCoin" => (PrimitiveType.Cylinder, new Vector3(0.35f, 0.04f, 0.35f)),
                "ScrapMetal" => (PrimitiveType.Cube, new Vector3(0.8f, 0.25f, 0.5f)),
                "TreasureChest" => (PrimitiveType.Cube, new Vector3(1f, 0.65f, 0.7f)),
                "HeavyMetal" => (PrimitiveType.Cube, new Vector3(1.8f, 0.7f, 1.1f)),
                "ShipPart" => (PrimitiveType.Cube, new Vector3(2.6f, 0.9f, 1.2f)),
                "AncientRing" => (PrimitiveType.Cylinder, new Vector3(0.22f, 0.03f, 0.22f)),
                "SmallChest" => (PrimitiveType.Cube, new Vector3(0.7f, 0.45f, 0.5f)),
                "AncientCeramic" => (PrimitiveType.Capsule, new Vector3(0.45f, 0.4f, 0.45f)),
                "BronzeCannon" => (PrimitiveType.Cube, new Vector3(0.9f, 0.9f, 3.2f)),
                _ => (PrimitiveType.Capsule, new Vector3(1.1f, 1.3f, 1.1f)),
            };

            GameObject item = GameObject.CreatePrimitive(shape);
            item.transform.SetParent(parent, false);
            item.transform.localScale = scale;
            float ground = Ground(terrain, xz);
            float halfHeight = shape == PrimitiveType.Capsule || shape == PrimitiveType.Cylinder ? scale.y : scale.y * 0.5f;
            item.transform.position = new Vector3(xz.x, ground + halfHeight + 0.02f, xz.y);
            if (shape == PrimitiveType.Capsule || shape == PrimitiveType.Cylinder)
            {
                // Mesh colliders are not needed; the primitive's own collider is the interaction target.
                Object.DestroyImmediate(item.GetComponent<Collider>());
                BoxCollider box = item.AddComponent<BoxCollider>();
                box.size = new Vector3(1f, 2f, 1f);
            }
            item.GetComponent<Renderer>().sharedMaterial = material;
            return item;
        }

        private static void SpawnPoint(Transform area, Terrain terrain, SalvageDefinition definition, Material material,
            string kind, string id, Vector2 xz)
        {
            var point = new GameObject($"Salvage Spawn ({id})");
            point.transform.SetParent(area, false);
            GameObject template = Visual(point.transform, terrain, material, kind, xz);
            template.name = "Template";
            Vector3 position = template.transform.position;
            point.transform.position = position;
            template.transform.position = position;
            template.SetActive(false);
            point.AddComponent<SalvageSpawnPoint>().Configure(id, definition, template, RespawnSeconds, 0f);
        }

        private static void Boat(Transform area, Material material, Material balloon, Material terminal, Material refillMarker)
        {
            GameObject hull = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hull.name = "Salvage Boat (teslimat)";
            hull.transform.SetParent(area, false);
            hull.transform.position = BoatPosition;
            hull.transform.localScale = new Vector3(3f, 0.8f, 7f);
            hull.GetComponent<Renderer>().sharedMaterial = material;
            // The hull is scenery; divers surface next to it, so it must not trap them under the waterline.
            Object.DestroyImmediate(hull.GetComponent<Collider>());

            var zone = new GameObject("Salvage Delivery Zone");
            zone.transform.SetParent(area, false);
            zone.transform.position = BoatPosition + new Vector3(0f, -2.5f, 0f);
            BoxCollider box = zone.AddComponent<BoxCollider>();
            box.size = new Vector3(10f, 6f, 12f);
            box.isTrigger = true;
            zone.AddComponent<SalvageDeliveryZone>();

            // Operation centre just under the hull: oxygen refill and safe checkpoint, cargo sales, shop, balloons.
            TestTraversalSceneBuilder.BuildRefillStation("Boat Refill", BoatPosition + new Vector3(0f, -2.6f, 0f),
                refillMarker, area);
            Station(area, "Satış terminali", PrimitiveType.Cube, BoatPosition + new Vector3(2.1f, -1.8f, 1.6f), terminal)
                .AddComponent<BoatTerminal>().Configure(BoatTerminalKind.Sales);
            Station(area, "Ekipman mağazası", PrimitiveType.Cube, BoatPosition + new Vector3(2.1f, -1.8f, -1.6f), terminal)
                .AddComponent<BoatTerminal>().Configure(BoatTerminalKind.Shop);
            Station(area, "Kaldırma balonu rafı", PrimitiveType.Sphere, BoatPosition + new Vector3(-2.1f, -1.8f, 0f), balloon)
                .AddComponent<LiftBalloonRack>().Configure("Kaldırma balonu", 0f);
        }

        private static GameObject Station(Transform area, string name, PrimitiveType shape, Vector3 position, Material material)
        {
            GameObject station = GameObject.CreatePrimitive(shape);
            station.name = name;
            station.transform.SetParent(area, false);
            station.transform.position = position;
            station.transform.localScale = Vector3.one * 0.8f;
            station.GetComponent<Renderer>().sharedMaterial = material;
            return station;
        }

        internal static float Ground(Terrain terrain, Vector2 xz) =>
            terrain.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + terrain.transform.position.y;
    }
}
