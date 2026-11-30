using System.Collections.Generic;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public enum SonarScanResult { Success, Cooldown, Unavailable }

    // The diver's hand sonar (wide area, finds points of interest) and metal detector (short range, finds buried
    // salvage). Ranges come from the team's shop upgrades. Both use plain distance queries, no radar simulation.
    [DefaultExecutionOrder(160)]
    public sealed class DiverInstruments : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float sonarCooldown = 3f;
        [SerializeField, Min(1f)] private float contactSeconds = 12f;
        [SerializeField] private Material pulseMaterial;

        private readonly List<PointOfInterest> contacts = new();
        private PlayerInventory inventory;
        private PlayerInputReader reader;
        private Transform view;
        private AudioSource speaker;
        private AudioSource detectorSpeaker;
        private DiverEquipment equipment;
        private AudioClip ping, beep;
        private float nextScan = float.NegativeInfinity;
        private float nextBeep;

        public IReadOnlyList<PointOfInterest> Contacts => contacts;
        // Visual hook: a sonar scan just went out (contacts are already updated).
        public event System.Action Scanned;
        public float ContactsUntil { get; private set; } = float.NegativeInfinity;
        public float LastScanTime { get; private set; } = float.NegativeInfinity;
        public float CooldownRemaining => Mathf.Max(0f, nextScan - Time.time);
        public float SonarRange => Upgrade(UpgradeStat.SonarRange, 40f);
        public float DetectorRange => Upgrade(UpgradeStat.DetectorRange, 8f);
        public float PinpointDistance => Mathf.Max(2.5f, DetectorRange * 0.2f);
        public IMetalDetectorTarget DetectorTarget { get; private set; }
        public float DetectorStrength { get; private set; }

        // Set by a bonded companion whose own sonar takes the shared sonar key while it is close.
        public System.Func<bool> CompanionSonar { get; set; }
        public bool CompanionHasSonarKey => CompanionSonar?.Invoke() == true;

        public void Configure(Material pulse) => pulseMaterial = pulse;

        // Contacts give live direction only while inside the sonar's range; beyond it only the map pin remains.
        public bool InRange(PointOfInterest point) => Distance(point) <= SonarRange;

        private void Awake()
        {
            inventory = GetComponent<PlayerInventory>();
            reader = GetComponent<PlayerInputReader>();
            equipment = GetComponent<DiverEquipment>();
            Camera camera = GetComponentInChildren<Camera>();
            view = camera != null ? camera.transform : transform;
            speaker = gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.spatialBlend = 0f;
            detectorSpeaker = gameObject.AddComponent<AudioSource>();
            detectorSpeaker.playOnAwake = false;
            detectorSpeaker.spatialBlend = 0f;
            ping = Tone("Sonar Ping", 0.45f, 880f, 440f);
            beep = Tone("Detector Beep", 0.05f, 1400f, 1400f);
        }

        private void OnEnable()
        {
            if (reader != null)
                reader.SonarPressed += ScanFromInput;
        }

        private void OnDisable()
        {
            if (reader != null)
                reader.SonarPressed -= ScanFromInput;
            if (detectorSpeaker != null)
                detectorSpeaker.Stop();
        }

        private void ScanFromInput()
        {
            if (!CompanionHasSonarKey)
                Scan();
        }

        public SonarScanResult Scan()
        {
            SalvageWorld world = SalvageWorld.Find();
            if (!isActiveAndEnabled || world == null || (reader != null && reader.HasMenu))
                return SonarScanResult.Unavailable;
            if (Time.time < nextScan)
            {
                inventory?.Report($"Sonar şarj oluyor ({CooldownRemaining:0.0} sn)");
                return SonarScanResult.Cooldown;
            }

            nextScan = Time.time + sonarCooldown;
            LastScanTime = Time.time;
            ContactsUntil = Time.time + contactSeconds;
            contacts.Clear();
            float range = SonarRange;
            bool located = false;
            foreach (PointOfInterest point in world.PointsOfInterest)
            {
                if (point == null || !CanDetect(world, point, range))
                    continue;
                contacts.Add(point);
                located |= world.Expedition.TryLocate(point.Id) == ExpeditionResult.Success;
            }
            contacts.Sort((a, b) => Distance(a).CompareTo(Distance(b)));

            Pulse(range);
            Scanned?.Invoke();
            float strongest = contacts.Count > 0 ? Strength(contacts[0]) : 0f;
            speaker.pitch = 0.8f + strongest * 0.6f;
            speaker.PlayOneShot(ping, 0.35f + strongest * 0.65f);
            inventory?.Report(contacts.Count > 0
                ? $"Sonar ({range:0} m): {contacts.Count} sinyal{(located ? " — haritaya işlendi" : "")}"
                : $"Sonar ({range:0} m): sinyal yok", changed: located);
            if (located)
            {
                world.Goals.Mark("sonar");
                inventory?.RequestSave();
            }
            return SonarScanResult.Success;
        }

        public bool CanDetect(SalvageWorld world, PointOfInterest point, float range)
        {
            PointOfInterestDefinition definition = point.Definition;
            if (!world.Expedition.IsUnlocked(point.Id) || world.Expedition.Status(point.Id) == PoiStatus.Completed ||
                Distance(point) > range)
                return false;
            return definition.requiredUpgrade == null ||
                world.Economy.Level(definition.requiredUpgrade.id) >= definition.requiredUpgradeLevel;
        }

        public float Distance(PointOfInterest point) => Vector3.Distance(transform.position, point.transform.position);

        // 0 at the edge of the sonar's range, 1 on top of the target.
        public float Strength(PointOfInterest point) => Mathf.Clamp01(1f - Distance(point) / Mathf.Max(1f, SonarRange));

        // Rough bearing relative to where the diver looks, plus the height difference.
        public string Bearing(Vector3 target)
        {
            Vector3 flat = target - view.position;
            flat.y = 0f;
            Vector3 forward = view.forward;
            forward.y = 0f;
            float angle = Vector3.SignedAngle(forward.sqrMagnitude > 0.001f ? forward : Vector3.forward, flat, Vector3.up);
            string[] arrows = { "↑", "↗", "→", "↘", "↓", "↙", "←", "↖" };
            string arrow = arrows[Mathf.RoundToInt(Mathf.Repeat(angle, 360f) / 45f) % 8];
            float height = target.y - view.position.y;
            string vertical = Mathf.Abs(height) < 3f ? "" : height > 0f ? $" · {height:0} m yukarıda" : $" · {-height:0} m aşağıda";
            return $"{arrow} {Vector3.Distance(view.position, target):0} m{vertical}";
        }

        private void Update()
        {
            SalvageWorld world = SalvageWorld.Find();
            if (Time.time > ContactsUntil)
                contacts.Clear();
            UpdateDetector(world);
        }

        private void UpdateDetector(SalvageWorld world)
        {
            DetectorTarget = null;
            DetectorStrength = 0f;
            if (world == null || reader?.HasMenu == true)
                return;

            float range = DetectorRange;
            float best = range;
            IReadOnlyList<IMetalDetectorTarget> targets = world.DetectorTargets;
            for (int i = 0; i < targets.Count; i++)
            {
                IMetalDetectorTarget buried = targets[i];
                if (!buried.CanDetect || !(buried switch
                    {
                        BuriedSalvage mound => mound.ContainsMetal,
                        BuriedExcavationObject item => item.Definition != null && item.Definition.isMetal,
                        _ => false
                    }))
                    continue;
                float distance = Vector3.Distance(transform.position, buried.DetectorPosition);
                if (distance > best)
                    continue;
                best = distance;
                DetectorTarget = buried;
            }
            if (DetectorTarget == null)
                return;

            DetectorStrength = Mathf.Clamp01(1f - best / range);
            if (best <= PinpointDistance)
                DetectorTarget.Pinpoint();
            // Beeps speed up as the diver closes in.
            if (Time.time >= nextBeep && (equipment == null ||
                equipment.Selected is DiverTool.Excavation or DiverTool.Detector))
            {
                nextBeep = Time.time + Mathf.Lerp(1.1f, 0.12f, DetectorStrength);
                detectorSpeaker.pitch = 0.75f + DetectorStrength * 0.85f;
                detectorSpeaker.PlayOneShot(beep, 0.25f + DetectorStrength * 0.5f);
            }
        }

        private float Upgrade(UpgradeStat stat, float fallback) =>
            inventory != null && inventory.Content != null
                ? inventory.Content.UpgradeValue(SalvageWorld.Find()?.Economy, stat, fallback)
                : fallback;

        private void Pulse(float range)
        {
            if (pulseMaterial == null)
                return;
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Diver Sonar Pulse";
            Destroy(sphere.GetComponent<Collider>());
            sphere.GetComponent<Renderer>().sharedMaterial = pulseMaterial;
            sphere.transform.position = transform.position;
            sphere.AddComponent<SonarPulseVisual>().Play(Mathf.Min(range, 60f));
        }

        private static AudioClip Tone(string name, float seconds, float startHz, float endHz)
        {
            const int rate = 22050;
            int samples = Mathf.Max(1, Mathf.RoundToInt(seconds * rate));
            var data = new float[samples];
            double phase = 0;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                phase += 2 * Mathf.PI * Mathf.Lerp(startHz, endHz, t) / rate;
                data[i] = Mathf.Sin((float)phase) * (1f - t) * 0.6f;
            }
            AudioClip clip = AudioClip.Create(name, samples, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }

    // Expanding sonar shell that fades out; purely cosmetic.
    public sealed class SonarPulseVisual : MonoBehaviour
    {
        private float radius;
        private float elapsed;

        public void Play(float maxRadius) => radius = maxRadius;

        private void Update()
        {
            elapsed += Time.deltaTime;
            float phase = elapsed / 1.2f;
            transform.localScale = Vector3.one * Mathf.Max(0.01f, radius * 2f * phase);
            if (phase >= 1f)
                Destroy(gameObject);
        }
    }
}
