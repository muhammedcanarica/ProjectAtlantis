using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [Serializable]
    public struct LiftSocket
    {
        public string id;
        public Vector3 localPosition;
        public Vector3 localEulerAngles;
    }

    // Read-only salvage data. Runtime state lives in SalvageAuthority records.
    [CreateAssetMenu(menuName = "Atlantis/Salvage Definition")]
    public sealed class SalvageDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        [TextArea] public string description;
        [Min(0f)] public float weightKg;
        public SalvageWeightClass weightClass;
        [Min(0)] public int baseValue;
        [Min(0f)] public float requiredLiftKg;
        public SalvageTransport methods;
        public bool isStoryItem;
        public bool isMetal;
        public LiftSocket[] liftSockets;
        [Tooltip("Bag item granted when collected (Inventory method only).")]
        public string inventoryItemId;

        public string EquipmentHint =>
            (methods & SalvageTransport.Inventory) != 0 ? "El ile toplanır" :
            (methods & SalvageTransport.Balloon) != 0 ? "Kaldırma balonu" :
            (methods & SalvageTransport.CoopCarry) != 0 ? "İki dalgıç veya yardımcı ekipman" :
            "Elle taşıma";
    }
}
