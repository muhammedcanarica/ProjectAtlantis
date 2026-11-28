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
            string scene = Parse(Environment.GetCommandLineArgs());
            if (scene == null || SceneManager.GetActiveScene().name == scene)
                return;
            if (scene.Length == 0 || !Application.CanStreamedLevelBeLoaded(scene))
            {
                // Never fall back to the first scene: it would load and later write its own save.
                Debug.LogError($"{Argument}: '{scene}' is not in the build. Quitting.");
                foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                    root.SetActive(false);
                Application.Quit(1);
                return;
            }
            // The first scene is switched off before any Start runs, so it neither loads nor writes its save.
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                root.SetActive(false);
            SceneManager.LoadScene(scene);
        }
    }
}
