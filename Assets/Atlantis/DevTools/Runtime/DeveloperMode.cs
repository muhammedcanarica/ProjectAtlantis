using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Atlantis.Persistence;
using Atlantis.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Atlantis.DevTools
{
    [DefaultExecutionOrder(-100)]
    internal sealed class DeveloperMode : MonoBehaviour
    {
        private static readonly Color PanelColor = new(0.11f, 0.15f, 0.18f, 1f);
        private static readonly Color Orange = new(1f, 0.74f, 0.43f, 1f);
        private static readonly Color Teal = new(0.52f, 0.92f, 0.87f, 1f);
        private DevSession session;
        private DevTab tab;
        private Vector2 scroll;
        private DevCommand confirmation;
        private bool automation;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            string[] args = Environment.GetCommandLineArgs();
            bool requested = DevLaunchOptions.Requested(args);
            SaveManager.ConfigureDeveloperAutomation(requested);
            var host = new GameObject("DeveloperMode");
            DontDestroyOnLoad(host);
            var mode = host.AddComponent<DeveloperMode>();
            if (!requested)
                return;
            mode.automation = true;
            if (!DevLaunchOptions.TryParse(args, out var options, out string error))
            {
                mode.FailStartup(error);
                return;
            }
            Application.runInBackground = true;
            mode.StartCoroutine(mode.RunStartup(options));
        }

        private IEnumerator RunStartup(DevLaunchOptions options)
        {
            // SaveManager.Start restores the world after Awake/sceneLoaded. The optional
            // -atlantisScene switch may replace the initial scene before that Start runs.
            yield return null;
            string requestedScene = SceneArgument.Parse(options.Args);
            if (!string.IsNullOrEmpty(requestedScene))
            {
                float deadline = Time.realtimeSinceStartup + 10f;
                while (SceneManager.GetActiveScene().name != requestedScene && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (SceneManager.GetActiveScene().name != requestedScene)
                {
                    FailStartup($"scene did not load: {requestedScene}");
                    yield break;
                }
                yield return null;
            }

            if (!BindSession() || !session.CanStartAutomation)
            {
                const string reason = "an initialized scene and a valid isolated -atlantisSaveRoot are required";
                foreach (string id in options.Commands)
                    LogCommand(id, DevResult.Failed(reason));
                FailStartup(reason);
                yield break;
            }

            bool allPassed = true;
            foreach (string id in options.Commands)
            {
                DevResult result;
                try
                {
                    result = session.RunAutomation(id);
                }
                catch (Exception error)
                {
                    Debug.LogException(error, this);
                    result = DevResult.Failed(error.Message);
                }
                if (result.Success && session is { IsMeasuringRide: true } measuring)
                {
                    while (session == measuring && measuring.IsMeasuringRide)
                        yield return null;
                    result = measuring.RideMeasurementResult ?? DevResult.Failed("scene changed during the dig measurement");
                }
                LogCommand(id, result);
                allPassed &= result.Success;
            }
            if (!allPassed)
            {
                FailStartup("one or more commands failed");
                yield break;
            }

            if (options.Tab.HasValue)
            {
                tab = options.Tab.Value;
                if (!TryOpen())
                {
                    FailStartup("the developer panel could not open");
                    yield break;
                }
                Debug.Log($"[DevMode] panel={tab.ToString().ToLowerInvariant()} ok", this);
            }

            // -atlantisDevPerf <seconds>: frame-time sample after the commands (the FPS probe disables saves, so it cannot run with them).
            int perfIndex = Array.IndexOf(options.Args, "-atlantisDevPerf");
            if (perfIndex >= 0)
            {
                if (perfIndex + 1 >= options.Args.Length || !float.TryParse(options.Args[perfIndex + 1],
                        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float seconds) ||
                    seconds < 1f || seconds > 300f)
                {
                    FailStartup("-atlantisDevPerf requires 1-300 seconds");
                    yield break;
                }
                for (int warm = 0; warm < 30; warm++)
                    yield return null;
                var frames = new System.Collections.Generic.List<float>((int)(seconds * 1200f));
                long gcStart = GC.CollectionCount(0);
                float end = Time.realtimeSinceStartup + seconds;
                while (Time.realtimeSinceStartup < end)
                {
                    yield return null;
                    frames.Add(Time.unscaledDeltaTime);
                }
                frames.Sort();
                float total = 0f;
                foreach (float frame in frames)
                    total += frame;
                int count = frames.Count;
                float worst1 = 0f;
                int slow = Math.Max(1, count / 100);
                for (int i = count - slow; i < count; i++)
                    worst1 += frames[i];
                Debug.Log(System.FormattableString.Invariant(
                    $"[DevMode] perf seconds={seconds:0} frames={count} avgFps={count / total:0.0} onePercentLowFps={slow / worst1:0.0} p99FrameMs={frames[Math.Min(count - 1, (int)(count * 0.99f))] * 1000f:0.00} gcCollections={GC.CollectionCount(0) - gcStart}"), this);
                Application.Quit(0);
                yield break;
            }

            if (options.Capture)
            {
                if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null ||
                    (Application.isEditor && Application.isBatchMode))
                {
                    FailStartup("panel capture requires a rendered game view");
                    yield break;
                }
                session.StartCapture(options.Args);
            }
            else if (!options.Tab.HasValue)
                Application.Quit(0);
        }

        private void LogCommand(string id, DevResult result)
        {
            string message = $"[DevMode] command={id} {(result.Success ? "ok" : "failed")}: {result.Message}";
            Debug.Log(message, this);
        }

        private void FailStartup(string error)
        {
            Debug.LogError($"[DevMode] {error}", this);
            Application.Quit(1);
        }

        private void OnEnable() => SceneManager.activeSceneChanged += OnSceneChanged;

        private void OnDisable()
        {
            SceneManager.activeSceneChanged -= OnSceneChanged;
            ReleaseSession();
        }

        private void OnSceneChanged(Scene previous, Scene next) => ReleaseSession();

        private void ReleaseSession()
        {
            Close();
            session?.RestorePlayer();
            session = null;
        }

        private void Update()
        {
            session?.UpdateRideMeasurement();
            if (Keyboard.current?.f10Key.wasPressedThisFrame != true)
                return;
            if (session?.Input != null && session.Input.Menu == PlayerMenu.Developer)
                Close();
            else
                TryOpen();
        }

        internal bool TryOpen()
        {
            if (!BindSession())
                return false;
            return session.Input.TryOpenMenu(PlayerMenu.Developer, close: () => confirmation = null);
        }

        private bool BindSession()
        {
            if (session?.Input == null)
            {
                Scene scene = SceneManager.GetActiveScene();
                var input = FindObjectsByType<PlayerInputReader>(FindObjectsSortMode.None)
                    .FirstOrDefault(reader => reader.gameObject.scene == scene && reader.isActiveAndEnabled);
                if (input == null)
                    return false;
                session = new DevSession(input, automation);
            }
            return true;
        }

        internal static void ArriveAtBoatAfter(AsyncOperation load)
        {
            DeveloperMode mode = FindFirstObjectByType<DeveloperMode>();
            if (mode != null)
                mode.StartCoroutine(mode.ArriveAtBoat(load));
        }

        private IEnumerator ArriveAtBoat(AsyncOperation load)
        {
            yield return load;
            yield return null;
            if (BindSession() && session.Enabled)
                session.Boat();
        }

        internal void Close()
        {
            if (session?.Input != null)
                session.Input.CloseMenu(PlayerMenu.Developer);
        }

        private void OnGUI()
        {
            if (session?.Input == null || session.Input.Menu != PlayerMenu.Developer)
                return;

            int previousDepth = GUI.depth;
            Color previousColor = GUI.color;
            bool previousEnabled = GUI.enabled;
            GUI.depth = -200;
            float width = Mathf.Min(650f, Screen.width - 28f);
            float height = Mathf.Min(590f, Screen.height - 28f);
            var rect = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
            GUI.color = PanelColor;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Orange;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 3f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUILayout.BeginArea(new Rect(rect.x + 12f, rect.y + 12f, rect.width - 24f, rect.height - 24f));
            GUILayout.BeginHorizontal();
            GUILayout.Label("Geliştirici Paneli", GUI.skin.box);
            if (GUILayout.Button("Kapat · F10 / Esc", GUILayout.Width(145f)))
                Close();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            foreach (var entry in DevSession.Tabs)
            {
                GUI.color = entry.Tab == tab ? Teal : Color.white;
                if (GUILayout.Button(entry.Label) && entry.Tab != tab)
                {
                    tab = entry.Tab;
                    scroll = Vector2.zero;
                    confirmation = null;
                    GUI.FocusControl(null);
                }
            }
            GUILayout.EndHorizontal();
            GUI.color = Orange;
            if (!session.Enabled)
                GUILayout.Label(session.IsIsolated ? "İzole kayıt yazılamıyor — geliştirici modu kapalı" :
                    session.SaveRoot == null ? "İzole kayıt bulunamadı — geliştirici modu kapalı" :
                    "Gerçek kayıt — geliştirici modu kapalı", GUI.skin.box);
            else if (automation)
                GUILayout.Label("Salt okunur test oturumu", GUI.skin.box);
            GUI.color = Color.white;

            scroll = GUILayout.BeginScrollView(scroll);
            DrawTab();
            GUILayout.EndScrollView();
            GUI.color = Teal;
            GUILayout.Label(session.Message ?? " ", GUI.skin.label);
            GUILayout.EndArea();
            GUI.color = previousColor;
            GUI.enabled = previousEnabled;
            GUI.depth = previousDepth;
        }

        private void DrawTab()
        {
            switch (tab)
            {
                case DevTab.Economy:
                    GUILayout.Label($"Bakiye · {session.BalanceText}");
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Özel tutar", GUILayout.Width(78f));
                    GUI.enabled = session.Enabled;
                    session.Amount = GUILayout.TextField(session.Amount, 10);
                    GUI.enabled = true;
                    GUILayout.EndHorizontal();
                    break;
                case DevTab.Player:
                    DrawPlayerControls();
                    break;
                case DevTab.Save:
                    GUILayout.Label(session.SaveRoot ?? "Kayıt dizini yok", GUI.skin.box);
                    break;
            }

            string group = null;
            foreach (var command in session.Commands)
            {
                if (command.Category != tab)
                    continue;
                if (command.Group != group)
                {
                    group = command.Group;
                    GUILayout.Label(session.CreatureSummary(group), GUI.skin.box);
                }
                DrawCommand(command);
            }
        }

        private void DrawPlayerControls()
        {
            foreach (var toggle in session.Toggles)
            {
                GUI.enabled = session.CanSet(toggle);
                bool current = toggle.Read();
                bool selected = GUILayout.Toggle(current, toggle.Label);
                if (current != selected)
                    session.TrySet(toggle, selected);
            }
            GUI.enabled = session.Enabled && session.HasSwim;
            GUILayout.Label($"Yüzme hızı · ×{session.Speed:0.0}");
            float speed = GUILayout.HorizontalSlider(session.Speed, 0.5f, 5f);
            if (speed != session.Speed)
                session.SetSpeed(speed);
            GUI.enabled = true;
            GUILayout.Label("Noclip · yüzme kontrolleriyle uç, Space / Ctrl ile yüksel veya alçal.");
        }

        private void DrawCommand(DevCommand command)
        {
            GUI.enabled = session.CanRun(command);
            bool confirming = confirmation == command;
            GUI.color = confirming ? Orange : Color.white;
            if (GUILayout.Button(confirming ? $"Emin misin? · {command.Label}" : command.Label))
            {
                if (!confirming && command.Confirm?.Invoke() == true)
                    confirmation = command;
                else
                {
                    session.TryRun(command, confirming);
                    confirmation = null;
                }
            }
            GUI.color = Color.white;
            GUI.enabled = true;
        }
    }

    internal sealed class DevLaunchOptions
    {
        private const string PanelArgument = "-atlantisDevPanel";
        private const string CommandArgument = "-atlantisDevCommand";
        internal const string WhaleCaptureArgument = "-atlantisWhaleCapture";
        internal const string ShipCaptureArgument = "-atlantisShipCapture";
        internal const string DiggerCaptureArgument = "-atlantisDiggerCapture";

        private DevLaunchOptions(string[] args, DevTab? tab, List<string> commands, bool capture)
        {
            Args = args;
            Tab = tab;
            Commands = commands;
            Capture = capture;
        }

        internal string[] Args { get; }
        internal DevTab? Tab { get; }
        internal IReadOnlyList<string> Commands { get; }
        internal bool Capture { get; }

        internal static bool Requested(string[] args) =>
            args.Any(arg => IsArgument(arg, PanelArgument) || IsArgument(arg, CommandArgument) ||
                arg == WhaleCaptureArgument || arg == ShipCaptureArgument || arg == DiggerCaptureArgument);

        internal static bool TryParse(string[] args, out DevLaunchOptions options, out string error)
        {
            options = null;
            error = null;
            DevTab? tab = null;
            var commands = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                bool panel = IsArgument(arg, PanelArgument);
                if (!panel && !IsArgument(arg, CommandArgument))
                    continue;
                if (arg.IndexOf('=') >= 0 || i + 1 >= args.Length ||
                    string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith("-", StringComparison.Ordinal))
                {
                    error = $"{arg} requires a separate value.";
                    return false;
                }
                string value = args[++i];
                if (!panel)
                    commands.Add(value);
                else
                {
                    DevTab? selected = value switch
                    {
                        "economy" => DevTab.Economy,
                        "creatures" => DevTab.Creatures,
                        "player" => DevTab.Player,
                        "world" => DevTab.World,
                        "save" => DevTab.Save,
                        _ => null
                    };
                    if (tab.HasValue || !selected.HasValue)
                    {
                        error = $"{PanelArgument} expects one tab: economy, creatures, player, world or save.";
                        return false;
                    }
                    tab = selected;
                }
            }

            int capture = Array.IndexOf(args, SceneArgument.CaptureArgument);
            bool whaleCapture = Array.IndexOf(args, WhaleCaptureArgument) >= 0 || Array.IndexOf(args, ShipCaptureArgument) >= 0 ||
                Array.IndexOf(args, DiggerCaptureArgument) >= 0;
            if (whaleCapture && (tab.HasValue || !SceneArgument.RequestsCaptureMarks(args)))
            {
                error = $"{WhaleCaptureArgument} and {ShipCaptureArgument} require -atlantisCapture <directory> marks without an open panel.";
                return false;
            }
            if (!whaleCapture && SceneArgument.RequestsCaptureMarks(args))
            {
                error = "developer capture expects a directory name, fps and seconds, not marks.";
                return false;
            }
            // The delivery spelling uses 'shot' as an optional marker. Preserve the
            // existing GameViewCapture contract and forward all other flags untouched.
            if (capture >= 0 && capture + 2 < args.Length && args[capture + 2] == "shot")
                args = args.Where((_, index) => index != capture + 2).ToArray();

            options = new DevLaunchOptions(args, tab, commands, capture >= 0);
            return true;
        }

        private static bool IsArgument(string arg, string name) =>
            arg != null && (arg == name || arg.StartsWith(name + "=", StringComparison.Ordinal));
    }
}
