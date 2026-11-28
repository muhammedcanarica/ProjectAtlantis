using UnityEngine;

namespace Atlantis.Player
{
    [RequireComponent(typeof(Collider))]
    public sealed class ExcavationRock : MonoBehaviour
    {
        [SerializeField] private string id;
        [SerializeField, Min(1)] private int hitPoints = 12;

        public string Id => id;
        public int HitPoints => hitPoints;

        public void Configure(string stableId, int drillTicks)
        {
            id = stableId;
            hitPoints = drillTicks;
        }
    }
}
