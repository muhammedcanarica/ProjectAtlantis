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
        private DiverInstruments instruments;
        private EquipmentPracticeStatue statue;
        private Material guidanceText;
        private Camera view;
        private AudioSource speaker, cutterLoop;
        private LineRenderer rope, magnetArc, scanSweep;
        private LineRenderer[] rings;
        private ParticleSystem sparks;
        private int scanCount, collected, opened, attached, released, shownContacts;
        private float nextSpark, sweepUntil;
        private bool magnetRunning;
        private IMetalDetectorTarget markedMetal;
        private float nextRopeSound;
        private DiverTool lastTool;
        private Vector3 sweepOrigin, sweepForward, sweepRight;

        public void Configure(DiverViewModel viewModel, Material effectMaterial, Material lineMaterial)
        {
            gear = viewModel;
            glow = effectMaterial;
            ropeMaterial = lineMaterial;
        }

        private void Awake()
        {
            equipment = GetComponent<DiverEquipment>();
            instruments = GetComponent<DiverInstruments>();
            view = GetComponentInChildren<Camera>();
            rope = DiveLines.Create(transform, "Winch Rope", ropeMaterial, 3, 0.038f, Color.white);
            rope.generateLightingData = true;
            magnetArc = DiveLines.Create(transform, "Magnet Pull", glow, 3, 0.023f, new Color(0.49f, 0.97f, 1f, 0.7f));
            scanSweep = DiveLines.Create(transform, "Scanner Sweep", glow, 19, 0.05f, new Color(0.23f, 1f, 0.9f, 0.65f));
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
            speaker.outputAudioMixerGroup = MusicManager.GroupFor(AudioChannel.SFX);
            cutterLoop = effects.AddComponent<AudioSource>();
            cutterLoop.playOnAwake = false;
            cutterLoop.outputAudioMixerGroup = MusicManager.GroupFor(AudioChannel.SFX);
            cutterLoop.loop = true;
            cutterLoop.clip = ProceduralAudio.Cutter;
            cutterLoop.volume = 0.46f;
        }

        private void Start()
        {
            if (EquipmentPlayground.IsPlayground(gameObject.scene))
            {
                statue = FindFirstObjectByType<EquipmentPracticeStatue>();
                if (statue != null)
                    statue.Cleaned += OnStatueCleaned;
            }
            if (gameObject.scene.name != "Prototype_CoralGardens" || SalvageWorld.Find(gameObject.scene) is not SalvageWorld world)
                return;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Shader shader = Shader.Find("Atlantis/WorldLabelText");
            if (shader != null)
                guidanceText = new Material(shader) { mainTexture = font.material.mainTexture };
            AddMarker("salvage.cache.old_coin", "BATI ÖNBELLEĞİ\nDedektör · gömülü metal\nKazıcı Yengeç / Emici Salyangoz", new Vector3(-1f, 1.45f, 2f));
            AddMarker("salvage.equipment.scrap.01", "HURDA ALANI\nElle topla · E / A", new Vector3(0f, 1.4f, 0.7f));
            AddMarker("salvage.equipment.anchor", "AĞIR ÇAPA\nKaldırma balonu · E / A", new Vector3(0.9f, 1.5f, 0f));
            AddMarker("salvage.equipment.grate_coin", "AÇIK AMBAR\nSikkeyi al · E / A", Vector3.up * 0.8f);

            void AddMarker(string id, string caption, Vector3 offset)
            {
                SalvageObject item = world.FindObject(id);
                if (item == null)
                    return;
                Vector3 location = item.AccessBarrier != null
                    ? item.AccessBarrier.transform.position + item.AccessBarrier.transform.forward * 0.2f
                    : item.TryGetComponent(out BuriedExcavationObject buried) ? buried.DetectorPosition : item.transform.position;
                var text = new GameObject("Equipment Guidance").AddComponent<TextMesh>();
                text.transform.SetParent(world.transform);
                text.transform.position = location + offset;
                text.text = caption;
                text.font = font;
                text.fontSize = 64;
                text.characterSize = 0.018f;
                text.color = new Color(0.73f, 1f, 0.93f);
                text.anchor = TextAnchor.MiddleCenter;
                text.alignment = TextAlignment.Center;
                text.GetComponent<MeshRenderer>().sharedMaterial = guidanceText != null ? guidanceText : font.material;
                text.gameObject.AddComponent<WorldLabel>();
            }
        }

        private void OnStatueCleaned()
        {
            if (!isActiveAndEnabled)
                return;
            speaker.PlayOneShot(ProceduralAudio.Chime, 0.56f);
            GetComponent<PlayerInventory>().Report("Heykel temizlendi");
        }

        private void OnDestroy()
        {
            if (statue != null)
                statue.Cleaned -= OnStatueCleaned;
            if (guidanceText != null)
                Destroy(guidanceText);
        }

        private void LateUpdate()
        {
            DiverTool selected = equipment.Selected;
            if (selected != lastTool)
            {
                ClearLines();
                lastTool = selected;
            }
            if (selected == DiverTool.Excavation)
                return;

            float now = Time.time;
            switch (selected)
            {
                case DiverTool.Detector:
                    DrawPinpoint();
                    break;
                case DiverTool.Scanner:
                    DrawScan(now);
                    break;
                case DiverTool.Magnet:
                    DrawMagnet(now);
                    break;
                case DiverTool.Cutter:
                    DrawCut(now);
                    break;
                case DiverTool.Winch:
                    DrawRope();
                    break;
            }
        }

        private void DrawPinpoint()
        {
            IMetalDetectorTarget target = instruments?.DetectorTarget;
            if (target?.Pinpointed != true)
                target = null;
            if (target == markedMetal)
                return;
            markedMetal = target;
            rings[0].enabled = target != null;
            if (target != null)
            {
                speaker.PlayOneShot(ProceduralAudio.Chime, 0.44f);
                PlaceRing(rings[0], target.DetectorPosition, 0.32f, 0.09f);
            }
        }

        private void DrawScan(float now)
        {
            if (scanCount != equipment.ScanCount)
            {
                scanCount = equipment.ScanCount;
                speaker.PlayOneShot(ProceduralAudio.Whoosh, 0.35f);
                if (equipment.Contacts.Count > 0)
                    speaker.PlayOneShot(ProceduralAudio.Reveal, 0.62f);
                sweepOrigin = view.transform.position - Vector3.up * 0.31f;
                sweepForward = view.transform.forward;
                sweepRight = view.transform.right;
                sweepUntil = now + 0.48f;
                for (int i = 0; i < equipment.Contacts.Count; i++)
                {
                    GroundContact contact = equipment.Contacts[i];
                    LineRenderer ring = rings[i];
                    float radius = contact.Size == ScanSize.VeryLarge ? 1.05f : 0.65f;
                    PlaceRing(ring, contact.Position, radius, 0.45f);
                }
                shownContacts = -1;
            }
            if (shownContacts != equipment.Contacts.Count)
            {
                shownContacts = equipment.Contacts.Count;
                for (int i = 0; i < rings.Length; i++)
                    rings[i].enabled = i < shownContacts;
            }
            scanSweep.enabled = now < sweepUntil;
            if (scanSweep.enabled)
            {
                float radius = Mathf.Lerp(0.55f, DiverEquipment.ScannerRange, 1f - (sweepUntil - now) / 0.48f);
                for (int i = 0; i < scanSweep.positionCount; i++)
                {
                    float angle = Mathf.Lerp(-0.65f, 0.65f, i / (scanSweep.positionCount - 1f));
                    scanSweep.SetPosition(i, sweepOrigin + radius *
                        (Mathf.Cos(angle) * sweepForward + Mathf.Sin(angle) * sweepRight));
                }
            }
        }

        private static void PlaceRing(LineRenderer ring, Vector3 center, float radius, float height)
        {
            for (int i = 0; i < ring.positionCount; i++)
            {
                float angle = 2f * Mathf.PI * i / ring.positionCount;
                ring.SetPosition(i, center + new Vector3(Mathf.Sin(angle) * radius, height, Mathf.Cos(angle) * radius));
            }
        }

        private void DrawMagnet(float now)
        {
            bool running = equipment.MagnetRunning;
            if (running && !magnetRunning)
                speaker.PlayOneShot(ProceduralAudio.Pop, 0.55f);
            magnetRunning = running;
            SalvageObject pulled = equipment.MagnetItem;
            if (pulled != null)
                magnetArc.widthMultiplier = Mathf.Lerp(1f, 2.1f, (Mathf.Sin(now * 24f) + 1f) * 0.5f);
            UpdateLine(magnetArc, pulled != null, view.transform.TransformPoint(new Vector3(0.22f, -0.18f, 0.78f)),
                pulled != null ? pulled.GetComponent<Collider>().bounds.center : default, Mathf.Sin(now * 31f) * 0.09f);
            if (collected != equipment.MagnetCollections)
            {
                collected = equipment.MagnetCollections;
                speaker.PlayOneShot(ProceduralAudio.Coin, 0.55f);
            }
        }

        private void DrawCut(float now)
        {
            if (opened != equipment.OpenedBarriers)
            {
                opened = equipment.OpenedBarriers;
                speaker.PlayOneShot(ProceduralAudio.Thud, 0.57f);
                speaker.PlayOneShot(ProceduralAudio.Chime, 0.4f);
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

        private void DrawRope()
        {
            if (attached != equipment.TowAttachments)
            {
                attached = equipment.TowAttachments;
                speaker.PlayOneShot(ProceduralAudio.Scrape, 0.75f);
            }
            if (released != equipment.TowReleases)
            {
                released = equipment.TowReleases;
                speaker.PlayOneShot(ProceduralAudio.Pop, 0.55f);
            }
            if (equipment.TowMoving && Time.time >= nextRopeSound)
            {
                nextRopeSound = Time.time + 0.43f;
                speaker.PlayOneShot(ProceduralAudio.MetalCreak, 0.37f);
            }
            Vector3 end = equipment.RopeEnd;
            float sag = -0.24f * Mathf.Clamp01(1f - equipment.RopeLength / EquipmentRules.TowSlack);
            UpdateLine(rope, equipment.Towed != null, gear.WinchOutlet, end, sag);
        }

        private void ClearLines()
        {
            rope.enabled = magnetArc.enabled = scanSweep.enabled = false;
            magnetRunning = false;
            markedMetal = null;
            sweepUntil = 0f;
            shownContacts = 0;
            foreach (LineRenderer ring in rings)
                ring.enabled = false;
            if (cutterLoop.isPlaying)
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
            Camera display = AtlanteanPlayerVisual.ResolveDisplayCamera(view);
            for (int i = 0; i < equipment.Contacts.Count; i++)
            {
                GroundContact contact = equipment.Contacts[i];
                Vector3 screen = display.WorldToScreenPoint(contact.Position + Vector3.up * 0.62f);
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
            ClearLines();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
    }
}
