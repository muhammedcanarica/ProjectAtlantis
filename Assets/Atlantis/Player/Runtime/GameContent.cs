using System.Collections.Generic;
using UnityEngine;

namespace Atlantis.Player
{
    public enum EquipmentKind { Shovel, Vacuum, Jet, Drill, Detector, Scanner, Magnet, Cutter, Winch, Sonar, LiftBalloon }

    [System.Serializable]
    public sealed class JournalEntry
    {
        public string id;
        public string title;
        [TextArea] public string text;
    }

    public sealed class GameContent : ScriptableObject
    {
        public ItemDefinition[] items;
        public RecipeDefinition[] recipes;
        public JournalEntry[] journalEntries;
        public SalvageDefinition[] salvage;
        public EquipmentUpgradeDefinition[] upgrades;
        public CreatureGrowthDefinition[] creatureGrowth;
        public ShipGrowthDefinition ship;
        [SerializeField] private Texture2D[] equipmentIcons;

        public Texture2D EquipmentIcon(EquipmentKind kind) => equipmentIcons != null &&
            (int)kind >= 0 && (int)kind < equipmentIcons.Length ? equipmentIcons[(int)kind] : null;

        public static IReadOnlyDictionary<string, (string Goal, string Hint)> TutorialSteps { get; } =
            new Dictionary<string, (string, string)>
            {
                ["look"] = ("Etrafına bak", "Kampı incele."),
                ["swim"] = ("Kampta yüz", "Yatay yönde yüz."),
                ["ascend"] = ("Biraz yüksel", "Yukarı yüz."),
                ["descend"] = ("Biraz alçal", "Aşağı yüz."),
                ["refill"] = ("İkmal alanına gir", "İkmal oksijen ve sağlığı yeniler."),
                ["marker"] = ("Kampa kişisel işaret koy", "Haritayı aç ve konumunu işaretle."),
                ["scrap"] = ("3 hurda topla", "Hurdaya yaklaş ve etkileşime gir."),
                ["fiber"] = ("2 lif topla", "Lif düğümlerini ara."),
                ["saddle"] = ("Kampta eyer üret", "İkmalde tezgâhı aç ve eyer tarifini seç."),
                ["manta"] = ("Vatozla bağ kur", "Vatoza yaklaş ve parazitleri seç."),
                ["equip_saddle"] = ("Vatoza eyer tak", "Vatozla yeniden etkileşime gir."),
                ["mount"] = ("Vatoza bin", "Eyerli vatozla etkileşime gir."),
                ["dismount"] = ("Vatozdan in", "Açık suda etkileşim tuşuna bas."),
                ["return_first"] = ("İlk seferi kampta kapat", "Haritadaki kamp işaretine dön."),
                ["crystal_cave"] = ("Kristal Mağarası'na git", "Lagün tarafındaki kristal girişini ara."),
                ["crystal"] = ("2 kristal çıkar", "Başlangıç aleti kristal için yeterli."),
                ["more_scrap"] = ("2 hurda daha topla", "Sonar için toplam 5 hurda gerekir."),
                ["shark"] = ("Köpek balığıyla bağ kur", "Gösterge güvenli aralıktayken besle."),
                ["sonar"] = ("Kampta sonar üret", "Tezgâhta sonar tarifini seç."),
                ["equip_sonar"] = ("Köpek balığına sonar tak", "Sonarla birlikte köpek balığına yaklaş."),
                ["command"] = ("Köpek balığına komut ver", "Komut menüsünden bir görev seç."),
                ["scan"] = ("Tablet sinyalini tara", "Sinyal menzili köpek balığının konumundan ölçülür."),
                ["tablet_cave"] = ("Tablet Mağarası'na git", "Sinyalin yönünü, mesafesini ve derinliğini izle."),
                ["tablet"] = ("İlk tableti al", "Mağaradaki tabletle etkileşime gir."),
                ["journal"] = ("Bulgu günlüğünü aç", "Günlük haritanın sağ tarafında."),
                ["return_second"] = ("Kampa dön — sefer sonucu", "Kampın konumunu haritadan kontrol et.")
            };

        // Operation goals: short goal text and one action hint.
        public static IReadOnlyDictionary<string, (string Goal, string Hint)> OperationGoalTexts { get; } =
            new Dictionary<string, (string, string)>
            {
                ["swim"] = ("Yüzmeye başla", "Etrafındaki parlak ganimetlere yaklaş."),
                ["collect_small"] = ("Küçük bir ganimet topla", "Sikke veya hurdaya bak ve topla."),
                ["carry"] = ("Bir sandığı tut", "Ağır yük seni yavaşlatır."),
                ["dig"] = ("Kum kaz", "Yengeçle kumlu zeminde kaz."),
                ["deliver"] = ("Kumu gemiye teslim et", "Kum deposunu gemide boşalt."),
                ["upgrade_crab"] = ("Yengeci geliştir", "Gemideki canlı mağazasından bir yengeç seviyesi al."),
                ["buy_snail"] = ("Emici Salyangozu satın al", "Gemideki canlı mağazasını kullan."),
                ["dig_snail"] = ("Salyangozla kum kaz", "Salyangozu seç ve kumlu zeminde kaz."),
                ["sell"] = ("Ganimetini sat", "Teknedeki satış terminalini kullan."),
                ["upgrade"] = ("İlk yükseltmeni al", "Ekipman mağazası teknede."),
                ["heavy"] = ("80 kg üzeri bir yük kurtar", "Taşıma II veya bir ortak dalgıçla kaldır."),
                ["sonar"] = ("Sonarla bilinmeyen bir sinyal bul", "Açık suya çık ve tara."),
                ["wreck"] = ("Sinyali takip et, batığı keşfet", "Haritadaki ◆ işaretine git."),
                ["clue"] = ("Atlantis ile ilgili ilk ipucunu bul", "Batığın kabinine bak.")
            };

        public JournalEntry FindJournalEntry(string id)
        {
            if (journalEntries != null)
                foreach (JournalEntry entry in journalEntries)
                    if (entry != null && entry.id == id)
                        return entry;

            return null;
        }

        public SalvageDefinition FindSalvage(string id)
        {
            if (salvage != null)
                foreach (SalvageDefinition definition in salvage)
                    if (definition != null && definition.id == id)
                        return definition;
            return null;
        }

        // Bag items that are also salvage (coins, scrap) sell for the salvage base value.
        public SalvageDefinition FindSalvageForItem(string itemId)
        {
            if (salvage != null && !string.IsNullOrEmpty(itemId))
                foreach (SalvageDefinition definition in salvage)
                    if (definition != null && definition.inventoryItemId == itemId && !definition.isStoryItem)
                        return definition;
            return null;
        }

        // Value of the team's owned level for a stat, or the fallback when the content has no such upgrade.
        public float UpgradeValue(Atlantis.Core.OperationEconomy economy, UpgradeStat stat, float fallback)
        {
            EquipmentUpgradeDefinition upgrade = FindUpgrade(stat);
            UpgradeLevel level = upgrade != null && economy != null ? upgrade.At(economy.Level(upgrade.id)) : null;
            return level != null && float.IsFinite(level.value) ? level.value : fallback;
        }

        public EquipmentUpgradeDefinition FindUpgrade(UpgradeStat stat)
        {
            if (upgrades != null)
                foreach (EquipmentUpgradeDefinition upgrade in upgrades)
                    if (upgrade != null && upgrade.stat == stat)
                        return upgrade;
            return null;
        }

        public CreatureGrowthDefinition FindGrowth(ExcavationToolKind kind)
        {
            if (kind == ExcavationToolKind.Shovel && FindGrowth("creature.crab") is { } crab)
                return crab;
            if (creatureGrowth != null)
                foreach (CreatureGrowthDefinition growth in creatureGrowth)
                    if (growth != null && growth.role == Atlantis.Core.CreatureRole.Digger && growth.kind == kind && !growth.UsesContactRig)
                        return growth;
            return null;
        }

        public CreatureGrowthDefinition FindGrowth(string speciesId)
        {
            if (creatureGrowth != null)
                foreach (CreatureGrowthDefinition growth in creatureGrowth)
                    if (growth != null && growth.id == speciesId)
                        return growth;
            return null;
        }

        public Dictionary<string, int> UpgradeMaxLevels()
        {
            var levels = new Dictionary<string, int>();
            if (upgrades != null)
                foreach (EquipmentUpgradeDefinition upgrade in upgrades)
                    if (upgrade != null)
                        levels.Add(upgrade.id, upgrade.MaxLevel);
            if (creatureGrowth != null)
                foreach (CreatureGrowthDefinition growth in creatureGrowth)
                    if (growth is { role: Atlantis.Core.CreatureRole.Digger })
                        levels.Add(growth.id, growth.MaxLevel);
            if (ship != null && ship.MaxLevel > 0)
                levels.Add(ship.id, ship.MaxLevel);
            return levels;
        }

        public ItemDefinition FindItem(string id)
        {
            if (items != null)
                foreach (ItemDefinition item in items)
                    if (item != null && item.id == id)
                        return item;

            return null;
        }

        public string DisplayName(string id)
        {
            ItemDefinition item = FindItem(id);
            return item != null ? item.displayName : id;
        }
    }
}
