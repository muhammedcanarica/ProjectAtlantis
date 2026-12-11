using System.Collections.Generic;
using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    // Visual and audio feedback for salvage events. Gameplay only raises events; everything here is cosmetic and
    // uses three pooled particle systems, so a busy dig or delivery never allocates new objects.
    [RequireComponent(typeof(PlayerInventory))]
    public sealed class SalvageEffects : MonoBehaviour
    {
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private Material sandMaterial;
        [SerializeField] private Material glowMaterial;
        [Tooltip("Beacon renderers on the delivery cradle; they flash when a load arrives.")]
        [SerializeField] private Renderer[] deliveryBeacons;

        private readonly Dictionary<Transform, Vector3> moundScales = new();
        private PlayerInventory inventory;
        private DiverInstruments instruments;
        private SalvageWorld world;
        private AudioSource speaker;
        private ParticleSystem sand, glow, suction;
        private MaterialPropertyBlock block;
        private float beaconsUntil;
        private float lastBeaconPulse = float.NaN;
        private long lastBalance;

        public void Configure(Material sandFx, Material glowFx, Renderer[] beacons)
        {
            sandMaterial = sandFx;
            glowMaterial = glowFx;
            deliveryBeacons = beacons;
        }

        private void Awake()
        {
            inventory = GetComponent<PlayerInventory>();
            instruments = GetComponent<DiverInstruments>();
            var audio = new GameObject("Salvage Audio");
            audio.transform.SetParent(transform, false);
            speaker = audio.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.outputAudioMixerGroup = MusicManager.GroupFor(AudioChannel.SFX);
            speaker.spatialBlend = 0f;
            block = new MaterialPropertyBlock();
            sand = Pool("Fx Sand", sandMaterial, new Color(0.72f, 0.65f, 0.5f, 0.8f), 0.6f, 1.4f, -0.15f, 0.08f, 0.22f);
            glow = Pool("Fx Glow", glowMaterial, new Color(1f, 0.85f, 0.4f, 0.9f), 0.8f, 1.6f, -0.1f, 0.06f, 0.18f);
            suction = Pool("Fx Pump Sediment", sandMaterial, new Color(0.84f, 0.73f, 0.56f, 0.9f),
                0.2f, 0.34f, 0f, 0.065f, 0.14f);
            if (suction != null)
            {
                ParticleSystem.LimitVelocityOverLifetimeModule drag = suction.limitVelocityOverLifetime;
                drag.enabled = false;
                ParticleSystem.SizeOverLifetimeModule shrink = suction.sizeOverLifetime;
                shrink.enabled = true;
                shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            }
        }

        private void Start()
        {
            // DiverInstruments owns the root speaker and its existing ping/beep cadence.
            if (instruments != null && TryGetComponent(out AudioSource instrumentSpeaker))
                instrumentSpeaker.volume = 0.38f;
            RefreshMounds();
        }

        private void OnEnable()
        {
            BuriedSalvage.Dug += OnDug;
            SalvageObject.Landed += OnLanded;
            LiftBalloonVisual.SoundRequested += OnBalloonSound;
            world = SalvageWorld.Find(gameObject.scene);
            if (world != null)
            {
                world.Delivered += OnDelivered;
                world.Economy.Changed += OnEconomyChanged;
                world.Expedition.Changed += RefreshMounds;
                lastBalance = world.Economy.Balance;
            }
            if (instruments != null)
                instruments.Scanned += OnScanned;
        }

        private void OnDisable()
        {
            BuriedSalvage.Dug -= OnDug;
            SalvageObject.Landed -= OnLanded;
            LiftBalloonVisual.SoundRequested -= OnBalloonSound;
            if (world != null)
            {
                world.Delivered -= OnDelivered;
                world.Economy.Changed -= OnEconomyChanged;
                world.Expedition.Changed -= RefreshMounds;
            }
            if (instruments != null)
                instruments.Scanned -= OnScanned;
            if (speaker != null)
                speaker.Stop();
        }

        private void OnDug(BuriedSalvage buried, PlayerInventory digger, bool done)
        {
            Vector3 at = buried.transform.position + Vector3.up * 0.2f;
            bool pump = DiverViewModel.UsesPump(digger, world?.Economy);
            Burst(sand, at, done ? 56 : pump ? 14 : 25, done ? 1.15f : 0.72f, Vector3.up * (done ? 1.3f : 0.7f));
            if (pump && digger != null)
            {
                DiverViewModel gear = digger.GetComponentInChildren<DiverViewModel>();
                Vector3 intake = digger.transform.position + digger.transform.forward * 0.8f;
                if (gear != null && gear.TryGetPumpIntake(out Vector3 nozzle))
                    intake = nozzle;
                EmitSuction(at, intake);
            }
            if (digger == inventory)
            {
                speaker.PlayOneShot(pump ? ProceduralAudio.Suction : ProceduralAudio.Scrape, pump ? 0.45f : 0.36f);
                if (done)
                    speaker.PlayOneShot(ProceduralAudio.Reveal, 0.58f);
            }
            if (done)
            {
                Vector3 revealed = buried.Content != null ? buried.Content.transform.position : at;
                Burst(glow, revealed + Vector3.up * 0.4f, 32, 0.65f, Vector3.up * 1.15f);
            }
        }

        private void RefreshMounds()
        {
            if (world == null)
                return;
            foreach (BuriedSalvage buried in world.BuriedSites)
            {
                if (buried == null)
                    continue;
                int work = world.Expedition.DigProgress(buried.BuriedId);
                if (work <= 0 || buried.Excavated)
                    continue;
                Transform mound = buried.transform.Find("Mound");
                if (mound == null)
                    continue;
                if (!moundScales.TryGetValue(mound, out Vector3 full))
                    moundScales[mound] = full = mound.localScale;
                float progress = Mathf.Clamp01(work / (float)buried.RequiredWork);
                float footprint = Mathf.Lerp(1f, 0.62f, progress);
                mound.localScale = Vector3.Scale(full, new Vector3(footprint, Mathf.Lerp(1f, 0.14f, progress), footprint));
            }
        }

        private void EmitSuction(Vector3 from, Vector3 intake)
        {
            if (suction == null)
                return;
            if (!suction.isPlaying)
                suction.Play();
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < 28; i++)
            {
                float duration = Random.Range(0.20f, 0.34f);
                emit.position = from + Random.insideUnitSphere * 0.22f;
                emit.velocity = (intake - emit.position) / duration;
                emit.startLifetime = duration;
                suction.Emit(emit, 1);
            }
        }

        private void OnLanded(SalvageObject item)
        {
            float weight = Mathf.InverseLerp(15f, 100f, item.Definition.weightKg);
            Burst(sand, item.transform.position + Vector3.up * 0.05f, Mathf.RoundToInt(Mathf.Lerp(16f, 32f, weight)),
                Mathf.Lerp(0.6f, 1.05f, weight), Vector3.up * 0.45f);
            float gain = NearbyGain(item.transform.position);
            if (gain > 0f)
                speaker.PlayOneShot(ProceduralAudio.Thud, gain * Mathf.Lerp(0.33f, 0.6f, weight));
        }

        private void OnBalloonSound(Vector3 position, bool atSurface)
        {
            float gain = NearbyGain(position);
            if (gain > 0f)
                speaker.PlayOneShot(atSurface ? ProceduralAudio.Surface : ProceduralAudio.Whoosh,
                    gain * (atSurface ? 0.44f : 0.55f));
        }

        private float NearbyGain(Vector3 position) => 1f - Mathf.InverseLerp(4f, 22f, Vector3.Distance(transform.position, position));

        private void OnDelivered(SalvageObject item)
        {
            Burst(glow, item.transform.position + Vector3.up * 0.5f, 30, 0.6f, Vector3.up * 1.2f);
            speaker.PlayOneShot(ProceduralAudio.Chime, 0.55f);
            beaconsUntil = Time.time + 1.2f;
        }

        private void OnScanned()
        {
            foreach (PointOfInterest point in instruments.Contacts)
                if (point != null && instruments.InRange(point))
                    Burst(glow, point.transform.position + Vector3.up * 2f, 24, 1.5f, Vector3.up * 2f);
        }

        private void OnEconomyChanged()
        {
            long balance = world.Economy.Balance;
            // A save restoring the balance right after the scene loads is not a sale: no coin sound.
            if (Time.timeSinceLevelLoad < 1f)
            {
                lastBalance = balance;
                return;
            }
            if (balance > lastBalance)
                speaker.PlayOneShot(ProceduralAudio.Coin, 0.5f);
            else if (balance < lastBalance)
                speaker.PlayOneShot(ProceduralAudio.Chime, 0.45f);
            lastBalance = balance;
        }

        private List<(Renderer renderer, int slot, Color emission)> beaconSlots;

        private void Update()
        {
            if (deliveryBeacons == null)
                return;
            float pulse = Time.time < beaconsUntil ? 4f + 3f * Mathf.Sin(Time.time * 25f) : 1f;
            if (pulse == lastBeaconPulse)
                return;
            lastBeaconPulse = pulse;
            if (beaconSlots == null)
            {
                // Emissive slots are found once; reading sharedMaterials every pulse would allocate an array.
                beaconSlots = new List<(Renderer, int, Color)>();
                foreach (Renderer beacon in deliveryBeacons)
                {
                    if (beacon == null)
                        continue;
                    Material[] materials = beacon.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                        if (materials[i] != null && materials[i].IsKeywordEnabled("_EMISSION"))
                            beaconSlots.Add((beacon, i, materials[i].GetColor(EmissionColor)));
                }
            }
            foreach ((Renderer beacon, int slot, Color emission) in beaconSlots)
            {
                if (beacon == null)
                    continue;
                beacon.GetPropertyBlock(block, slot);
                block.SetColor(EmissionColor, emission * pulse);
                beacon.SetPropertyBlock(block, slot);
            }
        }

        private static void Burst(ParticleSystem system, Vector3 position, int count, float spread, Vector3 velocity)
        {
            if (system == null)
                return;
            if (!system.isPlaying)
                system.Play();
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                emit.position = position + Random.insideUnitSphere * spread * 0.4f;
                emit.velocity = velocity + Random.insideUnitSphere * spread;
                system.Emit(emit, 1);
            }
        }

        private ParticleSystem Pool(string name, Material material, Color color, float minLife, float maxLife, float gravity,
            float minSize, float maxSize)
        {
            if (material == null)
                return null;
            var host = new GameObject(name);
            host.transform.SetParent(transform, false);
            var system = host.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(minLife, maxLife);
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startColor = color;
            main.gravityModifier = gravity;
            main.maxParticles = 300;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            ParticleSystem.LimitVelocityOverLifetimeModule drag = system.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 1.5f;
            host.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            return system;
        }

        private void OnDestroy()
        {
            foreach (ParticleSystem system in new[] { sand, glow, suction })
                if (system != null)
                    Destroy(system.gameObject);
            if (speaker != null)
                Destroy(speaker.gameObject);
        }
    }
}
