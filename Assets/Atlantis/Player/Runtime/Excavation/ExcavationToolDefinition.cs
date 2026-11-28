using Atlantis.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace Atlantis.Player
{
    public enum ExcavationToolMode { Press, Hold }
    public enum ExcavationToolKind { Shovel, Vacuum, Jet, Drill }

    [CreateAssetMenu(menuName = "Atlantis/Excavation Tool", fileName = "ExcavationTool")]
    public sealed class ExcavationToolDefinition : ScriptableObject
    {
        public string id;
        public string displayName;
        public ExcavationToolMode mode;
        [Min(0.01f)] public float radius;
        [Tooltip("Maximum centre drop per stroke or tick, in metres.")]
        [Min(0.001f)] public float maxDepth;
        [Tooltip("Collecting tools without a profile: grams per stroke or per second.")]
        [Min(0)] public int targetGrams;
        [Tooltip("Full stroke duration (press) or tick interval (hold), in seconds.")]
        [Min(0.01f)] public float intervalSeconds;
        [Min(0.01f)] public float reach;
        [Min(0)] public int price;
        [FormerlySerializedAs("viewModel")] public ExcavationToolKind kind;
        [Min(0f)] public float targetLitresPerSecond;
        [Range(0.1f, 1f)] public float footprintAspect = 1f;
        [Min(0f)] public float forwardOffset;
        [Min(0)] public int surfaceLimitMm;

        public bool CollectsSediment => kind is ExcavationToolKind.Shovel or ExcavationToolKind.Vacuum;

        public DigBrush Brush(float x, float z, int density = ExcavationState.LegacyDensityKgPerM3,
            float axisX = 0f, float axisZ = 1f)
        {
            if (kind == ExcavationToolKind.Jet)
                return new DigBrush(x + axisX * forwardOffset, z + axisZ * forwardOffset, radius, maxDepth,
                    disperses: true, axisX: axisX, axisZ: axisZ, aspect: footprintAspect, surfaceLimitMm: surfaceLimitMm);

            double grams = kind == ExcavationToolKind.Drill ? targetLitresPerSecond * density : targetGrams;
            return new DigBrush(x, z, radius, maxDepth, mode == ExcavationToolMode.Hold ? grams * intervalSeconds : grams,
                disperses: !CollectsSediment, cutsHardLayer: kind == ExcavationToolKind.Drill);
        }
    }
}
