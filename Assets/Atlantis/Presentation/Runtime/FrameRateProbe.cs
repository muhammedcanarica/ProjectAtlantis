using System;
using System.Globalization;
using Atlantis.Player;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Atlantis.Presentation
{
    // Opt-in standalone measurement: -atlantisFpsProbe <seconds> logs average FPS, 1% low and p99 frame time.
    [DefaultExecutionOrder(400)]
    public sealed class FrameRateProbe : MonoBehaviour
    {
        private const float WarmUpSeconds = 3f;
        private const double DigReportWaitSeconds = 5d;
        private const string PoseArgument = "-atlantisFpsAt";
        private const float MaximumHeightAboveWater = 2f;
        private const float PositionTolerance = 0.01f;
        private const float RotationTolerance = 0.1f;

        private float duration;
        private float elapsed;
        private float[] frameTimes;
        private int count;
        // Render counters; a player build that does not expose them reports n/a.
        private ProfilerRecorder drawCalls, batches, gcAllocated;
        private double drawCallTotal, batchTotal, gcAllocatedTotal;
        private string[] arguments;
        private Camera view;
        private ExcavationTool digTool;
        private ExcavationSite measuredSite;
        private BoatSedimentProcessor sedimentProbe;
        private double meshMsAtStart, colliderMsAtStart;
        private bool samplingFinished;
        private double quitDeadline;
        private PlayerVitals monitoredPlayer;
        private bool originallyFrozen;
        private PlayerInputReader playerInput;
        private PlayerSwimController playerSwim;
        private bool inputWasEnabled;
        private bool swimWasEnabled;
        private Vector3 initialCameraPosition;
        private int gcAtStart = -1;
        private long managedAllocationsAtStart;
        private long peakManagedHeapBytes;
        private int slowFrames;
        private float startupStall;
        private Quaternion initialCameraRotation;
        // CPU/GPU frame time from FrameTimingManager; needs "Frame Timing Stats" in the build, otherwise n/a.
        private readonly FrameTiming[] timing = new FrameTiming[1];
        private double cpuTotal, gpuTotal;
        private int timingCount, gpuCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartFromCommandLine()
        {
            string[] args = Environment.GetCommandLineArgs();
            float seconds = ParseSeconds(args);
            if (seconds <= 0f && ExcavationTool.RequestsRegionDigProbe(args))
                seconds = 10f;
            if (seconds <= 0f)
                return;

            // With -atlantisScene the measured scene is the one loaded next, not the first build scene.
            string scene = SceneArgument.Parse(args);
            if (scene != null && SceneManager.GetActiveScene().name != scene)
            {
                void Loaded(Scene loaded, LoadSceneMode mode)
                {
                    if (loaded.name != scene)
                        return;
                    SceneManager.sceneLoaded -= Loaded;
                    Create(args, seconds);
                }
                SceneManager.sceneLoaded += Loaded;
                return;
            }
            Create(args, seconds);
        }

        private static void Create(string[] args, float seconds)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            // The player pauses when unfocused; a measurement must not depend on window focus.
            Application.runInBackground = true;
            var probe = new GameObject("Frame Rate Probe").AddComponent<FrameRateProbe>();
            DontDestroyOnLoad(probe.gameObject);
            probe.arguments = args;
            probe.duration = seconds;
            probe.frameTimes = new float[Mathf.CeilToInt(seconds * 1000f)];
        }

        public static float ParseSeconds(string[] args)
        {
            if (SceneArgument.RequestsCaptureMarks(args))
                return 0f;
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "-atlantisFpsProbe" &&
                    float.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds) &&
                    seconds > 0f && seconds <= 600f)
                    return seconds;
            }

            return 0f;
        }

        public static bool TryParsePose(string[] args, out Vector3 position, out Vector2 angles) =>
            TryParsePose(args, PoseArgument, out position, out angles);

        public static bool TryParsePose(string[] args, string argument, out Vector3 position, out Vector2 angles)
        {
            position = default;
            angles = default;
            int index = Array.IndexOf(args, argument);
            if (index < 0 || index + 1 >= args.Length || Array.LastIndexOf(args, argument) != index ||
                string.IsNullOrEmpty(args[index + 1]))
                return false;

            string[] parts = args[index + 1].Split(',');
            if (parts.Length != 5)
                return false;

            var values = new float[5];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) ||
                    float.IsNaN(values[i]) || float.IsInfinity(values[i]))
                    return false;
            }

            position = new Vector3(values[0], values[1], values[2]);
            angles = new Vector2(values[3], values[4]);
            return true;
        }

        private void Start()
        {
            // SaveManager restores the normal spawn before the probe applies an optional pose.
            if (arguments == null)
                return;

            if (Array.IndexOf(arguments, PoseArgument) >= 0 && !TryApplyPose())
                return;

            view = Camera.main;
            if (view == null)
            {
                Abort("A main camera is required.");
                return;
            }
            var playerTool = view.GetComponentInParent<ExcavationTool>();
            bool regionProbe = ExcavationTool.RequestsRegionDigProbe(arguments);
            measuredSite = regionProbe ? playerTool?.RegionProbeSite : playerTool?.HomeSite;
            if (regionProbe && measuredSite == null)
            {
                Abort("The region dig probe requires a valid region and an isolated save root.");
                return;
            }
            if (regionProbe && Array.IndexOf(arguments, PoseArgument) < 0)
            {
                Vector3 probePose = playerTool.ProbePoint + new Vector3(0f, 5f, -2.5f);
                if (!TryPlacePlayer(probePose, new Vector2(0f, 65f)))
                {
                    Abort("The default dig viewing position is blocked. Use -atlantisFpsAt to supply a clear pose.");
                    return;
                }
            }
            if (Array.IndexOf(arguments, "-atlantisDigProbe") >= 0)
                digTool = playerTool;
            if (Array.IndexOf(arguments, SceneArgument.SedimentProbeArgument) >= 0)
                sedimentProbe = FindFirstObjectByType<BoatSedimentProcessor>();

            monitoredPlayer = view.GetComponentInParent<PlayerVitals>();
            if (monitoredPlayer != null)
            {
                originallyFrozen = monitoredPlayer.FreezeVitals;
                monitoredPlayer.FreezeVitals = true;
                monitoredPlayer.Respawned += PlayerRelocated;
                monitoredPlayer.ReturnedToCheckpoint += PlayerRelocated;
                if (monitoredPlayer.TryGetComponent(out playerInput))
                {
                    inputWasEnabled = playerInput.enabled;
                    playerInput.enabled = false;
                }
                if (monitoredPlayer.TryGetComponent(out playerSwim))
                {
                    swimWasEnabled = playerSwim.enabled;
                    playerSwim.enabled = false;
                }
            }

            // Diagnostics only: -atlantisProbeDisable TypeA,TypeB switches those components off to bisect a cost.
            int disable = Array.IndexOf(arguments, "-atlantisProbeDisable");
            if (disable >= 0 && disable + 1 < arguments.Length)
            {
                string[] types = arguments[disable + 1].Split(',');
                foreach (MonoBehaviour behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                    if (Array.IndexOf(types, behaviour.GetType().Name) >= 0)
                        behaviour.enabled = false;
            }

            drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            gcAllocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            initialCameraPosition = view.transform.position;
            initialCameraRotation = view.transform.rotation;
            Vector3 euler = initialCameraRotation.eulerAngles;
            Debug.Log(FormattableString.Invariant($"[FrameRateProbe] CameraPosition={initialCameraPosition.x:F3},{initialCameraPosition.y:F3},{initialCameraPosition.z:F3} yaw={euler.y:F3} pitch={Mathf.DeltaAngle(0f, euler.x):F3} roll={Mathf.DeltaAngle(0f, euler.z):F3}"));
        }

        private bool TryApplyPose()
        {
            if (!TryParsePose(arguments, out Vector3 position, out Vector2 angles))
            {
                Abort("Invalid -atlantisFpsAt. Expected x,y,z,yawDeg,pitchDeg.");
                return false;
            }

            if (!TryPlacePlayer(position, angles))
            {
                Abort("-atlantisFpsAt requires a clear position before the warning band, from 30 m below sea level to 2 m above it.");
                return false;
            }
            return true;
        }

        // Moves the diver only to a clear, in-bounds underwater spot; returns false and leaves it untouched otherwise.
        public static bool TryPlacePlayer(Vector3 position, Vector2 angles)
        {
            WorldBoundary boundary = FindFirstObjectByType<WorldBoundary>();
            if (boundary == null || !boundary.TryGetComponent(out PlayerVitals player) || player.Vitals == null ||
                !boundary.TryGetComponent(out CharacterController controller) || !controller.enabled ||
                !boundary.TryGetComponent(out FirstPersonLook look) || !IsSafePose(boundary, player, controller, position))
                return false;

            controller.enabled = false;
            controller.transform.position = position;
            look.SetView(angles.x, angles.y);
            controller.enabled = true;
            return true;
        }

        private static bool IsSafePose(WorldBoundary boundary, PlayerVitals player, CharacterController controller, Vector3 position)
        {
            float depth = player.Vitals.Settings.waterSurfaceY - position.y;
            if (depth < -MaximumHeightAboveWater || depth > Mathf.Min(30f, player.Vitals.SafeDepth) ||
                !boundary.Contains(position, boundary.WarningDistance))
                return false;

            Vector3 center = position + controller.center;
            Vector3 axis = Vector3.up * (controller.height * 0.5f - controller.radius);
            if (!boundary.HasTerrainClearance(center - axis, controller.radius))
                return false;

            Physics.SyncTransforms();
            int mask = 0;
            for (int layer = 0; layer < 32; layer++)
                if (!Physics.GetIgnoreLayerCollision(controller.gameObject.layer, layer))
                    mask |= 1 << layer;
            foreach (Collider hit in Physics.OverlapCapsule(center - axis, center + axis, controller.radius,
                         mask, QueryTriggerInteraction.Ignore))
            {
                if (hit != controller)
                    return false;
            }
            return true;
        }

        // Average = frames / time; 1% low = inverse of the mean of the slowest 1% frame times (TDD §09).
        public static (float average, float onePercentLow) Summarize(float[] times, int count) =>
            Summarize(times, count, out _);

        public static (float average, float onePercentLow) Summarize(float[] times, int count, out float p99FrameMs)
        {
            p99FrameMs = 0f;
            if (count <= 0)
                return (0f, 0f);

            double total = 0;
            for (int i = 0; i < count; i++)
                total += times[i];

            var sorted = new float[count];
            Array.Copy(times, sorted, count);
            Array.Sort(sorted);
            // Nearest rank: ceil(0.99 * count), using a zero-based index.
            p99FrameMs = sorted[count - count / 100 - 1] * 1000f;
            int slowest = Math.Max(1, count / 100);
            double slowTotal = 0;
            for (int i = count - slowest; i < count; i++)
                slowTotal += sorted[i];

            return ((float)(count / total), (float)(slowest / slowTotal));
        }

        public static bool IsStationary(Vector3 initialPosition, Quaternion initialRotation,
            Vector3 position, Quaternion rotation) =>
            (position - initialPosition).sqrMagnitude <= PositionTolerance * PositionTolerance &&
            Quaternion.Angle(initialRotation, rotation) <= RotationTolerance;

        private void LateUpdate()
        {
            if (arguments == null)
                return;
            if (samplingFinished)
            {
                QuitAfterDigReport();
                return;
            }

            if (view == null || !view.isActiveAndEnabled || Camera.main != view ||
                !IsStationary(initialCameraPosition, initialCameraRotation, view.transform.position, view.transform.rotation))
            {
                Abort("The camera moved or changed during the measurement.");
                return;
            }

            // Scene-load frames (shader/pipeline creation, collider cooking) are reported, not measured, and do
            // not count towards the warm-up; otherwise a long load could push a second stall into the samples.
            if (elapsed < WarmUpSeconds && Time.unscaledDeltaTime > 0.25f)
            {
                startupStall += Time.unscaledDeltaTime;
                return;
            }
            elapsed += Time.unscaledDeltaTime;
            if (elapsed < WarmUpSeconds)
                return;

            if (gcAtStart < 0)
            {
                gcAtStart = GC.CollectionCount(0);
                managedAllocationsAtStart = GC.GetAllocatedBytesForCurrentThread();
                if (measuredSite != null)
                {
                    meshMsAtStart = MeshWorkMs(measuredSite);
                    colliderMsAtStart = measuredSite.TotalColliderMs;
                }
            }
            if (count == frameTimes.Length)
                Array.Resize(ref frameTimes, frameTimes.Length * 2);
            if (Time.unscaledDeltaTime > 0.05f)
            {
                slowFrames++;
                Debug.Log($"[FrameRateProbe] slow frame {Time.unscaledDeltaTime * 1000f:0} ms at {elapsed - WarmUpSeconds:0.00} s");
            }
            frameTimes[count++] = Time.unscaledDeltaTime;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timing) == 1 && timing[0].cpuFrameTime > 0)
            {
                cpuTotal += timing[0].cpuFrameTime;
                timingCount++;
                // Some drivers report an occasional bogus GPU sample; only plausible values are averaged.
                if (timing[0].gpuFrameTime > 0 && timing[0].gpuFrameTime < 1000)
                {
                    gpuTotal += timing[0].gpuFrameTime;
                    gpuCount++;
                }
            }
            drawCallTotal += drawCalls.Valid ? drawCalls.LastValue : 0;
            batchTotal += batches.Valid ? batches.LastValue : 0;
            gcAllocatedTotal += gcAllocated.Valid ? gcAllocated.LastValue : 0;
            peakManagedHeapBytes = Math.Max(peakManagedHeapBytes, GC.GetTotalMemory(false));

            if (elapsed < WarmUpSeconds + duration)
                return;

            long mainThreadAllocated = GC.GetAllocatedBytesForCurrentThread() - managedAllocationsAtStart;
            var (average, low) = Summarize(frameTimes, count, out float p99FrameMs);
            string render = drawCalls.Valid && drawCallTotal > 0
                ? $" drawCalls={drawCallTotal / count:0} batches={batchTotal / count:0}"
                : " drawCalls=n/a";
            string gc = gcAllocated.Valid ? $" gcBytesPerFrame={gcAllocatedTotal / count:0}" :
                $" gcBytesPerFrame={(double)mainThreadAllocated / count:0} gcScope=mainThread";
            string times = timingCount > 0
                ? $" cpuMs={cpuTotal / timingCount:0.00} gpuMs={(gpuCount > 0 ? (gpuTotal / gpuCount).ToString("0.00") : "n/a")}"
                : " cpuMs=n/a gpuMs=n/a";
            string excavation = measuredSite != null ? FormattableString.Invariant(
                $" meshMsTotal={Math.Max(0, MeshWorkMs(measuredSite) - meshMsAtStart):F3} colliderMsTotal={Math.Max(0, measuredSite.TotalColliderMs - colliderMsAtStart):F3}") : string.Empty;
            Debug.Log($"[FrameRateProbe] {Screen.width}x{Screen.height} frames={count} avgFps={average:0.0} onePercentLowFps={low:0.0}{render}{times}{gc}{excavation} managedHeapBytes={GC.GetTotalMemory(false)} peakManagedHeapBytes={peakManagedHeapBytes} slowFrames50ms={slowFrames} startupStallMs={startupStall * 1000f:0} gcCollections={GC.CollectionCount(0) - gcAtStart} p99FrameMs={p99FrameMs.ToString("0.00", CultureInfo.InvariantCulture)}");
            samplingFinished = true;
            quitDeadline = Time.realtimeSinceStartupAsDouble + DigReportWaitSeconds;
            QuitAfterDigReport();
        }

        private static double MeshWorkMs(ExcavationSite site) => site.TotalRenderMeshMs;

        private void QuitAfterDigReport()
        {
            if (sedimentProbe != null && sedimentProbe.ProbeRunning)
                return;
            if (digTool != null && digTool.HasPendingDigProbe)
            {
                if (Time.realtimeSinceStartupAsDouble < quitDeadline)
                    return;
                Debug.LogWarning("[FrameRateProbe] Timed out waiting for the dig probe report.");
            }
            enabled = false;
            Application.Quit();
        }

        private void PlayerRelocated()
        {
            if (!samplingFinished)
                Abort("The player returned to a checkpoint during the measurement.");
        }

        private void Abort(string reason)
        {
            Debug.LogError($"[FrameRateProbe] {reason} Run invalid.");
            enabled = false;
            Application.Quit(1);
        }

        private void OnDisable()
        {
            drawCalls.Dispose();
            batches.Dispose();
            gcAllocated.Dispose();
            if (monitoredPlayer == null)
                return;
            monitoredPlayer.Respawned -= PlayerRelocated;
            monitoredPlayer.ReturnedToCheckpoint -= PlayerRelocated;
            monitoredPlayer.FreezeVitals = originallyFrozen;
            if (playerInput != null)
                playerInput.enabled = inputWasEnabled;
            if (playerSwim != null)
                playerSwim.enabled = swimWasEnabled;
            monitoredPlayer = null;
        }
    }
}
