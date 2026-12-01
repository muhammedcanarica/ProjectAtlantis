using System;
using UnityEngine;

namespace Atlantis.Player
{
    public enum UpgradeStat
    {
        CarryCapacity, BalloonCapacity, SwimSpeed, OxygenCapacity, BagCapacity, SonarRange,
        DetectorRange, DigPower, SedimentProcessing, Vacuum, SedimentCarry, SafeDepth, EquipmentItem
    }

    [Serializable]
    public sealed class UpgradeLevel
    {
        public string name;
        [Min(0)] public int price;
        [Tooltip("kg for carry/balloon, multiplier for swim speed, seconds for oxygen, slots for the bag.")]
        public float value;
    }

    // One shop track. levels[0] is the starting gear (level 1); each later level needs the one before it.
    [CreateAssetMenu(menuName = "Atlantis/Equipment Upgrade")]
    public sealed class EquipmentUpgradeDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        [TextArea] public string description;
        public UpgradeStat stat;
        public UpgradeLevel[] levels;
        public ItemDefinition grantsItem;
        [Tooltip("Optional extra requirement: another track must reach requiredLevel first.")]
        public string requiredUpgradeId;
        [Min(0)] public int requiredLevel;

        public int MaxLevel => levels?.Length ?? 0;

        public UpgradeLevel At(int level) => levels != null && level >= 1 && level <= levels.Length ? levels[level - 1] : null;

        public string Format(float value) => stat switch
        {
            UpgradeStat.CarryCapacity or UpgradeStat.BalloonCapacity => $"{value:0} kg",
            UpgradeStat.SwimSpeed => $"hız x{value:0.##}",
            UpgradeStat.OxygenCapacity => $"{value:0} sn oksijen",
            UpgradeStat.SonarRange => $"{value:0} m tarama",
            UpgradeStat.DetectorRange => $"{value:0} m algılama",
            UpgradeStat.DigPower => $"kazı gücü {value:0}",
            UpgradeStat.SedimentProcessing => $"{value:0} L / parti",
            UpgradeStat.SedimentCarry => $"{value:0} L",
            UpgradeStat.SafeDepth => $"{value:0} m güvenli derinlik",
            UpgradeStat.Vacuum or UpgradeStat.EquipmentItem => value > 0f ? "Kullanıma hazır" : "Kilitli",
            _ => $"{value:0} yuva"
        };
    }
}
