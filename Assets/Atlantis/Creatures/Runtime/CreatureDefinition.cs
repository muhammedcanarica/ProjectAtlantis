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
    }
}
