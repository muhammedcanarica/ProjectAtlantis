#if UNITY_EDITOR || ATLANTIS_ART05_REVIEW
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Atlantis.Persistence;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace Atlantis.Presentation
{
    // Windows review entry point. Drives the same input bindings as the interactive menu.
    internal sealed class CharacterSelectionEvidence : MonoBehaviour
    {
        private const string Argument = "-atlantisArt05Review";
        private string output, mode;
        private int requestedWidth, requestedHeight;
        private Mouse pointer;
        private Gamepad gamepad;
        private Keyboard keyboard;
        private bool recording, failed;
        private int frame;
        private ReviewAudio audio;
        private double recordingStarted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, Argument);
            if (index == -1)
                return;

            string live = Path.Combine(Application.persistentDataPath, "saves");
            if (index + 4 >= args.Length || !Path.IsPathFullyQualified(args[index + 1]) ||
                Array.IndexOf(args, "-atlantisSaveRoot") < 0 || SaveManager.ResolveSaveRoot(args, live) == null ||
                !int.TryParse(args[index + 3], out int width) || !int.TryParse(args[index + 4], out int height))
            {
                Debug.LogError("[ART05 review] Requires an absolute output, review mode, dimensions, and an isolated save root.");
                Application.Quit(6);
                return;
            }

            var worker = new GameObject("ART05 Review").AddComponent<CharacterSelectionEvidence>();
            DontDestroyOnLoad(worker.gameObject);
            worker.output = args[index + 1];
            worker.mode = args[index + 2];
            worker.requestedWidth = width;
            worker.requestedHeight = height;
            worker.StartCoroutine(worker.Run());
        }

        private IEnumerator Run()
        {
            Application.logMessageReceived += OnLog;
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = mode == "video" ? 24 : -1;
            Screen.SetResolution(requestedWidth, requestedHeight, FullScreenMode.Windowed);
            Directory.CreateDirectory(output);

            Check(CheckPrivateDesktop(out string desktop), $"Private desktop, UOI_IO=0: {desktop}");
            Check(SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 &&
                SystemInfo.graphicsDeviceVendorID != 0 && SystemInfo.graphicsDeviceVendorID != 0x1414,
                $"D3D11 hardware: {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsMemorySize} MB");
            if (failed)
                yield break;

            yield return new WaitForSecondsRealtime(1.5f);
            if ((Screen.width != requestedWidth || Screen.height != requestedHeight) && ResizePrivateWindow())
                yield return new WaitForSecondsRealtime(0.75f);
            Check(Screen.width == requestedWidth && Screen.height == requestedHeight,
                $"backbuffer {Screen.width}x{Screen.height}, requested {requestedWidth}x{requestedHeight}");
            var menu = FindAnyObjectByType<CinematicCharacterSelection>();
            Check(menu != null, "CharacterSelection booted");
            if (failed)
                yield break;
            Check(menu.Stages.All(stage => stage.Target != null && stage.Target.IsCreated() && stage.Rig.avatar.isValid),
                $"two Generic avatars, RTs {string.Join(" / ", menu.Stages.Select(stage => $"{stage.Target.width}x{stage.Target.height}"))}");
            if (failed)
                yield break;

            if (mode == "preview")
            {
                yield return Screenshot("Initial");
                Application.Quit();
                yield break;
            }

            if (mode == "profile")
            {
                yield return Profile(menu);
                yield break;
            }

            if (mode is "remember" or "remember-explorer")
            {
                bool reef = mode == "remember";
                string expected = reef ? "nerisi-reef-keeper" : "nerisi-explorer";
                Check(menu.SelectedIndex == (reef ? 1 : 0) && SaveManager.ReadCharacterPreference() == expected,
                    $"{expected} restored from the last confirmed choice");
                Application.Quit(failed ? 7 : 0);
                yield break;
            }

            pointer = InputSystem.AddDevice<Mouse>("ART05 Review Mouse");
            gamepad = InputSystem.AddDevice<Gamepad>("ART05 Review Gamepad");
            keyboard = InputSystem.AddDevice<Keyboard>("ART05 Review Keyboard");

            if (mode == "video")
            {
                Directory.CreateDirectory(Path.Combine(output, "Frames"));
                recording = true;
                recordingStarted = Time.realtimeSinceStartupAsDouble;
                audio = new ReviewAudio();
                AttachAudio();
                StartCoroutine(Record());
            }

            var stageCamera = menu.Stages[0].GetComponentInChildren<Camera>();
            var composite = menu.GetComponentInChildren<UnityEngine.UI.RawImage>();
            float initialDistance = stageCamera.transform.localPosition.z;
            yield return new WaitForSecondsRealtime(0.68f);
            PointerAt(0.255f, 0.53f);
            yield return new WaitForSecondsRealtime(0.57f);
            Check(menu.FocusedIndex == 0 && stageCamera.transform.localPosition.z < initialDistance - 0.05f &&
                composite.material.GetVector("_SideFade").y > 0.75f, "mouse hover moves explorer camera and dims the reef");
            yield return Click(0.255f, 0.53f);
            yield return new WaitForSecondsRealtime(0.46f);
            Check(menu.SelectedIndex == 0 && Playing(menu.Stages[0], NerisiClip.Wave), "mouse chose Keşifçi and Wave plays");
            yield return new WaitForSecondsRealtime(mode == "video" ? 1.08f : 2.18f);
            if (mode != "video")
                yield return Screenshot("Kesifci");

            bool explorer = mode == "explorer";
            if (!explorer)
            {
                yield return GamepadPress(GamepadButton.DpadRight);
                Check(menu.FocusedIndex == 1, "gamepad d-pad focuses Mercan Bekçisi");
                yield return new WaitForSecondsRealtime(0.64f);
                yield return GamepadPress(GamepadButton.South);
                yield return new WaitForSecondsRealtime(0.43f);
                Check(menu.SelectedIndex == 1 && Playing(menu.Stages[1], NerisiClip.Cheer),
                    "gamepad changed selection to Mercan Bekçisi and Cheer plays");
                yield return new WaitForSecondsRealtime(mode == "video" ? 1.18f : 2.04f);
                if (mode != "video")
                    yield return Screenshot("Mercan_Bekcisi");
            }

            if (mode != "video")
            {
                yield return KeyboardPress(Key.Escape);
                yield return new WaitForSecondsRealtime(1.05f);
                Check(menu.IsLanding && menu.Stages.All(stage => stage.Target == null),
                    "Escape returns to title and releases both render textures");
                yield return KeyboardPress(Key.Enter);
                yield return new WaitForSecondsRealtime(0.38f);
                Check(!menu.IsLanding && menu.Stages.All(stage => stage.Target != null) &&
                    menu.SelectedIndex == (explorer ? 0 : 1), "Enter reopened picker with the last choice and both previews");
            }

            yield return KeyboardPress(Key.DownArrow);
            Check(menu.FocusedIndex == 2, "keyboard focused Start");
            yield return new WaitForSecondsRealtime(0.36f);
            var previews = menu.Stages;
            yield return KeyboardPress(Key.Enter);
            Check(menu.IsTransitioning, "Enter starts camera move and water transition");

            double timeout = Time.realtimeSinceStartupAsDouble + 40;
            SaveManager save = null;
            while (Time.realtimeSinceStartupAsDouble < timeout)
            {
                if (SceneManager.GetActiveScene().name == "Prototype_CoralGardens")
                    save = FindAnyObjectByType<SaveManager>();
                if (save != null && save.LoadResult.HasValue)
                    break;
                yield return null;
            }
            var player = FindAnyObjectByType<AtlanteanPlayerVisual>();
            var choice = explorer ? AtlanteanPlayerVisual.CharacterChoice.Nerisi : AtlanteanPlayerVisual.CharacterChoice.ReefKeeper;
            Check(save != null && save.LoadResult.HasValue && player != null && player.Selected == choice &&
                player.Character != null && player.Character.Rig.avatar.isValid,
                $"Coral Gardens initialized SaveManager and correct player Prefab ({choice})");
            Check(previews.All(stage => stage == null), "scene unload removed both stages");
            Check(SaveManager.ReadCharacterPreference() == (explorer ? "nerisi-explorer" : "nerisi-reef-keeper"),
                "confirmed character persisted under the isolated save root");
            if (mode == "video")
                AttachAudio();
            yield return new WaitForSecondsRealtime(1.18f);
            Check(FindAnyObjectByType<CharacterSelectionTransition>() == null, "water curtain released after reveal");
            if (mode == "video")
            {
                InputSystem.QueueStateEvent(gamepad, new GamepadState { rightStick = new Vector2(0.70f, 0.06f) });
                yield return new WaitForSecondsRealtime(0.79f);
                InputSystem.QueueStateEvent(gamepad, new GamepadState());
                yield return new WaitForSecondsRealtime(0.64f);
            }
            else
                yield return Screenshot("Coral_Gardens");

            recording = false;
            if (frame > 0)
            {
                audio.Write(Path.Combine(output, "MenuAudio.wav"));
                Debug.Log(FormattableString.Invariant($"[ART05 review] {frame} frames in {Time.realtimeSinceStartupAsDouble - recordingStarted:F2} seconds"));
            }
            Application.Quit(failed ? 7 : 0);
        }

        private IEnumerator Profile(CinematicCharacterSelection menu)
        {
            pointer = InputSystem.AddDevice<Mouse>("ART05 Review Mouse");
            yield return Click(0.742f, 0.54f);
            PointerAt(0.50f, 0.08f);
            yield return new WaitForSecondsRealtime(2.15f);
            Check(menu.SelectedIndex == 1, "profile runs with Mercan Bekçisi selected");

            var frameMs = new List<double>();
            var gpuMs = new List<double>();
            var mainMs = new List<double>();
            var timings = new FrameTiming[1];
            double until = Time.realtimeSinceStartupAsDouble + 7;
            while (Time.realtimeSinceStartupAsDouble < until)
            {
                FrameTimingManager.CaptureFrameTimings();
                yield return new WaitForEndOfFrame();
                frameMs.Add(Time.unscaledDeltaTime * 1000.0);
                if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
                {
                    if (timings[0].gpuFrameTime > 0)
                        gpuMs.Add(timings[0].gpuFrameTime);
                    if (timings[0].cpuMainThreadFrameTime > 0)
                        mainMs.Add(timings[0].cpuMainThreadFrameTime);
                }
            }

            int width = menu.Stages[0].Target.width, height = menu.Stages[0].Target.height;
            string Stats(List<double> data)
            {
                if (data.Count == 0)
                    return "0,,,,";
                data.Sort();
                return FormattableString.Invariant($"{data.Count},{data.Average():F3},{data[data.Count / 2]:F3},{data[Mathf.CeilToInt(data.Count * 0.95f) - 1]:F3},{data[^1]:F3}");
            }
            string report = $"width,height,previewWidth,previewHeight,metric,samples,meanMs,p50Ms,p95Ms,maxMs\r\n" +
                $"{Screen.width},{Screen.height},{width},{height},Frame,{Stats(frameMs)}\r\n" +
                $"{Screen.width},{Screen.height},{width},{height},GPU,{Stats(gpuMs)}\r\n" +
                $"{Screen.width},{Screen.height},{width},{height},CPU main,{Stats(mainMs)}\r\n";
            File.WriteAllText(Path.Combine(output, "Performance.csv"), report);
            Debug.Log("[ART05 review]\n" + report);
            yield return Screenshot("Layout");
            Application.Quit(failed ? 7 : 0);
        }

        private void PointerAt(float x, float y, bool pressed = false)
        {
            var point = new MouseState { position = new Vector2(Screen.width * x, Screen.height * y) };
            if (pressed)
                point = point.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(pointer, point);
        }

        private IEnumerator Click(float x, float y)
        {
            PointerAt(x, y, true);
            yield return null;
            PointerAt(x, y);
            yield return null;
        }

        private IEnumerator KeyboardPress(Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        private IEnumerator GamepadPress(GamepadButton button)
        {
            InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(button));
            yield return null;
            InputSystem.QueueStateEvent(gamepad, new GamepadState());
            yield return null;
        }

        private static bool Playing(CharacterSelectionStage stage, NerisiClip clip) =>
            stage.Rig.GetCurrentAnimatorStateInfo(0).fullPathHash == NerisiMotion.State(clip);

        private IEnumerator Screenshot(string name)
        {
            yield return new WaitForEndOfFrame();
            Texture2D image = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
            Destroy(image);
        }

        private void AttachAudio()
        {
            var listener = FindAnyObjectByType<AudioListener>();
            if (listener != null && !listener.TryGetComponent<AudioSource>(out _))
                listener.gameObject.AddComponent<ReviewAudioTap>().Buffer = audio;
        }

        private IEnumerator Record()
        {
            while (recording)
            {
                yield return new WaitForEndOfFrame();
                Texture2D image = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(output, "Frames", $"{frame++:D5}.jpg"), image.EncodeToJPG(89));
                Destroy(image);
            }
        }

        private void Check(bool condition, string description)
        {
            if (condition)
                Debug.Log($"[ART05 review] PASS {description}");
            else
                Debug.LogError($"[ART05 review] FAIL {description}");
        }

        private void OnLog(string message, string trace, LogType type)
        {
            if (type is not (LogType.Error or LogType.Exception or LogType.Assert) || failed)
                return;
            failed = true;
            Application.Quit(7);
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            if (pointer != null && pointer.added)
                InputSystem.RemoveDevice(pointer);
            if (gamepad != null && gamepad.added)
                InputSystem.RemoveDevice(gamepad);
            if (keyboard != null && keyboard.added)
                InputSystem.RemoveDevice(keyboard);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left, Top, Right, Bottom;
            public int Width => Right - Left;
            public int Height => Bottom - Top;
        }

        private delegate bool WindowVisitor(IntPtr window, IntPtr context);

        [DllImport("user32.dll")]
        private static extern bool EnumThreadWindows(uint thread, WindowVisitor visitor, IntPtr context);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder buffer, int capacity);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr window, out NativeRect rect);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

        private bool ResizePrivateWindow()
        {
            // A private desktop can share a smaller monitor mode. Resize only this process's window,
            // leaving the monitor and the active desktop untouched.
            IntPtr player = IntPtr.Zero;
            EnumThreadWindows(GetCurrentThreadId(), (window, _) =>
            {
                var name = new StringBuilder(64);
                GetClassName(window, name, name.Capacity);
                if (!name.ToString().StartsWith("UnityWndClass", StringComparison.Ordinal))
                    return true;
                player = window;
                return false;
            }, IntPtr.Zero);

            if (player == IntPtr.Zero || !GetClientRect(player, out var client) || !GetWindowRect(player, out var frame))
                return false;

            const uint keepPositionAndFocus = 0x0002 | 0x0004 | 0x0010;
            return SetWindowPos(player, IntPtr.Zero, 0, 0,
                requestedWidth + frame.Width - client.Width, requestedHeight + frame.Height - client.Height,
                keepPositionAndFocus);
        }

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")]
        private static extern IntPtr GetThreadDesktop(uint thread);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetUserObjectInformationW")]
        private static extern bool GetDesktopName(IntPtr handle, int index, StringBuilder value, uint length, out uint needed);
        [DllImport("user32.dll", EntryPoint = "GetUserObjectInformationW")]
        private static extern bool GetDesktopFlag(IntPtr handle, int index, out int value, uint length, out uint needed);

        internal static bool CheckPrivateDesktop(out string name)
        {
            name = "unsupported platform";
            if (Application.platform != RuntimePlatform.WindowsPlayer)
                return false;
            IntPtr handle = GetThreadDesktop(GetCurrentThreadId());
            var result = new StringBuilder(256);
            bool gotName = GetDesktopName(handle, 2, result, 512, out _);
            bool gotInput = GetDesktopFlag(handle, 6, out int input, 4, out _);
            name = $"{result} (input={input})";
            return gotName && gotInput && input == 0 && result.ToString().StartsWith("CodexSandboxDesktop", StringComparison.Ordinal);
        }
    }

    internal sealed class ReviewAudioTap : MonoBehaviour
    {
        internal ReviewAudio Buffer;
        private void OnAudioFilterRead(float[] mix, int channels) => Buffer?.Append(mix, channels);
    }

    internal sealed class ReviewAudio
    {
        private readonly List<short> stereo = new(48000 * 2 * 16);
        private readonly int sampleRate = AudioSettings.outputSampleRate;
        private bool hasSignal;

        internal void Append(float[] mix, int channels)
        {
            lock (stereo)
                for (int i = 0; i < mix.Length; i += channels)
                {
                    short left = ToPcm(mix[i]);
                    short right = ToPcm(mix[i + (channels > 1 ? 1 : 0)]);
                    stereo.Add(left);
                    stereo.Add(right);
                    hasSignal |= left != 0 || right != 0;
                }
        }

        internal void Write(string path)
        {
            short[] pcm;
            lock (stereo)
            {
                if (!hasSignal)
                {
                    Debug.LogWarning("[ART05 review] No audio signal was available from the audio device.");
                    return;
                }
                pcm = stereo.ToArray();
            }

            const short channels = 2, bits = 16;
            int bytes = pcm.Length * sizeof(short);
            using var writer = new BinaryWriter(File.Create(path));
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(bytes + 36);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write(channels);
            writer.Write(sampleRate);
            writer.Write(sampleRate * channels * sizeof(short));
            writer.Write((short)(channels * sizeof(short)));
            writer.Write(bits);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(bytes);
            foreach (short sample in pcm)
                writer.Write(sample);
            Debug.Log($"[ART05 review] Recorded {pcm.Length / channels} audio samples at {sampleRate} Hz.");
        }

        private static short ToPcm(float sample) => (short)(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue);
    }
}
#endif
