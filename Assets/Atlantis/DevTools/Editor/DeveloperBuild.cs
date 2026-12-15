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
        private const string CompanionOutput = "Builds/ATL-D06.2.1/ProjectAtlantis.exe";
        private const string RideOutput = "Builds/ATL-D06.3/ProjectAtlantis.exe";
        private const string RideMotionOutput = "Builds/ATL-D06.3.1/ProjectAtlantis.exe";
        private const string IntegrationOutput = "Builds/ATL-INT01/ProjectAtlantis.exe";
        private const string MusicOutput = "Builds/ATL-A01/ProjectAtlantis.exe";
        private const string CozyOutput = "Builds/ATL-C01/ProjectAtlantis.exe";
        private const string FleetOutput = "Builds/ATL-C02/ProjectAtlantis.exe";
        private const string WhaleOutput = "Builds/ATL-C03/ProjectAtlantis.exe";
        private const string ShipOutput = "Builds/ATL-C04/ProjectAtlantis.exe";
        private const string DiggerOutput = "Builds/ATL-C05-A/ProjectAtlantis.exe";
        private const string DiggerLauncher = @"@echo off
setlocal
rem Ahtapot ve Istakoz Testi - ATL-C05-A (iki yeni kazici: cok kollu ahtapot, agir istakoz)
rem Ahtapot ve istakoz gemideki magazadan alinir. R / ekipman carki: eldeki canliyi sec. Sol tik kaz.
rem Ahtapot Sv1-3: 1/2/4 kol ayni anda kazar, Sv4 otomatik cok noktali alan kazisi, Sv5 sekiz kol ve binek.
rem Istakoz: tek vurusta cok kum, Sv3 cift kiskac, Sv4 otomatik, Sv5 binek. G (kumanda LB+Y): canli filosu.
rem F10 gelistirici paneli > Canlilar: ucretsiz ac / seviye; Ekonomi: Gemi Sv 1-5. Temiz baslangic icin AhtapotKayit klasorunun adini degistir.
pushd ""%~dp0"" || exit /b 1
if not exist ""%~dp0ProjectAtlantis.exe"" (
    echo ProjectAtlantis.exe bulunamadi. Once ATL-C05-A gelistirici build'ini alin.
    popd
    exit /b 1
)
start """" ""%~dp0ProjectAtlantis.exe"" -atlantisSaveRoot ""%~dp0AhtapotKayit""
popd
";
        private const string ShipLauncher = @"@echo off
setlocal
rem Gemi Gelisimi Testi - ATL-C04 (gemi seviyesi filo kapasitesini belirler: 3 / 8 / 16 / 32 / 64)
rem Gemi gemideki magazadan yukseltilir (Gemi satiri). G (kumanda LB+Y): canli filosu, ustte gemi ve Canli sayi/kapasite.
rem Kapasite doluyken yeni canli alinamaz; gemiyi yukselt. F10 gelistirici paneli > Ekonomi: Gemi Sv 1-5.
rem Temiz baslangic icin oyun kapaliyken GemiKayit klasorunun adini degistir.
pushd ""%~dp0"" || exit /b 1
if not exist ""%~dp0ProjectAtlantis.exe"" (
    echo ProjectAtlantis.exe bulunamadi. Once ATL-C04 gelistirici build'ini alin.
    popd
    exit /b 1
)
start """" ""%~dp0ProjectAtlantis.exe"" -atlantisSaveRoot ""%~dp0GemiKayit""
popd
";
        private const string WhaleLauncher = @"@echo off
setlocal
rem Balina Tasima Testi - ATL-C03 (balina kazicilardan kum toplar, gemiye teslim eder)
rem Balina gemideki magazadan alinir. G (kumanda LB+Y): canli yonetimi, Kum topla, Teslim et, Otomatik tasima (Sv4+), Gelistir.
rem Sv5 balina: E bin/in, WASD yuz, yukari/asagi dalis tuslari, kaziciya yakinken E topla, teslim kabugunda E teslim. F10: gelistirici paneli.
rem Temiz baslangic icin oyun kapaliyken BalinaKayit klasorunun adini degistir.
pushd ""%~dp0"" || exit /b 1
if not exist ""%~dp0ProjectAtlantis.exe"" (
    echo ProjectAtlantis.exe bulunamadi. Once ATL-C03 gelistirici build'ini alin.
    popd
    exit /b 1
)
start """" ""%~dp0ProjectAtlantis.exe"" -atlantisSaveRoot ""%~dp0BalinaKayit""
popd
";
        private const string FleetLauncher = @"@echo off
setlocal
rem Canli Filosu Testi - ATL-C02 (birden fazla canli, kazi alani, otomatik teslim)
rem G (kumanda LB+Y): canli yonetimi, Alan belirle, Gorev ver, Tumunu gorevlendir / geri cagir, Gelistir.
rem Alan: fare tekerlegi/D-pad boyut, sol tik/A onay, Esc/B iptal. Ek canli gemideki magazadan. F10: gelistirici paneli.
rem Temiz baslangic icin oyun kapaliyken FiloKayit klasorunun adini degistir.
pushd ""%~dp0"" || exit /b 1
if not exist ""%~dp0ProjectAtlantis.exe"" (
    echo ProjectAtlantis.exe bulunamadi. Once ATL-C02 gelistirici build'ini alin.
    popd
    exit /b 1
)
start """" ""%~dp0ProjectAtlantis.exe"" -atlantisSaveRoot ""%~dp0FiloKayit""
popd
";
        private const string CozyLauncher = @"@echo off
setlocal
rem Kum Teslim Testi - ATL-C01 (v2: kumu gemiye teslim et, dogrudan para)
rem Sol tik kaz, R canli degistir, E kumu gemiye teslim et / magaza, G canli komutlari, Esc duraklat, F10 gelistirici paneli.
rem Temiz baslangic icin oyun kapaliyken KumKayit klasorunun adini degistir.
pushd ""%~dp0"" || exit /b 1
if not exist ""%~dp0ProjectAtlantis.exe"" (
    echo ProjectAtlantis.exe bulunamadi. Once ATL-C01 gelistirici build'ini alin.
    popd
    exit /b 1
)
start """" ""%~dp0ProjectAtlantis.exe"" -atlantisSaveRoot ""%~dp0KumKayit""
popd
";
        private const string MusicLauncher = @"@echo off
setlocal
rem Muzik Testi - ATL-A01 (dinamik arka plan muzigi)
rem Yuzey: tekne ve su ustu. Dal: su alti. Antik kalintilar (-80, 60): ozel muzik. Gecis 8 sn crossfade.
rem Esc: duraklat menusu, Muzik sesi kaydiricisi ve calan kategori/parca. F10: gelistirici paneli.
pushd ""%~dp0"" || exit /b 1
if not exist ""%~dp0ProjectAtlantis.exe"" (
    echo ProjectAtlantis.exe bulunamadi. Once ATL-A01 gelistirici build'ini alin.
    popd
    exit /b 1
)
start """" ""%~dp0ProjectAtlantis.exe"" -atlantisSaveRoot ""%~dp0MuzikKayit""
popd
";
        private const string IntegrationLauncher = @"@echo off
setlocal
rem Entegrasyon Testi - ATL-INT01 (ART05 karakter secimi + D06.3.1 binek ve kazi dengesi)
rem Karakter secimi: fare/klavye/gamepad. Oyunda: W/S ileri-geri, A/D don, Sol tik kazi/emis, Space kenara sicra, E bin/in, G komut, F10 gelistirici paneli
pushd ""%~dp0"" || exit /b 1
if not exist ""%~dp0ProjectAtlantis.exe"" (
    echo ProjectAtlantis.exe bulunamadi. Once ATL-INT01 gelistirici build'ini alin.
    popd
    exit /b 1
)
start """" ""%~dp0ProjectAtlantis.exe"" -atlantisSaveRoot ""%~dp0EntegrasyonKayit""
popd
";
        private const string RideMotionLauncher = @"@echo off
setlocal
rem Binek Hareket Testi - ATL-D06.3.1
rem W/S ileri-geri, A/D don, Shift hizli, Sol tik kazi/emis, Space kenara sicra, E bin/in, G komut, F10 gelistirici paneli
pushd ""%~dp0"" || exit /b 1
if not exist ""%~dp0ProjectAtlantis.exe"" (
    echo ProjectAtlantis.exe bulunamadi. Once ATL-D06.3.1 gelistirici build'ini alin.
    popd
    exit /b 1
)
start """" ""%~dp0ProjectAtlantis.exe"" -atlantisSaveRoot ""%~dp0BinekHareketKayit""
popd
";
        private const string RideLauncher = @"@echo off
setlocal
rem Binilebilir Canli Testi - ATL-D06.3
rem E: bin/in. WASD: sur. Sol tik: kazi/emis. Space: kenara sicra (en cok 1,5 m). G: komut. F10: gelistirici paneli.
pushd ""%~dp0"" || exit /b 1
if not exist ""%~dp0ProjectAtlantis.exe"" (
    echo ProjectAtlantis.exe bulunamadi. Once ATL-D06.3 gelistirici build'ini alin.
    popd
    exit /b 1
)
start """" ""%~dp0ProjectAtlantis.exe"" -atlantisSaveRoot ""%~dp0BinekKayit""
popd
";
        private const string CompanionLauncher = @"@echo off
setlocal
rem Canli Tutus Testi - ATL-D06.2.1
rem Sv 1-3 canlilar elde, ekranin sag altinda. Sv 4 yalniz sahada: G ile koy ve komut ver.
rem E: yakindaki canlinin tortusunu aktar. F10: gelistirici paneli.
rem Temiz baslangic icin oyun kapaliyken TutusKayit klasorunun adini degistir.
pushd ""%~dp0"" || exit /b 1
if not exist ""%~dp0ProjectAtlantis.exe"" (
    echo ProjectAtlantis.exe bulunamadi. Once ATL-D06.2.1 gelistirici build'ini alin.
    popd
    exit /b 1
)
start """" ""%~dp0ProjectAtlantis.exe"" -atlantisSaveRoot ""%~dp0TutusKayit""
popd
";

        [MenuItem("Atlantis/Build Developer Build")]
        public static void BuildWindows64() => BuildWindows64(DefaultOutput, "ATL-DEV01");

        [MenuItem("Atlantis/Build Developer Build (D06.2.1)")]
        public static void BuildWindows64D0621()
        {
            BuildWindows64(CompanionOutput, "ATL-D06.2.1");
            string launcher = Path.Combine(Path.GetDirectoryName(CompanionOutput), "Canli_Tutus_Testi.cmd");
            File.WriteAllText(launcher, CompanionLauncher.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        }

        [MenuItem("Atlantis/Build Developer Build (D06.3)")]
        public static void BuildWindows64D063()
        {
            BuildWindows64(RideOutput, "ATL-D06.3");
            string launcher = Path.Combine(Path.GetDirectoryName(RideOutput), "Binilebilir_Canli_Testi.cmd");
            File.WriteAllText(launcher, RideLauncher.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        }

        [MenuItem("Atlantis/Build Developer Build (D06.3.1)")]
        public static void BuildWindows64D0631()
        {
            BuildWindows64(RideMotionOutput, "ATL-D06.3.1");
            string launcher = Path.Combine(Path.GetDirectoryName(RideMotionOutput), "Binek_Hareket_Testi.cmd");
            File.WriteAllText(launcher, RideMotionLauncher.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        }

        [MenuItem("Atlantis/Build Developer Build (INT01)")]
        public static void BuildWindows64Int01()
        {
            BuildWindows64(IntegrationOutput, "ATL-INT01");
            string launcher = Path.Combine(Path.GetDirectoryName(IntegrationOutput), "Atlantis_Entegrasyon_Testi.cmd");
            File.WriteAllText(launcher, IntegrationLauncher.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        }

        [MenuItem("Atlantis/Build Developer Build (A01 Music)")]
        public static void BuildWindows64A01()
        {
            BuildWindows64(MusicOutput, "ATL-A01");
            string launcher = Path.Combine(Path.GetDirectoryName(MusicOutput), "Muzik_Testi.cmd");
            File.WriteAllText(launcher, MusicLauncher.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        }

        [MenuItem("Atlantis/Build Developer Build (C01 Cozy)")]
        public static void BuildWindows64C01()
        {
            BuildWindows64(CozyOutput, "ATL-C01");
            string launcher = Path.Combine(Path.GetDirectoryName(CozyOutput), "Kum_Teslim_Testi.cmd");
            File.WriteAllText(launcher, CozyLauncher.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        }

        [MenuItem("Atlantis/Build Developer Build (C02 Fleet)")]
        public static void BuildWindows64C02()
        {
            BuildWindows64(FleetOutput, "ATL-C02");
            string launcher = Path.Combine(Path.GetDirectoryName(FleetOutput), "Canli_Filosu_Testi.cmd");
            File.WriteAllText(launcher, FleetLauncher.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        }

        [MenuItem("Atlantis/Build Developer Build (C03 Whale)")]
        public static void BuildWindows64C03()
        {
            BuildWindows64(WhaleOutput, "ATL-C03");
            string launcher = Path.Combine(Path.GetDirectoryName(WhaleOutput), "Balina_Tasima_Testi.cmd");
            File.WriteAllText(launcher, WhaleLauncher.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        }

        [MenuItem("Atlantis/Build Developer Build (C05-A Octopus & Lobster)")]
        public static void BuildWindows64C05A()
        {
            BuildWindows64(DiggerOutput, "ATL-C05-A");
            string launcher = Path.Combine(Path.GetDirectoryName(DiggerOutput), "Ahtapot_Istakoz_Testi.cmd");
            File.WriteAllText(launcher, DiggerLauncher.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        }

        [MenuItem("Atlantis/Build Developer Build (C04 Ship)")]
        public static void BuildWindows64C04()
        {
            BuildWindows64(ShipOutput, "ATL-C04");
            string launcher = Path.Combine(Path.GetDirectoryName(ShipOutput), "Gemi_Gelisimi_Testi.cmd");
            File.WriteAllText(launcher, ShipLauncher.Replace("\r\n", "\n").Replace("\n", "\r\n"));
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
