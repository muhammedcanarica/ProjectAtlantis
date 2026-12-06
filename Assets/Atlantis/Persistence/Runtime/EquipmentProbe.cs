using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        private static readonly float[] Marks = { 0.16f, 0.58f, 1.15f, 2.07f, 3.2f };
        private static readonly string[] Names = { "shovel", "vacuum", "jet", "drill", "detector", "scanner", "magnet", "cutter", "winch" };

        // The growth flag counts as a probe request so a stray flag runs read-only and then fails instead of being ignored.
        internal static bool Requested(string[] args) => args.Any(arg => arg == Argument || arg == "-atlantisGrowthLevel" ||
            arg?.StartsWith(Argument + "=", StringComparison.Ordinal) == true);

        public static void TryStart(SaveManager owner, string[] args, PlayerInventory inventory, string root)
        {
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

            if (!TryParseGrowthLevel(args, playground, out int growthLevel, out string growthError))
            {
                Fail(growthError);
                return;
            }
            if (growthLevel > 0)
            {
                var crab = inventory.Content?.FindGrowth(ExcavationToolKind.Shovel);
                var snail = inventory.Content?.FindGrowth(ExcavationToolKind.Vacuum);
                if (crab?.At(growthLevel)?.prefab == null || snail?.At(growthLevel)?.prefab == null ||
                    SalvageWorld.Find(inventory.gameObject.scene)?.Economy is not OperationEconomy economy)
                {
                    Fail($"Creature growth level {growthLevel} is unavailable in this scene.");
                    return;
                }

                economy.Restore(new EconomySaveData
                {
                    upgrades = new[]
                    {
                        new UpgradeLevelSaveData { upgradeId = "upgrade.vacuum", level = 2 },
                        new UpgradeLevelSaveData { upgradeId = crab.id, level = growthLevel },
                        new UpgradeLevelSaveData { upgradeId = snail.id, level = growthLevel }
                    }
                });
                int appliedLevel = excavation.CreatureLevel(snail);
                if (appliedLevel != growthLevel || excavation.CreatureLevel(crab) != growthLevel)
                {
                    Fail($"Could not apply creature growth level {growthLevel}.");
                    return;
                }
                Debug.Log($"[EquipmentProbe] growthLevel={appliedLevel}");
            }

            try
            {
                string captures = GameViewCapture.PrepareMarks(args, root);
                if (root == null && Array.IndexOf(args, SceneArgument.CaptureArgument) >= 0)
                    throw new ArgumentException("Equipment captures require an isolated -atlantisSaveRoot.");
                owner.StartCoroutine(playground ? RunPlayground(inventory, mode, captures) :
                    Run(inventory, excavation, equipment, mode, captures));
            }
            catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException)
            {
                Fail(error.Message);
            }
        }

        internal static bool TryParseGrowthLevel(string[] args, bool playground, out int level, out string error)
        {
            level = 0;
            error = null;
            int index = Array.FindIndex(args, IsGrowthArgument);
            if (index < 0)
                return true;
            if (playground)
            {
                error = $"{GrowthArgument} is only supported by the Coral Gardens equipment probe.";
                return false;
            }
            if (args[index] == GrowthArgument && index + 1 < args.Length &&
                Array.FindLastIndex(args, IsGrowthArgument) == index &&
                int.TryParse(args[index + 1], out level) && level is >= 1 and <= 3)
                return true;

            error = $"Use {GrowthArgument} <1|2|3> once with the Coral Gardens equipment probe.";
            return false;

            static bool IsGrowthArgument(string arg) => arg == GrowthArgument ||
                arg?.StartsWith(GrowthArgument + "=", StringComparison.Ordinal) == true;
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
            int mode, string directory)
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
            Pose(player, look, eye, focus);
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
            bool success = selected switch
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
            if (success && (directory == null || mark == Marks.Length))
                Application.Quit();
            else
                Fail("The tool did not complete its Coral Gardens scenario.");
        }

        private static void Pose(PlayerInventory player, FirstPersonLook look, Vector3 eye, Vector3 focus)
        {
            Vector3 angles = Quaternion.LookRotation(focus - eye).eulerAngles;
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
}
