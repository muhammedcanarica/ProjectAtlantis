using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    [RequireComponent(typeof(ExcavationTool))]
    [DefaultExecutionOrder(130)] // Steer toward the intake after DiverViewModel poses the pump in LateUpdate.
    public sealed class ExcavationEffects : MonoBehaviour
    {
        private const int SuctionParticleCap = 48;
        [SerializeField] private BuriedExcavationObject[] buriedItems;
        [SerializeField] private DiverViewModel viewModel;
        [SerializeField] private Material sandMaterial;

        private ExcavationTool tool;
        private AudioSource speaker, motor, suction;
        private ParticleSystem particles, suctionParticles;
        private readonly ParticleSystem.Particle[] liveSand = new ParticleSystem.Particle[SuctionParticleCap];
        private Light revealFlash;
        private Transform eye;
        private float load;

        public void Configure(BuriedExcavationObject[] buried, DiverViewModel gear, Material sand)
        {
            buriedItems = buried;
            viewModel = gear;
            sandMaterial = sand;
        }

        private void Awake()
        {
            tool = GetComponent<ExcavationTool>();
            eye = GetComponentInChildren<Camera>()?.transform;
            var audio = new GameObject("Excavation Audio");
            audio.transform.SetParent(transform, false);
            speaker = audio.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            motor = CreateLoop(audio, ProceduralAudio.ExcavationMotor);
            suction = CreateLoop(audio, ProceduralAudio.ExcavationSuction);

            particles = CreateParticles("Excavation Particles", 40);
            suctionParticles = CreateParticles("Excavation Suction Particles", SuctionParticleCap);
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
            tool.Dug += OnDug;
            tool.SuctionChanged += OnSuctionChanged;
        }

        private void OnDisable()
        {
            if (buriedItems != null)
                foreach (BuriedExcavationObject buried in buriedItems)
                    if (buried != null)
                        buried.Revealed -= OnRevealed;
            tool.Dug -= OnDug;
            tool.SuctionChanged -= OnSuctionChanged;
            OnSuctionChanged(false);
            motor.Stop();
            load = 0f;
            speaker.Stop();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            CancelInvoke(nameof(StopRevealFlash));
            StopRevealFlash();
        }

        private void OnDug(ExcavationToolDefinition definition, DigOutcome outcome, Vector3 point)
        {
            if (definition.mode == ExcavationToolMode.Press)
            {
                speaker.PlayOneShot(ProceduralAudio.Thud, 0.65f);
                if (AwayFromEye(point))
                    Burst(point, Mathf.Clamp(outcome.ChangedSamples, 4, 14), new Color(0.82f, 0.66f, 0.41f, 0.66f),
                        0.045f, 0.36f, 0.33f);
            }
            else if (AwayFromEye(point))
                PullSand(point, definition.radius);
        }

        private void OnRevealed(Vector3 point)
        {
            if (AwayFromEye(point))
                Burst(point, 12, new Color(1f, 0.9f, 0.56f), 0.04f, 0.65f, 0.45f);
            revealFlash.transform.position = point + Vector3.up * 0.25f;
            revealFlash.enabled = true;
            CancelInvoke(nameof(StopRevealFlash));
            Invoke(nameof(StopRevealFlash), 0.22f);
            speaker.PlayOneShot(ProceduralAudio.Reveal, 0.58f);
        }

        private void StopRevealFlash() => revealFlash.enabled = false;

        private bool AwayFromEye(Vector3 point) => eye != null && point.y < eye.position.y &&
            (point - eye.position).sqrMagnitude > 0.65f * 0.65f;

        private void LateUpdate()
        {
            if (!tool.IsVacuumRunning)
            {
                if (motor.isPlaying)
                    motor.Stop();
                if (suctionParticles.isPlaying)
                    OnSuctionChanged(false);
                load = 0f;
                return;
            }

            load = Mathf.MoveTowards(load, tool.IsSuctionActive ? 1f : 0f, Time.deltaTime * 5f);
            motor.pitch = Mathf.Lerp(0.82f, 1.15f, load);
            motor.volume = Mathf.Lerp(0.16f, 0.4f, load);
            if (!motor.isPlaying)
                motor.Play();
            suction.pitch = Mathf.Lerp(0.88f, 1.16f, load);
            suction.volume = Mathf.Lerp(0.08f, 0.5f, load);
            if (tool.IsSuctionActive && !suction.isPlaying)
                suction.Play();
            if (tool.IsSuctionActive && viewModel != null && viewModel.TryGetExcavationIntake(out Vector3 intake))
                SteerSand(intake);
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

        private void OnSuctionChanged(bool active)
        {
            if (active)
            {
                // Start on the event itself so sound never lags a frame behind Update order.
                if (!motor.isPlaying)
                    motor.Play();
                if (!suction.isPlaying)
                    suction.Play();
                return;
            }
            suction.Stop();
            if (!tool.IsVacuumRunning)
                motor.Stop();
            suctionParticles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void PullSand(Vector3 point, float radius)
        {
            if (viewModel == null)
                return;
            if (!suctionParticles.isPlaying)
                suctionParticles.Play();

            for (int i = 0; i < 6; i++)
            {
                float travel = Random.Range(0.13f, 0.23f);
                Vector2 scatter = Random.insideUnitCircle * radius * 0.65f;
                Vector3 from = point + new Vector3(scatter.x, 0.035f, scatter.y);
                if (tool.Site.TryGroundHeight(from, out float height))
                    from.y = height + 0.035f;
                if (!AwayFromEye(from))
                    continue;
                var emit = new ParticleSystem.EmitParams
                {
                    startColor = new Color(0.76f, 0.59f, 0.36f, 0.65f),
                    startSize = Random.Range(0.022f, 0.038f),
                    startLifetime = travel,
                    position = from,
                    velocity = Vector3.zero
                };
                suctionParticles.Emit(emit, 1);
            }
        }

        private void Burst(Vector3 point, int count, Color color, float size, float speed, float lifetime)
        {
            if (!particles.isPlaying)
                particles.Play();

            var emit = new ParticleSystem.EmitParams { startColor = color, startSize = size, startLifetime = lifetime };
            for (int i = 0; i < count; i++)
            {
                emit.position = point + Vector3.up * 0.05f + Random.insideUnitSphere * 0.11f;
                emit.velocity = (Vector3.up + Random.insideUnitSphere) * speed;
                particles.Emit(emit, 1);
            }
        }
    }
}
