using UnityEngine;

namespace Atlantis.Creatures
{
    public sealed class CreatureDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        [Min(0f)] public float wanderSpeed = 1.5f;
        [Min(0f)] public float turnSpeedDegrees = 90f;
        [Min(0f)] public float arriveDistance = 1.5f;
        [Min(1)] public int bondSteps = 3;
        [Min(0f)] public float bondTimeout = 60f;
        [Min(0f)] public float retryCooldown = 10f;
        public string requiredMountItemId;
        [Min(0f)] public float swimSpeed;
        [Min(0f)] public float followDistance;
        [Min(0.01f)] public float feedingPeriod = 2f;
        [Range(0f, 1f)] public float feedingWindowStart = 0.4f;
        [Range(0f, 1f)] public float feedingWindowEnd = 0.6f;
        public string requiredEquipmentId;
    }
}
