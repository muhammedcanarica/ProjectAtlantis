using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Atlantis.Persistence
{
    internal static class EquipmentProbe
    {
        private const string Argument = SceneArgument.EquipmentProbeArgument;
        private const string GrowthArgument = "-atlantisGrowthLevel";
        private const string PitchArgument = "-atlantisProbePitch";
        private const string GrowthChimeName = "Creature Growth"; // Procedural clip prepared by ExcavationEffects.Awake.
        internal const string GrowthAudioArgument = "-atlantisGrowthAudioProbe";
        private static readonly float[] Marks = { 0.16f, 0.58f, 1.15f, 2.07f, 3.2f };
        private static readonly string[] Names = { "shovel", "vacuum", "jet", "drill", "detector", "scanner", "magnet", "cutter", "winch" };

        // Stray options enter the read-only probe path and report an error.
        internal static bool Requested(string[] args) =>
            args.Any(arg => IsArgument(arg, Argument) || IsArgument(arg, PitchArgument)) || RequestsGrowthAudio(args) ||
            (!SedimentLoopProbe.Requested(args) && RequestsGrowthLevel(args));

        internal static bool RequestsGrowthAudio(string[] args) => Array.Exists(args, IsGrowthAudioArgument);
        internal static bool RequestsGrowthLevel(string[] args) => Array.Exists(args, IsGrowthArgument);

        internal static bool PitchConflictsWithStartPose(string[] args) =>
            Array.Exists(args, arg => arg?.StartsWith("-atlantisStartAt", StringComparison.Ordinal) == true);

        public static void TryStart(SaveManager owner, string[] args, PlayerInventory inventory, string root)
        {
            if (!TryParseGrowthAudio(args, out int audioLevel))
            {
                Fail($"Use {GrowthAudioArgument} <2|3> once, on its own or with {Argument} shovel.");
                return;
            }
            if (audioLevel > 0)
            {
                if (root == null || owner.LoadResult != SaveLoadResult.Missing ||
                    inventory.gameObject.scene.name != "Prototype_CoralGardens" ||
                    !inventory.TryGetComponent(out ExcavationTool crab))
                {
                    Fail($"{GrowthAudioArgument} requires fresh Coral Gardens and an isolated -atlantisSaveRoot.");
                    return;
                }
                owner.StartCoroutine(RunGrowthAudio(inventory, crab, audioLevel, root));
                return;
            }

            int index = Array.IndexOf(args, Argument);
            if (index < 0)
            {
                if (Requested(args))
                    Fail("Use -atlantisEquipmentProbe <tool>.");
                return;
            }

            int mode = index + 1 < args.Length ? Array.IndexOf(Names, args[index + 1]) : -1;
            bool playground = EquipmentPlayground.IsPlayground(inventory.gameObject.scene);
            if (mode < 0 || Array.LastIndexOf(args, Argument) != index ||
                Array.IndexOf(args, "-atlantisDigProbe") >= 0 || Array.IndexOf(args, "-atlantisFpsProbe") >= 0 ||
                Array.IndexOf(args, SceneArgument.SedimentProbeArgument) >= 0 ||
                (playground && Array.IndexOf(args, "-atlantisStartAt") >= 0) ||
                !inventory.TryGetComponent(out DiverEquipment equipment) ||
                !inventory.TryGetComponent(out ExcavationTool excavation) ||
                excavation.HomeSite == null || (!playground && !excavation.HomeSite.IsOceanPatch) ||
                (root != null && owner.LoadResult != SaveLoadResult.Missing))
            {
                Fail("Use a fresh Equipment_Playground or Coral Gardens session and one tool: " + string.Join(", ", Names));
                return;
            }

            if (!TryParseGrowthLevel(args, out int growthLevel, out string growthError))
            {
                Fail(growthError);
                return;
            }
            if (growthLevel > 0 && playground)
            {
                Fail($"{GrowthArgument} requires a Coral Gardens probe.");
                return;
            }
            if (!TryParsePitch(args, out float? pitch))
            {
                Fail($"Use {PitchArgument} <0–90 degrees> once.");
                return;
            }
            // -atlantisStartAt would replace the camera pose after the probe sets its pitch.
            if (pitch.HasValue && (playground || mode > (int)ExcavationToolKind.Vacuum ||
                PitchConflictsWithStartPose(args)))
            {
                Fail($"{PitchArgument} requires the Coral Gardens shovel or vacuum probe without -atlantisStartAt.");
                return;
            }
            if (growthLevel > 0)
            {
                string error = ApplyGrowthLevel(inventory, excavation, growthLevel);
                if (error != null)
                {
                    Fail(error);
                    return;
                }
                Debug.Log($"[EquipmentProbe] growthLevel={growthLevel}");
            }

            try
            {
                string captures = GameViewCapture.PrepareMarks(args, root);
                if (root == null && Array.IndexOf(args, SceneArgument.CaptureArgument) >= 0)
                    throw new ArgumentException("Equipment captures require an isolated -atlantisSaveRoot.");
                owner.StartCoroutine(playground ? RunPlayground(inventory, mode, captures) :
                    Run(inventory, excavation, equipment, mode, captures, pitch));
            }
            catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException)
            {
                Fail(error.Message);
            }
        }

        internal static bool TryParseGrowthLevel(string[] args, out int level, out string error)
        {
            level = 0;
            error = null;
            int index = Array.FindIndex(args, IsGrowthArgument);
            if (index < 0)
                return true;
            if (args[index] == GrowthArgument && index + 1 < args.Length &&
                Array.FindLastIndex(args, IsGrowthArgument) == index &&
                int.TryParse(args[index + 1], out level) && level is >= 1 and <= 3)
                return true;

            error = $"Use {GrowthArgument} <1|2|3> once with a Coral Gardens equipment or sediment probe.";
            return false;
        }

        internal static bool TryParsePitch(string[] args, out float? pitch)
        {
            pitch = null;
            int index = Array.FindIndex(args, IsPitchArgument);
            if (index < 0)
                return true;
            if (args[index] != PitchArgument || index + 1 >= args.Length ||
                Array.FindLastIndex(args, IsPitchArgument) != index ||
                !float.TryParse(args[index + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float degrees) ||
                !(degrees is >= 0f and <= 90f))
                return false;
            pitch = degrees;
            return true;
        }

        internal static bool TryParseGrowthAudio(string[] args, out int level)
        {
            level = 0;
            int index = Array.FindIndex(args, IsGrowthAudioArgument);
            if (index < 0)
                return true;
            if (args[index] != GrowthAudioArgument || index + 1 >= args.Length ||
                Array.FindLastIndex(args, IsGrowthAudioArgument) != index ||
                !int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out level) ||
                level is < 2 or > 3)
                return false;

            int equipment = Array.FindIndex(args, arg => IsArgument(arg, Argument));
            return !RequestsGrowthLevel(args) && !SedimentLoopProbe.Requested(args) &&
                !Array.Exists(args, arg => IsPitchArgument(arg) || IsArgument(arg, "-atlantisDigProbe") ||
                    IsArgument(arg, "-atlantisFpsProbe") || IsArgument(arg, "-atlantisFpsAt") ||
                    IsArgument(arg, SceneArgument.CaptureArgument)) &&
                !PitchConflictsWithStartPose(args) && !SceneArgument.RequestsWheelProbe(args) &&
                (equipment < 0 || (args[equipment] == Argument && equipment + 1 < args.Length &&
                    args[equipment + 1] == "shovel" && Array.FindLastIndex(args, arg => IsArgument(arg, Argument)) == equipment));
        }

        private static bool IsGrowthAudioArgument(string arg) => IsArgument(arg, GrowthAudioArgument);
        private static bool IsGrowthArgument(string arg) => IsArgument(arg, GrowthArgument);
        private static bool IsPitchArgument(string arg) => IsArgument(arg, PitchArgument);
        private static bool IsArgument(string arg, string option) => arg == option ||
            arg?.StartsWith(option + "=", StringComparison.Ordinal) == true;

        internal static string ApplyGrowthLevel(PlayerInventory inventory, ExcavationTool excavation, int level)
        {
            var crab = inventory.Content?.FindGrowth(ExcavationToolKind.Shovel);
            var snail = inventory.Content?.FindGrowth(ExcavationToolKind.Vacuum);
            if (crab?.At(level)?.prefab == null || snail?.At(level)?.prefab == null ||
                SalvageWorld.Find(inventory.gameObject.scene)?.Economy is not OperationEconomy economy)
                return $"Creature growth level {level} is unavailable in this scene.";

            economy.Restore(new EconomySaveData
            {
                upgrades = new[]
                {
                    new UpgradeLevelSaveData { upgradeId = "upgrade.vacuum", level = 2 },
                    new UpgradeLevelSaveData { upgradeId = crab.id, level = level },
                    new UpgradeLevelSaveData { upgradeId = snail.id, level = level }
                }
            });
            return excavation.CreatureLevel(snail) == level && excavation.CreatureLevel(crab) == level
                ? null : $"Could not apply creature growth level {level}.";
        }

        private static IEnumerator RunGrowthAudio(PlayerInventory player, ExcavationTool excavation, int level, string root)
        {
            var scene = player.gameObject.scene;
            var shop = scene.GetRootGameObjects().SelectMany(item => item.GetComponentsInChildren<BoatTerminal>())
                .FirstOrDefault(terminal => terminal.Kind == BoatTerminalKind.Shop);
            var listener = player.GetComponentInChildren<AudioListener>();
            var growth = player.Content.FindGrowth(ExcavationToolKind.Shovel);
            var target = growth?.At(level);
            var previous = growth?.At(level - 1);
            int rate = AudioSettings.outputSampleRate;
            if (shop == null || listener == null || !listener.isActiveAndEnabled || rate <= 0 ||
                target?.prefab == null || previous?.prefab == null ||
                SalvageWorld.Find(scene)?.Economy is not OperationEconomy economy)
            {
                Fail("Growth audio requires an active listener, the Coral Gardens shop and both crab levels.");
                yield break;
            }
            AudioClip chime = Resources.FindObjectsOfTypeAll<AudioClip>().FirstOrDefault(clip => clip.name == GrowthChimeName);
            if (chime == null || chime.channels != 1)
            {
                Fail("The excavation effects did not prepare the mono Creature Growth chime.");
                yield break;
            }

            economy.Restore(new EconomySaveData
            {
                balance = target.price,
                upgrades = new[] { new UpgradeLevelSaveData { upgradeId = growth.id, level = level - 1 } }
            });
            if (!excavation.SelectForEquipmentProbe(ExcavationToolKind.Shovel) ||
                excavation.ActiveTool?.kind != ExcavationToolKind.Shovel)
            {
                Fail("Could not equip the crab before purchasing growth.");
                yield break;
            }

            Application.runInBackground = true;
            var look = player.GetComponent<FirstPersonLook>();
            var vitals = player.GetComponent<PlayerVitals>();
            vitals.FreezeVitals = true;
            player.GetComponent<PlayerSwimController>().enabled = false;
            player.GetComponent<PlayerInputReader>().enabled = false;
            look.enabled = false;
            // Stay in shop range with the listener above water so the underwater bed cannot mask silence.
            Vector3 focus = shop.transform.position + Vector3.up * 0.8f;
            Vector3 eye = focus + Vector3.right;
            eye.y = vitals.Vitals.Settings.waterSurfaceY + 0.1f;
            Pose(player, look, eye, focus);

            const float seconds = 1.5f;
            var capture = listener.gameObject.AddComponent<GrowthAudioCapture>();
            try
            {
                // Let the initial equip and audio graph settle before the measured purchase.
                yield return new WaitForSecondsRealtime(0.35f);
                capture.Begin(Mathf.RoundToInt(rate * seconds));
                // Capture a short lead-in and timestamp the purchase on the same DSP clock as the samples.
                yield return new WaitForSecondsRealtime(0.1f);
                double purchaseDspTime = AudioSettings.dspTime;
                EconomyResult result = shop.BuyGrowth(player, growth, level);
                if (result != EconomyResult.Success)
                {
                    Fail($"Could not buy crab growth level {level}: {result}.");
                    yield break;
                }
                // Allow the final DSP block to arrive while retaining exactly 1.5 seconds of samples.
                double deadline = Time.realtimeSinceStartupAsDouble + seconds + 0.25d;
                while (!capture.Complete && Time.realtimeSinceStartupAsDouble < deadline)
                    yield return null;

                string error = capture.Save(root, rate, chime, purchaseDspTime);
                if (error != null)
                    Fail(error);
                else
                    Application.Quit();
            }
            finally
            {
                UnityEngine.Object.Destroy(capture);
            }
        }

        private static IEnumerator RunPlayground(PlayerInventory player, int mode, string directory)
        {
            Application.runInBackground = true;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            int mark = 0;
            bool captureFailed = false;
            try
            {
                var run = new EquipmentPlaygroundRun(player, keyboard, mouse, directory == null ? null : Capture);
                yield return run.Run(mode, reset: false);
                bool completed = run.Completed && !captureFailed && (directory == null || mark == Marks.Length);
                Debug.Log($"[EquipmentProbe] scene={EquipmentPlayground.SceneName} tool={Names[mode]} " +
                    $"success={completed} marks={mark} player={player.transform.position}");
                if (completed)
                    Application.Quit();
                else
                    Fail(run.Failure ?? "The requested capture marks were incomplete.");
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
            }

            void Capture(float time)
            {
                if (captureFailed || mark == Marks.Length || time < Marks[mark])
                    return;
                captureFailed = !GameViewCapture.TryWriteFrame(
                    Path.Combine(directory, $"playground_{Names[mode]}_{mark + 1:00}.png"));
                if (!captureFailed)
                    mark++;
            }
        }

        private static IEnumerator Run(PlayerInventory player, ExcavationTool excavation, DiverEquipment equipment,
            int mode, string directory, float? pitch)
        {
            SalvageWorld world = SalvageWorld.Find(player.gameObject.scene);
            ExcavationSite site = excavation.HomeSite;
            DiverTool selected = mode < 4 ? DiverTool.Excavation : (DiverTool)(mode - 3);
            if (!equipment.Allows(selected))
            {
                mode = 0;
                selected = DiverTool.Excavation;
            }
            Vector3 focus, eye;
            CuttableBarrier barrier = null;
            SalvageObject anchor = null;
            var end = new WaitForEndOfFrame();
            Application.runInBackground = true;
            if (selected == DiverTool.Excavation)
            {
                var kind = (ExcavationToolKind)mode;
                if (!excavation.SelectForEquipmentProbe(kind, previewLockedVacuum: true))
                {
                    Fail("Could not equip excavation tool.");
                    yield break;
                }
                kind = excavation.ActiveTool.kind;
                mode = (int)kind;
                focus = site.transform.position + (kind switch
                {
                    ExcavationToolKind.Shovel => new Vector3(3.25f, 0f, 3.25f),
                    ExcavationToolKind.Vacuum => new Vector3(6.25f, 0f, 7.25f),
                    ExcavationToolKind.Jet => new Vector3(9.25f, 0f, 8.25f),
                    _ => new Vector3(13.25f, 0f, 10.25f)
                });
                if (site.TryGroundHeight(focus, out float y))
                    focus.y = y;
                eye = focus + new Vector3(0f, 1.73f, -0.85f);
                if (pitch.HasValue)
                {
                    eye = focus - Quaternion.Euler(pitch.Value, 0f, 0f) * Vector3.forward * Vector3.Distance(eye, focus);
                    // Low pitches keep a standing eye height instead of skimming the sand.
                    eye.y = Mathf.Max(eye.y, focus.y + 1.2f);
                }
            }
            else if (selected == DiverTool.Cutter)
            {
                barrier = UnityEngine.Object.FindObjectsByType<CuttableBarrier>(FindObjectsSortMode.None)
                    .FirstOrDefault(item => item.Id == "barrier.merchant_hold.grate");
                if (barrier == null)
                {
                    Fail("Could not find the merchant hold grate. Regenerate Coral Gardens.");
                    yield break;
                }
                focus = barrier.transform.position;
                eye = focus + barrier.transform.forward * 1.78f + Vector3.up * 0.24f;
            }
            else
            {
                string id = selected switch
                {
                    DiverTool.Detector => "salvage.cache.old_coin",
                    DiverTool.Scanner => "salvage.cache.small_chest",
                    DiverTool.Magnet => "salvage.equipment.scrap.01",
                    _ => "salvage.equipment.anchor"
                };
                SalvageObject target = world.FindObject(id);
                if (target == null)
                {
                    Fail($"Could not find {id}. Regenerate Coral Gardens.");
                    yield break;
                }
                if (selected == DiverTool.Winch)
                {
                    anchor = target;
                    // The first LateUpdate can move the anchor after SaveManager starts this probe.
                    yield return end;
                    Physics.SyncTransforms();
                }
                focus = target.TryGetComponent(out BuriedExcavationObject buried)
                    ? buried.DetectorPosition : target.GetComponent<Collider>().bounds.center;
                eye = focus + (selected switch
                {
                    DiverTool.Winch => new Vector3(0f, 0.8f, -3.25f),
                    DiverTool.Magnet => new Vector3(0f, 0.99f, 2.94f),
                    _ => new Vector3(0f, 1.45f, -2.5f)
                });
            }

            equipment.Select(selected);
            var look = player.GetComponent<FirstPersonLook>();
            player.GetComponent<PlayerVitals>().FreezeVitals = true;
            player.GetComponent<PlayerSwimController>().enabled = false;
            player.GetComponent<PlayerInputReader>().enabled = false;
            look.enabled = false;
            Pose(player, look, eye, focus, pitch);
            if (pitch.HasValue)
                Debug.Log(FormattableString.Invariant($"[EquipmentProbe] pitch={look.Pitch}"));
            Debug.Log(FormattableString.Invariant($"[EquipmentProbe] tool={Names[mode]} point={focus.x:F2},{focus.y:F2},{focus.z:F2}"));
            if (anchor == null)
                yield return end;
            else
            {
                Transform view = player.GetComponentInChildren<Camera>().transform;
                if (!Physics.Raycast(view.position, view.forward, out RaycastHit hit, DiverEquipment.TowAttachRange,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    hit.collider.GetComponentInParent<SalvageObject>() != anchor)
                {
                    Fail($"Winch aim did not reach the anchor. First hit: {hit.collider?.name ?? "none"}.");
                    yield break;
                }
            }

            // Let startup and the newly positioned camera render before issuing the first measured use.
            const float warmupSeconds = 0.25f;
            double warmupDeadline = Time.realtimeSinceStartupAsDouble + warmupSeconds;
            float warmupMax = Time.unscaledDeltaTime;
            do
            {
                yield return end;
                warmupMax = Mathf.Max(warmupMax, Time.unscaledDeltaTime);
            }
            while (Time.realtimeSinceStartupAsDouble < warmupDeadline);

            Vector3 anchorBeforeRetreat = default;
            bool reposed = false, digWorked = false, jetWorked = false;
            void Dug(ExcavationToolDefinition definition, DigOutcome outcome, Vector3 point) => digWorked = true;
            excavation.Dug += Dug;
            if (selected == DiverTool.Excavation)
                excavation.SetEquipmentProbeUse(true);
            else
                equipment.SetProbeUse(true);

            var frames = new List<float>(1024);
            float elapsed = 0f;
            int mark = 0;
            int captureFrames = 0;
            bool capturedLastFrame = false;
            bool levelView = pitch is < 20f;
            bool activeCapturePending = directory != null && pitch.HasValue && !levelView;
            try
            {
                // A press queued at end of frame needs the next Update to attempt attachment.
                if (anchor != null)
                    yield return null;
                while (elapsed < 3.65f)
                {
                    if (anchor != null && !reposed && elapsed >= 0.7f)
                    {
                        if (equipment.Towed != anchor)
                        {
                            Fail("Winch did not keep the anchor attached before retreat.");
                            yield break;
                        }
                        anchorBeforeRetreat = anchor.transform.position;
                        reposed = true;
                        Pose(player, look, eye + Vector3.back * 1.45f, equipment.RopeEnd);
                    }
                    yield return end;
                    float dt = Time.unscaledDeltaTime;
                    elapsed += dt;
                    // Readback and PNG encoding happen after rendering and inflate the next frame's delta.
                    if (capturedLastFrame)
                        captureFrames++;
                    else if (dt > 0f)
                        frames.Add(dt);
                    capturedLastFrame = false;
                    jetWorked |= excavation.IsWorking;
                    if (activeCapturePending && (mode == (int)ExcavationToolKind.Shovel
                            ? excavation.ShovelProgress is >= ShovelStroke.BiteProgress and < 1f
                            : excavation.IsSuctionActive))
                    {
                        if (!GameViewCapture.TryWriteFrame(Path.Combine(directory, $"{Names[mode]}_active.png")))
                        {
                            Fail("Could not write the active tool capture.");
                            yield break;
                        }
                        activeCapturePending = false;
                        capturedLastFrame = true;
                    }
                    if (directory != null && mark < Marks.Length && elapsed >= Marks[mark])
                    {
                        if (!GameViewCapture.TryWriteFrame(Path.Combine(directory, $"{Names[mode]}_{mark + 1:00}.png")))
                        {
                            Fail("Could not write game-camera capture.");
                            yield break;
                        }
                        mark++;
                        capturedLastFrame = true;
                    }
                }
            }
            finally
            {
                excavation.Dug -= Dug;
                excavation.SetEquipmentProbeUse(false);
                equipment.SetProbeUse(false);
            }

            float moved = reposed && anchor != null ? Vector3.Distance(anchorBeforeRetreat, anchor.transform.position) : 0f;
            float signal = player.GetComponent<DiverInstruments>().DetectorStrength;
            bool capturesComplete = directory == null || mark == Marks.Length;
            bool success = levelView ? capturesComplete : selected switch
            {
                DiverTool.Detector => signal > 0f,
                DiverTool.Scanner => equipment.Contacts.Count > 0,
                DiverTool.Magnet => equipment.MagnetCollections > 0,
                DiverTool.Cutter => barrier != null && barrier.Opened,
                DiverTool.Winch => reposed && equipment.Towed == anchor && moved > 0.3f,
                _ => digWorked || (excavation.ActiveTool.kind == ExcavationToolKind.Jet && jetWorked)
            };
            if (frames.Count == 0)
            {
                Fail("No frame timings were collected outside capture frames.");
                yield break;
            }
            float firstUse = frames[0];
            frames.Sort();
            float p99 = frames[Mathf.CeilToInt(frames.Count * 0.99f) - 1];
            int slowest = Mathf.Max(1, Mathf.CeilToInt(frames.Count * 0.01f));
            float low = slowest / frames.Skip(frames.Count - slowest).Sum();
            Debug.Log(FormattableString.Invariant(
                $"[EquipmentProbe] tool={Names[mode]} success={success} marks={mark} frames={frames.Count} avgFps={frames.Count / frames.Sum():F1} onePercentLowFps={low:F1} p99FrameMs={p99 * 1000f:F2} warmupMaxMs={warmupMax * 1000f:F2} firstUseFrameMs={firstUse * 1000f:F2} captureFramesExcluded={captureFrames} signal={signal:F2} contacts={equipment.Contacts.Count} collected={equipment.MagnetCollections} cut={barrier?.Progress ?? 0f:F2} towedMetres={moved:F2}"));
            if (activeCapturePending)
                Fail("The tool did not reach an active bite or suction for capture.");
            else if (success && capturesComplete)
                Application.Quit();
            else
                Fail("The tool did not complete its Coral Gardens scenario.");
        }

        private static void Pose(PlayerInventory player, FirstPersonLook look, Vector3 eye, Vector3 focus, float? pitch = null)
        {
            Vector3 angles = Quaternion.LookRotation(focus - eye).eulerAngles;
            if (pitch.HasValue)
                look.SetViewForEquipmentProbe(angles.y, pitch.Value);
            else
                look.SetView(angles.y, Mathf.DeltaAngle(0f, angles.x));
            CharacterController controller = player.GetComponent<CharacterController>();
            bool enabled = controller.enabled;
            controller.enabled = false;
            player.transform.position += eye - player.GetComponentInChildren<Camera>().transform.position;
            controller.enabled = enabled;
            Physics.SyncTransforms();
        }

        private static void Fail(string reason)
        {
            Debug.LogError($"[EquipmentProbe] {reason}");
            Application.Quit(1);
        }
    }

    // Added only to the listener during the probe, upstream of the OS session volume.
    internal sealed class GrowthAudioCapture : MonoBehaviour
    {
        private const int MaxChannels = 8;
        private const double NoiseFloor = 0.003; // Linear RMS, about -50 dBFS.
        private const double MinChimeCorrelation = 0.7;
        private float[] samples;
        private int frames, channels, written;
        private double firstSampleDspTime;

        internal bool Complete
        {
            get
            {
                int count = Volatile.Read(ref written);
                return count > 0 && count == frames * channels;
            }
        }

        internal void Begin(int frameCount)
        {
            frames = frameCount;
            Volatile.Write(ref samples, new float[frameCount * MaxChannels]);
        }

        private void OnAudioFilterRead(float[] data, int channelCount)
        {
            float[] buffer = Volatile.Read(ref samples);
            if (buffer == null || channelCount is < 1 or > MaxChannels)
                return;
            if (channels == 0)
            {
                channels = channelCount;
                firstSampleDspTime = AudioSettings.dspTime;
            }
            if (channels != channelCount)
                return;

            int offset = written;
            int count = Math.Min(data.Length, frames * channels - offset);
            if (count > 0)
            {
                Array.Copy(data, 0, buffer, offset, count);
                Volatile.Write(ref written, offset + count);
            }
        }

        internal string Save(string root, int rate, AudioClip chime, double purchaseDspTime)
        {
            if (!Complete)
                return "The AudioListener did not supply 1.5 s of mixed audio. Check that Unity audio is enabled.";

            int count = frames * channels;
            int window = Math.Max(1, rate / 100); // 10 ms RMS windows for audible duration.
            double peak = 0d, energy = 0d;
            int audibleFrames = 0;
            for (int frame = 0; frame < frames; frame += window)
            {
                int windowFrames = Math.Min(window, frames - frame);
                int end = (frame + windowFrames) * channels;
                double windowEnergy = 0d;
                for (int i = frame * channels; i < end; i++)
                {
                    double sample = samples[i];
                    peak = Math.Max(peak, Math.Abs(sample));
                    windowEnergy += sample * sample;
                }
                energy += windowEnergy;
                if (windowEnergy > NoiseFloor * NoiseFloor * windowFrames * channels)
                    audibleFrames += windowFrames;
            }
            int purchaseFrame = (int)Math.Round((purchaseDspTime - firstSampleDspTime) * rate);
            int onset = FindChime(samples, frames, channels, rate, chime, purchaseFrame, out double correlation);
            double onsetMs = onset < 0 ? -1d : (onset - purchaseFrame) * 1000d / rate;
            Debug.Log(FormattableString.Invariant(
                $"[EquipmentProbe] growthAudio peak={peak:F6} rms={Math.Sqrt(energy / count):F6} onsetMs={onsetMs:F1} chimeCorrelation={correlation:F3} durationAboveNoiseMs={audibleFrames * 1000d / rate:F1}"));

            string directory = Path.Combine(root, "captures");
            try
            {
                if (!SaveManager.IsDirectDirectoryPath(directory))
                    throw new IOException("Capture directory must stay inside the save root and cannot use links.");
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "growth_audio.wav");
                using var writer = new BinaryWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write));
                int blockAlign = channels * sizeof(short);
                int dataSize = count * sizeof(short);
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + dataSize);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1); // PCM
                writer.Write((short)channels);
                writer.Write(rate);
                writer.Write(rate * blockAlign);
                writer.Write((short)blockAlign);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(dataSize);
                for (int i = 0; i < count; i++)
                    writer.Write((short)Mathf.Clamp(Mathf.RoundToInt(samples[i] * 32768f), short.MinValue, short.MaxValue));
            }
            catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException)
            {
                return $"Could not write growth audio WAV: {error.Message}";
            }
            return onset < 0 ? "The mixed audio did not contain an audible Creature Growth chime after the purchase." : null;
        }

        internal static int FindChime(float[] mixed, int frameCount, int channels, int rate, AudioClip chime,
            int purchaseFrame, out double bestCorrelation)
        {
            bestCorrelation = 0d;
            var clipSamples = new float[chime.samples];
            if (!chime.GetData(clipSamples, 0))
                return -1;

            // Match the first 400 ms, including all four notes. Resample the template to the capture clock.
            // The notes and their main overtones are below 2.2 kHz, so use a sample stride near 8 kHz.
            int stride = Math.Max(1, rate / 8000);
            int templateFrames = Math.Min(rate * 2 / 5, Mathf.FloorToInt(chime.length * rate));
            var reference = new float[templateFrames / stride];
            double referenceEnergy = 0d;
            for (int i = 0; i < reference.Length; i++)
            {
                double sourceFrame = i * stride * (double)chime.frequency / rate;
                int left = (int)sourceFrame;
                reference[i] = Mathf.LerpUnclamped(clipSamples[left], clipSamples[Math.Min(left + 1, clipSamples.Length - 1)],
                    (float)(sourceFrame - left));
                referenceEnergy += reference[i] * (double)reference[i];
            }

            var mono = new float[frameCount];
            for (int frame = 0; frame < mono.Length; frame++)
            {
                for (int channel = 0; channel < channels; channel++)
                    mono[frame] += mixed[frame * channels + channel];
                mono[frame] /= channels;
            }

            int onset = -1;
            int step = Math.Max(1, stride / 2);
            double minMatch = NoiseFloor * Math.Sqrt(referenceEnergy * reference.Length);
            // Search the lead-in too: a chime already playing before the purchase must not count as its feedback.
            for (int start = 0; start <= frameCount - templateFrames; start += step)
            {
                double dot = 0d, signalEnergy = 0d;
                for (int i = 0; i < reference.Length; i++)
                {
                    double value = mono[start + i * stride];
                    dot += value * reference[i];
                    signalEnergy += value * value;
                }
                if (dot <= minMatch)
                    continue;
                double correlation = dot / Math.Sqrt(signalEnergy * referenceEnergy);
                if (correlation > bestCorrelation)
                {
                    bestCorrelation = correlation;
                    onset = start;
                }
            }
            return bestCorrelation >= MinChimeCorrelation && onset >= purchaseFrame - step ? onset : -1;
        }
    }
}
