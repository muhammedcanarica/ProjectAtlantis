using UnityEngine;

namespace Atlantis.Player
{
    public enum ExcavationToolMode { Press, Hold }
    public enum ExcavationToolViewModel { Shovel, Pump }

    [CreateAssetMenu(menuName = "Atlantis/Excavation Tool", fileName = "ExcavationTool")]
    public sealed class ExcavationToolDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        public ExcavationToolMode mode;
        [Min(0.01f)] public float radius;
        [Min(0.001f)] public float depth;
        [Min(0.01f)] public float intervalSeconds;
        [Min(0.01f)] public float reach;
        [Min(0)] public int price;
        public ExcavationToolViewModel viewModel;
    }
}
