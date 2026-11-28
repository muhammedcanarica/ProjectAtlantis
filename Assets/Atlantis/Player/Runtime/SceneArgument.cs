using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Atlantis.Player
{
    // Standalone test entry: `-atlantisScene Test_Excavation` opens another built scene instead of the first one.
    public static class SceneArgument
    {
        public const string Argument = "-atlantisScene";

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

            string scene = Parse(Environment.GetCommandLineArgs());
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

    public enum DigProfileChoice { A, B }

    public static class DigProfileArgument
    {
        public const string Argument = "-atlantisDigProfile";
        public const string SceneName = "Test_Excavation";
        public const string LegacyWorldId = "world.test_excavation";

        public static DigProfileChoice Selected { get; private set; } = DigProfileChoice.B;
        internal static bool IsValid { get; private set; }

        public static bool TryParse(string[] args, out DigProfileChoice choice)
        {
            choice = DigProfileChoice.B;
            if (Array.Exists(args, arg => arg != null && arg.StartsWith(Argument + "=", StringComparison.Ordinal)))
                return false;
            int index = Array.IndexOf(args, Argument);
            if (index < 0)
                return true;
            if (index + 1 >= args.Length || Array.LastIndexOf(args, Argument) != index)
                return false;
            if (args[index + 1] == "A")
            {
                choice = DigProfileChoice.A;
                return true;
            }
            return args[index + 1] == "B";
        }

        public static string WorldId(DigProfileChoice choice) => LegacyWorldId + (choice == DigProfileChoice.A ? ".a" : ".b");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ReadCommandLine()
        {
            IsValid = TryParse(Environment.GetCommandLineArgs(), out DigProfileChoice choice);
            Selected = choice;
            if (!IsValid)
                Debug.LogError($"{Argument} requires A or B. Quitting.");
        }

        public static void Select(DigProfileChoice choice) => Selected = choice;
    }
}
