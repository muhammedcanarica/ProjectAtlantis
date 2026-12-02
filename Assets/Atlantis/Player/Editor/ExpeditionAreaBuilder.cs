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

        internal static Transform Build(Transform reef, Transform lootArea, Terrain terrain, GameContent content, Shader lit,
            Dictionary<string, SalvageDefinition> salvage, out Transform merchantHull)
        {
            if (!AssetDatabase.IsValidFolder(ExpeditionFolder))
                AssetDatabase.CreateFolder(DataFolder, "Expedition");
            EnsureRingItem(content);

            salvage["ShipPart"] = SalvageTestAreaBuilder.Definition("ShipPart", "salvage.def.ship_part", "Ağır gemi parçası",
                "Batığın kırık omurgasından kopmuş dövme demir parça.", 120f, SalvageWeightClass.Heavy, 380, 120f,
                SalvageTransport.CoopCarry | SalvageTransport.Balloon, null);
            salvage["AncientRing"] = SalvageTestAreaBuilder.Definition("AncientRing", "salvage.def.ancient_ring", "Antik yüzük",
                "Kumun altında kalmış işlemeli bir yüzük.", 0.05f, SalvageWeightClass.Small, 250, 0f,
                SalvageTransport.Inventory, RingItemId);
            salvage["SmallChest"] = SalvageTestAreaBuilder.Definition("SmallChest", "salvage.def.small_chest", "Küçük hazine sandığı",
                "Gömülü, küçük ama dolu bir sandık.", 15f, SalvageWeightClass.Medium, 100, 15f, SalvageTransport.Carry, null);
            salvage["AncientCeramic"] = SalvageTestAreaBuilder.Definition("AncientCeramic", "salvage.def.ancient_ceramic",
                "Antik seramik", "Sağlam kalmış eski bir amfora.", 8f, SalvageWeightClass.Medium, 110, 8f,
                SalvageTransport.Carry, null);
            const string cannonDescription = "Ticaret gemisinin bronz topu. Kumdan çıkar ve üstüne balon bağla.";
            SalvageDefinition cannon = SalvageTestAreaBuilder.Definition("BronzeCannon", "salvage.def.bronze_cannon",
                "Bronz gemi topu", cannonDescription, 140f, SalvageWeightClass.Heavy, 500, 140f, SalvageTransport.Balloon, null);
            // Upgrade the pre-D04 asset in place so saved cargo keeps its definition ID.
            cannon.description = cannonDescription;
            cannon.weightKg = cannon.requiredLiftKg = 140f;
            cannon.weightClass = SalvageWeightClass.Heavy;
            cannon.baseValue = 500;
            EditorUtility.SetDirty(cannon);
            salvage["BronzeCannon"] = cannon;
            salvage["BoundCargoCrate"] = SalvageTestAreaBuilder.Definition("BoundCargoCrate", "salvage.def.bound_cargo_crate",
                "Halatlı kargo sandığı", "Batığın kuşaklı yük sandığı. İki kaldırma bağlantısı var.", 480f,
                SalvageWeightClass.Massive, 900, 480f, SalvageTransport.Balloon, null);
            salvage["BronzeBell"] = SalvageTestAreaBuilder.Definition("BronzeBell", "salvage.def.bronze_bell",
                "Büyük bronz çan", "Kumdan çıkan, oyma kuşaklı büyük gemi çanı.", 800f,
                SalvageWeightClass.Massive, 1600, 800f, SalvageTransport.Balloon, null);
            salvage["BronzeBell"].isMetal = true;
            salvage["GoldenMask"] = SalvageTestAreaBuilder.Definition("GoldenMask", "salvage.def.golden_mask",
                "Altın maske", "Gömülü odadan çıkarılan ağır, yaldızlı maske.", 30f,
                SalvageWeightClass.Medium, 350, 30f, SalvageTransport.Carry, null);
            salvage["JeweledIdol"] = SalvageTestAreaBuilder.Definition("JeweledIdol", "salvage.def.jeweled_idol",
                "Mücevherli idol", "Gömülü odanın renkli taşlarla bezeli küçük heykeli.", 30f,
                SalvageWeightClass.Medium, 350, 30f, SalvageTransport.Carry, null);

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


            Transform merchant = Ship(reef, terrain, "Eski ticaret gemisi", MerchantWreckSite.HullModel, WreckCenter,
                MerchantWreckSite.Yaw, 1f, out merchantHull);
            MerchantWreckSite.Dress(merchant, merchantHull, terrain);
            Point(merchant, wreck, log, 16f);
            Loot(merchant, terrain, salvage, "wreck", merchantHull, MerchantWreckSite.Loot);
            ClueItem(merchant, log, merchantHull.TransformPoint(MerchantWreckSite.LogPosition));
            BuildEquipmentUsePoints(reef, terrain, salvage, merchantHull);

            Transform buried = new GameObject("Kumlu gömü alanı").transform;
            buried.SetParent(reef, false);
            buried.position = Ground3(terrain, CacheCenter);
            Point(buried, cache, null, 14f);
            Transform research = Ship(reef, terrain, "Kayıp araştırma gemisi", ResearchVesselSite.HullModel, VesselCenter,
                ResearchVesselSite.Yaw, ResearchVesselSite.Scale, out Transform researchHull);
            ResearchVesselSite.Dress(research, researchHull, terrain);
            Point(research, vessel, record, 12f);
            Loot(research, terrain, salvage, "vessel", researchHull, ResearchVesselSite.Loot);
            ClueItem(research, record, researchHull.TransformPoint(ResearchVesselSite.RecordPosition));

            Transform ruins = RuinSite.Build(reef, terrain, RuinCenter);
            Point(ruins, ruin, tablet, 14f);
            GameObject tabletItem = ClueItem(ruins, tablet, Ground3(terrain, RuinCenter) + Vector3.up * 0.05f);
            Buried(ruins, terrain, "buried.ruin.tablet", "Antik tablet", 5, RuinCenter, tabletItem);
            GameObject ceramic = Salvage(ruins, terrain, salvage["AncientCeramic"],
                "AncientCeramic", "salvage.ruin.ceramic", RuinCenter + new Vector2(4f, -3f));
            Buried(ruins, terrain, "buried.ruin.ceramic", "Antik seramik", 4, RuinCenter + new Vector2(4f, -3f), ceramic);

            SeabedDetails.Build(reef, terrain);
            return buried;
        }

        internal static void AddHeavyOperation(SalvageObject load, ExcavationSite site, WorldBoundary boundary, float burialDepth)
        {
            bool cannon = load.SalvageId == CoralGardensExcavationBuilder.CannonId;
            Transform anchor = OperationPoint(load.transform.parent, load.transform.position,
                cannon ? "OperationCannon" : "OperationStatue", cannon ? "poi.operation_cannon" : "poi.operation_statue",
                cannon ? "Gömülü gemi topu" : "Gömülü taş heykel", cannon ? "TOP" : "HEYKEL",
                cannon ? PoiKind.BuriedTreasure : PoiKind.AncientRuin, load.Definition.description);
            // Release around the carriage. The barrel overhang does not add to the area that must be dug.
            BuryLoad(load, anchor, site, boundary, burialDepth, cannon ? 0.36f : 0.20f,
                cannon ? 1.31f : 2.07f, cannon ? 0f : 0.60f, cannon ? 1.6f : 0.6f,
                sandHeight: cannon ? 0.45f : 1.24f, socketYawOffset: cannon ? 0f : 90f);
        }

        internal static void AddWreckCargoOperation(Terrain terrain, ExcavationSite site, WorldBoundary boundary,
            Transform merchant, SalvageObject shipPart, Dictionary<string, SalvageDefinition> definitions)
        {
            Transform anchor = OperationPoint(merchant, Ground3(terrain, CoralGardensExcavationBuilder.CargoCenter),
                "OperationWreckCargo", "poi.operation_wreck_cargo", "Batığın gömülü kargosu", "BATIK KARGOSU",
                PoiKind.Shipwreck, "Sancak tarafındaki ayrı kum ceplerinden üç yükü çıkar.");
            shipPart.transform.position = Ground3(terrain, CoralGardensExcavationBuilder.ShipPartCenter) + Vector3.up * 0.02f;
            BuryLoad(shipPart, anchor, site, boundary, 0.42f, 0.11f, 0.94f, 0f, 1.6f);
            Cargo("BoundCargoCrate", CoralGardensExcavationBuilder.CargoCrateId, CoralGardensExcavationBuilder.CargoCrateCenter,
                0.50f, 0.13f, 1.22f, 0.61f, 1.6f);
            Cargo("BronzeBell", CoralGardensExcavationBuilder.CargoBellId, CoralGardensExcavationBuilder.CargoBellCenter,
                0.60f, 0.14f, 0.46f, 0.94f, 0.45f);

            void Cargo(string model, string id, Vector2 at, float depth, float exposure, float socketY, float socketOffset,
                float floatDepthAboveBody)
            {
                GameObject item = Salvage(anchor, terrain, definitions[model], model, id, at);
                BuryLoad(item.GetComponent<SalvageObject>(), anchor, site, boundary, depth, exposure,
                    socketY, socketOffset, floatDepthAboveBody);
                item.SetActive(true);
            }
        }

        internal static void AddAncientAnnex(Terrain terrain, ExcavationSite site, Vector3 origin,
            Dictionary<string, SalvageDefinition> definitions)
        {
            Transform anchor = OperationPoint(site.transform, origin, "OperationAncientAnnex", "poi.operation_ancient_annex",
                "Gömülü antik oda", "GÖMÜLÜ ODA", PoiKind.AncientRuin,
                "Kumun örttüğü alçak eşiği aç ve taş raflardaki iki eseri tekneye taşı.");
            GameObject room = ModelKit.Place("Ruin_AncientAnnex", anchor, Vector3.zero, Vector3.zero);
            room.AddComponent<MeshCollider>().sharedMesh = room.GetComponent<MeshFilter>().sharedMesh;
            RuinSite.AddAnnexRelicSupports(room);
            room.isStatic = true;
            ModelKit.Place("Ruin_Glowcaps", anchor, new Vector3(-1.7f, 0.04f, 3.85f), Vector3.zero, 0.62f);
            RuinSite.AnnexLights(anchor);

            var entrance = new GameObject("Excavated entrance").AddComponent<ExcavatedEntrance>();
            entrance.transform.SetParent(anchor, false);
            GameObject plug = ModelKit.Place("Ruin_AnnexSandPlug", entrance.transform, Vector3.zero, Vector3.zero);
            var solid = plug.AddComponent<BoxCollider>();
            solid.size = new Vector3(1.78f, 2.20f, 0.30f);
            solid.center = new Vector3(0f, 1.10f, -0.12f);
            entrance.Configure(site, CoralGardensExcavationBuilder.AnnexEntranceId, plug,
                new Bounds(origin + new Vector3(0f, 0.16f, -0.20f), new Vector3(1.68f, 0f, 1.10f)));

            Relic("GoldenMask", CoralGardensExcavationBuilder.AnnexMaskId, new Vector3(-1.26f, 0.89f, 4.10f), 185f);
            Relic("JeweledIdol", CoralGardensExcavationBuilder.AnnexIdolId, new Vector3(1.28f, 0.89f, 4.10f), 165f);

            void Relic(string model, string id, Vector3 local, float yaw)
            {
                Vector3 at = origin + local;
                GameObject item = Salvage(anchor, terrain, definitions[model], model, id, new Vector2(at.x, at.z), yaw);
                item.transform.position = at;
                item.GetComponent<SalvageObject>().SealBehindEntrance(entrance);
                item.SetActive(true);
            }
        }

        internal static void AddLargeDig(Terrain terrain, ExcavationSite site, Vector2 center, WorldBoundary boundary,
            Dictionary<string, SalvageDefinition> definitions)
        {
            Transform anchor = OperationPoint(site.transform, Ground3(terrain, center), "LargeDig", "poi.large_dig",
                "Geniş kazı alanı", "KAZI ALANI", PoiKind.BuriedTreasure,
                "Sığ sikkeler ve sandıklarla başla. Derinde antik eserler ve balonla kaldırılabilen bir hazine var.");
            Bury("GoldCoin", "coin.01", new Vector2(-4.5f, -3.5f), 0.24f);
            Bury("GoldCoin", "coin.02", new Vector2(4f, -3.5f), 0.37f);
            Bury("SmallChest", "chest.01", new Vector2(-4f, 3.8f), 0.56f);
            Bury("AncientCeramic", "ceramic.01", new Vector2(-2.8f, -2.8f), 1.15f);
            Bury("AncientRing", "ring.01", new Vector2(0.4f, 4.2f), 1.55f);
            Bury("SmallChest", "chest.02", new Vector2(-2f, 4.8f), 1.82f);

            const string description = "Derin kumdan kazıyla çıkarılan, iki balon bağlantılı ağır hazine sandığı.";
            var hoard = SalvageTestAreaBuilder.Definition("LargeDigHoard", "salvage.def.large_dig_hoard", "Derin hazine",
                description, 480f, SalvageWeightClass.Massive, 1400, 480f, SalvageTransport.Balloon, null);
            hoard.isMetal = true;
            Vector2 at = center + new Vector2(-1.05f, -0.55f);
            GameObject item = Salvage(anchor, terrain, hoard, "BoundCargoCrate", "salvage.large_dig.hoard.01", at, 0f);
            // Keep the full crate footprint and flatten the model so the lid and its base both fit in the 4 m cut.
            item.transform.Find("Model").localScale = new Vector3(1f, 0.48f, 1f);
            var box = item.GetComponent<BoxCollider>();
            box.size = new Vector3(box.size.x, box.size.y * 0.48f, box.size.z);
            box.center = new Vector3(box.center.x, box.size.y / 2f, box.center.z);
            var burial = SetBurial(item, at, 3.15f);
            burial.ConfigureLiftFootprint(new Bounds(box.center + Vector3.up * (box.size.y / 2f - 0.06f),
                new Vector3(box.size.x + 0.16f, 0f, box.size.z + 0.16f)), fullClearance: true);
            ConfigureOperationLift(item.GetComponent<SalvageObject>(), boundary, Ground3(terrain, at),
                1f, box.size.y + 0.03f, 0.52f, 1.6f, 0f);
            AssetDatabase.SaveAssetIfDirty(hoard);
            item.SetActive(true);

            void Bury(string model, string id, Vector2 offset, float depth)
            {
                Vector2 xz = center + offset;
                GameObject find = Salvage(anchor, terrain, definitions[model], model, "salvage.large_dig." + id, xz);
                SetBurial(find, xz, depth);
                find.SetActive(true);
            }

            BuriedExcavationObject SetBurial(GameObject find, Vector2 xz, float depth)
            {
                var body = find.GetComponent<BoxCollider>();
                find.transform.position = Ground3(terrain, xz) - Vector3.up * (depth + body.center.y + body.size.y / 2f);
                var buried = find.AddComponent<BuriedExcavationObject>();
                buried.Configure(site, depth: depth);
                return buried;
            }
        }

        private static Transform OperationPoint(Transform parent, Vector3 origin, string file, string id, string label,
            string buoyLabel, PoiKind kind, string description)
        {
            var anchor = new GameObject(label).transform;
            anchor.SetParent(parent, false);
            anchor.position = origin;
            Point(anchor, Poi(file, id, label, kind, description, null, startsLocated: false), null, 10f);
            var buoy = ModelKit.Place("Marker_HeavySalvage", anchor, Vector3.zero, Vector3.zero);
            buoy.transform.position = new Vector3(origin.x, 0f, origin.z);
            ModelKit.Label(buoy.transform, buoyLabel, new Vector3(0f, 1.38f, 0f), 180f,
                new Color(1f, 0.88f, 0.35f), 0.38f);
            return anchor;
        }

        private static void BuryLoad(SalvageObject load, Transform anchor, ExcavationSite site, WorldBoundary boundary,
            float depth, float exposureY, float socketY, float socketOffset, float floatDepthAboveBody,
            float sandHeight = 0.37f, float socketYawOffset = 0f)
        {
            Vector3 origin = load.transform.position;
            load.transform.SetParent(anchor, true);
            load.transform.position = origin - Vector3.up * depth;
            var box = load.GetComponent<BoxCollider>();
            Transform model = load.transform.Find("Model");
            float scale = model.localScale.x;
            bool cannon = load.SalvageId == CoralGardensExcavationBuilder.CannonId;
            var burial = load.gameObject.AddComponent<BuriedExcavationObject>();
            burial.Configure(site);
            var sand = new GameObject("Burial sand banks");
            sand.transform.SetParent(load.transform, false);
            sand.transform.localPosition = new Vector3(box.center.x, depth - 0.19f * scale, box.center.z);
            if (cannon)
            {
                sand.transform.localRotation = model.localRotation;
                // Leave the two axles visible on either side of the banks between them.
                Bank(new Vector3(-0.82f, 0f, -0.23f) * scale, new Vector2(0.60f, 0.42f) * scale, 1f, -10f);
                Bank(new Vector3(0.84f, 0f, -0.23f) * scale, new Vector2(0.57f, 0.40f) * scale, 0.75f, 12f);
                Bank(new Vector3(0f, 0f, 0.86f) * scale, new Vector2(0.43f, 0.39f) * scale, 0.65f, -8f);
            }
            else
            {
                BankOnFootprint(-0.15f, 0.09f, 0.55f, 0.53f, 1f, 0f);
                BankOnFootprint(0.38f, 0.16f, 0.36f, 0.33f, 0.68f, 21f);
                BankOnFootprint(0.08f, -0.36f, 0.32f, 0.32f, 0.61f, -19f);
            }
            float digFootprint = cannon ? 0.68f : 0.86f;
            burial.ConfigureLiftFootprint(new Bounds(new Vector3(box.center.x, exposureY * scale, box.center.z),
                new Vector3(box.size.x * digFootprint, 0f, box.size.z * digFootprint)), sand);

            ConfigureOperationLift(load, boundary, origin, scale, socketY, socketOffset, floatDepthAboveBody,
                model.localEulerAngles.y + socketYawOffset);

            void BankOnFootprint(float x, float z, float radiusX, float radiusZ, float height, float rotation) =>
                Bank(new Vector3(x * box.size.x, 0f, z * box.size.z),
                    new Vector2(radiusX * box.size.x, radiusZ * box.size.z), height, rotation);

            void Bank(Vector3 position, Vector2 radius, float height, float rotation)
            {
                GameObject bank = ModelKit.Place("Dig_OperationSandBank", sand.transform, position,
                    new Vector3(0f, rotation, 0f));
                bank.transform.localScale = new Vector3(radius.x, sandHeight * height * scale, radius.y);
            }
        }

        private static void ConfigureOperationLift(SalvageObject load, WorldBoundary boundary, Vector3 origin, float scale,
            float socketY, float socketOffset, float floatDepthAboveBody, float yaw)
        {
            load.Definition.liftSockets = socketOffset == 0f
                ? new[] { Socket("top", yaw) }
                : new[] { Socket("front", yaw), Socket("back", yaw + 180f) };
            EditorUtility.SetDirty(load.Definition);

            var filled = new GameObject[load.Definition.liftSockets.Length];
            var ready = new GameObject[filled.Length];
            for (int i = 0; i < filled.Length; i++)
            {
                LiftSocket socket = load.Definition.liftSockets[i];
                var marker = ModelKit.Place("Gear_LiftSocket", load.transform, socket.localPosition, socket.localEulerAngles);
                ready[i] = ModelKit.Place("Gear_LiftSocketReady", marker.transform, Vector3.zero, Vector3.zero);
                ready[i].SetActive(false);
                filled[i] = ModelKit.Place("Gear_LiftSocketLatch", marker.transform, Vector3.zero, Vector3.zero);
                filled[i].SetActive(false);
            }
            // West of each load is open surface water, clear of the buoy and the boat.
            load.ConfigureLiftOperation(boundary, new Vector2(origin.x - 3f * scale, origin.z), ready, filled);
            using var serialized = new SerializedObject(load);
            serialized.FindProperty("floatDepth").floatValue = load.GetComponent<BoxCollider>().size.y + floatDepthAboveBody * scale;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            LiftSocket Socket(string socketId, float direction) => new()
            {
                id = socketId,
                localPosition = (Vector3.up * socketY + Quaternion.Euler(0f, direction, 0f) * Vector3.forward * socketOffset) * scale,
                localEulerAngles = new Vector3(0f, direction, 0f)
            };

        }

        private static void BuildEquipmentUsePoints(Transform reef, Terrain terrain,
            Dictionary<string, SalvageDefinition> salvage, Transform hull)
        {
            var lootArea = new GameObject("Equipment Salvage").transform;
            lootArea.SetParent(reef, false);
            Vector2[] scraps = { new(-43f, -65f), new(-44.25f, -65.6f), new(-43.7f, -66.7f) };
            for (int i = 0; i < scraps.Length; i++)
                Salvage(lootArea, terrain, salvage["ScrapMetal"], "ScrapMetal",
                    $"salvage.equipment.scrap.{i + 1:00}", scraps[i]).SetActive(true);

            GameObject anchor = Salvage(lootArea, terrain, salvage["HeavyMetal"], "TowAnchor",
                "salvage.equipment.anchor", new Vector2(-32f, -69f));
            anchor.GetComponent<SalvageObject>().SetTowable();
            anchor.SetActive(true);

            var locker = new GameObject("Open Merchant Locker").transform;
            locker.SetParent(hull, false);
            locker.localPosition = new Vector3(1.45f, 1.38f, 0.45f);
            Material steel = ModelKit.Material("Iron");
            Plate(locker, "Back", new Vector3(0f, 0.48f, -0.43f), new Vector3(1.12f, 0.96f, 0.09f), steel);
            Plate(locker, "Roof", new Vector3(0f, 0.96f, 0f), new Vector3(1.12f, 0.1f, 0.95f), steel);
            foreach (float x in new[] { -0.55f, 0.55f })
                Plate(locker, "Side", new Vector3(x, 0.48f, 0f), new Vector3(0.09f, 0.96f, 0.95f), steel);

            var barrier = new GameObject("Cuttable Grate").AddComponent<CuttableBarrier>();
            barrier.transform.SetParent(locker, false);
            barrier.transform.localPosition = new Vector3(0f, 0.49f, 0.46f);
            var panel = new GameObject("Grate Panel");
            panel.transform.SetParent(barrier.transform, false);
            panel.AddComponent<BoxCollider>().size = new Vector3(1.02f, 0.89f, 0.085f);
            for (int i = -2; i <= 2; i++)
                Plate(panel.transform, "Grate Bar", new Vector3(i * 0.22f, 0f, 0f), new Vector3(0.08f, 0.89f, 0.09f), steel, false);
            Material warning = ModelKit.Material("SafetyYellow");
            foreach (float y in new[] { -0.38f, 0.38f })
                Plate(panel.transform, "Cut Rail", new Vector3(0f, y, 0.026f), new Vector3(1.02f, 0.11f, 0.09f), warning, false);
            barrier.Configure("barrier.merchant_hold.grate", panel, startsOpen: true);

            Vector3 position = locker.TransformPoint(new Vector3(0f, 0.055f, 0.09f));
            GameObject coin = Salvage(lootArea, terrain, salvage["GoldCoin"], "GoldCoin",
                "salvage.equipment.grate_coin", new Vector2(position.x, position.z));
            coin.transform.position = position;
            coin.GetComponent<SalvageObject>().SealBehind(barrier);
            coin.SetActive(true);

            static void Plate(Transform parent, string name, Vector3 center, Vector3 size, Material material, bool solid = true)
            {
                GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                part.name = name;
                part.transform.SetParent(parent, false);
                part.transform.localPosition = center;
                part.transform.localScale = size;
                part.GetComponent<Renderer>().sharedMaterial = material;
                if (!solid)
                    UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>());
            }
        }

        internal static BuriedExcavationObject[] BuildCacheLoot(Transform cache, Terrain terrain,
            Dictionary<string, SalvageDefinition> salvage, ExcavationSite patch)
        {
            var profile = AssetDatabase.LoadAssetAtPath<ExcavationProfile>(
                "Assets/Atlantis/Content/Data/Excavation/Profile_C_SimpleArcade.asset");
            var finds = new (string kind, string id, Vector2 offset, int work, ExcavationLoot loot)[]
            {
                ("ScrapMetal", "buried.cache.rusty_metal", new(-5f, 2f), 3, ExcavationLoot.Coin),
                ("GoldCoin", "buried.cache.old_coin", new(3f, 4f), 2, ExcavationLoot.Coin),
                ("AncientRing", "buried.cache.ancient_ring", new(-2f, -4f), 3, ExcavationLoot.Ring),
                ("SmallChest", "buried.cache.small_chest", new(5f, -3f), 6, ExcavationLoot.Chest),
                ("AncientCeramic", "buried.cache.ceramic", new(0f, 7f), 4, ExcavationLoot.Ceramic),
            };
            var items = new BuriedExcavationObject[finds.Length];
            for (int i = 0; i < finds.Length; i++)
            {
                var find = finds[i];
                Vector2 xz = CacheCenter + find.offset;
                GameObject item = Salvage(cache, terrain, salvage[find.kind], find.kind,
                    find.id.Replace("buried.", "salvage."), xz);
                item.SetActive(true);
                Physics.SyncTransforms();
                Collider body = item.GetComponent<Collider>();
                float depth = profile.LootDepth(find.loot);
                float surface = SalvageTestAreaBuilder.Ground(terrain, xz);
                item.transform.position += Vector3.up * (surface - depth - body.bounds.max.y);
                var buried = item.AddComponent<BuriedExcavationObject>();
                buried.Configure(patch, find.loot, depth);
                buried.ConfigureLegacyDig(find.id, find.work);
                items[i] = buried;
            }
            return items;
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

        private static void Loot(Transform parent, Terrain terrain, Dictionary<string, SalvageDefinition> salvage,
            string prefix, Transform hull, (string kind, Vector3 local)[] items)
        {
            var counts = new Dictionary<string, int>();
            foreach ((string kind, Vector3 local) in items)
            {
                counts[kind] = counts.TryGetValue(kind, out int count) ? count + 1 : 1;
                string id = $"salvage.{prefix}.{salvage[kind].id.Replace("salvage.def.", "")}.{counts[kind]:00}";
                Vector3 world = hull.TransformPoint(new Vector3(local.x, 0f, local.z));
                GameObject item = Salvage(parent, terrain, salvage[kind], kind, id, new Vector2(world.x, world.z));
                // y > 0: an exact height inside the hull (decks, shelves) instead of the seabed.
                if (local.y > 0f)
                    item.transform.position = hull.TransformPoint(local);
                item.SetActive(true);
            }
        }

        // Builds the salvage object inactive so it can also be hidden inside a dig until excavated.
        private static GameObject Salvage(Transform parent, Terrain terrain, SalvageDefinition definition, string kind, string id,
            Vector2 xz, float? yaw = null)
        {
            GameObject item = SalvageTestAreaBuilder.Visual(parent, terrain, kind, xz, yaw);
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

        internal static Vector3 Ground3(Terrain terrain, Vector2 xz) =>
            new(xz.x, SalvageTestAreaBuilder.Ground(terrain, xz), xz.y);
    }
}
