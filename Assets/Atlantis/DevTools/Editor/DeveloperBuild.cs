using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Atlantis.DevTools
{
    public static class DeveloperBuild
    {
        [MenuItem("Atlantis/Build Developer Build")]
        public static void BuildWindows64()
        {
            const string output = "Builds/ATL-DEV01/ProjectAtlantis.exe";
            string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes.Length == 0)
                throw new BuildFailedException("Build listesinde etkin sahne yok.");
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
                extraScriptingDefines = new[] { "ATLANTIS_DEV" }
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"ATL-DEV01: {report.summary.result}");
        }
    }
}
