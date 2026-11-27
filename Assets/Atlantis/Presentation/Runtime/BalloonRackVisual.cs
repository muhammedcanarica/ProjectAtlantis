using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    // Shows one folded balloon per size the team owns, so the rack itself tells the current balloon level.
    public sealed class BalloonRackVisual : MonoBehaviour
    {
        [SerializeField] private GameObject[] tiers;
        [SerializeField] private float[] capacities = { 150f, 500f, 1000f };

        private SalvageCarrier carrier;
        private float nextCheck;

        public void Configure(GameObject[] tierVisuals) => tiers = tierVisuals;

        private void Update()
        {
            if (Time.time < nextCheck || tiers == null)
                return;
            nextCheck = Time.time + 0.5f;
            if (carrier == null)
                carrier = FindFirstObjectByType<SalvageCarrier>();
            float owned = carrier != null ? carrier.OwnedBalloonKg : capacities[0];
            for (int i = 0; i < tiers.Length && i < capacities.Length; i++)
                if (tiers[i] != null && tiers[i].activeSelf != (capacities[i] <= owned))
                    tiers[i].SetActive(capacities[i] <= owned);
        }
    }
}
