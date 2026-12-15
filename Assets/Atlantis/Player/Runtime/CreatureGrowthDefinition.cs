using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [Serializable]
    public sealed class CreatureGrowthLevel
    {
        public const int MaxDigPoints = 8;

        public string name;
        [Min(0)] public int price;
        [Min(0.01f)] public float power = 1f;
        [Min(0.01f)] public float width = 1f;
        [Min(0.01f)] public float speed = 1f;
        [Min(0.01f)] public float size = 1f;
        public GameObject prefab;
        public Texture2D icon;
        public bool commandable;
        public bool rideable;
        public bool multiPickup;
        public bool autoHaul;
        [Min(0f)] public float swimSpeed;
        [Min(0f)] public float walkSpeed;
        [Min(0f)] public float walkStride;
        [Min(0f)] public float runStride;
        [Min(0f)] public float turnDegreesPerCycle;
        [Min(0f)] public float digInterval;
        [Min(0)] public int companionCapacityLitres;
        [Range(1, MaxDigPoints)] public int digPoints = 1;
        [Min(0f)] public float digReach;

        public int DigPoints => Mathf.Clamp(digPoints, 1, MaxDigPoints);
        internal float TurnDegrees => turnDegreesPerCycle > 0f ? turnDegreesPerCycle : 100f;

        internal CreatureGrowthLevel WithPowerScale(float scale)
        {
            var copy = (CreatureGrowthLevel)MemberwiseClone();
            copy.power *= scale;
            return copy;
        }

        // Project Atlantis uses profile C (1,000 grams per litre) for companion storage.
        public long CompanionCapacityGrams => companionCapacityLitres * 1000L;
    }

    [CreateAssetMenu(menuName = "Atlantis/Creature Growth", fileName = "Growth")]
    public sealed class CreatureGrowthDefinition : ScriptableObject
    {
        public const string OctopusId = "creature.octopus";
        public const string LobsterId = "creature.lobster";
        public const int OwnershipLevel = 2;
        public const int LastHandLevel = 3;
        public const int CommandLevel = CompanionOrders.MinimumLevel;
        public const int RideLevel = 5;
        public string id;
        public string displayName;
        public string shortName;
        public CreatureRole role = CreatureRole.Digger;
        [Min(0)] public int fleetPrice;
        [Range(0f, 1f)] public float haulFillThreshold = 0.5f;
        [Min(0f)] public float haulWaitSeconds = 20f;
        public bool waitForCurrentHaulRoundOnly;
        public string workVerb = "kaz";
        [Min(0.01f)] public float rideTurnSpeed = 95f;
        [Min(0.01f)] public float rideBodyRadius = 1.25f;
        [Min(0f)] public float rideExitClearance;
        public bool deployOnLeft = true;
        public Color workMarkerColor = new(1f, 0.47f, 0.14f);
        public ExcavationToolKind kind;
        public EquipmentUpgradeDefinition ownership;
        public CreatureGrowthLevel[] levels;

#if ATLANTIS_DEV
        public int MaxLevel => levels?.Length ?? 0;
#else
        public int MaxLevel => Math.Min(levels?.Length ?? 0, RideLevel);
#endif
        public CreatureGrowthLevel At(int level) => level >= 1 && level <= MaxLevel ? levels[level - 1] : null;
        public bool UsesContactRig => id is OctopusId or LobsterId;
        public string SelectionId => UsesContactRig ? id : kind.ToString();

        public bool IsOwned(OperationEconomy economy) => ownership == null || economy?.Level(ownership.id) >= OwnershipLevel;
        public int FleetStartLevel => role == CreatureRole.Hauler ? 1 : CommandLevel;
        public bool HasFleetOffer => fleetPrice > 0 && (role == CreatureRole.Hauler
            ? At(1)?.swimSpeed > 0f : At(CommandLevel)?.commandable == true);

        public EconomyResult TryPurchase(OperationEconomy economy, int targetLevel)
        {
            if (role == CreatureRole.Hauler)
                return EconomyResult.UnknownItem;
            CreatureGrowthLevel level = At(targetLevel);
            if (targetLevel >= 1 && targetLevel <= MaxLevel && level == null)
                return EconomyResult.UnknownItem;
            return economy.TryPurchase(id, targetLevel, MaxLevel, level?.price ?? 0,
                ownership != null ? ownership.id : null, OwnershipLevel);
        }
    }
}
