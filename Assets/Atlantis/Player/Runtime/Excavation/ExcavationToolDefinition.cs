using System;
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
        [Serializable]
        private struct ArcadeMask
        {
            [Min(0.01f)] public float radius;
            [Tooltip("Width of the smooth edge band in metres. The vacuum band starts outside its core.")]
            [Min(0f)] public float falloffWidth;
            [Min(0f)] public float depth;
            [Min(0.01f)] public float intervalSeconds;
            [Min(0f)] public float reach;
            [Min(0)] public int surfaceLimitMm;
            [Range(0.1f, 1f)] public float aspect;
            [Min(1)] public int ticksPerStage;
        }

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
        [SerializeField] private ArcadeMask arcade;

        public bool CollectsSediment => kind is ExcavationToolKind.Shovel or ExcavationToolKind.Vacuum;
        public float ArcadeRadius => arcade.radius;
        public float ArcadeIntervalSeconds => arcade.intervalSeconds;
        public int ArcadeTicksPerStage => arcade.ticksPerStage;
        public float Reach(bool arcadeMasks) => arcadeMasks && arcade.reach > 0f ? arcade.reach : reach;

        public DigBrush ArcadeBrush(float x, float z, float axisX = 0f, float axisZ = 1f, int? depthLimitMm = null)
        {
            if (kind == ExcavationToolKind.Drill)
            {
                const float size = ExcavationState.HardTileSize;
                x = (Mathf.Floor(x / size) + 0.5f) * size;
                z = (Mathf.Floor(z / size) + 0.5f) * size;
                return new DigBrush(x, z, size * 0.5f, 0f, disperses: true, cutsHardLayer: true, mask: DigMask.HardTile);
            }

            DigMask mask = kind switch
            {
                ExcavationToolKind.Shovel => DigMask.Scoop,
                ExcavationToolKind.Vacuum => DigMask.Disc,
                _ => DigMask.Strip
            };
            return new DigBrush(x, z, arcade.radius, arcade.depth, disperses: !CollectsSediment,
                axisX: axisX, axisZ: axisZ, aspect: arcade.aspect, surfaceLimitMm: depthLimitMm ?? arcade.surfaceLimitMm, mask: mask,
                falloffWidth: arcade.falloffWidth);
        }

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
