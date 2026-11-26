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

        internal static void Build(Transform parent, Terrain terrain, GameContent content, Shader lit)
        {
            EnsureFolder();
            EnsureCoinItem(content);
            var definitions = new Dictionary<string, SalvageDefinition>
            {
                ["GoldCoin"] = Definition("GoldCoin", "salvage.def.gold_coin", "Altın sikke",
                    "Eski bir ticaret gemisinden kalmış küçük altın sikke.", 0.1f, SalvageWeightClass.Small, 150, 0f,
                    SalvageTransport.Inventory, CoinItemId),
                ["ScrapMetal"] = Definition("ScrapMetal", "salvage.def.scrap_metal", "Hurda metal",
                    "Satılabilir paslı metal parçası.", 5f, SalvageWeightClass.Small, 8, 0f,
                    SalvageTransport.Inventory, "item.scrap"),
                ["TreasureChest"] = Definition("TreasureChest", "salvage.def.treasure_chest", "Hazine sandığı",
                    "Kilitli, ağır bir sandık. Elle tekneye taşınabilir.", 30f, SalvageWeightClass.Medium, 100, 30f,
                    SalvageTransport.Carry, null),
                ["HeavyMetal"] = Definition("HeavyMetal", "salvage.def.heavy_metal", "Ağır metal parçası",
                    "Bir batıktan kopmuş kalın gövde parçası.", 80f, SalvageWeightClass.Heavy, 200, 80f,
                    SalvageTransport.CoopCarry, null),
                ["AncientStatue"] = Definition("AncientStatue", "salvage.def.ancient_statue", "Antik heykel",
                    "Bilinmeyen bir medeniyete ait taş heykel.", 400f, SalvageWeightClass.Massive, 500, 400f,
                    SalvageTransport.Balloon, null),
            };

            Transform area = new GameObject("Salvage Test Area").transform;
            area.SetParent(parent, false);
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

            Material rackMaterial = CoralGardensGeometry.RockMaterial("SalvageBalloon", lit, new Color(0.95f, 0.62f, 0.12f));
            Rack(area, terrain, "Küçük kaldırma balonu", 150f, new Vector2(-33f, -66f), rackMaterial, 0.7f);
            Rack(area, terrain, "Büyük kaldırma balonu", 500f, new Vector2(-31f, -68f), rackMaterial, 1f);
            Boat(area, CoralGardensGeometry.RockMaterial("SalvageBoat", lit, new Color(0.82f, 0.84f, 0.86f)));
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

        private static SalvageDefinition Definition(string file, string id, string name, string description, float weight,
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
            (PrimitiveType shape, Vector3 scale) = kind switch
            {
                "GoldCoin" => (PrimitiveType.Cylinder, new Vector3(0.35f, 0.04f, 0.35f)),
                "ScrapMetal" => (PrimitiveType.Cube, new Vector3(0.8f, 0.25f, 0.5f)),
                "TreasureChest" => (PrimitiveType.Cube, new Vector3(1f, 0.65f, 0.7f)),
                "HeavyMetal" => (PrimitiveType.Cube, new Vector3(1.8f, 0.7f, 1.1f)),
                _ => (PrimitiveType.Capsule, new Vector3(1.1f, 1.3f, 1.1f)),
            };

            GameObject item = GameObject.CreatePrimitive(shape);
            item.name = $"{definition.displayName} ({id})";
            item.transform.SetParent(area, false);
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
            item.AddComponent<SalvageObject>().Configure(definition, id, 0f);
        }

        private static void Rack(Transform area, Terrain terrain, string label, float capacity, Vector2 xz, Material material,
            float size)
        {
            GameObject rack = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            rack.name = label;
            rack.transform.SetParent(area, false);
            rack.transform.localScale = Vector3.one * size;
            rack.transform.position = new Vector3(xz.x, Ground(terrain, xz) + size * 0.5f + 0.4f, xz.y);
            rack.GetComponent<Renderer>().sharedMaterial = material;
            rack.AddComponent<LiftBalloonRack>().Configure(label, capacity);
        }

        private static void Boat(Transform area, Material material)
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
        }

        internal static float Ground(Terrain terrain, Vector2 xz) =>
            terrain.SampleHeight(new Vector3(xz.x, 0f, xz.y)) + terrain.transform.position.y;
    }
}
