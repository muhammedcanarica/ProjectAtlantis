using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Atlantis.Core
{
    public enum ScanSize { Large, VeryLarge }
    public enum ScanDepth { Shallow, Medium, Deep }

    public static class EquipmentRules
    {
        public const float TowMaxLength = 8f;
        public const float TowSlack = 2.5f;

        public static bool CanScan(SalvageWeightClass weight, bool exposed) =>
            !exposed && weight >= SalvageWeightClass.Medium;

        public static ScanSize Size(SalvageWeightClass weight) =>
            weight >= SalvageWeightClass.Heavy ? ScanSize.VeryLarge : ScanSize.Large;

        public static ScanDepth Depth(float metres) =>
            metres < 0.2f ? ScanDepth.Shallow : metres < 0.6f ? ScanDepth.Medium : ScanDepth.Deep;

        public static bool CanMagnetCollect(SalvageWeightClass weight, SalvageTransport methods,
            bool metal, bool exposed, SalvageStatus status) =>
            metal && exposed && weight == SalvageWeightClass.Small && status == SalvageStatus.InWorld &&
            (methods & SalvageTransport.Inventory) != 0;

        public static bool BreakTow(float length, bool blocked) =>
            !float.IsFinite(length) || length > TowMaxLength || blocked;

        public static float AdvanceCut(float progress, float delta, float requiredSeconds) =>
            Math.Min(requiredSeconds, progress + Math.Max(0f, delta));

        public static bool ValidBarriers(CutBarrierSaveData[] barriers, IReadOnlyDictionary<string, float> durations)
        {
            if (barriers == null)
                return true;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (CutBarrierSaveData barrier in barriers)
                if (barrier == null || string.IsNullOrWhiteSpace(barrier.id) || !ids.Add(barrier.id) ||
                    !float.IsFinite(barrier.seconds) || barrier.seconds <= 0f ||
                    (durations != null && (!durations.TryGetValue(barrier.id, out float duration) ||
                        barrier.seconds > duration || barrier.opened != (barrier.seconds == duration))))
                    return false;
            return true;
        }
    }

    [Serializable, DataContract]
    public sealed class CutBarrierSaveData
    {
        [DataMember(IsRequired = true)]
        public string id;
        [DataMember(IsRequired = true)]
        public float seconds;
        [DataMember(IsRequired = true)]
        public bool opened;
    }
}
