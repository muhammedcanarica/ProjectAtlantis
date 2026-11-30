using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atlantis.Presentation
{
    internal static class DiveLines
    {
        public static LineRenderer Create(Transform parent, string name, Material material, int points, float width, Color color)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.sharedMaterial = material;
            line.positionCount = points;
            line.startWidth = line.endWidth = width;
            line.startColor = line.endColor = color;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }
    }

    [DefaultExecutionOrder(140)]
    public sealed class EquipmentEffects : MonoBehaviour
    {
        private static readonly GUIContent[] ContactLabels =
        {
            new("Büyük · 0–20 cm"), new("Büyük · 20–60 cm"), new("Büyük · 60+ cm"),
            new("Çok büyük · 0–20 cm"), new("Çok büyük · 20–60 cm"), new("Çok büyük · 60+ cm")
        };

        [SerializeField] private DiverViewModel gear;
        [SerializeField] private Material glow;
        [SerializeField] private Material ropeMaterial;
        private DiverEquipment equipment;
        private Camera view;
        private AudioSource speaker, cutterLoop;
        private LineRenderer rope, magnetArc;
        private LineRenderer[] rings;
        private ParticleSystem sparks;
        private int scanCount, collected;
        private float nextSpark;

        public void Configure(DiverViewModel viewModel, Material effectMaterial, Material lineMaterial)
        {
            gear = viewModel;
            glow = effectMaterial;
            ropeMaterial = lineMaterial;
        }

        private void Awake()
        {
            equipment = GetComponent<DiverEquipment>();
            view = GetComponentInChildren<Camera>();
            rope = DiveLines.Create(transform, "Winch Rope", ropeMaterial, 3, 0.038f, Color.white);
            rope.generateLightingData = true;
            magnetArc = DiveLines.Create(transform, "Magnet Pull", glow, 3, 0.023f, new Color(0.49f, 0.97f, 1f, 0.7f));
            rings = new LineRenderer[4];
            for (int i = 0; i < rings.Length; i++)
            {
                rings[i] = DiveLines.Create(transform, "Scanner Hologram", glow, 20, 0.038f, new Color(0.25f, 1f, 0.94f, 0.85f));
                rings[i].loop = true;
            }

            var effects = new GameObject("Cutter Sparks");
            effects.transform.SetParent(transform, false);
            sparks = effects.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var settings = sparks.main;
            settings.playOnAwake = false;
            settings.maxParticles = 64;
            settings.simulationSpace = ParticleSystemSimulationSpace.World;
            settings.gravityModifier = 0.24f;
            var emission = sparks.emission;
            emission.enabled = false;
            var shape = sparks.shape;
            shape.enabled = false;
            var render = sparks.GetComponent<ParticleSystemRenderer>();
            render.sharedMaterial = glow;
            render.renderMode = ParticleSystemRenderMode.Stretch;
            render.velocityScale = 0.12f;

            speaker = effects.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            cutterLoop = effects.AddComponent<AudioSource>();
            cutterLoop.playOnAwake = false;
            cutterLoop.loop = true;
            cutterLoop.clip = ProceduralAudio.Cutter;
            cutterLoop.volume = 0.46f;
        }

        private void LateUpdate()
        {
            float now = Time.time;
            UpdateLine(rope, equipment.Towed != null, gear.WinchOutlet, equipment.RopeEnd, -0.35f);
            SalvageObject pulled = equipment.MagnetItem;
            UpdateLine(magnetArc, pulled != null, view.transform.TransformPoint(new Vector3(0.22f, -0.18f, 0.78f)),
                pulled != null ? pulled.transform.position + Vector3.up * 0.14f : default, Mathf.Sin(now * 31f) * 0.09f);

            if (scanCount != equipment.ScanCount)
            {
                scanCount = equipment.ScanCount;
                speaker.PlayOneShot(ProceduralAudio.Reveal, 0.5f);
                for (int i = 0; i < equipment.Contacts.Count; i++)
                {
                    GroundContact contact = equipment.Contacts[i];
                    LineRenderer ring = rings[i];
                    float radius = contact.Size == ScanSize.VeryLarge ? 1.05f : 0.65f;
                    for (int j = 0; j < ring.positionCount; j++)
                    {
                        float angle = 2f * Mathf.PI * j / ring.positionCount;
                        ring.SetPosition(j, contact.Position + new Vector3(Mathf.Sin(angle) * radius, 0.45f, Mathf.Cos(angle) * radius));
                    }
                }
            }
            for (int i = 0; i < rings.Length; i++)
                rings[i].enabled = i < equipment.Contacts.Count;

            if (collected != equipment.MagnetCollections)
            {
                collected = equipment.MagnetCollections;
                speaker.PlayOneShot(ProceduralAudio.Coin, 0.55f);
            }
            if (equipment.Cutting)
            {
                if (!cutterLoop.isPlaying)
                    cutterLoop.Play();
                if (now >= nextSpark)
                {
                    nextSpark = now + 0.045f;
                    EmitSparks();
                }
            }
            else if (cutterLoop.isPlaying)
                cutterLoop.Stop();
        }

        private static void UpdateLine(LineRenderer line, bool visible, Vector3 start, Vector3 end, float sag)
        {
            line.enabled = visible;
            if (!visible)
                return;
            line.SetPosition(0, start);
            line.SetPosition(1, (start + end) * 0.5f + Vector3.up * sag);
            line.SetPosition(2, end);
        }

        private void EmitSparks()
        {
            if (!sparks.isPlaying)
                sparks.Play();
            var spark = new ParticleSystem.EmitParams
            {
                position = equipment.CutPoint - view.transform.forward * 0.026f,
                startSize = 0.052f,
                startColor = new Color(1f, 0.71f, 0.25f, 0.94f),
                startLifetime = 0.3f
            };
            for (int i = 0; i < 5; i++)
            {
                spark.velocity = (Random.insideUnitSphere + Vector3.up - view.transform.forward * 0.65f) * 2.7f;
                sparks.Emit(spark, 1);
            }
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || equipment.Contacts.Count == 0)
                return;
            GUIStyle panel = HudStyle.Panel;
            for (int i = 0; i < equipment.Contacts.Count; i++)
            {
                GroundContact contact = equipment.Contacts[i];
                Vector3 screen = view.WorldToScreenPoint(contact.Position + Vector3.up * 0.62f);
                if (screen.z <= 0f || screen.x < 0f || screen.x > Screen.width || screen.y < 0f || screen.y > Screen.height)
                    continue;
                GUIContent label = ContactLabels[(int)contact.Size * 3 + (int)contact.Depth];
                Vector2 labelSize = panel.CalcSize(label);
                GUI.Box(new Rect(screen.x - labelSize.x * 0.5f, Screen.height - screen.y - labelSize.y,
                    labelSize.x, labelSize.y), label, panel);
            }
        }

        private void OnDisable()
        {
            rope.enabled = magnetArc.enabled = false;
            foreach (LineRenderer ring in rings)
                ring.enabled = false;
            cutterLoop.Stop();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
