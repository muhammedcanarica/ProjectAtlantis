using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Atlantis.DevTools
{
    public static class DeveloperBuild
    {
        private const string DefaultOutput = "Builds/ATL-DEV01/ProjectAtlantis.exe";
        private const string CompanionOutput = "Builds/ATL-D06.2/ProjectAtlantis.exe";
        private const string CompanionLauncher = @"@echo off
setlocal
rem Canli Komut Testi - ATL-D06.2
rem G: canli komut menusu. Takip et, kaz, bekle, geri cagir ve eline al.
rem E: yakindaki canlinin tortusunu aktar. F10: gelistirici paneli.
rem Temiz baslangic icin oyun kapaliyken KomutKayit klasorunun adini degistir.
pushd ""%~dp0"" || exit /b 1
if not exist ""%~dp0ProjectAtlantis.exe"" (
    echo ProjectAtlantis.exe bulunamadi. Once ATL-D06.2 gelistirici build'ini alin.
    popd
    exit /b 1
)
start """" ""%~dp0ProjectAtlantis.exe"" -atlantisSaveRoot ""%~dp0KomutKayit""
popd
";

        [MenuItem("Atlantis/Build Developer Build")]
        public static void BuildWindows64() => BuildWindows64(DefaultOutput, "ATL-DEV01");

        [MenuItem("Atlantis/Build Developer Build (D06.2)")]
        public static void BuildWindows64D062()
        {
            BuildWindows64(CompanionOutput, "ATL-D06.2");
            string launcher = Path.Combine(Path.GetDirectoryName(CompanionOutput), "Canli_Komut_Testi.cmd");
            File.WriteAllText(launcher, CompanionLauncher.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        }

        private static void BuildWindows64(string output, string task)
        {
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
                throw new BuildFailedException($"{task}: {report.summary.result}");
        }
    }
}
