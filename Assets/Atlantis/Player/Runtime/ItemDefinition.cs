using UnityEngine;

namespace Atlantis.Player
{
    public enum ItemKind { Resource, Equipment, Upgrade, Plan }

    public sealed class ItemDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        public ItemKind kind;
    }
}
