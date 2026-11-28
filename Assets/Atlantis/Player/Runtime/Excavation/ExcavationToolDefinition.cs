using Atlantis.Core;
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
        [Tooltip("Maximum centre drop per stroke or tick, in metres.")]
        [Min(0.001f)] public float maxDepth;
        [Tooltip("Target grams per stroke (press) or per second (hold).")]
        [Min(1)] public int targetGrams;
        [Tooltip("Full stroke duration (press) or tick interval (hold), in seconds.")]
        [Min(0.01f)] public float intervalSeconds;
        [Min(0.01f)] public float reach;
        [Min(0)] public int price;
        public ExcavationToolViewModel viewModel;

        public DigBrush Brush(float x, float z) => new(x, z, radius, maxDepth,
            mode == ExcavationToolMode.Hold ? targetGrams * (double)intervalSeconds : targetGrams);
    }
}
