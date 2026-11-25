using System;
using UnityEngine;

namespace Atlantis.Presentation
{
    // Opt-in standalone measurement: -atlantisFpsProbe <seconds> logs average FPS and 1% low, then quits.
    public sealed class FrameRateProbe : MonoBehaviour
    {
        private const float WarmUpSeconds = 3f;

        private float duration;
        private float elapsed;
        private float[] frameTimes;
        private int count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartFromCommandLine()
        {
            float seconds = ParseSeconds(Environment.GetCommandLineArgs());
            if (seconds <= 0f)
                return;

            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var probe = new GameObject("Frame Rate Probe").AddComponent<FrameRateProbe>();
            DontDestroyOnLoad(probe.gameObject);
            probe.duration = seconds;
            probe.frameTimes = new float[Mathf.CeilToInt(seconds * 1000f)];
        }

        public static float ParseSeconds(string[] args)
        {
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "-atlantisFpsProbe" &&
                    float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float seconds) &&
                    seconds > 0f && seconds <= 600f)
                    return seconds;
            }

            return 0f;
        }

        // Average = frames / time; 1% low = inverse of the mean of the slowest 1% frame times (TDD §09).
        public static (float average, float onePercentLow) Summarize(float[] times, int count)
        {
            if (count <= 0)
                return (0f, 0f);

            double total = 0;
            for (int i = 0; i < count; i++)
                total += times[i];

            var sorted = new float[count];
            Array.Copy(times, sorted, count);
            Array.Sort(sorted);
            int slowest = Math.Max(1, count / 100);
            double slowTotal = 0;
            for (int i = count - slowest; i < count; i++)
                slowTotal += sorted[i];

            return ((float)(count / total), (float)(slowest / slowTotal));
        }

        private void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            if (elapsed < WarmUpSeconds)
                return;

            if (count < frameTimes.Length)
                frameTimes[count++] = Time.unscaledDeltaTime;

            if (elapsed < WarmUpSeconds + duration && count < frameTimes.Length)
                return;

            var (average, low) = Summarize(frameTimes, count);
            Debug.Log($"[FrameRateProbe] {Screen.width}x{Screen.height} frames={count} avgFps={average:0.0} onePercentLowFps={low:0.0}");
            enabled = false;
            Application.Quit();
        }
    }
}
