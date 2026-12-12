using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [CreateAssetMenu(menuName = "Atlantis/Sediment/Boat")]
    public sealed class BoatSedimentDefinition : ScriptableObject
    {
        public SedimentRegionDefinition defaultRegion;
        public SedimentRegionDefinition[] otherRegions;
        public EquipmentUpgradeDefinition equipment;
        [Min(1)] public int playerLitres;
        [Min(1)] public int storeLitres;
        [Min(1)] public int pricePerLitre;
        [Min(1f)] public float minDigAreaSize = DigArea.DefaultMinSize;
        [Min(1f)] public float maxDigAreaSize = DigArea.DefaultMaxSize;
        [Min(1f)] public float defaultDigAreaSize = DigArea.DefaultSize;
        [Min(0.5f)] public float digAreaCellSpacing = DigArea.DefaultSpacing;
        [Min(0.1f)] public float sieveSeconds;
        [Min(0.1f)] public float sluiceSeconds;
    }
}
