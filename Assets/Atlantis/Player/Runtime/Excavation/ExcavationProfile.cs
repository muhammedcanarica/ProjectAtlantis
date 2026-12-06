using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public enum ExcavationLoot { None, Coin, Chest, Ceramic, Ring }

    [CreateAssetMenu(menuName = "Atlantis/Excavation Profile", fileName = "ExcavationProfile")]
    public sealed class ExcavationProfile : ScriptableObject
    {
        [Serializable]
        public struct ToolBalance
        {
            [Min(0.01f)] public float radius;
            [Tooltip("Litres per shovel stroke or per second of vacuum use.")]
            [Min(0.01f)] public float targetLitres;
            [Min(0.001f)] public float maxDepth;
            [Min(0.01f)] public float intervalSeconds;
        }

        [SerializeField] private string displayName;
        [SerializeField, Min(1)] private int densityKgPerM3;
        [SerializeField, Min(1)] private int capacityKg;
        [Tooltip("Slope limit for legacy brushes. Basit Arcade does not use a slope limit.")]
        [SerializeField, Min(0)] private int slopePercent;
        [Tooltip("Seconds to settle the sand render mesh after a Basit Arcade dig. Zero makes it immediate.")]
        [SerializeField, Min(0f)] private float sandTransitionSeconds;
        [SerializeField, Min(0f)] private float radiusGrowthPerMetre;
        [SerializeField] private ToolBalance shovel;
        [SerializeField] private ToolBalance vacuum;
        [SerializeField, Min(0f)] private float coinDepth;
        [SerializeField, Min(0f)] private float chestDepth;
        [SerializeField, Min(0f)] private float ceramicDepth;
        [SerializeField, Min(0f)] private float ringDepth;
        [SerializeField, Min(0)] private int hardBandDepthMm;

        public string DisplayName => displayName;
        public int DensityKgPerM3 => densityKgPerM3;
        public long CapacityGrams => capacityKg * 1000L;
        public int SlopePercent => slopePercent;
        public float SandTransitionSeconds => sandTransitionSeconds;
        public int HardBandDepthMm => hardBandDepthMm;

        public ToolBalance Balance(ExcavationToolMode mode) => mode == ExcavationToolMode.Press ? shovel : vacuum;

        public float LootDepth(ExcavationLoot item) => item switch
        {
            ExcavationLoot.Coin => coinDepth,
            ExcavationLoot.Chest => chestDepth,
            ExcavationLoot.Ceramic => ceramicDepth,
            ExcavationLoot.Ring => ringDepth,
            _ => 0f
        };

        public DigBrush Brush(ExcavationToolMode mode, float x, float z, CreatureGrowthLevel growth = null)
        {
            ToolBalance balance = Balance(mode);
            double litres = balance.targetLitres;
            float power = growth?.power ?? 1f;
            if (mode == ExcavationToolMode.Hold)
                litres *= balance.intervalSeconds * (growth?.speed ?? 1f);
            return new DigBrush(x, z, balance.radius * (growth?.width ?? 1f), balance.maxDepth * power,
                litres * densityKgPerM3 * power, radiusGrowthPerMetre);
        }
    }
}
