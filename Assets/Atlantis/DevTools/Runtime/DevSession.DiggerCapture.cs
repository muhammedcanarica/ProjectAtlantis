using System;
using System.Collections;
using System.IO;
using System.Linq;
using Atlantis.Core;
using Atlantis.Persistence;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.DevTools
{
    // ATL-C05-A review shots from the real game: hand stroke, automatic multi-contact digging, whale transfer
    // and the Sv5 ride for the octopus and the lobster. Every shot uses the normal dig, stock and order paths.
    internal sealed partial class DevSession
    {
        private void StartDiggerCapture(string[] args)
        {
            try
            {
                if (!CanStartAutomation || scene.name != "Prototype_CoralGardens" || camera == null ||
                    LargeDig?.State?.Grid == null || excavation == null)
                    throw new InvalidOperationException("Digger capture requires Coral Gardens and an isolated save root.");
                save.StartCoroutine(CaptureDiggers(GameViewCapture.PrepareMarks(args, SaveRoot)));
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
            }
        }

        private IEnumerator CaptureDiggers(string directory)
        {
            int written = 0, expected = 0;
            var look = Input.GetComponent<FirstPersonLook>();
            var commands = excavation.Companions;
            var site = LargeDig;
            var grid = site.State.Grid;
            var arms = camera.GetComponentsInChildren<Renderer>().Where(renderer => !renderer.forceRenderingOff).ToArray();
            float previousCapture = Time.captureDeltaTime;
            var cameraPose = (camera.transform.localPosition, camera.transform.localRotation);
            try
            {
                Time.captureDeltaTime = 0.05f;
                vitals.DeveloperUnlimitedOxygen = vitals.DeveloperPressureImmunity = vitals.DeveloperImmortality = true;
                Economy.SetDeveloperLevel(Content.ship.id, Content.ship.MaxLevel, Content.ship.MaxLevel);
                Vector3 areaCentre = site.transform.position + new Vector3(grid.CellsX * 0.5f, 0f, grid.CellsZ * 0.5f) * grid.Spacing;
                string[] species = { CreatureGrowthDefinition.OctopusId, CreatureGrowthDefinition.LobsterId };
                // Four hand, two field, one whale and two ride shots per species; a skipped step fails the run.
                expected = species.Length * 9;
                string area = null;
                for (int s = 0; s < species.Length; s++)
                {
                    var growth = Content.FindGrowth(species[s]);
                    string name = species[s] == CreatureGrowthDefinition.OctopusId ? "octopus" : "lobster";
                    if (growth == null || !UnlockCreature(growth).Success || !SetCreatureLevel(growth, 3).Success)
                    {
                        Debug.LogError($"[DiggerCapture] Cannot prepare {name}.");
                        continue;
                    }

                    // 1. Held at Sv3: one stroke, every contact digs in the same update.
                    swim.enabled = false;
                    Vector3 sand = site.transform.position + new Vector3(9f, 0f, 45f + 6f * s);
                    if (!site.TryGroundHeight(sand, out sand.y))
                        continue;
                    PlaceEye(sand + new Vector3(-0.9f, 1.4f, -0.4f), sand);
                    if (!excavation.SelectEquipmentSlot(excavation.EquipmentSlotForSpecies(growth.id)))
                        Debug.LogError($"[DiggerCapture] Cannot hold {name}.");
                    // Re-apply the view while the equip pose settles; dig only once the aim is on sand.
                    // The aim ray leaves the camera, so the camera itself looks at the sand (the look pitch can be overridden).
                    look.enabled = false;
                    for (int i = 0; i < 40 && (i < 30 || excavation.Target != ExcavationTarget.Diggable); i++)
                    {
                        PlaceEye(sand + new Vector3(-0.9f, 1.4f, -0.4f), sand);
                        Aim(camera.transform.position, sand);
                        yield return null;
                    }
                    if (excavation.Target != ExcavationTarget.Diggable)
                        Debug.LogError($"[DiggerCapture] {name} hand aim is {excavation.Target}.");
                    yield return new WaitForEndOfFrame();
                    written += Write($"{s + 1}0_{name}_hand_L3") ? 1 : 0;
                    int cuts = 0;
                    void Count(ExcavationToolDefinition definition, DigOutcome outcome, Vector3 point) => cuts++;
                    excavation.Dug += Count;
                    excavation.SetEquipmentProbeUse(true);
                    yield return null;
                    excavation.SetEquipmentProbeUse(false);
                    for (double end = Time.timeAsDouble + 4d; cuts == 0 && Time.timeAsDouble < end;)
                        yield return null;
                    excavation.Dug -= Count;
                    yield return new WaitForEndOfFrame();
                    written += Write($"{s + 1}1_{name}_hand_L3_contact_{cuts}cuts") ? 1 : 0;
                    for (int i = 0; i < 25; i++)
                        yield return null;
                    PlaceEye(sand + new Vector3(-0.3f, 1.9f, -0.2f), sand);
                    Aim(camera.transform.position, sand);
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    written += Write($"{s + 1}2_{name}_hand_L3_pits") ? 1 : 0;
                    // Swimming with the creature in hand, looking ahead instead of at the sand.
                    for (int i = 0; i < 20; i++)
                    {
                        PlaceEye(sand + new Vector3(-3f, 1.6f, 0f), sand + new Vector3(6f, 1.4f, 0f));
                        Aim(camera.transform.position, sand + new Vector3(6f, 1.4f, 0f));
                        yield return null;
                    }
                    yield return new WaitForEndOfFrame();
                    written += Write($"{s + 1}2_{name}_hand_L3_ahead") ? 1 : 0;
                    camera.transform.SetLocalPositionAndRotation(cameraPose.Item1, cameraPose.Item2);

                    // 2. Sv4 in a dig area: several reserved cells dug by the arms or both claws.
                    if (!SetCreatureLevel(growth, 4).Success)
                        continue;
                    PlaceEye(areaCentre + new Vector3(-6f, 3f, -6f), areaCentre);
                    string message = "area";
                    if (!commands.TryDeploy(growth.id, out message) ||
                        area == null && !commands.TryCreateArea(site, areaCentre, Vector2.one * commands.MaxDigAreaSize, out area) ||
                        !commands.TryAssignArea(growth.id, area, out message))
                    {
                        Debug.LogError($"[DiggerCapture] {name} field: {message}");
                        continue;
                    }
                    var actor = commands.Get(growth.id);
                    for (double end = Time.timeAsDouble + 60d; Time.timeAsDouble < end;)
                    {
                        if (actor.ClaimedCells.Count > 1 && actor.State == CompanionState.Digging)
                            break;
                        yield return null;
                    }
                    SetArmsHidden(true);
                    look.enabled = false;
                    for (int shot = 0; shot < 2; shot++)
                    {
                        Frame(actor.transform, 3.2f, 0.55f);
                        yield return new WaitForEndOfFrame();
                        written += Write($"{s + 1}3_{name}_field_L4_{(char)('a' + shot)}_{actor.ClaimedCells.Count}cells") ? 1 : 0;
                        for (int i = 0; i < 9; i++)
                            yield return null;
                    }
                    // Short in-game clips (PNG sequences; Claude converts them to MP4): area digging, waiting for
                    // orders, and walking after the diver.
                    yield return Burst($"{s + 1}6_{name}_clip_field_dig_L4", 60, () => Frame(actor.transform, 3.2f, 0.55f));
                    commands.TryOrder(growth.id, CompanionOrder.Wait, out _);
                    yield return Burst($"{s + 1}7_{name}_clip_wait_L4", 50, () => Frame(actor.transform, 3f, 0.45f));
                    Teleport(actor.transform.position + actor.transform.right * 9f + Vector3.up * 1.2f);
                    commands.TryOrder(growth.id, CompanionOrder.Follow, out _);
                    yield return Burst($"{s + 1}8_{name}_clip_walk_L4", 70, () => Frame(actor.transform, 4f, 0.4f));

                    // 3. A whale takes the creature's sand; the creature plays Transfer from its mouth.
                    var whaleGrowth = Content.FindGrowth(FleetCreature.WhaleSpeciesId);
                    if (whaleGrowth != null && commands.DeveloperAddCreature(whaleGrowth) == EconomyResult.Success &&
                        commands.DeveloperSetWhaleLevel(3) == EconomyResult.Success &&
                        commands.TryOrder(growth.id, CompanionOrder.Wait, out message))
                    {
                        var whale = commands.DeveloperLatestWhale;
                        long grams = Math.Min(actor.Stock.CapacityGrams, whale.Stock.CapacityGrams) * 3 / 5;
                        actor.Stock.Restore(grams, 0, carriedRegions: new[]
                            { new SedimentRegionMass { regionId = site.RegionId, grams = grams } });
                        if (commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.Collect, out message, growth.id))
                        {
                            for (double end = Time.timeAsDouble + 45d; Time.timeAsDouble < end;)
                            {
                                if (whale.Phase == WhalePhase.Collecting && whale.Stock.Grams > grams / 4)
                                    break;
                                yield return null;
                            }
                            Vector3 between = Vector3.Lerp(actor.transform.position, whale.transform.position, 0.5f);
                            Vector3 side = Vector3.Cross(Vector3.up, whale.transform.position - actor.transform.position).normalized;
                            float distance = Mathf.Max(6f, Vector3.Distance(actor.transform.position, whale.transform.position) * 1.4f);
                            Aim(between + side * distance + Vector3.up * distance * 0.35f, between + Vector3.up * 0.6f);
                            yield return new WaitForEndOfFrame();
                            written += Write($"{s + 1}4_{name}_whale_transfer_{whale.Stock.Grams / 1000}L") ? 1 : 0;
                            for (double end = Time.timeAsDouble + 20d; actor.Stock.Grams > 0 && Time.timeAsDouble < end;)
                                yield return null;
                        }
                        whale.gameObject.SetActive(false);
                    }
                    else
                        Debug.LogError($"[DiggerCapture] {name} whale: {message}");

                    // 4. Sv5 ride: the rider drives and the arms or claws dig under the body.
                    SetArmsHidden(false);
                    look.enabled = true;
                    camera.transform.SetLocalPositionAndRotation(cameraPose.Item1, cameraPose.Item2);
                    if (!SetCreatureLevel(growth, 5).Success)
                        continue;
                    for (int i = 0; i < 10; i++)
                        yield return null;
                    swim.enabled = true;
                    if (!actor.DeveloperMount(out message))
                    {
                        Debug.LogError($"[DiggerCapture] {name} mount: {message}");
                        continue;
                    }
                    actor.DeveloperAutoDrive(6f);
                    for (int shot = 0; shot < 2; shot++)
                    {
                        for (double end = Time.timeAsDouble + 1.6d; Time.timeAsDouble < end;)
                            yield return null;
                        yield return new WaitForEndOfFrame();
                        written += Write($"{s + 1}5_{name}_ride_L5_{(char)('a' + shot)}") ? 1 : 0;
                    }
                    actor.DeveloperAutoDrive(6f);
                    yield return Burst($"{s + 1}9_{name}_clip_ride_L5", 70, null);
                    actor.TryDismount(force: true);
                    for (int i = 0; i < 5; i++)
                        yield return null;
                    commands.TryOrder(growth.id, CompanionOrder.Wait, out _);
                    actor.gameObject.SetActive(false);
                }
            }
            finally
            {
                SetArmsHidden(false);
                camera.transform.SetLocalPositionAndRotation(cameraPose.Item1, cameraPose.Item2);
                look.enabled = true;
                swim.enabled = true;
                Time.captureDeltaTime = previousCapture;
                bool complete = expected > 0 && written == expected;
                if (!complete)
                    Debug.LogError($"[DiggerCapture] Wrote {written}/{expected} shots.");
                Application.Quit(complete ? 0 : 1);
            }

            void PlaceEye(Vector3 eye, Vector3 target)
            {
                Vector3 offset = camera.transform.position - Input.transform.position;
                Teleport(eye - offset);
                Vector3 angles = Quaternion.LookRotation(target - eye).eulerAngles;
                look.SetView(angles.y, Mathf.DeltaAngle(0f, angles.x));
            }

            void Frame(Transform subject, float distance, float height)
            {
                Vector3 centre = subject.position + Vector3.up * 0.4f;
                Aim(centre + (subject.right * 0.8f + subject.forward * 0.9f).normalized * distance + Vector3.up * distance * height,
                    centre);
            }

            void Aim(Vector3 eye, Vector3 target) =>
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye, Vector3.up));

            void SetArmsHidden(bool hidden)
            {
                foreach (var renderer in arms)
                    if (renderer != null)
                        renderer.forceRenderingOff = hidden;
            }

            // Frames go to <directory>/<name>/frame_###.png; a failed frame is logged, not counted as a shot.
            IEnumerator Burst(string name, int frames, Action beforeFrame)
            {
                string folder = Path.Combine(directory, name);
                Directory.CreateDirectory(folder);
                for (int i = 0; i < frames; i++)
                {
                    beforeFrame?.Invoke();
                    yield return new WaitForEndOfFrame();
                    if (!GameViewCapture.TryWriteFrame(Path.Combine(folder, $"frame_{i:000}.png")))
                        Debug.LogError($"[DiggerCapture] Failed burst frame {name} {i}.");
                    yield return null;
                }
                Debug.Log($"[DiggerCapture] {folder} ({frames} frames)");
            }

            bool Write(string name)
            {
                string path = Path.Combine(directory, name + ".png");
                bool ok = GameViewCapture.TryWriteFrame(path);
                if (ok)
                    Debug.Log($"[DiggerCapture] {path}");
                else
                    Debug.LogError($"[DiggerCapture] Failed to write {path}.");
                return ok;
            }
        }
    }
}
