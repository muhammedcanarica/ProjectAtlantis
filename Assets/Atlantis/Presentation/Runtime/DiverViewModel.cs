using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    // First-person gear: shows only the tool being used, low on the screen, with a little sway. Priority:
    // digging tool > sonar (just after a scan) > metal detector (near buried metal); a folded balloon shows on
    // the other hand while the diver carries one. Purely visual; it reads state from the gameplay components.
    public sealed class DiverViewModel : MonoBehaviour
    {
        [SerializeField] private GameObject sonar;
        [SerializeField] private GameObject detector;
        [SerializeField] private GameObject shovel;
        [SerializeField] private GameObject pump;
        [SerializeField] private GameObject balloon;
        [SerializeField] private Vector3 toolAnchor = new(0.26f, -0.3f, 0.62f);
        [SerializeField] private Vector3 balloonAnchor = new(-0.3f, -0.34f, 0.6f);

        private DiverInstruments instruments;
        private SalvageCarrier carrier;
        private PlayerInventory inventory;
        private PlayerInputReader reader;
        private float digUntil;
        private GameObject shown;

        public void Configure(GameObject sonarModel, GameObject detectorModel, GameObject shovelModel, GameObject pumpModel,
            GameObject balloonModel)
        {
            sonar = sonarModel;
            detector = detectorModel;
            shovel = shovelModel;
            pump = pumpModel;
            balloon = balloonModel;
        }

        private void Awake()
        {
            instruments = GetComponentInParent<DiverInstruments>();
            carrier = GetComponentInParent<SalvageCarrier>();
            inventory = GetComponentInParent<PlayerInventory>();
            reader = GetComponentInParent<PlayerInputReader>();
            foreach (GameObject model in new[] { sonar, detector, shovel, pump, balloon })
                if (model != null)
                    model.SetActive(false);
        }

        private void OnEnable() => BuriedSalvage.Dug += OnDug;

        private void OnDisable() => BuriedSalvage.Dug -= OnDug;

        private void OnDug(BuriedSalvage buried, PlayerInventory digger, bool done)
        {
            if (digger == inventory)
                digUntil = Time.time + 1.1f;
        }

        private void LateUpdate()
        {
            bool menu = reader != null && reader.HasMenu;
            GameObject tool = null;
            if (!menu && Time.time < digUntil)
                tool = UsesPump() ? pump : shovel;
            else if (!menu && instruments != null && Time.time - instruments.LastScanTime < 2f)
                tool = sonar;
            else if (!menu && instruments != null && instruments.DetectorTarget != null)
                tool = detector;

            if (tool != shown)
            {
                if (shown != null)
                    shown.SetActive(false);
                shown = tool;
                if (shown != null)
                    shown.SetActive(true);
            }

            float t = Time.time;
            if (shown != null)
            {
                Vector3 sway = new(Mathf.Sin(t * 1.3f) * 0.01f, Mathf.Sin(t * 2.1f) * 0.008f, 0f);
                // A short forward jab while digging; a gentle sweep for the detector.
                if (shown == shovel || shown == pump)
                    sway.z += Mathf.Max(0f, Mathf.Sin((digUntil - t) * 9f)) * 0.12f;
                if (shown == detector)
                    sway.x += Mathf.Sin(t * 2.4f) * 0.05f;
                shown.transform.localPosition = toolAnchor + sway;
            }

            if (balloon != null)
            {
                bool holding = !menu && carrier != null && carrier.BalloonCapacityKg > 0f;
                if (balloon.activeSelf != holding)
                    balloon.SetActive(holding);
                if (holding)
                    balloon.transform.localPosition = balloonAnchor + new Vector3(0f, Mathf.Sin(t * 1.7f) * 0.01f, 0f);
            }
        }

        private bool UsesPump() =>
            inventory != null && inventory.Content != null &&
            inventory.Content.UpgradeValue(SalvageWorld.Find()?.Economy, UpgradeStat.DigPower, 1f) > 1f;
    }
}
