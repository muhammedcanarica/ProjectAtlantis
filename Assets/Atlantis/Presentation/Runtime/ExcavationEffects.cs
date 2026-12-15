using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

#if UNITY_EDITOR
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Atlantis.Tests.PlayMode")]
#endif

namespace Atlantis.Presentation
{
    [RequireComponent(typeof(ExcavationTool))]
    [DefaultExecutionOrder(130)] // Read the animated mouth after DiverViewModel has posed it.
    public sealed class ExcavationEffects : MonoBehaviour
    {
        private const int SuctionParticleCap = 160;
        [SerializeField] private BuriedExcavationObject[] buriedItems;
        [SerializeField] private ExcavatedEntrance excavatedEntrance;
        [SerializeField] private DiverViewModel viewModel;
        [SerializeField] private Material sandMaterial;

        [SerializeField] private Material waterMaterial;
        [SerializeField] private Mesh stoneMesh;

        private ExcavationTool tool;
        private AudioSource speaker, crabContactAudio, gurgle, suction, waterLoop, drillLoop;
        private AudioClip shovelContact, crabClack, snailStart, snailStop, revealSound, growthChime;
        private ParticleSystem particles, suctionParticles, waterParticles, foamParticles, stoneParticles, growthParticles;
        private LineRenderer jetCore, suctionCore;
        private readonly ParticleSystem.Particle[] liveSand = new ParticleSystem.Particle[SuctionParticleCap];
        private readonly SuctionGrain[] snailSand = new SuctionGrain[SuctionParticleCap];
        private int snailSandCount;
        private Light revealFlash;
        private Transform eye;
        private float load, waterEmission;
        private float chipSize = 0.085f;
        private bool snailRunning;

#if UNITY_EDITOR
        internal event System.Action<AudioSource, AudioClip> GrowthChimePlayed;
#endif

        private struct SuctionGrain
        {
            public Vector3 Source, Lift;
            public float Age, Duration, Size;
        }

        public void Configure(BuriedExcavationObject[] buried, DiverViewModel gear, Material sand,
            Material water = null, Mesh stone = null, ExcavatedEntrance entrance = null)
        {
            buriedItems = buried;
            viewModel = gear;
            sandMaterial = sand;
            waterMaterial = water;
            stoneMesh = stone;
            excavatedEntrance = entrance;
        }

        private void Awake()
        {
            tool = GetComponent<ExcavationTool>();
            eye = GetComponentInChildren<Camera>()?.transform;
            var audio = new GameObject("Excavation Audio");
            audio.transform.SetParent(transform, false);
            speaker = audio.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.outputAudioMixerGroup = MusicManager.GroupFor(AudioChannel.SFX);
            var impactAudio = new GameObject("Crab Contact Audio");
            impactAudio.transform.SetParent(audio.transform, false);
            crabContactAudio = impactAudio.AddComponent<AudioSource>();
            crabContactAudio.playOnAwake = false;
            crabContactAudio.outputAudioMixerGroup = MusicManager.GroupFor(AudioChannel.SFX);
            crabContactAudio.spatialBlend = 0.75f;
            crabContactAudio.dopplerLevel = 0f;
            crabContactAudio.minDistance = 2f;
            // Prepare the one-shot clips along with the particle pools before the first accepted dig.
            shovelContact = ProceduralAudio.Thud;
            crabClack = ProceduralAudio.CrabContact;
            snailStart = ProceduralAudio.SnailStart;
            snailStop = ProceduralAudio.SnailStop;
            revealSound = ProceduralAudio.Reveal;
            if (viewModel != null && (viewModel.HasCrab || viewModel.HasSnail))
            {
                growthChime = ProceduralAudio.CreatureGrowth;
                growthParticles = CreateParticles("Creature Growth Sparkles", 32);
            }
            gurgle = CreateLoop(audio, ProceduralAudio.ExcavationGurgle);
            GameObject suctionEmitter = audio;
            if (viewModel != null && viewModel.HasSnail)
            {
                suctionEmitter = new GameObject("Suction Contact Audio");
                suctionEmitter.transform.SetParent(audio.transform, false);
            }
            suction = CreateLoop(suctionEmitter, ProceduralAudio.ExcavationSuction);
            suction.dopplerLevel = 0f;
            suction.minDistance = 2f;
            waterLoop = CreateLoop(audio, ProceduralAudio.ExcavationJet);
            drillLoop = CreateLoop(audio, ProceduralAudio.ExcavationDrill);
            waterLoop.volume = 0.45f;
            drillLoop.volume = 0.47f;

            particles = CreateParticles("Excavation Particles", 40);
            suctionParticles = CreateParticles("Excavation Suction Particles", SuctionParticleCap);
            var suctionRender = suctionParticles.GetComponent<ParticleSystemRenderer>();
            suctionRender.renderMode = ParticleSystemRenderMode.Stretch;
            suctionRender.velocityScale = 0.1f;
            if (viewModel != null && viewModel.HasSnail)
            {
                suctionRender.velocityScale = 0.018f;
                ParticleSystem.MainModule streamSettings = suctionParticles.main;
                streamSettings.loop = true;
            }
            suctionCore = DiveLines.Create(transform, "Suction Stream", sandMaterial, 3, 0.055f,
                new Color(0.94f, 0.78f, 0.49f, 0.66f));
            suctionCore.startWidth = 0.26f;
            waterParticles = CreateParticles("Water Jet Stream", 40);
            var stream = waterParticles.GetComponent<ParticleSystemRenderer>();
            stream.sharedMaterial = waterMaterial != null ? waterMaterial : sandMaterial;
            stream.renderMode = ParticleSystemRenderMode.Stretch;
            stream.velocityScale = 0.08f;
            foamParticles = CreateParticles("Water Jet Impact Foam", 48);
            foamParticles.GetComponent<ParticleSystemRenderer>().sharedMaterial = stream.sharedMaterial;
            jetCore = DiveLines.Create(transform, "Water Jet Core", stream.sharedMaterial, 3, 0.034f,
                new Color(0.75f, 0.95f, 1f, 0.8f));
            jetCore.endWidth = 0.095f;

            stoneParticles = CreateParticles("Drill Stone Chips", 42);
            ParticleSystem.MainModule chips = stoneParticles.main;
            chips.gravityModifier = 0.28f;
            // Particle meshes must have exactly one sub mesh; otherwise keep billboard chips.
            if (stoneMesh != null && stoneMesh.subMeshCount == 1)
            {
                var renderer = stoneParticles.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = stoneMesh;
                Vector3 size = stoneMesh.bounds.size;
                chipSize /= Mathf.Max(size.x, size.y, size.z);
            }
            var flash = new GameObject("Excavation Reveal Light");
            flash.transform.SetParent(transform, false);
            revealFlash = flash.AddComponent<Light>();
            revealFlash.type = LightType.Point;
            revealFlash.color = new Color(1f, 0.79f, 0.35f);
            revealFlash.range = 2f;
            revealFlash.intensity = 1.7f;
            revealFlash.enabled = false;
        }

        private static AudioSource CreateLoop(GameObject audio, AudioClip clip)
        {
            AudioSource source = audio.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.outputAudioMixerGroup = MusicManager.GroupFor(AudioChannel.SFX);
            source.clip = clip;
            source.loop = true;
            source.volume = 0f;
            return source;
        }

        private ParticleSystem CreateParticles(string name, int capacity)
        {
            var pool = new GameObject(name);
            pool.transform.SetParent(transform, false);
            var system = pool.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = capacity;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            if (sandMaterial != null)
                system.GetComponent<ParticleSystemRenderer>().sharedMaterial = sandMaterial;
            return system;
        }

        private void OnEnable()
        {
            if (buriedItems != null)
                foreach (BuriedExcavationObject buried in buriedItems)
                    if (buried != null)
                        buried.Revealed += OnRevealed;
            if (excavatedEntrance != null)
                excavatedEntrance.Revealed += OnRevealed;
            tool.Dug += OnDug;
            tool.RideDug += OnRideDug;
            tool.CreatureContactDug += OnCreatureContact;
            tool.WorkingChanged += OnWorkingChanged;
            if (growthParticles != null)
                viewModel.GrowthFeedbackStarted += OnCreatureGrowth;
        }

        private void OnDisable()
        {
            if (buriedItems != null)
                foreach (BuriedExcavationObject buried in buriedItems)
                    if (buried != null)
                        buried.Revealed -= OnRevealed;
            if (excavatedEntrance != null)
                excavatedEntrance.Revealed -= OnRevealed;
            tool.Dug -= OnDug;
            tool.RideDug -= OnRideDug;
            tool.CreatureContactDug -= OnCreatureContact;
            tool.WorkingChanged -= OnWorkingChanged;
            if (growthParticles != null)
            {
                viewModel.GrowthFeedbackStarted -= OnCreatureGrowth;
                growthParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            OnWorkingChanged(false);
            ClearSuctionSand();
            gurgle.Stop();
            snailRunning = false;
            load = 0f;
            speaker.Stop();
            crabContactAudio.Stop();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            stoneParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            CancelInvoke(nameof(StopRevealFlash));
            StopRevealFlash();
        }

        private void OnDug(ExcavationToolDefinition definition, DigOutcome outcome, Vector3 point)
        {
            if (definition.Species is { UsesContactRig: true })
                return;
            bool arcade = tool.Site.UsesArcadeMasks;
            if (definition.mode == ExcavationToolMode.Press)
            {
                bool creature = viewModel != null && viewModel.HasCrab;
                if (creature)
                {
                    var contact = new HeldDigContact(point, tool.AimNormal, false, definition.Reach(arcade));
                    point = contact.Surface;
                    crabContactAudio.transform.position = point;
                    crabContactAudio.PlayOneShot(crabClack, 0.65f);
                    Burst(point, 4, new Color(0.84f, 0.67f, 0.44f, 0.42f), 0.026f, 0.19f, 0.21f, spread: 0.025f);
                    Burst(point, 1, new Color(0.75f, 0.58f, 0.32f, 0.88f), 0.042f, 0.15f, 0.29f,
                        drift: contact.Normal * 0.42f, spread: 0.01f);
                }
                else
                    speaker.PlayOneShot(shovelContact, 0.65f);
                if (AwayFromEye(point))
                    Burst(point, arcade ? 4 : Mathf.Clamp(outcome.ChangedSamples, 4, 9),
                        new Color(0.82f, 0.66f, 0.41f, arcade ? 0.32f : 0.48f),
                        0.028f, 0.36f, 0.19f);
            }
            else if (AwayFromEye(point))
            {
                switch (definition.kind)
                {
                    case ExcavationToolKind.Vacuum:
                        if (viewModel != null && viewModel.HasSnail)
                        {
                            var contact = new HeldDigContact(point, tool.AimNormal, true, definition.Reach(arcade));
                            suction.transform.position = contact.Surface;
                            QueueSnailSand(contact.Surface, contact.Normal, held: true);
                        }
                        else
                            PullSand(point, arcade ? definition.ArcadeRadius : definition.radius);
                        break;
                    case ExcavationToolKind.Jet:
                        Burst(point, arcade ? 3 : 5, new Color(0.76f, 0.61f, 0.38f, arcade ? 0.33f : 0.52f),
                            0.04f, 0.7f, 0.25f,
                            drift: eye.forward * 0.7f);
                        break;
                    case ExcavationToolKind.Drill:
                        speaker.PlayOneShot(ProceduralAudio.Thud, 0.75f);
                        Burst(point, arcade ? 28 : 8, new Color(0.65f, 0.58f, 0.47f, 0.95f),
                            chipSize * 1.4f, 1.85f, 0.58f, pool: stoneParticles);
                        break;
                }
            }
        }

        private void OnCreatureContact(DigOutcome outcome, Vector3 point, bool first)
        {
            if (first)
            {
                crabContactAudio.transform.position = point;
                crabContactAudio.PlayOneShot(crabClack, 0.65f);
            }
            if (AwayFromEye(point))
                Burst(point, Mathf.Clamp(outcome.ChangedSamples, 4, 12), new Color(0.82f, 0.66f, 0.41f, 0.48f),
                    0.04f, 0.36f, 0.28f, spread: 0.28f);
        }

        private void OnRideDug(CreatureCompanion actor, DigOutcome outcome, Vector3 point, Vector3 normal)
        {
            if (actor.Growth.UsesContactRig)
                return;
            if (actor.Growth.kind == ExcavationToolKind.Vacuum)
                QueueSnailSand(point, normal);
            else
            {
                speaker.PlayOneShot(crabClack, 0.65f);
                if (outcome.ChangedSamples > 0)
                    Burst(point, Mathf.Clamp(outcome.ChangedSamples, 4, 12), new Color(0.82f, 0.66f, 0.41f, 0.48f),
                        0.04f, 0.36f, 0.28f, spread: 0.28f);
            }
        }

        private void OnRevealed(Vector3 point)
        {
            if (AwayFromEye(point))
                Burst(point, 12, new Color(1f, 0.9f, 0.56f), 0.04f, 0.65f, 0.45f);
            revealFlash.transform.position = point + Vector3.up * 0.25f;
            revealFlash.enabled = true;
            CancelInvoke(nameof(StopRevealFlash));
            Invoke(nameof(StopRevealFlash), 0.22f);
            speaker.PlayOneShot(revealSound, 0.58f);
        }

        private void OnCreatureGrowth(ExcavationToolKind kind, Vector3 grip)
        {
            // Route the chime through the same speaker as bites, suction starts and reveals.
            speaker.PlayOneShot(growthChime, 0.6f);
#if UNITY_EDITOR
            GrowthChimePlayed?.Invoke(speaker, growthChime);
#endif
            growthParticles.Play();
            Color color = kind == ExcavationToolKind.Shovel ? new Color(1f, 0.50f, 0.23f) :
                new Color(0.38f, 0.95f, 0.86f);
            const int count = 18;
            var emit = new ParticleSystem.EmitParams { startLifetime = 0.52f };
            for (int i = 0; i < count; i++)
            {
                float angle = i * (2f * Mathf.PI / count);
                Vector3 radial = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                emit.startColor = i % 3 == 0 ? Color.Lerp(color, Color.white, 0.68f) : color;
                emit.startSize = i % 3 == 0 ? 0.024f : 0.015f;
                emit.position = grip + 0.12f * radial;
                emit.velocity = radial * 0.28f + Vector3.up * 0.18f;
                growthParticles.Emit(emit, 1);
            }
        }

        private void StopRevealFlash() => revealFlash.enabled = false;

        private bool AwayFromEye(Vector3 point) => eye != null && point.y < eye.position.y &&
            (point - eye.position).sqrMagnitude > 0.65f * 0.65f;

        private void LateUpdate()
        {
            Vector3 intake = default, mouthForward = default;
            var mount = tool.ExistingCompanions?.Mounted;
            Transform mouth = mount != null && mount.Growth.kind == ExcavationToolKind.Vacuum ? mount.WorkSocket : null;
            if (mouth != null)
            {
                intake = mouth.position;
                mouthForward = mouth.forward;
            }
            bool hasIntake = mouth != null || viewModel != null && viewModel.TryGetExcavationIntake(out intake, out mouthForward);
            bool hasSnail = mouth != null || viewModel != null && viewModel.HasSnail;
            bool activeSuction = mouth != null ? mount.RideSuctionActive : tool.IsSuctionActive;
            bool running = mouth != null ? activeSuction : tool.IsVacuumRunning && (!hasSnail || hasIntake);
            if (running != snailRunning)
            {
                snailRunning = running;
                speaker.PlayOneShot(running ? snailStart : snailStop, 0.36f);
            }
            if (!running)
            {
                if (gurgle.isPlaying)
                    gurgle.Stop();
                if (suction.isPlaying)
                    suction.Stop();
                if (suctionCore.enabled)
                    suctionCore.enabled = false;
                if (mouth != null && snailSandCount > 0)
                    DrawSnailSand(intake, mouthForward);
                else
                    ClearSuctionSand();
                load = 0f;
                if (tool.IsWorking && tool.ActiveTool?.kind == ExcavationToolKind.Jet)
                    SprayWater();
                return;
            }

            bool held = mouth == null && hasSnail;
            suction.spatialBlend = held ? 0.75f : 0f;
            if (held && activeSuction)
                suction.transform.position = new HeldDigContact(tool.AimPoint, tool.AimNormal, true,
                    tool.ActiveTool.Reach(tool.Site.UsesArcadeMasks)).Surface;
            load = Mathf.MoveTowards(load, activeSuction ? 1f : 0f, Time.deltaTime * 4f);
            gurgle.pitch = 1f;
            gurgle.volume = Mathf.Lerp(0.20f, 0.62f, load);
            if (!gurgle.isPlaying)
                gurgle.Play();
            suction.pitch = Mathf.Lerp(0.88f, 1.16f, load);
            suction.volume = Mathf.Lerp(0.08f, 0.60f, load);
            if ((activeSuction || (held && snailSandCount > 0)) && !suction.isPlaying)
                suction.Play();
            if (hasSnail)
            {
                // The last successful tick can exhaust the spot before LateUpdate.
                if (snailSandCount > 0)
                    DrawSnailSand(intake, mouthForward, held);
            }
            else if (tool.IsSuctionActive && hasIntake)
            {
                Vector3 source = tool.AimPoint + tool.AimNormal * 0.04f;
                Vector3 stream = intake - source;
                suctionCore.enabled = stream.sqrMagnitude > 0.05f;
                suctionCore.SetPosition(0, source);
                suctionCore.SetPosition(1, source + stream * 0.6f + Vector3.up * 0.09f);
                suctionCore.SetPosition(2, intake);
                SteerSand(intake);
            }
        }

        private void QueueSnailSand(Vector3 point, Vector3 normal, bool held = false)
        {
            for (int i = 0; i < 8 && snailSandCount < snailSand.Length; i++)
            {
                Vector2 scatter = Random.insideUnitCircle * 0.075f;
                Vector3 source = point + Vector3.ProjectOnPlane(new Vector3(scatter.x, 0f, scatter.y), normal) + normal * (held ? 0.023f : 0.045f);
                snailSand[snailSandCount++] = new SuctionGrain
                {
                    Source = source,
                    Lift = source + normal * (held ? Random.Range(0.06f, 0.115f) : Random.Range(0.17f, 0.27f)),
                    Duration = held ? Random.Range(0.19f, 0.30f) : Random.Range(0.27f, 0.43f),
                    Size = Random.Range(0.028f, 0.049f)
                };
            }
        }

        private void DrawSnailSand(Vector3 intake, Vector3 forward, bool held = false)
        {
            if (!suctionParticles.isPlaying)
                suctionParticles.Play();

            // The final control point sits in front of the animated opening, so grains enter the lips.
            Vector3 entry = intake + forward * (held ? 0.060f : 0.19f);
            Vector3 inside = intake - forward * 0.018f;
            int count = 0;
            for (int i = 0; i < snailSandCount;)
            {
                ref SuctionGrain grain = ref snailSand[i];
                if (grain.Age >= grain.Duration)
                {
                    grain = snailSand[--snailSandCount];
                    continue;
                }

                float t = grain.Age / grain.Duration;
                float fade = Mathf.InverseLerp(0.72f, 1f, t);
                Vector3 a = Vector3.LerpUnclamped(grain.Source, grain.Lift, t);
                Vector3 b = Vector3.LerpUnclamped(grain.Lift, entry, t);
                Vector3 c = Vector3.LerpUnclamped(entry, inside, t);
                Vector3 d = Vector3.LerpUnclamped(a, b, t);
                Vector3 e = Vector3.LerpUnclamped(b, c, t);
                liveSand[count++] = new ParticleSystem.Particle
                {
                    position = Vector3.LerpUnclamped(d, e, t),
                    velocity = (e - d) * (3f / grain.Duration),
                    startLifetime = grain.Duration,
                    remainingLifetime = grain.Duration - grain.Age,
                    startColor = new Color(1f, 0.89f, 0.64f, Mathf.Lerp(0.98f, 0.04f, fade)),
                    startSize = grain.Size * Mathf.Lerp(1f, 0.12f, fade)
                };
                grain.Age += Time.deltaTime;
                i++;
            }
            if (count > 0)
                suctionParticles.SetParticles(liveSand, count);
            else
                ClearSuctionSand();
        }

        private void ClearSuctionSand()
        {
            snailSandCount = 0;
            if (suctionParticles.isPlaying || suctionParticles.particleCount > 0)
                suctionParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void SteerSand(Vector3 intake)
        {
            int count = suctionParticles.GetParticles(liveSand);
            if (count == 0)
                return;

            float minTravelTime = Mathf.Max(Time.deltaTime, 0.03f);
            for (int i = 0; i < count; i++)
            {
                Vector3 toIntake = intake - liveSand[i].position;
                if (toIntake.sqrMagnitude < 0.02f * 0.02f)
                    liveSand[i].remainingLifetime = -1f;
                else
                    liveSand[i].velocity = toIntake / Mathf.Max(minTravelTime, liveSand[i].remainingLifetime);
            }
            suctionParticles.SetParticles(liveSand, count);
        }

        private void OnWorkingChanged(bool active)
        {
            if (active)
            {
                switch (tool.ActiveTool.kind)
                {
                    case ExcavationToolKind.Vacuum:
                        if (!gurgle.isPlaying)
                            gurgle.Play();
                        suction.Play();
                        break;
                    case ExcavationToolKind.Jet:
                        waterEmission = 1f;
                        waterLoop.Play();
                        break;
                    case ExcavationToolKind.Drill:
                        drillLoop.Play();
                        break;
                }
                return;
            }
            if (!tool.IsVacuumRunning)
                gurgle.Stop();
            suction.Stop();
            waterLoop.Stop();
            drillLoop.Stop();
            jetCore.enabled = false;
            suctionCore.enabled = false;
            if (!tool.IsVacuumRunning || viewModel == null || !viewModel.HasSnail)
                ClearSuctionSand();
            waterParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void SprayWater()
        {
            if (viewModel == null || !viewModel.TryGetJetOutlet(out Vector3 outlet))
            {
                jetCore.enabled = false;
                return;
            }

            Vector3 contact = tool.AimPoint + tool.AimNormal * 0.025f;
            Vector3 span = contact - outlet;
            jetCore.enabled = true;
            jetCore.SetPosition(0, outlet);
            jetCore.SetPosition(1, outlet + span * 0.62f + Random.insideUnitSphere * 0.009f);
            jetCore.SetPosition(2, contact);

            waterEmission = Mathf.Min(4f, waterEmission + Time.deltaTime * 62f);
            int count = (int)waterEmission;
            if (count == 0)
                return;
            waterEmission -= count;
            if (!waterParticles.isPlaying)
                waterParticles.Play();
            const float travelSpeed = 17f;
            var emit = new ParticleSystem.EmitParams
            {
                startColor = new Color(0.55f, 0.91f, 1f, 0.74f),
                startSize = 0.053f,
                startLifetime = span.magnitude / travelSpeed,
                position = outlet,
                velocity = span.normalized * travelSpeed
            };
            for (int i = 0; i < count; i++)
            {
                emit.position = outlet + span * (i * 0.065f) + Random.insideUnitSphere * 0.013f;
                waterParticles.Emit(emit, 1);
            }

            Vector3 streak = Vector3.ProjectOnPlane(span, tool.AimNormal).normalized;
            Burst(contact, 2, new Color(0.77f, 0.97f, 1f, 0.75f), 0.078f, 0.35f, 0.29f,
                drift: streak * 1.6f + tool.AimNormal * 0.2f, pool: foamParticles);
        }

        private void PullSand(Vector3 point, float radius)
        {
            if (viewModel == null)
                return;
            if (!suctionParticles.isPlaying)
                suctionParticles.Play();

            for (int i = 0; i < 18; i++)
            {
                float travel = Random.Range(0.15f, 0.34f);
                Vector2 scatter = Random.insideUnitCircle * radius * 0.78f;
                Vector3 from = point + new Vector3(scatter.x, 0.035f, scatter.y);
                if (tool.Site.TryGroundHeight(from, out float height))
                    from.y = height + 0.035f;
                if (!AwayFromEye(from))
                    continue;
                var emit = new ParticleSystem.EmitParams
                {
                    startColor = new Color(0.86f, 0.71f, 0.46f, 0.72f),
                    startSize = Random.Range(0.022f, 0.055f),
                    startLifetime = travel,
                    position = from,
                    velocity = Vector3.zero
                };
                suctionParticles.Emit(emit, 1);
            }
        }

        private void Burst(Vector3 point, int count, Color color, float size, float speed, float lifetime,
            Vector3 drift = default, ParticleSystem pool = null, float spread = 0.11f)
        {
            pool ??= particles;
            if (!pool.isPlaying)
                pool.Play();

            var emit = new ParticleSystem.EmitParams { startColor = color, startSize = size, startLifetime = lifetime };
            for (int i = 0; i < count; i++)
            {
                emit.position = point + Vector3.up * Mathf.Min(0.05f, spread) + Random.insideUnitSphere * spread;
                emit.velocity = drift + (Vector3.up + Random.insideUnitSphere) * speed;
                pool.Emit(emit, 1);
            }
        }
    }
}
