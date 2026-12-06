using UnityEngine;

namespace Atlantis.Presentation
{
    // Generated salvage transients and ambient loops, shared between all emitters.
    public static class ProceduralAudio
    {
        private const int Rate = 22050;
        private static AudioClip chime, coin, thud, scrape, whoosh, pop, suction, reveal, surface;
        private static AudioClip water, ruins, woodCreak, metalCreak, excavationGurgle, excavationSuction;
        private static AudioClip snailStart, snailStop, crabContact, creatureGrowth;

        private static AudioClip excavationJet, excavationDrill, cutter;
        private static AudioClip sieve, sluice, mineral;

        // Unity's null check, not ??=: clips are destroyed when play mode ends but the static fields survive.
        public static AudioClip Chime => chime != null ? chime : chime = Tones("Fx Chime", 0.5f, 660f, 990f);
        public static AudioClip Coin => coin != null ? coin : coin = Tones("Fx Coin", 0.25f, 1320f, 1760f);
        public static AudioClip Thud => thud != null ? thud : thud = Noise("Fx Thud", 0.3f, 180f, 0.7f);
        public static AudioClip Scrape => scrape != null ? scrape : scrape = Noise("Fx Scrape", 0.22f, 900f, 0.5f);
        public static AudioClip Whoosh => whoosh != null ? whoosh : whoosh = Noise("Fx Whoosh", 0.8f, 500f, 0.35f);
        public static AudioClip Pop => pop != null ? pop : pop = Tones("Fx Pop", 0.12f, 440f, 880f);
        public static AudioClip Suction => suction != null ? suction : suction = Noise("Fx Sand Pump", 0.36f, 420f, 0.85f);
        public static AudioClip ExcavationGurgle => excavationGurgle != null ? excavationGurgle : excavationGurgle = GurgleLoop();
        public static AudioClip ExcavationSuction => excavationSuction != null ? excavationSuction : excavationSuction = SuctionLoop();
        public static AudioClip SnailStart => snailStart != null ? snailStart : snailStart =
            SuctionBreath("Snail Suction Start", 0.43f, opening: true);
        public static AudioClip SnailStop => snailStop != null ? snailStop : snailStop =
            SuctionBreath("Snail Suction Stop", 0.25f, opening: false);
        public static AudioClip CrabContact => crabContact != null ? crabContact : crabContact =
            Noise("Crab Claw Clack and Scrape", 0.19f, 720f, 0.57f);
        public static AudioClip CreatureGrowth => creatureGrowth != null ? creatureGrowth : creatureGrowth = GrowthChime();
        public static AudioClip ExcavationJet => excavationJet != null ? excavationJet : excavationJet =
            ToolLoop("Excavation Water Jet", drill: false);
        public static AudioClip ExcavationDrill => excavationDrill != null ? excavationDrill : excavationDrill =
            ToolLoop("Excavation Hydraulic Drill", drill: true);
        public static AudioClip Cutter => cutter != null ? cutter : cutter = Noise("Fx Metal Cutter", 0.36f, 2400f, 0.65f);
        public static AudioClip Reveal => reveal != null ? reveal : reveal = Glide("Fx Excavation Reveal", 0.43f, 310f, 810f, 1.5f);
        public static AudioClip Sieve => sieve != null ? sieve : sieve = ProcessingLoop(false);
        public static AudioClip Sluice => sluice != null ? sluice : sluice = ProcessingLoop(true);
        public static AudioClip Mineral => mineral != null ? mineral : mineral = Tones("Fx Mineral Reveal", 0.34f, 740f, 1180f);
        public static AudioClip Surface => surface != null ? surface : surface = Glide("Fx Surface Bubbles", 0.28f, 460f, 275f, 1.95f);
        public static AudioClip Water => water != null ? water : water = WaterLoop();
        public static AudioClip Ruins => ruins != null ? ruins : ruins = RuinsLoop();
        public static AudioClip WoodCreak => woodCreak != null ? woodCreak : woodCreak = Glide("Fx Wreck Wood", 1.15f, 149f, 91f, 2.47f);
        public static AudioClip MetalCreak => metalCreak != null ? metalCreak : metalCreak = Glide("Fx Wreck Metal", 1.4f, 274f, 180f, 2.83f);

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

        private static AudioClip GrowthChime()
        {
            var data = new float[Mathf.RoundToInt(0.72f * Rate)];
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
            for (int note = 0; note < notes.Length; note++)
            {
                int onset = Mathf.RoundToInt(note * 0.075f * Rate);
                for (int i = onset; i < data.Length; i++)
                {
                    float age = (i - onset) / (float)Rate;
                    float phase = 2f * Mathf.PI * notes[note] * age;
                    // 25 ms soft attack keeps the first note from clicking.
                    float fade = Mathf.SmoothStep(0f, 1f, age / 0.025f) * Mathf.Exp(-11f * age);
                    data[i] += (0.21f * Mathf.Sin(phase) + 0.06f * Mathf.Sin(phase * 2.01f)) * fade;
                }
            }
            return Clip("Creature Growth", data);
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

        private static AudioClip ProcessingLoop(bool washing)
        {
            var random = new System.Random(washing ? 76 : 29);
            var data = new float[Rate * 2];
            float filtered = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                float noise = (float)random.NextDouble() * 2f - 1f;
                filtered += (washing ? 0.12f : 0.32f) * (noise - filtered);
                float rhythm = washing ? 0.7f + 0.3f * Mathf.Sin(t * Mathf.PI * 3f)
                    : Mathf.Pow(Mathf.Abs(Mathf.Sin(t * Mathf.PI * 5f)), 3f);
                float loopEdge = Mathf.Clamp01(Mathf.Min(i, data.Length - i - 1) / 120f);
                data[i] = (washing ? filtered : noise - filtered * 0.55f) * rhythm * loopEdge * 0.5f;
            }
            return Clip(washing ? "Fx Sluice Water" : "Fx Sieve Rattle", data);
        }

        private static AudioClip Glide(string name, float seconds, float fromHz, float toHz, float overtone)
        {
            var data = new float[Mathf.RoundToInt(seconds * Rate)];
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)(data.Length - 1);
                phase += 2f * Mathf.PI * Mathf.Lerp(fromHz, toHz, t * t) / Rate;
                float envelope = Mathf.Sin(Mathf.PI * t) * (1f - t);
                float tremor = 0.72f + 0.28f * Mathf.Sin(t * 37f);
                data[i] = (Mathf.Sin(phase) + 0.35f * Mathf.Sin(phase * overtone)) * envelope * tremor * 0.48f;
            }
            return Clip(name, data);
        }

        private static AudioClip WaterLoop()
        {
            const int duration = 37;
            const int overlap = Rate;
            var data = new float[duration * Rate];
            var noise = new float[data.Length + overlap];
            var random = new System.Random(263);
            float slow = 0f, flow = 0f;
            for (int i = 0; i < noise.Length; i++)
            {
                float sample = (float)random.NextDouble() * 2f - 1f;
                slow += (sample - slow) * 0.013f;
                flow += (sample - flow) * 0.055f;
                noise[i] = slow * 1.35f + flow * 0.38f;
            }
            int tail = data.Length - overlap;
            for (int i = 0; i < data.Length; i++)
            {
                float phase = 2f * Mathf.PI * i / data.Length;
                float tide = 0.74f + 0.16f * Mathf.Sin(5f * phase) + 0.1f * Mathf.Sin(9f * phase);
                float sample = noise[i + overlap];
                if (i >= tail)
                    sample = Mathf.Lerp(sample, noise[i - tail], (i - tail) / (float)(overlap - 1));
                data[i] = sample * tide;
            }
            return Clip("Ambient Underwater", data);
        }

        private static AudioClip RuinsLoop()
        {
            var data = new float[41 * Rate];
            for (int i = 0; i < data.Length; i++)
            {
                float phase = 2f * Mathf.PI * i / data.Length;
                float swell = 0.65f + 0.22f * Mathf.Sin(7f * phase) + 0.13f * Mathf.Sin(11f * phase);
                data[i] = (0.14f * Mathf.Sin(41f * 48f * phase) + 0.1f * Mathf.Sin(41f * 71f * phase) +
                    0.04f * Mathf.Sin(41f * 108f * phase + Mathf.Sin(3f * phase))) * swell;
            }
            return Clip("Ambient Ruins", data);
        }

        private static AudioClip GurgleLoop()
        {
            // Two soft pulses at the same cadence as SuckLoop. All phase terms are periodic.
            var data = new float[(int)(1.2f * Rate)];
            for (int i = 0; i < data.Length; i++)
            {
                float phase = 2f * Mathf.PI * i / data.Length;
                float pulse = 0.5f + 0.5f * Mathf.Cos(2f * (phase - 2f * Mathf.PI * 5f / 36f));
                float wobble = 1.6f * Mathf.Sin(5f * phase) + 0.9f * Mathf.Sin(9f * phase);
                data[i] = (0.075f * Mathf.Sin(92f * phase + wobble) +
                    0.04f * Mathf.Sin(151f * phase - wobble)) * (0.25f + 0.75f * pulse * pulse);
            }
            return Clip("Snail Gurgle Loop", data);
        }

        private static AudioClip SuctionBreath(string name, float seconds, bool opening)
        {
            var data = new float[(int)(seconds * Rate)];
            var random = new System.Random(opening ? 81 : 83);
            float breath = 0f, phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / (data.Length - 1);
                float flow = opening ? t : 1f - t;
                breath += Mathf.Lerp(0.04f, 0.22f, flow) * ((float)random.NextDouble() * 2f - 1f - breath);
                phase += 2f * Mathf.PI * Mathf.Lerp(84f, 166f, flow) / Rate;
                float bubble = Mathf.Sin(phase + 1.1f * Mathf.Sin(t * 42f));
                data[i] = Mathf.Sin(Mathf.PI * t) * (0.43f * breath + 0.085f * bubble);
            }
            return Clip(name, data);
        }

        private static AudioClip SuctionLoop()
        {
            const int overlap = Rate / 20;
            var data = new float[Rate];
            var head = new float[overlap];
            var random = new System.Random(73);
            float filtered = 0f;
            for (int i = 0; i < data.Length + overlap; i++)
            {
                filtered += 0.16f * ((float)random.NextDouble() * 2f - 1f - filtered);
                if (i < overlap)
                    head[i] = filtered;
                else if (i < data.Length)
                    data[i - overlap] = filtered;
                else
                    data[i - overlap] = Mathf.Lerp(filtered, head[i - data.Length], (i - data.Length) / (float)overlap);
            }
            return Clip("Excavation Suction", data);
        }

        private static AudioClip ToolLoop(string name, bool drill)
        {
            const int overlap = Rate / 30;
            var data = new float[Rate];
            var head = new float[overlap];
            var random = new System.Random(drill ? 31 : 41);
            float filtered = 0f, low = 0f;
            for (int i = 0; i < data.Length + overlap; i++)
            {
                float phase = 2f * Mathf.PI * i / Rate;
                float noise = (float)random.NextDouble() * 2f - 1f;
                filtered += (noise - filtered) * (drill ? 0.32f : 0.66f);
                low += (filtered - low) * 0.055f;
                float sample = drill
                    ? (filtered * 0.52f + Mathf.Sin(81f * phase) * 0.36f) *
                        (0.56f + 0.44f * Mathf.Cos(23f * phase))
                    : (filtered - low) * (0.58f + 0.1f * Mathf.Sin(17f * phase));
                if (i < overlap)
                    head[i] = sample;
                else if (i < data.Length)
                    data[i - overlap] = sample;
                else
                    data[i - overlap] = Mathf.Lerp(sample, head[i - data.Length], (i - data.Length) / (float)overlap);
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
