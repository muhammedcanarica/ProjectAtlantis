using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Atlantis.Core;
using Atlantis.Persistence;
using Atlantis.Player;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Atlantis.DevTools
{
    internal sealed partial class DevSession
    {
        private void StartWhaleCapture(string[] args)
        {
            try
            {
                if (!CanStartAutomation || scene.name != "Prototype_CoralGardens" || camera == null ||
                    LargeDig?.State?.Grid == null || processor == null)
                    throw new InvalidOperationException("Whale capture requires Coral Gardens and an isolated save root.");
                save.StartCoroutine(CaptureWhales(GameViewCapture.PrepareMarks(args, SaveRoot)));
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
            }
        }

        private IEnumerator CaptureWhales(string directory)
        {
            Vector2[] digPoints =
            {
                new(0.125f, 0.797f), new(0.18f, 0.76f), new(0.22f, 0.82f), new(0.28f, 0.75f),
                new(0.24f, 0.63f), new(0.42f, 0.77f), new(0.70f, 0.76f), new(0.72f, 0.24f)
            };
            string[] pickupPhases = { "approach", "opening", "flow", "closing", "leaving" };
            bool complete = false;
            string waitingFor = "capture initialization";
            float previousCaptureDelta = Time.captureDeltaTime;
            int previousMask = camera.cullingMask;
            bool previousOrthographic = camera.orthographic;
            float previousOrthoSize = camera.orthographicSize;
            bool lineupFogOverride = false, fogChanged = false, previousFog = false;
            var capsule = Input.GetComponent<CharacterController>();
            var look = Input.GetComponent<FirstPersonLook>();
            bool previousLookEnabled = look.enabled;
            bool previousSwim = swim.enabled;
            var previousPose = (Input.transform.position, Input.transform.rotation,
                camera.transform.localPosition, camera.transform.localRotation);
            var reviewModels = new GameObject("Whale Scale Lineup");
            var playerRenderers = Input.GetComponentsInChildren<Renderer>(true)
                .Select(renderer => (Renderer: renderer, WasHidden: renderer.forceRenderingOff,
                    Layer: renderer.gameObject.layer)).ToArray();
            var commands = excavation.Companions;
            WhaleCompanion rider = null;
            try
            {
                Time.captureDeltaTime = 0.05f;
                camera.cullingMask |= LayerMask.GetMask(FirstPersonLook.CharacterHeadLayer);
                vitals.DeveloperUnlimitedOxygen = vitals.DeveloperPressureImmunity = vitals.DeveloperImmortality = true;
                swim.enabled = false;
                var whaleGrowth = Content.FindGrowth(FleetCreature.WhaleSpeciesId);
                if (whaleGrowth?.At(5)?.size != 23f)
                {
                    Debug.LogError("[WhaleCapture] Run Atlantis > Update Whale Growth Sizes before building.");
                    yield break;
                }
                var crab = Content.FindGrowth("creature.crab");
                var snail = Content.FindGrowth("creature.snail");
                var boat = InScene<Transform>().FirstOrDefault(item => item.name == "Salvage Boat");
                Expect("the lineup models and the delivery shell");
                if (boat == null || whaleGrowth?.At(5)?.prefab == null || crab?.At(5)?.prefab == null ||
                    snail?.At(5)?.prefab == null || !processor.TryGetDeliveryPoint(out Vector3 shell))
                    yield break;

                Expect("the side-on scale lineup");
                var occupiedLayers = new HashSet<int>(InScene<Renderer>().Select(renderer => renderer.gameObject.layer));
                int lineupLayer = Enumerable.Range(10, 21).FirstOrDefault(layer =>
                    !occupiedLayers.Contains(layer) && string.IsNullOrEmpty(LayerMask.LayerToName(layer)));
                if (lineupLayer == 0 || processor.Definition.deliveryShellMaterial == null ||
                    processor.Definition.worldLabelMaterial == null)
                {
                    Debug.LogError("[WhaleCapture] The lineup needs an unused layer and the serialized boat materials.");
                    yield break;
                }
                SetPlayerVisible(true);
                look.enabled = false;
                StageWhaleLineup(reviewModels.transform, boat, crab, snail, whaleGrowth, capsule, look);
                foreach (Transform part in reviewModels.GetComponentsInChildren<Transform>(true))
                    part.gameObject.layer = lineupLayer;
                foreach (var (renderer, _, _) in playerRenderers)
                    if (renderer != null && !renderer.forceRenderingOff)
                        renderer.gameObject.layer = lineupLayer;
                camera.cullingMask = 1 << lineupLayer;
                lineupFogOverride = true;
                RenderPipelineManager.beginCameraRendering += BeginLineupRender;
                RenderPipelineManager.endCameraRendering += EndLineupRender;
                yield return null; // Let the avatar and undersea camera settle before reading the game view.
                yield return new WaitForEndOfFrame();
                if (!Write("01_scale_lineup"))
                    yield break;
                RestoreFog();
                reviewModels.SetActive(false);
                RestorePlayerLayers();
                look.enabled = previousLookEnabled;
                camera.cullingMask = previousMask | LayerMask.GetMask(FirstPersonLook.CharacterHeadLayer);
                camera.orthographic = previousOrthographic;
                camera.orthographicSize = previousOrthoSize;
                SetPlayerVisible(false);

                var grid = LargeDig.State.Grid;
                Vector3 digPoint = CaptureDigPoint(grid, digPoints[0]);
                Expect("the Large Dig ground height and player staging");
                if (!LargeDig.TryGroundHeight(digPoint, out digPoint.y))
                    yield break;
                if (!Teleport(digPoint + Vector3.up * 2f).Success)
                    yield break;
                int number = commands.NextFleetNumber(crab);
                if (!Succeeded("buying the capture crab", commands.DeveloperAddCreature(crab)))
                    yield break;
                string diggerId = FleetCreature.MakeId(crab.id, number);
                Expect("deploying the capture crab and setting it to Wait");
                if (!commands.TryDeploy(diggerId, out string deployMessage) ||
                    !commands.TryOrder(diggerId, CompanionOrder.Wait, out deployMessage))
                {
                    Debug.LogError($"[WhaleCapture] {deployMessage}");
                    yield break;
                }
                var digger = commands.Get(diggerId);
                if (digger == null)
                    yield break;

                foreach (int level in new[] { 3, 5 })
                {
                    if (!Succeeded($"buying the L{level} whale", commands.DeveloperAddCreature(whaleGrowth)) ||
                        !Succeeded($"upgrading the capture whale to L{level}", commands.DeveloperSetWhaleLevel(level)))
                        yield break;
                    var whale = commands.DeveloperLatestWhale;
                    Expect($"a reachable L{level} digger pose and a clear approach start");
                    if (whale == null || !TryStageWhalePickup(whale, digger, grid, digPoints, out Vector3 service, out float yaw))
                        yield break;
                    whale.ShowLabelsForCapture = true;
                    // Seed the show stock in the isolated, read-only developer world. All shots below
                    // use the normal reservation, stock transfer and payment methods.
                    long grams = whale.Stock.CapacityGrams * 3 / 5;
                    digger.Stock.CapacityGrams = grams;
                    digger.Stock.Restore(grams, 0, carriedRegions: new[]
                    {
                        new SedimentRegionMass { regionId = LargeDig.RegionId, grams = grams }
                    });
                    Expect($"the L{level} Collect order for {diggerId}");
                    if (!commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.Collect, out string message, diggerId))
                    {
                        Debug.LogError(message);
                        yield break;
                    }

                    int stage = 0;
                    Vector3 pickupStart = whale.transform.position;
                    Vector3 leavingFrom = default;
                    double openingAt = double.PositiveInfinity;
                    double closingAt = double.PositiveInfinity;
                    double deadline = Time.timeAsDouble + 20d;
                    bool stagedAfterBlockedApproach = false;
                    Expect($"L{level} {pickupPhases[stage]}");
                    while (stage < pickupPhases.Length)
                    {
                        if (Time.timeAsDouble >= deadline)
                        {
                            Debug.LogWarning($"[WhaleCapture] Timed out waiting for {waitingFor}; {Describe(whale)}.");
                            if (stage != 1 || stagedAfterBlockedApproach ||
                                !commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.Wait, out _))
                                yield break;
                            // Keep the sequence usable in capture when ocean traffic blocks the run-up.
                            // The docked fallback still executes the normal animation and stock transfer.
                            stagedAfterBlockedApproach = true;
                            Expect($"the L{level} digger reservation retry window");
                            double retryDeadline = Time.timeAsDouble + Math.Max(24d, whale.Growth.haulWaitSeconds) + 1d;
                            while (!whale.CanVisit(digger, newRound: true) && Time.timeAsDouble < retryDeadline)
                                yield return null;
                            if (!whale.CanVisit(digger, newRound: true))
                                yield break;
                            Expect($"L{level} opening at the checked pickup pose");
                            whale.DeveloperPlace(service, yaw);
                            Physics.SyncTransforms();
                            if (!commands.TryWhaleOrder(whale.CreatureId, WhaleOrder.Collect, out message, diggerId))
                            {
                                Debug.LogError($"[WhaleCapture] {message}");
                                yield break;
                            }
                            deadline = Time.timeAsDouble + 8d;
                        }

                        bool collecting = whale.Phase == WhalePhase.Collecting;
                        if (collecting)
                        {
                            openingAt = Math.Min(openingAt, Time.timeAsDouble);
                            if (whale.Stock.Grams == grams)
                                closingAt = Math.Min(closingAt, Time.timeAsDouble);
                        }
                        bool capture = stage switch
                        {
                            0 => whale.Phase == WhalePhase.GoingToDigger &&
                                (whale.transform.position - pickupStart).sqrMagnitude > 0.18f * 0.18f,
                            1 => collecting && whale.Stock.Grams == 0 && Time.timeAsDouble - openingAt >= 0.2d,
                            2 => collecting && whale.Stock.Grams > grams / 3 && whale.Stock.Grams < grams &&
                                Time.timeAsDouble - whale.LastSandEmissionAt is >= 0.05d and < 0.15d,
                            3 => collecting && Time.timeAsDouble - closingAt >= 0.12d,
                            _ => !collecting && Vector3.Distance(whale.transform.position, leavingFrom) > 0.6f
                        };
                        if (capture)
                        {
                            FrameWhalePorts(whale, digger.transform.position + Vector3.up * 0.95f, stage is 0 or 4);
                            if (stage == 3)
                                leavingFrom = whale.transform.position;
                            yield return new WaitForEndOfFrame();
                            if (!Write($"L{level}_{stage + 1:00}_{pickupPhases[stage]}"))
                                yield break;
                            stage++;
                            if (stage < pickupPhases.Length)
                            {
                                Expect($"L{level} {pickupPhases[stage]}");
                                deadline = Time.timeAsDouble + (stage == 1 ? 30d : stage == 4 ? 12d : 6d);
                            }
                        }
                        yield return null;
                    }
                    if (level == 3)
                        whale.gameObject.SetActive(false);
                    else
                        rider = whale;
                }

                Expect("the Sv5 dock pose at the delivery shell");
                if (rider == null || !commands.TryWhaleOrder(rider.CreatureId, WhaleOrder.Wait, out _))
                    yield break;
                bool docked = false;
                for (int candidate = 0; candidate < 4 && !docked; candidate++)
                {
                    if (!rider.TryGetServicePose(shell, true, candidate, out Vector3 dock, out float dockYaw))
                        break;
                    rider.DeveloperPlace(dock, dockYaw);
                    Physics.SyncTransforms();
                    docked = rider.CanReachWater && Vector3.Distance(rider.transform.position, dock) < 0.45f;
                }
                if (!docked)
                {
                    Debug.LogError($"[WhaleCapture] Cannot stage Sv5 at shell {shell:F2}; {Describe(rider)}.");
                    yield break;
                }
                Expect("the Sv5 Deliver order and a stock-backed shell payment");
                if (!commands.TryWhaleOrder(rider.CreatureId, WhaleOrder.Deliver, out string deliveryMessage))
                {
                    Debug.LogError($"[WhaleCapture] {deliveryMessage}");
                    yield break;
                }
                FrameWhalePorts(rider, shell + Vector3.up * 0.95f, false);
                double payoutDeadline = Time.timeAsDouble + 20d;
                while (rider.LastPayment == 0 && Time.timeAsDouble < payoutDeadline)
                    yield return null;
                if (rider.LastPayment == 0)
                {
                    Debug.LogError($"[WhaleCapture] No stock-backed shell payment; {Describe(rider)}.");
                    yield break;
                }
                Expect($"the delivery stream and the +{rider.LastPayment} payment popup");
                // Let the newly emitted particles clear the mouth while the popup is still fully visible.
                yield return new WaitForSeconds(0.22f);
                FrameWhalePorts(rider, shell + Vector3.up * 0.95f, false);
                yield return new WaitForEndOfFrame();
                if (!Write("02_delivery_flow_and_payment"))
                    yield break;

                Expect("the Sv5 delivery animation to finish");
                double rideDeadline = Time.timeAsDouble + 5d;
                while (rider.Phase == WhalePhase.Delivering && Time.timeAsDouble < rideDeadline)
                    yield return null;
                if (rider.Phase == WhalePhase.Delivering)
                    yield break;
                Expect("mounting the Sv5 whale and activating its third-person camera");
                var hitbox = rider.GetComponent<BoxCollider>();
                Vector3 eye = hitbox.bounds.center + rider.transform.right * (hitbox.size.x * 0.5f + 1f);
                if (!Teleport(eye - Vector3.up * 1.1f).Success)
                    yield break;
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(hitbox.bounds.center - eye));
                if (!rider.TryMount())
                {
                    Debug.LogError($"[WhaleCapture] Could not mount Sv5 from {eye:F2}; {Describe(rider)}.");
                    yield break;
                }
                SetPlayerVisible(true);
                look.SetView(rider.transform.eulerAngles.y + 30f, 15f);
                yield return null;
                yield return new WaitForEndOfFrame();
                complete = Write("03_L5_riding");
            }
            finally
            {
                if (rider != null && commands.MountedWhale == rider)
                    rider.TryDismount(force: true);
                RestoreFog();
                Object.Destroy(reviewModels);
                RestorePlayerLayers();
                look.enabled = previousLookEnabled;
                foreach (var (renderer, wasHidden, _) in playerRenderers)
                    if (renderer != null)
                        renderer.forceRenderingOff = wasHidden;
                camera.cullingMask = previousMask;
                camera.orthographic = previousOrthographic;
                camera.orthographicSize = previousOrthoSize;
                capsule.enabled = false;
                Input.transform.SetPositionAndRotation(previousPose.Item1, previousPose.Item2);
                capsule.enabled = true;
                camera.transform.SetLocalPositionAndRotation(previousPose.Item3, previousPose.Item4);
                swim.enabled = previousSwim;
                Time.captureDeltaTime = previousCaptureDelta;
                RestorePlayer();
                if (!complete)
                    Debug.LogError($"[WhaleCapture] Scenario incomplete while waiting for {waitingFor}.");
                Application.Quit(complete ? 0 : 1);
            }

            void SetPlayerVisible(bool visible)
            {
                foreach (var (renderer, wasHidden, _) in playerRenderers)
                    if (renderer != null)
                        renderer.forceRenderingOff = wasHidden || !visible || renderer.transform.IsChildOf(camera.transform);
            }

            void RestorePlayerLayers()
            {
                foreach (var (renderer, _, layer) in playerRenderers)
                    if (renderer != null)
                        renderer.gameObject.layer = layer;
            }

            void Expect(string step)
            {
                waitingFor = step;
                Debug.Log($"[WhaleCapture] Waiting for {step}.");
            }

            bool Succeeded(string step, EconomyResult result)
            {
                Expect(step);
                if (result != EconomyResult.Success)
                    Debug.LogError($"[WhaleCapture] {step}: {result}.");
                return result == EconomyResult.Success;
            }

            bool Write(string name)
            {
                string path = Path.Combine(directory, name + ".png");
                bool written = GameViewCapture.TryWriteFrame(path);
                if (written)
                    Debug.Log($"[WhaleCapture] {path}");
                else
                    Debug.LogError($"[WhaleCapture] Failed to write {path} while waiting for {waitingFor}.");
                return written;
            }

            void BeginLineupRender(ScriptableRenderContext context, Camera rendered)
            {
                if (!lineupFogOverride || rendered != camera)
                    return;
                previousFog = RenderSettings.fog;
                fogChanged = true;
                RenderSettings.fog = false;
            }

            void EndLineupRender(ScriptableRenderContext context, Camera rendered)
            {
                if (rendered != camera || !fogChanged)
                    return;
                RenderSettings.fog = previousFog;
                fogChanged = false;
            }

            void RestoreFog()
            {
                lineupFogOverride = false;
                if (fogChanged)
                    RenderSettings.fog = previousFog;
                fogChanged = false;
                RenderPipelineManager.beginCameraRendering -= BeginLineupRender;
                RenderPipelineManager.endCameraRendering -= EndLineupRender;
            }
        }

        private Vector3 CaptureDigPoint(ExcavationGrid grid, Vector2 cell) => LargeDig.transform.position +
            new Vector3(grid.CellsX * cell.x, 0f, grid.CellsZ * cell.y) * grid.Spacing;

        private bool TryStageWhalePickup(WhaleCompanion whale, CreatureCompanion digger, ExcavationGrid grid, Vector2[] digPoints,
            out Vector3 service, out float yaw)
        {
            foreach (Vector2 cell in digPoints)
            {
                Vector3 point = CaptureDigPoint(grid, cell);
                if (!LargeDig.TryGroundHeight(point, out point.y))
                    continue;
                digger.RestoreField(point, 0f, CompanionState.Waiting);
                Physics.SyncTransforms();
                if (digger.IsHeld || (digger.transform.position - point).sqrMagnitude > 0.75f * 0.75f)
                    continue;
                whale.DeveloperPlace(point + new Vector3(-12f, 4f, -8f), 45f);
                for (int i = 0; i < 4; i++)
                {
                    if (!whale.TryGetServicePose(digger.transform.position, false, i, out service, out yaw))
                        break;
                    Vector3 bow = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                    Vector3 start = service - bow * 4.5f + Vector3.up * 0.7f;
                    whale.DeveloperPlace(start, yaw);
                    Physics.SyncTransforms();
                    if (whale.CanReachWater && Vector3.Distance(whale.transform.position, start) < 0.55f)
                    {
                        Debug.Log($"[WhaleCapture] L{whale.Level} staged at {start:F2} for digger {point:F2}, dock {service:F2}.");
                        return true;
                    }
                }
                Debug.LogWarning($"[WhaleCapture] L{whale.Level} has no pickup run-up at {point:F2}.");
            }
            service = default;
            yaw = 0f;
            return false;
        }

        private void FrameWhalePorts(WhaleCompanion whale, Vector3 receiver, bool wide)
        {
            Vector3 mouth = whale.MouthPosition;
            Vector3 focus = Vector3.Lerp(receiver, mouth, 0.5f);
            float gap = Vector3.Distance(receiver, mouth);
            if (wide)
                focus = Vector3.Lerp(focus, whale.transform.position + Vector3.up * 1.2f, 0.28f);
            float sideDistance = wide ? Mathf.Max(7f, whale.Growth.At(whale.Level).size * 0.57f) :
                Mathf.Clamp(gap * 1.1f + 3f, 4.5f, 9f);
            Vector3 offset = whale.transform.right * sideDistance + Vector3.up * (wide ? 2.2f : 1.5f) +
                whale.transform.forward * (wide ? 1.2f : 0.8f);
            Vector3 otherSide = offset - whale.transform.right * (2f * sideDistance);
            if (Obscured(focus + offset) && !Obscured(focus + otherSide))
                offset = otherSide;
            camera.transform.SetPositionAndRotation(focus + offset, Quaternion.LookRotation(-offset, Vector3.up));

            bool Obscured(Vector3 eye) =>
                Physics.Linecast(eye, Vector3.MoveTowards(mouth, eye, 0.45f), Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) ||
                Physics.Linecast(eye, Vector3.MoveTowards(receiver, eye, 0.45f), Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);
        }

        private void StageWhaleLineup(Transform stage, Transform boat, CreatureGrowthDefinition crab,
            CreatureGrowthDefinition snail, CreatureGrowthDefinition whales, CharacterController capsule, FirstPersonLook look)
        {
            const float gap = 1.4f;
            const float floorDepth = 13f;
            Vector3 start = new(boat.position.x - 42f, -10.5f, boat.position.z + 16f);
            Vector3 viewOffset = new(0f, 5.6f, -28f);
            Quaternion viewRotation = Quaternion.LookRotation(-viewOffset, Vector3.up);
            float x = 0f;
            float playerWidth = capsule.radius * 2f;
            float playerCentre = playerWidth * 0.5f;
            Teleport(start + Vector3.right * playerCentre +
                Vector3.up * (capsule.height * 0.5f - capsule.center.y));
            look.SetView(90f, 0f);
            Label("Player\n1.8 m", playerCentre);
            x += playerWidth + gap;
            Place(crab.At(5).prefab, "Crab L5\n4.3 m");
            Place(snail.At(5).prefab, "Snail L5\n4 m");
            // The ship of the current level replaces the authored boat model (ATL-C04).
            var shipModel = processor.ShipVisual?.Model;
            Place(shipModel != null ? shipModel : boat.gameObject,
                shipModel != null ? $"Ship L{processor.ShipVisual.ShownLevel}" : "Boat\n10.5 m", boatModel: true);
            for (int level = 1; level <= 5; level++)
            {
                var whale = whales.At(level);
                Place(whale.prefab, $"Whale L{level}\n{whale.size:0} m");
            }

            float width = x - gap;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Scale lineup level seabed";
            floor.transform.SetParent(stage);
            floor.transform.position = start + new Vector3(width * 0.5f, -0.25f, 0f);
            floor.transform.localScale = new Vector3(width + 4f, 0.5f, floorDepth);
            floor.GetComponent<Collider>().enabled = false;
            floor.GetComponent<Renderer>().sharedMaterial = processor.Definition.deliveryShellMaterial;

            camera.orthographic = true;
            camera.orthographicSize = Mathf.Max(5f, (width + 4f) / (2f * camera.aspect));
            Vector3 focus = start + new Vector3(width * 0.5f, 1.35f, 0f);
            camera.transform.SetPositionAndRotation(focus + viewOffset, viewRotation);

            void Place(GameObject prefab, string caption, bool boatModel = false)
            {
                var model = Object.Instantiate(prefab, stage);
                foreach (Collider collider in model.GetComponentsInChildren<Collider>())
                    collider.enabled = false;
                foreach (Animator animator in model.GetComponentsInChildren<Animator>())
                    animator.enabled = false;
                // Keep each model root's import rotation (the ship FBX carries its axis conversion there).
                Quaternion import = prefab.transform.rotation;
                model.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, 90f, 0f) * import);
                Bounds bounds = ModelBounds(model);
                if (boatModel && bounds.size.z > bounds.size.x)
                {
                    model.transform.rotation = import;
                    bounds = ModelBounds(model);
                }
                float centre = x + bounds.size.x * 0.5f;
                Vector3 foot = start + Vector3.right * centre;
                model.transform.position += foot - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                Label(caption, centre);
                x += bounds.size.x + gap;
            }

            void Label(string caption, float centre)
            {
                var text = new GameObject(caption).AddComponent<TextMesh>();
                text.transform.SetParent(stage);
                text.transform.SetPositionAndRotation(start + new Vector3(centre, 0.05f, -floorDepth * 0.5f - 0.2f),
                    viewRotation);
                text.anchor = TextAnchor.MiddleCenter;
                text.alignment = TextAlignment.Center;
                text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                text.fontSize = 40;
                text.characterSize = 0.105f;
                text.color = new Color(0.92f, 0.98f, 1f);
                text.text = caption;
                processor.Definition.ApplyWorldLabelMaterial(text);
            }
        }

        private static Bounds ModelBounds(GameObject model)
        {
            Bounds? result = null;
            Mesh baked = null;
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
            {
                Bounds bounds;
                if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh != null)
                {
                    // Renderer.bounds can include the extended jaw from the Collect clip.
                    // Ground the displayed pose and space the row by its actual silhouette.
                    baked ??= new Mesh();
                    skin.BakeMesh(baked);
                    baked.RecalculateBounds();
                    Bounds local = baked.bounds;
                    var corners = new Vector3[8];
                    for (int i = 0; i < corners.Length; i++)
                        corners[i] = new Vector3((i & 1) == 0 ? local.min.x : local.max.x,
                            (i & 2) == 0 ? local.min.y : local.max.y,
                            (i & 4) == 0 ? local.min.z : local.max.z);
                    bounds = GeometryUtility.CalculateBounds(corners, skin.localToWorldMatrix);
                }
                else if (renderer is MeshRenderer)
                    bounds = renderer.bounds;
                else
                    continue;

                if (result is Bounds combined)
                {
                    combined.Encapsulate(bounds);
                    result = combined;
                }
                else
                    result = bounds;
            }
            if (baked != null)
                Object.Destroy(baked);
            return result ?? new Bounds(model.transform.position, Vector3.zero);
        }

        private static string Describe(WhaleCompanion whale) => whale == null ? "no whale" :
            $"{whale.CreatureId} Sv{whale.Level} {whale.Phase} '{whale.StatusLabel}' at {whale.transform.position:F2} " +
            $"stock {whale.Stock.Grams} g";
    }
}
