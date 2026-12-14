using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using Atlantis.Player;
using UnityEngine;

#if UNITY_EDITOR || ATLANTIS_DEV
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Atlantis.DevTools")]
#endif

namespace Atlantis.Persistence
{
    internal static class GameViewCapture
    {
        public const string Argument = SceneArgument.CaptureArgument;
        private const string FixedArgument = "-atlantisCaptureFixed";

        public static void TryStart(MonoBehaviour owner, string[] args, string root, ExcavationSite site,
            bool wheelProbe = false, bool quitWhenDone = false)
        {
            int index = Array.IndexOf(args, Argument);
            if (index < 0)
            {
                if (wheelProbe || quitWhenDone)
                    Reject($"{SceneArgument.WheelProbeArgument} requires {Argument}.");
                return;
            }
            bool marks = SceneArgument.RequestsCaptureMarks(args);
            if (marks && (Array.IndexOf(args, SceneArgument.SedimentProbeArgument) >= 0 ||
                Array.IndexOf(args, SceneArgument.EquipmentProbeArgument) >= 0))
                return;
            int fps = 0;
            double seconds = 0;
            if (index + 1 >= args.Length || Array.LastIndexOf(args, Argument) != index ||
                !IsDirectoryName(args[index + 1]) || (!marks && (index + 3 >= args.Length ||
                !int.TryParse(args[index + 2], NumberStyles.None, CultureInfo.InvariantCulture, out fps) || fps < 1 || fps > 60 ||
                !double.TryParse(args[index + 3], NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) ||
                !(seconds > 0 && seconds <= 600))))
            {
                Reject($"{Argument} expects a directory name followed by 'marks' or by fps (1–60) and seconds (0–600].");
                return;
            }

            Camera camera = Camera.main;
            if (camera == null)
            {
                Reject($"{Argument} requires the main camera.");
                return;
            }
            ExcavationTool tool = marks && !wheelProbe ? camera.GetComponentInParent<ExcavationTool>() : null;
            if (marks && !wheelProbe && (tool == null || tool.ProbeCaptureSeconds < 0))
            {
                Debug.LogError($"{Argument} marks requires a profile C dig probe with timed captures.");
                return;
            }

            try
            {
                string directory = Path.Combine(root, "captures", args[index + 1]);
                if (!SaveManager.IsDirectDirectoryPath(directory))
                    throw new IOException("Capture directory must stay inside the save root and cannot use links.");
                Directory.CreateDirectory(directory);
                if (marks && wheelProbe)
                {
                    owner.StartCoroutine(Capture(directory, 1, 1d, null, quitWhenDone: true));
                    return;
                }
                if (marks)
                {
                    owner.StartCoroutine(CaptureMarks(directory, tool, FixPose(camera, site, freezePlayer: true)));
                    return;
                }
                Action releasePose = null;
                if (Array.IndexOf(args, FixedArgument) >= 0 && Array.IndexOf(args, "-atlantisFpsAt") < 0)
                    releasePose = FixPose(camera, site, Array.IndexOf(args, "-atlantisFpsProbe") < 0);
                owner.StartCoroutine(Capture(directory, fps, seconds, releasePose, quitWhenDone: wheelProbe || quitWhenDone));
            }
            catch (Exception error) when (IsCaptureError(error))
            {
                Reject($"[GameViewCapture] {error.Message}");
            }

            void Reject(string message)
            {
                Debug.LogError(message);
                if (wheelProbe || quitWhenDone)
                    Application.Quit(1);
            }
        }

        private static bool IsDirectoryName(string name) => !string.IsNullOrEmpty(name) &&
            name.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-');

        private static bool IsCaptureError(Exception error) => error is IOException || error is UnauthorizedAccessException ||
            error is ArgumentException || error is NotSupportedException || error is System.Security.SecurityException ||
            error is UnityException;

        internal static string PrepareMarks(string[] args, string root)
        {
            int index = Array.IndexOf(args, Argument);
            if (!SceneArgument.RequestsCaptureMarks(args))
                return null;
            if (root == null || index != Array.LastIndexOf(args, Argument) || !IsDirectoryName(args[index + 1]))
                throw new ArgumentException($"{Argument} marks requires a directory name and an isolated save root.");
            string directory = Path.Combine(root, "captures", args[index + 1]);
            if (!SaveManager.IsDirectDirectoryPath(directory))
                throw new IOException("Capture directory must stay inside the save root and cannot use links.");
            Directory.CreateDirectory(directory);
            return directory;
        }

        private static Action FixPose(Camera camera, ExcavationSite site, bool freezePlayer)
        {
            CharacterController controller = camera.GetComponentInParent<CharacterController>();
            if (site == null || controller == null || !controller.TryGetComponent(out FirstPersonLook look) ||
                !controller.TryGetComponent(out PlayerSwimController swim) || !controller.TryGetComponent(out PlayerVitals vitals))
                throw new ArgumentException($"{FixedArgument} requires an excavation player and grid.");

            string[] args = Environment.GetCommandLineArgs();
            int dig = Array.IndexOf(args, "-atlantisDigProbe");
            ExcavationToolKind kind = dig >= 0 && dig + 1 < args.Length ? args[dig + 1] switch
            {
                "vacuum" => ExcavationToolKind.Vacuum,
                "jet" => ExcavationToolKind.Jet,
                "drill" => ExcavationToolKind.Drill,
                _ => ExcavationToolKind.Shovel
            } : ExcavationToolKind.Shovel;
            Vector3 target = site.transform.position + ExcavationTool.ProbeOffset(kind, site.UsesArcadeMasks);
            const float pitch = 78f;
            float eyeHeight = site.UsesArcadeMasks ? 2.3f : 1.85f;
            if (site.IsOceanPatch)
            {
                var tool = controller.GetComponent<ExcavationTool>();
                target = tool != null && tool.HasDigProbe ? tool.ProbePoint :
                    site.transform.position + new Vector3(8f, 0f, 8f);
                if (site.TryGroundHeight(target, out float ground))
                    target.y = ground;
                if (dig >= 0 && dig + 1 < args.Length && args[dig + 1] == "sweep")
                    eyeHeight = 9.5f;
            }
            Vector3 eye = target + Vector3.up * eyeHeight - Vector3.forward * (eyeHeight / Mathf.Tan(pitch * Mathf.Deg2Rad));
            look.SetView(0f, pitch);
            bool controllerEnabled = controller.enabled;
            controller.enabled = false;
            controller.transform.position += eye - camera.transform.position;
            controller.enabled = controllerEnabled;
            if (!freezePlayer)
                return null; // The frame-rate probe freezes the player after recording this pose.

            bool lookEnabled = look.enabled, swimEnabled = swim.enabled, wasFrozen = vitals.FreezeVitals;
            look.enabled = swim.enabled = false;
            vitals.FreezeVitals = true;
            return () =>
            {
                if (look != null) look.enabled = lookEnabled;
                if (swim != null) swim.enabled = swimEnabled;
                if (vitals != null) vitals.FreezeVitals = wasFrozen;
            };
        }

        private static IEnumerator CaptureMarks(string directory, ExcavationTool tool, Action releasePose)
        {
            var endOfFrame = new WaitForEndOfFrame();
            int last = -1, written = 0;
            bool wasRunningInBackground = Application.runInBackground;
            Application.runInBackground = true;
            tool.SetProbeInitialCapturePending(true);
            try
            {
                while (tool != null && last < 20)
                {
                    yield return endOfFrame;
                    if (tool == null || (!tool.HasDigProbe && tool.ProbeCaptureSeconds == last))
                        break;
                    int mark = tool.ProbeCaptureSeconds;
                    if (mark <= last)
                        continue;
                    if (!TryWriteFrame(Path.Combine(directory, $"{tool.ActiveTool.kind.ToString().ToLowerInvariant()}_{mark:D2}s.png")))
                        yield break;
                    if (mark == 0)
                        tool.SetProbeInitialCapturePending(false);
                    last = mark;
                    written++;
                }
                Debug.Log($"[GameViewCapture] marks={written}/5 directory={directory}");
                if (last == 20 && tool != null && tool.HasPendingDigProbe)
                    yield return null; // Give the probe an Update after the last mark's terrain publish.
            }
            finally
            {
                if (tool != null)
                    tool.SetProbeInitialCapturePending(false);
                Application.runInBackground = wasRunningInBackground;
                releasePose?.Invoke();
            }
        }

        private static IEnumerator Capture(string directory, int fps, double seconds, Action releasePose, bool quitWhenDone)
        {
            var endOfFrame = new WaitForEndOfFrame();
            int total = (int)Math.Ceiling(fps * seconds), written = 0, slot = 0;
            double start = -1;
            bool completed = false;
            try
            {
                while (slot < total)
                {
                    yield return endOfFrame;
                    double now = Time.realtimeSinceStartupAsDouble;
                    if (start < 0)
                        start = now;
                    double elapsed = now - start;
                    if (elapsed >= seconds && written > 0)
                        break;
                    int due = Math.Min(total - 1, (int)(elapsed * fps));
                    if (due < slot)
                        continue;
                    if (!TryWriteFrame(Path.Combine(directory, $"frame_{due:D6}.png")))
                        yield break;
                    written++;
                    slot = due + 1;
                }
                Debug.Log($"[GameViewCapture] frames={written}/{total} fps={fps} directory={directory}");
                completed = written > 0;
            }
            finally
            {
                releasePose?.Invoke();
                if (quitWhenDone)
                    Application.Quit(completed ? 0 : 1);
            }
        }

        internal static bool TryWriteFrame(string path)
        {
            Texture2D frame = null;
            try
            {
                frame = ScreenCapture.CaptureScreenshotAsTexture();
                byte[] png = frame.EncodeToPNG();
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                file.Write(png, 0, png.Length);
                return true;
            }
            catch (Exception error) when (IsCaptureError(error))
            {
                Debug.LogError($"[GameViewCapture] {error.Message}");
                return false;
            }
            finally
            {
                if (frame != null)
                    UnityEngine.Object.Destroy(frame);
            }
        }
    }
}
