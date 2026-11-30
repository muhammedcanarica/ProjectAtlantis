using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Persistence
{
    internal static class EquipmentProbe
    {
        private const string Argument = SceneArgument.EquipmentProbeArgument;
        private static readonly float[] Marks = { 0.16f, 0.58f, 1.15f, 2.07f, 3.2f };
        private static readonly string[] Names = { "shovel", "vacuum", "jet", "drill", "detector", "scanner", "magnet", "cutter", "winch" };

        public static void TryStart(SaveManager owner, string[] args, PlayerInventory inventory, string root)
        {
            int index = Array.IndexOf(args, Argument);
            if (index < 0)
            {
                if (args.Any(arg => arg?.StartsWith(Argument + "=", StringComparison.Ordinal) == true))
                    Fail("Use -atlantisEquipmentProbe <tool>.");
                return;
            }

            int mode = index + 1 < args.Length ? Array.IndexOf(Names, args[index + 1]) : -1;
            if (mode < 0 || Array.LastIndexOf(args, Argument) != index ||
                Array.IndexOf(args, "-atlantisDigProbe") >= 0 || Array.IndexOf(args, "-atlantisFpsProbe") >= 0 ||
                Array.IndexOf(args, SceneArgument.SedimentProbeArgument) >= 0 ||
                !inventory.TryGetComponent(out DiverEquipment equipment) ||
                !inventory.TryGetComponent(out ExcavationTool excavation) || !excavation.HomeSite.IsOceanPatch ||
                (root != null && owner.LoadResult != SaveLoadResult.Missing))
            {
                Fail("Use a fresh Coral Gardens session and one tool: " + string.Join(", ", Names));
                return;
            }

            try
            {
                string captures = GameViewCapture.PrepareMarks(args, root);
                if (root == null && Array.IndexOf(args, SceneArgument.CaptureArgument) >= 0)
                    throw new ArgumentException("Equipment captures require an isolated -atlantisSaveRoot.");
                owner.StartCoroutine(Run(inventory, excavation, equipment, mode, captures));
            }
            catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException)
            {
                Fail(error.Message);
            }
        }

        private static IEnumerator Run(PlayerInventory player, ExcavationTool excavation, DiverEquipment equipment,
            int mode, string directory)
        {
            SalvageWorld world = SalvageWorld.Find();
            ExcavationSite site = excavation.HomeSite;
            DiverTool selected = mode < 4 ? DiverTool.Excavation : (DiverTool)(mode - 3);
            Vector3 focus, eye;
            CuttableBarrier barrier = null;
            SalvageObject anchor = null;
            if (selected == DiverTool.Excavation)
            {
                var kind = (ExcavationToolKind)mode;
                if (!excavation.SelectForEquipmentProbe(kind))
                {
                    Fail("Could not equip excavation tool.");
                    yield break;
                }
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
                    anchor = target;
                focus = target.TryGetComponent(out BuriedExcavationObject buried)
                    ? buried.DetectorPosition : target.GetComponent<Collider>().bounds.center;
                eye = focus + (selected switch
                {
                    DiverTool.Winch => new Vector3(0f, 0.77f, -3.3f),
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
            Application.runInBackground = true;
            Pose(player, look, eye, focus);
            Debug.Log(FormattableString.Invariant($"[EquipmentProbe] tool={Names[mode]} point={focus.x:F2},{focus.y:F2},{focus.z:F2}"));
            yield return null;

            Vector3 anchorStart = anchor != null ? anchor.transform.position : default;
            bool reposed = false, digWorked = false, jetWorked = false;
            void Dug(ExcavationToolDefinition definition, DigOutcome outcome, Vector3 point) => digWorked = true;
            excavation.Dug += Dug;
            if (selected == DiverTool.Excavation)
                excavation.SetEquipmentProbeUse(true);
            else
                equipment.SetProbeUse(true);

            var end = new WaitForEndOfFrame();
            var frames = new List<float>(1024);
            float elapsed = 0f;
            int mark = 0;
            try
            {
                while (elapsed < 3.65f)
                {
                    if (anchor != null && !reposed && elapsed >= 0.7f)
                    {
                        reposed = true;
                        Pose(player, look, eye + Vector3.back * 1.8f, anchor.transform.position);
                    }
                    yield return end;
                    float dt = Time.unscaledDeltaTime;
                    elapsed += dt;
                    if (elapsed >= 0.15f)
                        frames.Add(dt);
                    jetWorked |= excavation.IsWorking;
                    if (directory != null && mark < Marks.Length && elapsed >= Marks[mark])
                    {
                        if (!GameViewCapture.TryWriteFrame(Path.Combine(directory, $"{Names[mode]}_{mark + 1:00}.png")))
                        {
                            Fail("Could not write game-camera capture.");
                            yield break;
                        }
                        mark++;
                    }
                }
            }
            finally
            {
                excavation.Dug -= Dug;
                excavation.SetEquipmentProbeUse(false);
                equipment.SetProbeUse(false);
            }

            float moved = anchor != null ? Vector3.Distance(anchorStart, anchor.transform.position) : 0f;
            float signal = player.GetComponent<DiverInstruments>().DetectorStrength;
            bool success = selected switch
            {
                DiverTool.Detector => signal > 0f,
                DiverTool.Scanner => equipment.Contacts.Count > 0,
                DiverTool.Magnet => equipment.MagnetCollections > 0,
                DiverTool.Cutter => barrier != null && barrier.Opened,
                DiverTool.Winch => moved > 0.3f,
                _ => digWorked || (excavation.ActiveTool.kind == ExcavationToolKind.Jet && jetWorked)
            };
            frames.Sort();
            float p99 = frames[Mathf.CeilToInt(frames.Count * 0.99f) - 1];
            int slowest = Mathf.Max(1, Mathf.CeilToInt(frames.Count * 0.01f));
            float low = slowest / frames.Skip(frames.Count - slowest).Sum();
            Debug.Log(FormattableString.Invariant(
                $"[EquipmentProbe] tool={Names[mode]} success={success} marks={mark} frames={frames.Count} avgFps={frames.Count / frames.Sum():F1} onePercentLowFps={low:F1} p99FrameMs={p99 * 1000f:F2} signal={signal:F2} contacts={equipment.Contacts.Count} collected={equipment.MagnetCollections} cut={barrier?.Progress ?? 0f:F2} towedMetres={moved:F2}"));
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
