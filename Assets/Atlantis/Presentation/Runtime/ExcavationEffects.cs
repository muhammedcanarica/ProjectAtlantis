using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    [RequireComponent(typeof(ExcavationTool))]
    public sealed class ExcavationEffects : MonoBehaviour
    {
        [SerializeField] private BuriedExcavationObject chest;
        [SerializeField] private DiverViewModel viewModel;
        [SerializeField] private Material sandMaterial;

        private ExcavationTool tool;
        private AudioSource speaker, suction;
        private ParticleSystem particles;
        private Light revealFlash;

        public void Configure(BuriedExcavationObject buried, DiverViewModel gear, Material sand)
        {
            chest = buried;
            viewModel = gear;
            sandMaterial = sand;
        }

        private void Awake()
        {
            tool = GetComponent<ExcavationTool>();
            var audio = new GameObject("Excavation Audio");
            audio.transform.SetParent(transform, false);
            speaker = audio.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            suction = audio.AddComponent<AudioSource>();
            suction.playOnAwake = false;
            suction.clip = ProceduralAudio.Suction;
            suction.loop = true;
            suction.volume = 0.32f;

            var pool = new GameObject("Excavation Particles");
            pool.transform.SetParent(transform, false);
            particles = pool.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = particles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 256;
            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = false;
            if (sandMaterial != null)
                particles.GetComponent<ParticleSystemRenderer>().sharedMaterial = sandMaterial;

            revealFlash = pool.AddComponent<Light>();
            revealFlash.type = LightType.Point;
            revealFlash.color = new Color(1f, 0.79f, 0.35f);
            revealFlash.range = 2f;
            revealFlash.intensity = 1.7f;
            revealFlash.enabled = false;
        }

        private void OnEnable()
        {
            if (tool.Site != null)
                tool.Site.Dug += OnSiteDug;
            if (chest != null)
                chest.Revealed += OnRevealed;
            tool.Dug += OnToolDug;
            tool.SuctionChanged += OnSuctionChanged;
            OnSuctionChanged(tool.IsSuctionActive);
        }

        private void OnDisable()
        {
            if (tool.Site != null)
                tool.Site.Dug -= OnSiteDug;
            if (chest != null)
                chest.Revealed -= OnRevealed;
            tool.Dug -= OnToolDug;
            tool.SuctionChanged -= OnSuctionChanged;
            OnSuctionChanged(false);
            speaker.Stop();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            CancelInvoke(nameof(StopRevealFlash));
            StopRevealFlash();
        }

        private void OnSiteDug(DigOutcome outcome, Vector3 point)
        {
            int count = Mathf.Clamp(outcome.ChangedSamples * 2, 8, 24);
            Burst(point, count, new Color(0.79f, 0.67f, 0.48f, 0.88f), 0.13f, 0.55f, 0.42f);
        }

        private void OnRevealed(Vector3 point)
        {
            Burst(point, 30, new Color(1f, 0.9f, 0.56f), 0.08f, 0.95f, 0.72f);
            revealFlash.transform.position = point + Vector3.up * 0.25f;
            revealFlash.enabled = true;
            Invoke(nameof(StopRevealFlash), 0.22f);
            speaker.PlayOneShot(ProceduralAudio.Reveal, 0.58f);
        }

        private void StopRevealFlash() => revealFlash.enabled = false;

        private void OnToolDug(ExcavationToolDefinition definition)
        {
            if (definition.viewModel != ExcavationToolViewModel.Shovel)
                return;

            speaker.PlayOneShot(ProceduralAudio.Scrape, 0.4f);
            if (viewModel != null)
                viewModel.PlayExcavationShovel();
        }

        private void OnSuctionChanged(bool active)
        {
            if (active)
                suction.Play();
            else
                suction.Stop();
            if (viewModel != null)
                viewModel.SetExcavationSuction(active);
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
