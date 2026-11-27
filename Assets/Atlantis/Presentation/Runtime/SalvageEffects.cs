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
        private ParticleSystem sand, glow;
        private MaterialPropertyBlock block;
        private float beaconsUntil;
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
            speaker = gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.spatialBlend = 0f;
            block = new MaterialPropertyBlock();
            sand = Pool("Fx Sand", sandMaterial, new Color(0.72f, 0.65f, 0.5f, 0.8f), 0.6f, 1.4f, -0.15f, 0.08f, 0.22f);
            glow = Pool("Fx Glow", glowMaterial, new Color(1f, 0.85f, 0.4f, 0.9f), 0.8f, 1.6f, -0.1f, 0.06f, 0.18f);
        }

        private void OnEnable()
        {
            BuriedSalvage.Dug += OnDug;
            SalvageObject.Landed += OnLanded;
            world = SalvageWorld.Find();
            if (world != null)
            {
                world.Delivered += OnDelivered;
                world.Economy.Changed += OnEconomyChanged;
                lastBalance = world.Economy.Balance;
            }
            if (instruments != null)
                instruments.Scanned += OnScanned;
        }

        private void OnDisable()
        {
            BuriedSalvage.Dug -= OnDug;
            SalvageObject.Landed -= OnLanded;
            if (world != null)
            {
                world.Delivered -= OnDelivered;
                world.Economy.Changed -= OnEconomyChanged;
            }
            if (instruments != null)
                instruments.Scanned -= OnScanned;
        }

        private void OnDug(BuriedSalvage buried, PlayerInventory digger, bool done)
        {
            Vector3 at = buried.transform.position + Vector3.up * 0.2f;
            bool pump = inventory.Content != null &&
                inventory.Content.UpgradeValue(world?.Economy, UpgradeStat.DigPower, 1f) > 1f;
            // The pump pulls sand up towards the diver; the shovel throws it out sideways.
            Vector3 pull = pump ? (digger.transform.position - at).normalized * 1.6f + Vector3.up : Vector3.up * 0.8f;
            Burst(sand, at, done ? 40 : 18, 0.6f, pull);
            Transform mound = buried.transform.Find("Mound");
            if (mound != null)
            {
                if (!moundScales.TryGetValue(mound, out Vector3 full))
                    moundScales[mound] = full = mound.localScale;
                float progress = world != null ? (float)world.Expedition.DigProgress(buried.BuriedId) / buried.RequiredWork : 1f;
                mound.localScale = Vector3.Scale(full, new Vector3(1f, Mathf.Lerp(1f, 0.3f, progress), 1f));
            }
            if (digger == inventory)
                speaker.PlayOneShot(done ? ProceduralAudio.Pop : ProceduralAudio.Scrape, done ? 0.6f : 0.45f);
            if (done)
                Burst(glow, at + Vector3.up * 0.3f, 16, 0.3f, Vector3.up * 0.6f);
        }

        private void OnLanded(SalvageObject item)
        {
            Burst(sand, item.transform.position + Vector3.up * 0.05f, 14, 0.5f, Vector3.up * 0.4f);
            if ((item.transform.position - transform.position).sqrMagnitude < 400f)
                speaker.PlayOneShot(ProceduralAudio.Thud, 0.5f);
        }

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
            if (balance > lastBalance)
                speaker.PlayOneShot(ProceduralAudio.Coin, 0.5f);
            else if (balance < lastBalance)
                speaker.PlayOneShot(ProceduralAudio.Chime, 0.45f);
            lastBalance = balance;
        }

        private void Update()
        {
            if (deliveryBeacons == null)
                return;
            float pulse = Time.time < beaconsUntil ? 4f + 3f * Mathf.Sin(Time.time * 25f) : 1f;
            foreach (Renderer beacon in deliveryBeacons)
            {
                if (beacon == null)
                    continue;
                for (int i = 0; i < beacon.sharedMaterials.Length; i++)
                {
                    Material material = beacon.sharedMaterials[i];
                    if (material == null || !material.IsKeywordEnabled("_EMISSION"))
                        continue;
                    beacon.GetPropertyBlock(block, i);
                    block.SetColor(EmissionColor, material.GetColor(EmissionColor) * pulse);
                    beacon.SetPropertyBlock(block, i);
                }
            }
        }

        private static void Burst(ParticleSystem system, Vector3 position, int count, float spread, Vector3 velocity)
        {
            if (system == null)
                return;
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = true };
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
            host.transform.SetParent(null, false);
            var system = host.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.loop = false;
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
            foreach (ParticleSystem system in new[] { sand, glow })
                if (system != null)
                    Destroy(system.gameObject);
        }
    }
}
