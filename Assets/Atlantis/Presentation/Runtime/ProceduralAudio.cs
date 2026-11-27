using UnityEngine;

namespace Atlantis.Presentation
{
    // Tiny generated sound effects (no audio assets in the project): soft and short so repeats never grate.
    public static class ProceduralAudio
    {
        private const int Rate = 22050;
        private static AudioClip chime, coin, thud, scrape, whoosh, pop;

        // Unity's null check, not ??=: clips are destroyed when play mode ends but the static fields survive.
        public static AudioClip Chime => chime != null ? chime : chime = Tones("Fx Chime", 0.5f, 660f, 990f);
        public static AudioClip Coin => coin != null ? coin : coin = Tones("Fx Coin", 0.25f, 1320f, 1760f);
        public static AudioClip Thud => thud != null ? thud : thud = Noise("Fx Thud", 0.3f, 180f, 0.7f);
        public static AudioClip Scrape => scrape != null ? scrape : scrape = Noise("Fx Scrape", 0.22f, 900f, 0.5f);
        public static AudioClip Whoosh => whoosh != null ? whoosh : whoosh = Noise("Fx Whoosh", 0.8f, 500f, 0.35f);
        public static AudioClip Pop => pop != null ? pop : pop = Tones("Fx Pop", 0.12f, 440f, 880f);

        // Two stacked sine tones with a fast decay.
        private static AudioClip Tones(string name, float seconds, float a, float b)
        {
            int samples = Mathf.RoundToInt(seconds * Rate);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / Rate;
                float envelope = Mathf.Exp(-t * 7f) * Mathf.Min(1f, t * 200f);
                data[i] = (Mathf.Sin(2f * Mathf.PI * a * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * b * t)) * 0.3f * envelope;
            }
            return Clip(name, data);
        }

        // Low-passed noise burst: thuds, sand and water rushes. Deterministic seed, identical every run.
        private static AudioClip Noise(string name, float seconds, float cutoff, float gain)
        {
            int samples = Mathf.RoundToInt(seconds * Rate);
            var data = new float[samples];
            var random = new System.Random(11);
            float smooth = 0f, alpha = Mathf.Clamp01(2f * Mathf.PI * cutoff / Rate);
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                smooth += alpha * ((float)random.NextDouble() * 2f - 1f - smooth);
                data[i] = smooth * gain * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 1.2f)) * (1f - t);
            }
            return Clip(name, data);
        }

        private static AudioClip Clip(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
