using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Atlantis.Player.Editor
{
    public static class DigContactBuild
    {
        public static void Build()
        {
            const string path = "Builds/ATL-D06.2.2";
            Directory.CreateDirectory(path);
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                target = BuildTarget.StandaloneWindows64,
                locationPathName = path + "/ProjectAtlantis.exe",
                scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
                extraScriptingDefines = new[] { "ATLANTIS_ART05_REVIEW" }
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"ATL-D06.2.2 Windows build {report.summary.result}");
            File.WriteAllText(path + "/ATL-D06.2.2.cmd", "@echo off\r\n" +
                "start \"\" \"%~dp0ProjectAtlantis.exe\" -atlantisSaveRoot \"%~dp0TestSaves\" -logFile \"%~dp0TestPlayer.log\"\r\n");
            UnityEngine.Debug.Log($"[DigContactBuild] {report.summary.totalSize} bytes in {report.summary.totalTime}");
        }
    }
}
