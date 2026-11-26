using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    // A discoverable place: loot field, shipwreck, buried treasure or ancient ruin. The scene's PointOfInterest
    // gives it a world position and holds its salvage, buried digs and clue pickup as children.
    [CreateAssetMenu(menuName = "Atlantis/Point Of Interest")]
    public sealed class PointOfInterestDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        public PoiKind kind;
        [TextArea] public string description;
        [Tooltip("Clue that must be found before the point can be located or discovered. Empty = open from the start.")]
        public ClueDefinition requiredClue;
        [Tooltip("Shown on the map from the start (no sonar contact needed).")]
        public bool startsLocated;
        [Tooltip("Optional equipment needed for the sonar to pick this point up.")]
        public EquipmentUpgradeDefinition requiredUpgrade;
        [Min(1)] public int requiredUpgradeLevel = 1;

        public string KindLabel => kind switch
        {
            PoiKind.Shipwreck => "Batık",
            PoiKind.BuriedTreasure => "Gömülü hazine",
            PoiKind.AncientRuin => "Antik kalıntı",
            _ => "Ganimet alanı"
        };
    }
}
