using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [CreateAssetMenu(menuName = "Atlantis/Vitals Profile")]
    public sealed class VitalsProfile : ScriptableObject
    {
        public VitalsSettings settings = new VitalsSettings();
    }
}
