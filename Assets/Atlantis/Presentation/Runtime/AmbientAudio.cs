using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    [DisallowMultipleComponent]
    public sealed class AmbientAudio : MonoBehaviour
    {
        private static readonly Vector2 MerchantCenter = new(45f, -70f);
        private static readonly Vector2 ResearchCenter = new(80f, -35f);
        private static readonly Vector2 RuinsCenter = new(-80f, 60f);

        private readonly System.Random random = new();
        private PlayerVitals vitals;
        private Transform eyes;
        private AudioSource water, ruins;
        private float nextCreak = float.PositiveInfinity;

        private void Awake()
        {
            vitals = GetComponent<PlayerVitals>();
            Camera view = GetComponentInChildren<Camera>();
            eyes = view != null ? view.transform : transform;
            var host = new GameObject("Underwater Audio");
            host.transform.SetParent(transform, false);
            water = CreateLoop(host, ProceduralAudio.Water);
            ruins = CreateLoop(host, ProceduralAudio.Ruins);
        }

        private void OnEnable()
        {
            PlayWithRandomPhase(water);
            PlayWithRandomPhase(ruins);
        }

        private void OnDisable()
        {
            if (water != null)
                water.Stop();
            if (ruins != null)
                ruins.Stop();
            nextCreak = float.PositiveInfinity;
        }

        private void OnDestroy()
        {
            if (water != null)
                Destroy(water.gameObject);
        }

        private void Update()
        {
            Vector3 position = eyes.position;
            float surface = vitals != null ? vitals.Vitals?.Settings.waterSurfaceY ?? 0f : 0f;
            float submerged = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.85f, surface - position.y));
            Vector2 xz = new(position.x, position.z);
            float merchant = ZoneWeight(xz, MerchantCenter, 20f) * submerged;
            float research = ZoneWeight(xz, ResearchCenter, 15f) * submerged;
            float wreck = Mathf.Max(merchant, research);
            float ancient = ZoneWeight(xz, RuinsCenter, 35f) * submerged;
            float blend = 1f - Mathf.Exp(-Time.deltaTime * 1.7f);
            float waterLevel = submerged * Mathf.Lerp(Mathf.Lerp(0.18f, 0.14f, wreck), 0.09f, ancient);
            water.volume = Mathf.Lerp(water.volume, waterLevel, blend);
            ruins.volume = Mathf.Lerp(ruins.volume, 0.055f * ancient, blend);

            if (wreck <= 0.08f)
                nextCreak = float.PositiveInfinity;
            else if (float.IsPositiveInfinity(nextCreak))
                nextCreak = Time.time + Between(7f, 14f);
            else if (Time.time >= nextCreak)
            {
                AudioClip creak = research > merchant ? ProceduralAudio.MetalCreak : ProceduralAudio.WoodCreak;
                water.PlayOneShot(creak, wreck * Between(0.45f, 0.73f));
                nextCreak = Time.time + Between(14f, 31f);
            }
        }

        private static float ZoneWeight(Vector2 position, Vector2 center, float radius) =>
            Mathf.SmoothStep(0f, 1f, 1f - Mathf.InverseLerp(radius * 0.6f, radius, Vector2.Distance(position, center)));

        private float Between(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

        private void PlayWithRandomPhase(AudioSource source)
        {
            source.volume = 0f;
            source.Play();
            source.timeSamples = random.Next(source.clip.samples);
        }

        private static AudioSource CreateLoop(GameObject host, AudioClip clip)
        {
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.outputAudioMixerGroup = MusicManager.GroupFor(AudioChannel.Ambience);
            source.spatialBlend = 0f;
            source.loop = true;
            source.volume = 0f;
            source.clip = clip;
            return source;
        }
    }
}
