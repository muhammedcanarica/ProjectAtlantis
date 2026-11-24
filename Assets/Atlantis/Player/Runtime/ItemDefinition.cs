using UnityEngine;

namespace Atlantis.Player
{
    public enum ItemKind { Resource, Equipment, Upgrade, Plan }

    public sealed class ItemDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        public ItemKind kind;
        [Min(0f)] public float mountSpeed;
        [Min(0f)] public float sonarRadius;
        [Min(0f)] public float sonarCooldown;
        [Min(0f)] public float signalDuration;
    }
}
