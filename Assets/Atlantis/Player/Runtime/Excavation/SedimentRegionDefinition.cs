using System;
using System.Linq;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [CreateAssetMenu(menuName = "Atlantis/Sediment/Region")]
    public sealed class SedimentRegionDefinition : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public SedimentMineralDefinition mineral;
            [Min(0)] public int unitsPerKiloLitre;
        }

        public string regionId;
        public ExcavationProfile profile;
        [Range(0, 1000)] public int wastePermille;
        public Entry[] yields;

        public SedimentDistribution Build() => new(profile.DensityKgPerM3, wastePermille,
            yields.Select(entry => new SedimentYield(entry.mineral.id, entry.unitsPerKiloLitre)).ToArray());
    }
}
