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
            Dictionary<string, SalvageDefinition> salvage)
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


            Transform merchant = Ship(reef, terrain, "Eski ticaret gemisi", "Wreck_Merchant", WreckCenter, 35f, 1f, out Transform merchantHull);
            // The upper mast broke off and lies on the sand beside the port side.
            ModelKit.Place("Wreck_BrokenMast", merchant, merchant.InverseTransformPoint(merchantHull.TransformPoint(new Vector3(-6.5f, 0.3f, 4f))),
                new Vector3(0f, 50f, 0f)).name = "Broken Mast";
            Func<Vector2, Vector2> local = Frame(merchantHull);
            Point(merchant, wreck, log, 16f);
            Loot(merchant, terrain, salvage, "wreck", local, new (string, Vector2)[]
            {
                ("GoldCoin", new(-1.5f, 6f)), ("GoldCoin", new(1.2f, 4f)), ("GoldCoin", new(0.5f, -2f)),
                ("ScrapMetal", new(-1.8f, 1f)), ("ScrapMetal", new(1.8f, 8f)),
                ("TreasureChest", new(0f, 2.5f)), ("TreasureChest", new(-1.5f, -6f)),
                ("ShipPart", new(5.5f, 3f)), ("AncientStatue", new(0f, 7.5f)), ("BronzeCannon", new(-6f, -2f)),
            });
            ClueItem(merchant, log, merchantHull.TransformPoint(new Vector3(0f, 3.52f, -7.6f)));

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
                GameObject item = Salvage(buried, terrain, salvage[find.kind], find.kind,
                    find.id.Replace("buried.", "salvage."), xz);
                Buried(buried, terrain, find.id, salvage[find.kind].displayName, find.work, xz, item);
            }

            Transform research = Ship(reef, terrain, "Kayıp araştırma gemisi", "Wreck_Research", VesselCenter, -60f, 0.6f,
                out Transform researchHull);
            Func<Vector2, Vector2> vesselLocal = Frame(researchHull);
            Point(research, vessel, record, 12f);
            Loot(research, terrain, salvage, "vessel", vesselLocal, new (string, Vector2)[]
            {
                ("ScrapMetal", new(0f, 2f)), ("SmallChest", new(0f, -1f)),
            });
            ClueItem(research, record, researchHull.TransformPoint(new Vector3(0f, 3.52f, -7.6f)));

            Transform ruins = Ruin(reef, terrain, RuinCenter);
            Point(ruins, ruin, tablet, 14f);
            GameObject tabletItem = ClueItem(ruins, tablet, Ground3(terrain, RuinCenter) + Vector3.up * 0.05f);
            Buried(ruins, terrain, "buried.ruin.tablet", "Antik tablet", 5, RuinCenter, tabletItem);
            GameObject ceramic = Salvage(ruins, terrain, salvage["AncientCeramic"],
                "AncientCeramic", "salvage.ruin.ceramic", RuinCenter + new Vector2(4f, -3f));
            Buried(ruins, terrain, "buried.ruin.ceramic", "Antik seramik", 4, RuinCenter + new Vector2(4f, -3f), ceramic);

            SeabedDetails.Build(reef, terrain);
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

        // Wreck model on an unscaled anchor (the point of interest); loot hangs under the anchor, the tilted and
        // scaled hull is a sibling of the loot. The hull mesh doubles as its collider, so the breach and the open
        // deck are real ways in.
        private static Transform Ship(Transform reef, Terrain terrain, string name, string model, Vector2 center, float yaw,
            float scale, out Transform ship)
        {
            var anchor = new GameObject(name).transform;
            anchor.SetParent(reef, false);
            anchor.position = Ground3(terrain, center);
            ship = new GameObject("Hull").transform;
            ship.SetParent(anchor, false);
            ship.position = anchor.position + Vector3.down * 0.3f;
            ship.rotation = Quaternion.Euler(0f, yaw, 8f);
            ship.localScale = Vector3.one * scale;
            GameObject body = ModelKit.Place(model, ship, Vector3.zero, Vector3.zero);
            body.name = "Model";
            body.AddComponent<MeshCollider>().sharedMesh = body.GetComponent<MeshFilter>().sharedMesh;
            return anchor;
        }

        private static Func<Vector2, Vector2> Frame(Transform hull) => local =>
        {
            Vector3 world = hull.TransformPoint(new Vector3(local.x, 0f, local.y));
            return new Vector2(world.x, world.z);
        };

        // Collapsed colonnade: fluted columns (some broken), fallen drums, two wall runs, carved slabs and a stepped
        // dais whose open centre holds the buried tablet.
        private static Transform Ruin(Transform reef, Terrain terrain, Vector2 center)
        {
            var ruin = new GameObject("Çökmüş sütunlar").transform;
            ruin.SetParent(reef, false);
            ruin.position = Ground3(terrain, center);
            bool[] standing = { true, false, true, false, true, false };
            for (int i = 0; i < standing.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / standing.Length;
                Vector2 xz = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 6f;
                GameObject column = ModelKit.Place(standing[i] ? "Ruin_Column" : "Ruin_ColumnBroken", ruin, Vector3.zero,
                    new Vector3(0f, i * 37f, 0f));
                column.name = $"Column {i}";
                column.transform.position = Ground3(terrain, xz) + Vector3.down * 0.25f;
                var capsule = column.AddComponent<CapsuleCollider>();
                capsule.radius = 0.5f;
                capsule.height = standing[i] ? 4f : 1.8f;
                capsule.center = new Vector3(0f, capsule.height * 0.5f, 0f);
            }
            Piece(ruin, terrain, "Ruin_Dais", center, 0f, false);
            Piece(ruin, terrain, "Ruin_ColumnDrum", center + new Vector2(-3.5f, 2.6f), 25f, true);
            Piece(ruin, terrain, "Ruin_ColumnDrum", center + new Vector2(3.8f, 3.1f), 110f, true);
            Piece(ruin, terrain, "Ruin_Wall", center + new Vector2(-7.5f, -6f), 40f, true);
            Piece(ruin, terrain, "Ruin_Wall", center + new Vector2(8.5f, -4.5f), -35f, true);
            Piece(ruin, terrain, "Ruin_GlyphSlab", center + new Vector2(0f, 8.5f), 180f, true);
            Piece(ruin, terrain, "Ruin_GlyphSlab", center + new Vector2(-8.5f, 3f), 100f, true);
            return ruin;
        }

        private static void Piece(Transform parent, Terrain terrain, string model, Vector2 xz, float yaw, bool solid)
        {
            GameObject piece = ModelKit.Place(model, parent, Vector3.zero, new Vector3(0f, yaw, 0f));
            piece.name = model;
            piece.transform.position = Ground3(terrain, xz) + Vector3.down * 0.15f;
            if (solid)
                piece.AddComponent<MeshCollider>().sharedMesh = piece.GetComponent<MeshFilter>().sharedMesh;
        }

        private static void Loot(Transform parent, Terrain terrain, Dictionary<string, SalvageDefinition> salvage,
            string prefix, Func<Vector2, Vector2> toWorld, (string kind, Vector2 local)[] items)
        {
            var counts = new Dictionary<string, int>();
            foreach ((string kind, Vector2 local) in items)
            {
                counts[kind] = counts.TryGetValue(kind, out int count) ? count + 1 : 1;
                string id = $"salvage.{prefix}.{salvage[kind].id.Replace("salvage.def.", "")}.{counts[kind]:00}";
                GameObject item = Salvage(parent, terrain, salvage[kind], kind, id, toWorld(local));
                item.SetActive(true);
            }
        }

        // Builds the salvage object inactive so it can also be hidden inside a dig until excavated.
        private static GameObject Salvage(Transform parent, Terrain terrain, SalvageDefinition definition, string kind, string id,
            Vector2 xz)
        {
            GameObject item = SalvageTestAreaBuilder.Visual(parent, terrain, kind, xz);
            item.name = $"{definition.displayName} ({id})";
            item.SetActive(false);
            SalvageTestAreaBuilder.SetupLoot(item.AddComponent<SalvageObject>(), definition, id);
            return item;
        }

        // Story items have their own models (book, document case, carved tablet), clearly not sellable loot.
        private static GameObject ClueItem(Transform parent, ClueDefinition clue, Vector3 position)
        {
            string model = clue.id switch
            {
                "clue.captains_log" => "Story_CaptainsLog",
                "clue.research_record" => "Story_ResearchRecord",
                _ => "Story_AncientTablet"
            };
            var item = new GameObject($"{clue.title} (ipucu)");
            item.transform.SetParent(parent, true);
            item.transform.position = position;
            item.transform.rotation = Quaternion.Euler(0f, 20f, 0f);
            ModelKit.Place(model, item.transform, Vector3.zero, Vector3.zero).name = "Model";
            var box = item.AddComponent<BoxCollider>();
            box.size = new Vector3(0.6f, 0.3f, 0.6f);
            box.center = new Vector3(0f, 0.15f, 0f);
            item.AddComponent<CluePickup>().Configure(clue);
            return item;
        }

        private static void Buried(Transform parent, Terrain terrain, string id, string label, int work, Vector2 xz,
            GameObject hidden)
        {
            var dig = new GameObject($"Gömülü: {label} ({id})");
            dig.transform.SetParent(parent, true);
            dig.transform.position = Ground3(terrain, xz) + Vector3.up * 0.2f;
            BoxCollider box = dig.AddComponent<BoxCollider>();
            box.size = new Vector3(1.6f, 0.8f, 1.6f);

            GameObject mound = ModelKit.Place("Dig_SandMound", dig.transform, Vector3.zero, new Vector3(0f, xz.x * 13f % 360f, 0f));
            mound.name = "Mound";

            hidden.transform.SetParent(dig.transform, true);
            hidden.SetActive(false);
            dig.AddComponent<BuriedSalvage>().Configure(id, label, work, hidden);
        }

        private static Vector3 Ground3(Terrain terrain, Vector2 xz) =>
            new(xz.x, SalvageTestAreaBuilder.Ground(terrain, xz), xz.y);
    }
}
