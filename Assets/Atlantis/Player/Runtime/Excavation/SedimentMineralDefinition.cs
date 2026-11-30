using UnityEngine;

namespace Atlantis.Player
{
    public enum MineralRarity { Common, Uncommon, Rare, VeryRare }
    public enum MineralShape { Nugget, Gem, Coin }

    [CreateAssetMenu(menuName = "Atlantis/Sediment/Mineral")]
    public sealed class SedimentMineralDefinition : ItemDefinition
    {
        [Min(1)] public int price;
        public MineralRarity rarity;
        public MineralShape shape;
        public Color colour = Color.white;
    }
}
