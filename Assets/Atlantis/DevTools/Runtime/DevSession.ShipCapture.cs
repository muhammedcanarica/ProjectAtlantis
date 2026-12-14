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
    // ATL-C04 review shots from the real game: the shop and G screen at full capacity, then every ship level.
    internal sealed partial class DevSession
    {
        private void StartShipCapture(string[] args)
        {
            try
            {
                if (!CanStartAutomation || scene.name != "Prototype_CoralGardens" || camera == null ||
                    processor?.ShipVisual == null || Content?.ship == null || excavation == null)
                    throw new InvalidOperationException("Ship capture requires Coral Gardens, the ship visual and an isolated save root.");
                save.StartCoroutine(CaptureShips(GameViewCapture.PrepareMarks(args, SaveRoot)));
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
            }
        }

        private IEnumerator CaptureShips(string directory)
        {
            bool complete = false, shot = false;
            var ship = Content.ship;
            var visual = processor.ShipVisual;
            var commands = excavation.Companions;
            var look = Input.GetComponent<FirstPersonLook>();
            var interactor = Input.GetComponent<PlayerInteractor>();
            var shop = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Shop);
            var shopCollider = shop.GetComponent<Collider>();
            Transform anchor = processor.transform.Find("Salvage Boat");
            var cameraPose = (camera.transform.localPosition, camera.transform.localRotation);
            try
            {
                vitals.DeveloperUnlimitedOxygen = vitals.DeveloperPressureImmunity = vitals.DeveloperImmortality = true;
                swim.enabled = false;
                var crab = Content.FindGrowth("creature.crab");
                for (int i = 0; i < 2; i++)
                    if (commands.DeveloperAddCreature(crab) != EconomyResult.Success)
                        yield break;
                Economy.CreditIncome(ship.At(2).price + 1_000);

                yield return FaceShop();
                if (!ReferenceEquals(interactor.Current, shop))
                {
                    Debug.LogError("[ShipCapture] No interaction position at the shop.");
                    yield break;
                }
                yield return Menu("01_shop_sv1_full", OpenShop, PlayerMenu.Terminal);
                if (!shot)
                    yield break;
                yield return Menu("02_fleet_menu_sv1", commands.OpenMenu, PlayerMenu.CreatureCommands);
                if (!shot)
                    yield break;
                if (shop.BuyShip(inventory) != EconomyResult.Success)
                    yield break;
                yield return Menu("03_shop_sv2_bought", OpenShop, PlayerMenu.Terminal);
                if (!shot)
                    yield break;

                look.enabled = false;
                // The first-person arms follow the camera; hide them for the exterior shots.
                var arms = camera.GetComponentsInChildren<Renderer>().Where(renderer => !renderer.forceRenderingOff).ToArray();
                foreach (var renderer in arms)
                    renderer.forceRenderingOff = true;
                for (int level = 1; level <= ship.MaxLevel; level++)
                {
                    Economy.SetDeveloperLevel(ship.id, level, ship.MaxLevel);
                    yield return null;
                    Bounds hull = visual.Model.GetComponentsInChildren<Renderer>().Select(renderer => renderer.bounds)
                        .Aggregate((all, next) => { all.Encapsulate(next); return all; });
                    Vector3 above = (anchor.right * 0.9f + anchor.forward * 0.75f + Vector3.up * 0.45f).normalized;
                    Aim(hull.center + above * (hull.size.magnitude * 0.95f), hull.center);
                    yield return new WaitForEndOfFrame();
                    if (!Write($"1{level}_ship_L{level}_above"))
                        yield break;
                    Vector3 waterline = anchor.position + Vector3.down * 0.8f;
                    Aim(waterline - anchor.right * Mathf.Max(11f, hull.size.z * 0.62f) + Vector3.down * 5f +
                        anchor.forward * (hull.size.z * 0.15f), waterline);
                    yield return new WaitForEndOfFrame();
                    if (!Write($"1{level}_ship_L{level}_below"))
                        yield break;
                }
                foreach (var renderer in arms)
                    renderer.forceRenderingOff = false;
                camera.transform.SetLocalPositionAndRotation(cameraPose.Item1, cameraPose.Item2);
                look.enabled = true;
                RestorePlayer();
                yield return FaceShop();
                yield return Menu("20_shop_sv5", OpenShop, PlayerMenu.Terminal);
                if (!shot)
                    yield break;
                yield return Menu("21_fleet_menu_sv5", commands.OpenMenu, PlayerMenu.CreatureCommands);
                if (!shot)
                    yield break;
                complete = true;
            }
            finally
            {
                look.enabled = true;
                swim.enabled = true;
                if (!complete)
                    Debug.LogError("[ShipCapture] Scenario incomplete.");
                Application.Quit(complete ? 0 : 1);
            }

            IEnumerator FaceShop()
            {
                Transform view = camera.transform;
                Vector3 localView = Input.transform.InverseTransformPoint(view.position);
                foreach (Vector3 facing in new[] { Vector3.right, Vector3.forward, Vector3.left, Vector3.back })
                {
                    Quaternion yaw = Quaternion.LookRotation(facing);
                    Teleport(shopCollider.bounds.center - 1.75f * facing - yaw * localView);
                    look.SetView(yaw.eulerAngles.y, 0f);
                    yield return null;
                    if (ReferenceEquals(interactor.Current, shop))
                        yield break;
                }
            }

            // Coroutines cannot return values: the menu shot reports through 'shot'.
            IEnumerator Menu(string name, Func<bool> open, PlayerMenu menu)
            {
                shot = false;
                if (!open() || Input.Menu != menu)
                {
                    Debug.LogError($"[ShipCapture] Could not open {menu} for {name}.");
                    yield break;
                }
                yield return null;
                yield return new WaitForEndOfFrame();
                shot = Write(name);
                Input.CloseMenu(menu);
                yield return null;
            }

            bool OpenShop()
            {
                shop.Interact(inventory);
                return true;
            }

            void Aim(Vector3 eye, Vector3 target) =>
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye, Vector3.up));

            bool Write(string name)
            {
                string path = Path.Combine(directory, name + ".png");
                bool written = GameViewCapture.TryWriteFrame(path);
                if (written)
                    Debug.Log($"[ShipCapture] {path}");
                else
                    Debug.LogError($"[ShipCapture] Failed to write {path}.");
                return written;
            }
        }
    }
}
