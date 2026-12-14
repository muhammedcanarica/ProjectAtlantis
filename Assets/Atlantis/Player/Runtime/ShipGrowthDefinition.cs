using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [Serializable]
    public sealed class ShipGrowthLevel
    {
        public string name;
        [Min(0)] public int price;
        [Min(1)] public int fleetCapacity = 3;
        public GameObject prefab;
        public Texture2D icon;
    }

    // ATL-C04: the ship level sets how many creatures the fleet may hold. The level is an economy level, saved with it.
    [CreateAssetMenu(menuName = "Atlantis/Ship Growth", fileName = "ShipGrowth")]
    public sealed class ShipGrowthDefinition : ScriptableObject
    {
        public const string DefaultId = "ship.expedition";
        public string id = DefaultId;
        public ShipGrowthLevel[] levels;

        public int MaxLevel => levels?.Length ?? 0;
        public ShipGrowthLevel At(int level) => level >= 1 && level <= MaxLevel ? levels[level - 1] : null;
        public int Level(OperationEconomy economy) => Mathf.Clamp(economy?.Level(id) ?? 1, 1, Mathf.Max(1, MaxLevel));
        public int Capacity(OperationEconomy economy) => At(Level(economy))?.fleetCapacity ?? int.MaxValue;

        public EconomyResult TryUpgrade(OperationEconomy economy)
        {
            if (economy == null)
                return EconomyResult.UnknownItem;
            int next = Level(economy) + 1;
            ShipGrowthLevel level = At(next);
            return level == null ? EconomyResult.MaxLevel : economy.TryPurchase(id, next, MaxLevel, level.price);
        }
    }
}
