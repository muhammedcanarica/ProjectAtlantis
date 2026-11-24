using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public enum RecipeEffect { Equipment, BagCapacity, DepthTier }

    public sealed class RecipeDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        public ItemDefinition output;
        public ItemAmount[] costs;
        public string requiredPlanId;
        public RecipeEffect effect;
        public int bagCapacity;
        public float oxygenCapacity;
        public float safeDepth;
    }
}
