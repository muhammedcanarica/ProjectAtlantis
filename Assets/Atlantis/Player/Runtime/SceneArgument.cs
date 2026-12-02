using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Atlantis.Player
{
    // Standalone test entry: `-atlantisScene Test_Excavation` opens another built scene instead of the first one.
    public static class SceneArgument
    {
        public const string Argument = "-atlantisScene";
        public const string CaptureArgument = "-atlantisCapture";
        public const string SedimentProbeArgument = "-atlantisSedimentProbe";
        public const string EquipmentProbeArgument = "-atlantisEquipmentProbe";
        public const string WheelProbeArgument = "-atlantisWheelProbe";

        public static bool RequestsWheelProbe(string[] args) => Array.Exists(args, IsWheelProbeArgument);

        public static bool TryParseWheelProbe(string[] args, int slotCount, out int slot)
        {
            slot = -1;
            int index = Array.FindIndex(args, IsWheelProbeArgument);
            if (index < 0)
                return true;
            if (args[index] != WheelProbeArgument || index + 1 >= args.Length ||
                Array.FindLastIndex(args, IsWheelProbeArgument) != index ||
                !int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int requested) ||
                requested >= slotCount)
                return false;
            slot = requested;
            return true;
        }

        private static bool IsWheelProbeArgument(string arg) => arg == WheelProbeArgument ||
            arg?.StartsWith(WheelProbeArgument + "=", StringComparison.Ordinal) == true;

        public static bool RequestsCaptureMarks(string[] args)
        {
            int capture = Array.IndexOf(args, CaptureArgument);
            return capture >= 0 && capture + 2 < args.Length && args[capture + 2] == "marks";
        }

        public static string Parse(string[] args)
        {
            int index = Array.IndexOf(args, Argument);
            if (index < 0)
                return null;
            // Present but without a name is an error (empty string), not "no request".
            return index + 1 < args.Length && !string.IsNullOrWhiteSpace(args[index + 1]) ? args[index + 1] : string.Empty;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void LoadRequestedScene()
        {
            if (!DigProfileArgument.IsValid)
            {
                StopInitialScene();
                Application.Quit(1);
                return;
            }

            string[] args = Environment.GetCommandLineArgs();
            if (RequestsCaptureMarks(args) && Array.IndexOf(args, "-atlantisFpsProbe") >= 0)
            {
                Debug.LogError($"{CaptureArgument} marks and -atlantisFpsProbe require separate runs.");
                StopInitialScene();
                Application.Quit(1);
                return;
            }

            string scene = Parse(args);
            if (scene == null || SceneManager.GetActiveScene().name == scene)
                return;
            if (scene.Length == 0 || !Application.CanStreamedLevelBeLoaded(scene))
            {
                // Never fall back to the first scene: it would load and later write its own save.
                Debug.LogError($"{Argument}: '{scene}' is not in the build. Quitting.");
                StopInitialScene();
                Application.Quit(1);
                return;
            }
            // The first scene is switched off before any Start runs, so it neither loads nor writes its save.
            StopInitialScene();
            SceneManager.LoadScene(scene);
        }

        private static void StopInitialScene()
        {
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                root.SetActive(false);
        }
    }

    public enum DigProfileChoice { A, B, C }

    public static class DigProfileArgument
    {
        public const string Argument = "-atlantisDigProfile";
        public const string SceneName = "Test_Excavation";
        public const string LegacyWorldId = "world.test_excavation";

        public static DigProfileChoice Selected { get; private set; } = DigProfileChoice.C;
        internal static bool IsValid { get; private set; }

        public static bool TryParse(string[] args, out DigProfileChoice choice)
        {
            choice = DigProfileChoice.C;
            if (Array.Exists(args, arg => arg != null && arg.StartsWith(Argument + "=", StringComparison.Ordinal)))
                return false;
            int index = Array.IndexOf(args, Argument);
            if (index < 0)
                return true;
            if (index + 1 >= args.Length || Array.LastIndexOf(args, Argument) != index)
                return false;
            switch (args[index + 1])
            {
                case "A": choice = DigProfileChoice.A; return true;
                case "B": choice = DigProfileChoice.B; return true;
                case "C": return true;
                default: return false;
            }
        }

        public static string WorldId(DigProfileChoice choice) => LegacyWorldId + "." + choice.ToString().ToLowerInvariant();

        public static DigProfileChoice Next(DigProfileChoice choice) => choice switch
        {
            DigProfileChoice.A => DigProfileChoice.B,
            DigProfileChoice.B => DigProfileChoice.C,
            _ => DigProfileChoice.A
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ReadCommandLine()
        {
            IsValid = TryParse(Environment.GetCommandLineArgs(), out DigProfileChoice choice);
            Selected = choice;
            if (!IsValid)
                Debug.LogError($"{Argument} requires A, B or C. Quitting.");
        }

        public static void Select(DigProfileChoice choice) => Selected = choice;
    }
}
