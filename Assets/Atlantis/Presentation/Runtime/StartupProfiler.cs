using System;
using System.Text;
using UnityEngine;

namespace Atlantis.Presentation
{
    // Diagnostics for the first-frame stall: `-atlantisStartupProfile` logs when scripts first run (engine boot
    // before any scene) and the durations of the first frames. D01 used it to split FrameRateProbe's
    // startupStallMs into engine start-up and in-game work.
    public sealed class StartupProfiler : MonoBehaviour
    {
        private const string Argument = "-atlantisStartupProfile";
        private const int Frames = 12;

        private readonly StringBuilder frames = new();
        private int frame;
        private float bootTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void StartFromCommandLine()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), Argument) < 0)
                return;
            var go = new GameObject("Startup Profiler");
            DontDestroyOnLoad(go);
            go.AddComponent<StartupProfiler>().bootTime = Time.realtimeSinceStartup;
        }

        private void Update()
        {
            frames.Append($" {Time.unscaledDeltaTime * 1000.0:0}");
            if (++frame < Frames)
                return;
            Debug.Log($"[StartupProfiler] beforeSceneLoad={bootTime:0.000}s firstFramesMs={frames} " +
                $"sinceBoot={Time.realtimeSinceStartup - bootTime:0.000}s");
            enabled = false;
        }
    }
}
