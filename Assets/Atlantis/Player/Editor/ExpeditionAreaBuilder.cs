using System;
using System.Collections.Generic;
using Atlantis.Core;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Atlantis.Player.Editor
{
    // P5 exploration content in Coral Gardens: a sonar-findable merchant wreck with the captain's log, a buried
    // cache for the metal detector, and the clue chain's research vessel and collapsed ruin (small placeholders).
    // Definitions are created once and never overwritten, so Inspector tuning survives rebuilds.
    internal static class ExpeditionAreaBuilder
    {
        private const string DataFolder = "Assets/Atlantis/Content/Data";
        private const string ExpeditionFolder = DataFolder + "/Expedition";
        private const string SalvageFolder = DataFolder + "/Salvage";
        internal const string RingItemId = "item.ancient_ring";

        internal static readonly Vector2 WreckCenter = new(45f, -70f);
        internal static readonly Vector2 CacheCenter = new(-85f, -40f);
        internal static readonly Vector2 VesselCenter = new(80f, -35f);
        internal static readonly Vector2 RuinCenter = new(-80f, 60f);

        internal static void Build(Transform reef, Transform lootArea, Terrain terrain, GameContent content, Shader lit,
            Dictionary<string, SalvageDefinition> salvage, Dictionary<string, Material> materials)
        {
            if (!AssetDatabase.IsValidFolder(ExpeditionFolder))
                AssetDatabase.CreateFolder(DataFolder, "Expedition");
            EnsureRingItem(content);

            salvage["ShipPart"] = SalvageTestAreaBuilder.Definition("ShipPart", "salvage.def.ship_part", "Ağır gemi parçası",
                "Batığın kırık omurgasından kopmuş dövme demir parça.", 120f, SalvageWeightClass.Heavy, 380, 120f,
                SalvageTransport.CoopCarry, null);
            salvage["AncientRing"] = SalvageTestAreaBuilder.Definition("AncientRing", "salvage.def.ancient_ring", "Antik yüzük",
                "Kumun altında kalmış işlemeli bir yüzük.", 0.05f, SalvageWeightClass.Small, 250, 0f,
                SalvageTransport.Inventory, RingItemId);
            salvage["SmallChest"] = SalvageTestAreaBuilder.Definition("SmallChest", "salvage.def.small_chest", "Küçük hazine sandığı",
                "Gömülü, küçük ama dolu bir sandık.", 15f, SalvageWeightClass.Medium, 100, 15f, SalvageTransport.Carry, null);
            salvage["AncientCeramic"] = SalvageTestAreaBuilder.Definition("AncientCeramic", "salvage.def.ancient_ceramic",
                "Antik seramik", "Sağlam kalmış eski bir amfora.", 8f, SalvageWeightClass.Medium, 110, 8f,
                SalvageTransport.Carry, null);
            // Balloon III target: too heavy for Balloon II, worth the investment.
            salvage["BronzeCannon"] = SalvageTestAreaBuilder.Definition("BronzeCannon", "salvage.def.bronze_cannon",
                "Bronz gemi topu", "Ticaret gemisinin bronz topu. Ancak büyük bir balonla kalkar.", 650f,
                SalvageWeightClass.Massive, 1100, 650f, SalvageTransport.Balloon, null);
            materials["BronzeCannon"] = CoralGardensGeometry.RockMaterial("SalvageBronze", lit, new Color(0.55f, 0.42f, 0.2f), 0.4f);
            materials["ShipPart"] = materials["HeavyMetal"];
            materials["AncientRing"] = materials["GoldCoin"];
            materials["SmallChest"] = materials["TreasureChest"];
            materials["AncientCeramic"] = CoralGardensGeometry.RockMaterial("SalvageCeramic", lit, new Color(0.72f, 0.42f, 0.26f));

            SalvageTestAreaBuilder.EnsureContentLists(content, salvage.Values, new[]
            {
                SalvageTestAreaBuilder.Upgrade("Sonar", "upgrade.sonar", "Sonar", "El sonarının tarama menzili.",
                    UpgradeStat.SonarRange, ("Sonar I", 0, 40f), ("Sonar II", 300, 100f), ("Sonar III", 900, 200f)),
                SalvageTestAreaBuilder.Upgrade("Detector", "upgrade.detector", "Metal dedektörü",
                    "Gömülü metali algılama menzili.", UpgradeStat.DetectorRange, ("Metal dedektörü I", 0, 8f),
                    ("Metal dedektörü II", 200, 16f)),
                SalvageTestAreaBuilder.Upgrade("Dig", "upgrade.dig", "Kazı ekipmanı", "Her kazı hamlesinde kaldırılan kum.",
                    UpgradeStat.DigPower, ("El küreği", 0, 1f), ("Kum pompası", 200, 3f)),
            });

            // Clue chain: captain's log → research record → ancient tablet.
            ClueDefinition log = Clue("CaptainsLog", "clue.captains_log", "Kaptanın günlüğü",
                "\"Derinde, hiçbir haritada olmayan düzgün kesilmiş taş yapılar gördük. Araştırma gemisi Meltem onları " +
                "incelemek için doğudaki sığ kayalıklara yöneldi ve bir daha dönmedi.\"");
            ClueDefinition record = Clue("ResearchRecord", "clue.research_record", "Araştırma kaydı",
                "Meltem'in kayıt defteri: taşların üzerindeki semboller bilinen hiçbir dile benzemiyor. Aynı işaretler " +
                "kuzeybatıdaki çökmüş sütunlarda da görülmüş.");
            ClueDefinition tablet = Clue("AncientTablet", "clue.ancient_tablet", "Antik tablet",
                "Kumun altından çıkan tablet, dalgaların yuttuğu bir şehri ve onun halkını anlatıyor. Atlantis bir " +
                "efsane olmayabilir.");

            PointOfInterestDefinition field = Poi("LootField", "poi.coral_loot_field", "Kamp önü ganimet alanı",
                PoiKind.LootField, "Kampın güneyinde dağılmış yük.", null, startsLocated: true);
            PointOfInterestDefinition wreck = Poi("MerchantWreck", "poi.merchant_wreck", "Eski ticaret gemisi",
                PoiKind.Shipwreck, "Doğuda batmış bir ticaret gemisi.", null, startsLocated: false);
            PointOfInterestDefinition cache = Poi("BuriedCache", "poi.buried_cache", "Kumlu gömü alanı",
                PoiKind.BuriedTreasure, "Batıdaki kumlukta gömülü metal.", null, startsLocated: false);
            PointOfInterestDefinition vessel = Poi("ResearchVessel", "poi.research_vessel", "Kayıp araştırma gemisi",
                PoiKind.Shipwreck, "Meltem araştırma gemisinin son konumu.", log, startsLocated: false);
            PointOfInterestDefinition ruin = Poi("AncientRuin", "poi.ancient_ruin", "Çökmüş sütunlar",
                PoiKind.AncientRuin, "Sembollerle kaplı taş sütunlar.", record, startsLocated: false);
            Link(log, Array.Empty<ClueDefinition>(), vessel);
            Link(record, new[] { log }, ruin);
            Link(tablet, new[] { record });
            AssetDatabase.SaveAssets();

            lootArea.gameObject.AddComponent<PointOfInterest>().Configure(field, null, 30f);

            Material hull = CoralGardensGeometry.RockMaterial("WreckHull", lit, new Color(0.28f, 0.22f, 0.17f));
            Material stone = CoralGardensGeometry.RockMaterial("RuinStone", lit, new Color(0.66f, 0.64f, 0.56f));
            Material sand = CoralGardensGeometry.RockMaterial("BuriedSand", lit, new Color(0.62f, 0.56f, 0.42f));
            Material paper = CoralGardensGeometry.RockMaterial("ClueItem", lit, new Color(0.86f, 0.8f, 0.6f));

            Transform merchant = Ship(reef, terrain, "Eski ticaret gemisi", WreckCenter, 35f, 1f, hull, out Transform merchantHull);
            Func<Vector2, Vector2> local = Frame(merchantHull);
            Point(merchant, wreck, log, 16f);
            Loot(merchant, terrain, salvage, materials, "wreck", local, new (string, Vector2)[]
            {
                ("GoldCoin", new(-1.5f, 6f)), ("GoldCoin", new(1.2f, 4f)), ("GoldCoin", new(0.5f, -2f)),
                ("ScrapMetal", new(-1.8f, 1f)), ("ScrapMetal", new(1.8f, 8f)),
                ("TreasureChest", new(0f, 2.5f)), ("TreasureChest", new(-1.5f, -6f)),
                ("ShipPart", new(5.5f, 3f)), ("AncientStatue", new(0f, 7.5f)), ("BronzeCannon", new(-6f, -2f)),
            });
            ClueItem(merchant, log, merchantHull.TransformPoint(new Vector3(0f, 3.75f, -7.6f)), paper);

            Transform buried = new GameObject("Kumlu gömü alanı").transform;
            buried.SetParent(reef, false);
            buried.position = Ground3(terrain, CacheCenter);
            Point(buried, cache, null, 14f);
            var finds = new (string kind, string id, Vector2 offset, int work)[]
            {
                ("ScrapMetal", "buried.cache.rusty_metal", new(-5f, 2f), 3),
                ("GoldCoin", "buried.cache.old_coin", new(3f, 4f), 2),
                ("AncientRing", "buried.cache.ancient_ring", new(-2f, -4f), 3),
                ("SmallChest", "buried.cache.small_chest", new(5f, -3f), 6),
                ("AncientCeramic", "buried.cache.ceramic", new(0f, 7f), 4),
            };
            foreach (var find in finds)
            {
                Vector2 xz = CacheCenter + find.offset;
                GameObject item = Salvage(buried, terrain, salvage[find.kind], materials[find.kind], find.kind,
                    find.id.Replace("buried.", "salvage."), xz);
                Buried(buried, terrain, find.id, salvage[find.kind].displayName, find.work, xz, item, sand);
            }

            Transform research = Ship(reef, terrain, "Kayıp araştırma gemisi", VesselCenter, -60f, 0.6f, hull,
                out Transform researchHull);
            Func<Vector2, Vector2> vesselLocal = Frame(researchHull);
            Point(research, vessel, record, 12f);
            Loot(research, terrain, salvage, materials, "vessel", vesselLocal, new (string, Vector2)[]
            {
                ("ScrapMetal", new(0f, 2f)), ("SmallChest", new(0f, -1f)),
            });
            ClueItem(research, record, researchHull.TransformPoint(new Vector3(0f, 3.75f, -7.6f)), paper);

            Transform ruins = Ruin(reef, terrain, RuinCenter, stone);
            Point(ruins, ruin, tablet, 14f);
            GameObject tabletItem = ClueItem(ruins, tablet, Ground3(terrain, RuinCenter) + Vector3.up * 0.3f, stone);
            Buried(ruins, terrain, "buried.ruin.tablet", "Antik tablet", 5, RuinCenter, tabletItem, sand);
            GameObject ceramic = Salvage(ruins, terrain, salvage["AncientCeramic"], materials["AncientCeramic"],
                "AncientCeramic", "salvage.ruin.ceramic", RuinCenter + new Vector2(4f, -3f));
            Buried(ruins, terrain, "buried.ruin.ceramic", "Antik seramik", 4, RuinCenter + new Vector2(4f, -3f), ceramic, sand);
        }

        private static void EnsureRingItem(GameContent content)
        {
            string path = $"{DataFolder}/Item_AncientRing.asset";
            var ring = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
            if (ring == null)
            {
                ring = ScriptableObject.CreateInstance<ItemDefinition>();
                ring.id = RingItemId;
                ring.displayName = "Antik yüzük";
                ring.kind = ItemKind.Resource;
                AssetDatabase.CreateAsset(ring, path);
            }
            if (Array.Exists(content.items, item => item != null && item.id == RingItemId))
                return;
            content.items = new List<ItemDefinition>(content.items) { ring }.ToArray();
            EditorUtility.SetDirty(content);
        }

        private static ClueDefinition Clue(string file, string id, string title, string description)
        {
            string path = $"{ExpeditionFolder}/Clue_{file}.asset";
            var clue = AssetDatabase.LoadAssetAtPath<ClueDefinition>(path);
            if (clue != null)
                return clue;
            clue = ScriptableObject.CreateInstance<ClueDefinition>();
            clue.id = id;
            clue.title = title;
            clue.description = description;
            AssetDatabase.CreateAsset(clue, path);
            return clue;
        }

        private static PointOfInterestDefinition Poi(string file, string id, string name, PoiKind kind, string description,
            ClueDefinition requiredClue, bool startsLocated)
        {
            string path = $"{ExpeditionFolder}/Poi_{file}.asset";
            var point = AssetDatabase.LoadAssetAtPath<PointOfInterestDefinition>(path);
            if (point != null)
                return point;
            point = ScriptableObject.CreateInstance<PointOfInterestDefinition>();
            point.id = id;
            point.displayName = name;
            point.kind = kind;
            point.description = description;
            point.requiredClue = requiredClue;
            point.startsLocated = startsLocated;
            AssetDatabase.CreateAsset(point, path);
            return point;
        }

        // Links are only written on first creation, like every other value.
        private static void Link(ClueDefinition clue, ClueDefinition[] required, params PointOfInterestDefinition[] unlocks)
        {
            // New assets start with empty arrays; anything already linked was set or tuned before.
            if (clue.requiredClues?.Length > 0 || clue.unlocks?.Length > 0)
                return;
            clue.requiredClues = required;
            clue.unlocks = unlocks;
            EditorUtility.SetDirty(clue);
        }

        private static void Point(Transform anchor, PointOfInterestDefinition definition, ClueDefinition clue, float radius) =>
            anchor.gameObject.AddComponent<PointOfInterest>().Configure(definition, clue, radius);

        // Placeholder wreck: open-topped hull with a pointed bow, a broken starboard side to swim through, a rear
        // deck with an open cabin, ribs and a leaning mast. Rolled a little so it reads as wrecked from afar.
        private static Transform Ship(Transform reef, Terrain terrain, string name, Vector2 center, float yaw, float scale,
            Material material, out Transform ship)
        {
            // Unscaled anchor (the point of interest); loot hangs under it, the rolled hull is a sibling of the loot.
            var anchor = new GameObject(name).transform;
            anchor.SetParent(reef, false);
            anchor.position = Ground3(terrain, center);
            ship = new GameObject("Hull").transform;
            ship.SetParent(anchor, false);
            ship.position = anchor.position + Vector3.down * 0.3f;
            ship.rotation = Quaternion.Euler(0f, yaw, 8f);
            ship.localScale = Vector3.one * scale;

            Part(ship, "Port Side", new Vector3(-3.2f, 1.6f, 0f), new Vector3(0.4f, 3.2f, 20f), 0f, material);
            Part(ship, "Starboard Aft", new Vector3(3.2f, 1.6f, -6f), new Vector3(0.4f, 3.2f, 8f), 0f, material);
            Part(ship, "Starboard Broken", new Vector3(3.2f, 0.6f, 5f), new Vector3(0.4f, 1.2f, 10f), 0f, material);
            Part(ship, "Bow Port", new Vector3(-1.6f, 1.6f, 11.6f), new Vector3(0.4f, 3.2f, 4.6f), 36f, material);
            Part(ship, "Bow Starboard", new Vector3(1.6f, 1.6f, 11.6f), new Vector3(0.4f, 3.2f, 4.6f), -36f, material);
            Part(ship, "Stern", new Vector3(0f, 1.6f, -10f), new Vector3(6.8f, 3.2f, 0.4f), 0f, material);
            Part(ship, "Aft Deck", new Vector3(0f, 3.35f, -6f), new Vector3(6.8f, 0.3f, 8f), 0f, material);
            Part(ship, "Cabin Back", new Vector3(0f, 4.6f, -9.4f), new Vector3(4f, 2.2f, 0.3f), 0f, material);
            Part(ship, "Cabin Port", new Vector3(-2f, 4.6f, -7.6f), new Vector3(0.3f, 2.2f, 3.6f), 0f, material);
            Part(ship, "Cabin Starboard", new Vector3(2f, 4.6f, -7.6f), new Vector3(0.3f, 2.2f, 3.6f), 0f, material);
            Part(ship, "Cabin Roof", new Vector3(0f, 5.85f, -7.6f), new Vector3(4.3f, 0.3f, 3.9f), 0f, material);
            for (int rib = 0; rib < 3; rib++)
                Part(ship, $"Rib {rib}", new Vector3(0f, 3.25f, 1f + rib * 3f), new Vector3(6.8f, 0.25f, 0.25f), 0f, material);

            GameObject mast = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            mast.name = "Mast";
            mast.transform.SetParent(ship, false);
            mast.transform.localPosition = new Vector3(0.6f, 5.5f, 2f);
            mast.transform.localRotation = Quaternion.Euler(0f, 0f, -28f);
            mast.transform.localScale = new Vector3(0.35f, 4.5f, 0.35f);
            mast.GetComponent<Renderer>().sharedMaterial = material;

            return anchor;
        }

        private static Func<Vector2, Vector2> Frame(Transform hull) => local =>
        {
            Vector3 world = hull.TransformPoint(new Vector3(local.x, 0f, local.y));
            return new Vector2(world.x, world.z);
        };

        private static void Part(Transform parent, string name, Vector3 position, Vector3 size, float yaw, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            part.transform.localScale = size;
            part.GetComponent<Renderer>().sharedMaterial = material;
        }

        private static Transform Ruin(Transform reef, Terrain terrain, Vector2 center, Material stone)
        {
            var ruin = new GameObject("Çökmüş sütunlar").transform;
            ruin.SetParent(reef, false);
            ruin.position = Ground3(terrain, center);
            float[] heights = { 5f, 3.2f, 5.5f, 1.6f, 4.4f, 2.4f };
            for (int i = 0; i < heights.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / heights.Length;
                Vector2 xz = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 6f;
                GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pillar.name = $"Pillar {i}";
                pillar.transform.SetParent(ruin, false);
                pillar.transform.localScale = new Vector3(1.1f, heights[i] * 0.5f, 1.1f);
                pillar.transform.position = Ground3(terrain, xz) + Vector3.up * (heights[i] * 0.5f - 0.3f);
                pillar.GetComponent<Renderer>().sharedMaterial = stone;
            }
            Part(ruin, "Fallen Lintel", new Vector3(-2f, 0.4f, 3f), new Vector3(6f, 0.8f, 1.2f), 25f, stone);
            return ruin;
        }

        private static void Loot(Transform parent, Terrain terrain, Dictionary<string, SalvageDefinition> salvage,
            Dictionary<string, Material> materials, string prefix, Func<Vector2, Vector2> toWorld, (string kind, Vector2 local)[] items)
        {
            var counts = new Dictionary<string, int>();
            foreach ((string kind, Vector2 local) in items)
            {
                counts[kind] = counts.TryGetValue(kind, out int count) ? count + 1 : 1;
                string id = $"salvage.{prefix}.{salvage[kind].id.Replace("salvage.def.", "")}.{counts[kind]:00}";
                GameObject item = Salvage(parent, terrain, salvage[kind], materials[kind], kind, id, toWorld(local));
                item.SetActive(true);
            }
        }

        // Builds the salvage object inactive so it can also be hidden inside a dig until excavated.
        private static GameObject Salvage(Transform parent, Terrain terrain, SalvageDefinition definition, Material material,
            string kind, string id, Vector2 xz)
        {
            GameObject item = SalvageTestAreaBuilder.Visual(parent, terrain, material, kind, xz);
            item.name = $"{definition.displayName} ({id})";
            item.SetActive(false);
            item.AddComponent<SalvageObject>().Configure(definition, id, 0f);
            return item;
        }

        private static GameObject ClueItem(Transform parent, ClueDefinition clue, Vector3 position, Material material)
        {
            GameObject item = GameObject.CreatePrimitive(PrimitiveType.Cube);
            item.name = $"{clue.title} (ipucu)";
            item.transform.SetParent(parent, true);
            item.transform.position = position;
            item.transform.rotation = Quaternion.Euler(0f, 20f, 0f);
            item.transform.localScale = new Vector3(0.5f, 0.12f, 0.36f);
            item.GetComponent<Renderer>().sharedMaterial = material;
            item.AddComponent<CluePickup>().Configure(clue);
            return item;
        }

        private static void Buried(Transform parent, Terrain terrain, string id, string label, int work, Vector2 xz,
            GameObject hidden, Material sand)
        {
            var dig = new GameObject($"Gömülü: {label} ({id})");
            dig.transform.SetParent(parent, true);
            dig.transform.position = Ground3(terrain, xz) + Vector3.up * 0.2f;
            BoxCollider box = dig.AddComponent<BoxCollider>();
            box.size = new Vector3(1.6f, 0.8f, 1.6f);

            GameObject mound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            mound.name = "Mound";
            Object.DestroyImmediate(mound.GetComponent<Collider>());
            mound.transform.SetParent(dig.transform, false);
            mound.transform.localScale = new Vector3(1.6f, 0.45f, 1.6f);
            mound.GetComponent<Renderer>().sharedMaterial = sand;

            hidden.transform.SetParent(dig.transform, true);
            hidden.SetActive(false);
            dig.AddComponent<BuriedSalvage>().Configure(id, label, work, hidden);
        }

        private static Vector3 Ground3(Terrain terrain, Vector2 xz) =>
            new(xz.x, SalvageTestAreaBuilder.Ground(terrain, xz), xz.y);
    }
}
