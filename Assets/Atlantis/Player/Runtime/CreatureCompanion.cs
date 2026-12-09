using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public interface ICreatureCompanionVisual
    {
        bool SupportsCompanion { get; }
        bool FinishingCompanionSuction { get; }
        Transform CompanionToolSocket { get; }
        bool PoseCompanionWork(float progress, double started, bool contact, Vector3 target, float deltaTime);
        void PoseCompanionMotion(float distance, bool swimming, float deltaTime);
    }

    // The player's visual layer reports its seated proportions; gameplay never reads character bones directly.
    // A new character (e.g. ATL-ART03 Nerisi) only implements this on its player visual component.
    public interface IRiderVisual
    {
        // Height of the rider's eyes above the creature's Seat socket while seated.
        float SeatedEyeHeight { get; }
    }

    public sealed class CreatureCompanion : MonoBehaviour, IInteractable
    {
        private const float BodyRadius = 0.24f;
        private const float BodyHeight = 0.65f;
        private const float FootClearance = 0.025f;
        private const float MaxStep = 0.30f;
        private const float MinWalkableNormalY = 0.67f;
        private const float FollowDistance = 2.5f;
        private const float CatchUpDistance = 12f;
        // Dig attempts that change nothing for this long move to the next work point (any dig interval).
        private const double MaxIdleSeconds = 4d;
        private double idleSince = double.NaN;
        // A follower that moves less than this in the window is blocked: flip the detour, then rejoin the diver.
        private const double FollowStallSeconds = 2d;
        private const float FollowStallDistance = 0.15f;
        private Vector3 followCheck;
        private double followCheckAt;
        private int followStalls;
        // Real brush radius of the companion's tool (the growth width multiplier is already applied to the copy).
        private float WorkRadius => site != null && site.UsesArcadeMasks ? Tool.ArcadeRadius : Tool.radius;
        private const float RecallDistance = 1.1f;
        private const float RecallRimReach = 1.65f;
        private const float RecallHeightTolerance = 0.05f;
        private const double RouteTimeLimit = 14d;
        private const string Unreachable = "Hedefe ulaşılamıyor";
        private const int WorkPoints = 5;
        private const float PlacementSeconds = 0.24f;
        private const float HopReach = 0.64f;
        private const float HopLift = 0.16f;
        private const float HopSeconds = 0.18f;
        private const float RideTurnSpeed = 240f;
        private const float RideStepHeight = 0.42f;
        private const float RideGroundProbeHeight = ExcavationSite.LargeDigDepthMm / 1000f + RideStepHeight;
        private const float RideClimbHeight = 1.5f;
        private const float RideClimbRiseSpeed = 3.5f;
        private const float RideClimbSeconds = 0.85f;
        private const float CameraRadius = 0.3f;
        // Landing footprint samples after a climb: three rings of sixteen rays under the creature.
        private const int FootprintRings = 3, FootprintRays = 16;
        // Used only when the player has no IRiderVisual (tests, headless rigs).
        private const float FallbackSeatedEyeHeight = 0.45f;
        private const string CannotDismount = "Burada inilemez";
        private static readonly Vector3[] ExitDirections = { Vector3.right, Vector3.left, Vector3.back, Vector3.up };

        private static readonly float[] Detours = { 0f, 35f, -35f, 65f, -65f };
        private static readonly float[] RecallBearings = { 0f, 55f, -55f, 100f, -100f };
        private static readonly Vector2[] PlacementOffsets =
        {
            new(0.9f, -0.5f), new(-0.9f, -0.5f), new(0f, -1.3f), new(1.4f, 0.3f), new(-1.4f, 0.3f)
        };
        private readonly RouteProgress route = new(1.25d, 3);
        private RaycastHit[] hits = new RaycastHit[16];

        private CreatureCompanionCommands owner;
        private CapsuleCollider interaction;
        private CreatureGrowthLevel stats;
        private GameObject model;
        private ICreatureCompanionVisual visual;
        private LineRenderer ring, beacon;
        private Vector3 modelScale, hopStart, hopHeading;
        private RaycastHit hopGround;
        private double placedAt, hopStarted, swimUntil;
        private bool hopping;
        private Material markerMaterial;
        private ExcavationSite site;
        private Vector3 orderPoint, workPoint;
        private Vector3 recallPosition, recallHeading;
        private RaycastHit recallGround;
        private bool hasRecallGround;
        private int sample, workTicks, detourSign;
        private double deadline, nextTick, strikeStart;
        private bool contact, pickupOnArrival, posedWork;
        private double nextMarkerUpdate;
        private Collider[] overlaps = new Collider[8];
        private Transform seat;
        private PlayerInputReader rideInput;
        private PlayerSwimController riderSwim;
        private CharacterController riderController;
        private PlayerInteractor riderInteractor;
        private PlayerVitals riderVitals;
        private FirstPersonLook riderLook;
        private Camera riderCamera;
        private IRiderVisual riderVisual;
        private Vector3 preRidePosition, savedCameraPosition, cameraVelocity, lastCameraPosition, climbStartPosition;
        private Quaternion savedCameraRotation;
        private int savedCameraMask;
        private float savedPitch;
        private double climbUntil;
        private bool climbPressed, rideStrike, rideSuctionHeld, rideCameraReady;
        private string rideFeedback;
#if UNITY_EDITOR || ATLANTIS_DEV
        private double autoDriveUntil;
#endif

        public CreatureGrowthDefinition Growth { get; private set; }
        public SedimentStock Stock { get; private set; }
        public CompanionState State { get; private set; }
        public string Reason { get; private set; }
        internal ExcavationToolDefinition Tool { get; private set; }
        internal Collider Interaction => interaction;
        internal bool IsHeld => State == CompanionState.Held;
        public bool IsRidden => State == CompanionState.Ridden;
        public bool IsRideable => stats?.rideable == true;
        public Transform WorkSocket => visual?.CompanionToolSocket;
        public bool RideSuctionActive { get; private set; }
        internal string WorkVerb => Growth.kind == ExcavationToolKind.Shovel ? "kaz" : "emiş";
        internal bool HasWorldVisual => stats.prefab != null &&
            stats.prefab.GetComponentInChildren<ICreatureCompanionVisual>() is { SupportsCompanion: true };
        public bool IsShortSwimming => !IsHeld && (hopping || Time.timeAsDouble < swimUntil ||
            IsRidden && Time.timeAsDouble < climbUntil);
        private float CollisionRadius => IsRideable ? Growth.kind == ExcavationToolKind.Shovel ? 1.25f : 1.05f : BodyRadius;
        private float CollisionHeight => IsRideable ? 2.6f : BodyHeight;
        private string Species => Growth.kind == ExcavationToolKind.Shovel ? "Yengeç" : "Salyangoz";
        public string FillText => $"{Stock.Grams / 1000f:0.#}/{stats.companionCapacityLitres} L";
        public string Status => State switch
        {
            CompanionState.Following => "Takip ediyor",
            CompanionState.MovingToTarget => "Hedefe gidiyor",
            CompanionState.Digging => "Kazıyor",
            CompanionState.Returning => "Geri geliyor",
            CompanionState.Ridden => "Biniliyor",
            CompanionState.Waiting => Reason ?? "Bekliyor",
            // Mid-size creatures are carried, never held in the hands (ATL-D06.2.1).
            _ => "Yanında"
        };
        public string Summary => $"{Species} · {Status} · {FillText}";

        internal void Initialize(CreatureCompanionCommands commands, CreatureGrowthDefinition growth)
        {
            owner = commands;
            Growth = growth;
            Stock = new SedimentStock(0, allowsOverflow: false);
            interaction = gameObject.AddComponent<CapsuleCollider>();
            interaction.isTrigger = true;
            interaction.enabled = false;
            RefreshLevel();
        }

        internal void RefreshLevel()
        {
            int level = Mathf.Max(CreatureGrowthDefinition.CommandLevel, owner.Tool.CreatureLevel(Growth));
            var next = Growth.At(level);
            if (next == null || stats == next)
                return;
            if (!IsHeld)
                Hold();
            if (model != null)
                Destroy(model);
            model = null;
            visual = null;
            seat = null;
            if (Tool != null)
                Destroy(Tool);
            stats = next;
            Stock.CapacityGrams = stats.CompanionCapacityGrams;
            Tool = owner.Tool.CompanionTool(Growth, stats);
            interaction.radius = CollisionRadius + 0.12f;
            interaction.height = Mathf.Max(interaction.radius * 2f, BodyHeight + 0.2f);
            interaction.center = Vector3.up * (interaction.height * 0.5f - 0.1f);
        }

        internal bool TryPlace()
        {
            Transform player = owner.transform;
            Vector3 forward = Flat(player.forward).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            if (Growth.kind == ExcavationToolKind.Shovel)
                side = -side;

            foreach (Vector2 offset in PlacementOffsets)
            {
                float spacing = IsRideable ? 2.8f : 1f;
                Vector3 point = player.position + (side * offset.x + forward * offset.y) * spacing;
                if (!TryGround(point + Vector3.up * 0.4f, 120f, out var ground) ||
                    ground.normal.y < MinWalkableNormalY || Blocked(point + Vector3.up * 0.2f, ground.point) ||
                    IsRideable && !InsideBoundary(point, CollisionRadius))
                    continue;

                if (model == null)
                {
                    if (!HasWorldVisual)
                        return false;
                    // The field rigs are authored with their sole at Y=0.
                    model = Instantiate(stats.prefab, transform);
                    visual = model.GetComponentInChildren<ICreatureCompanionVisual>();
                    modelScale = model.transform.localScale;
                    foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
                        collider.enabled = false;
                    if (IsRideable)
                        foreach (Transform bone in model.GetComponentsInChildren<Transform>(true))
                            if (bone.name == "Seat")
                            {
                                seat = bone;
                                break;
                            }
                }
                hopping = false;
                swimUntil = 0d;
                PlaceOn(ground, player.forward);
                placedAt = Time.timeAsDouble;
                model.transform.localScale = modelScale * 0.72f;
                return true;
            }
            return false;
        }

        internal bool Issue(CompanionOrder order, ExcavationSite digSite, Vector3 target, bool inRange)
        {
            if (!CompanionOrders.TryResolve(State, order, inRange, out var next))
                return false;
            pickupOnArrival = order == CompanionOrder.PickUp && !inRange;
            site = digSite;
            if (order == CompanionOrder.Dig)
            {
                orderPoint = workPoint = target;
                sample = workTicks = 0;
                idleSince = double.NaN;
                ShowRing();
            }
            if (next == CompanionState.Held)
                PickUp();
            else
                ChangeState(next);
            return true;
        }

        internal void CancelPracticeDig(ExcavationSite patch)
        {
            if (site == patch && State is CompanionState.MovingToTarget or CompanionState.Digging)
            {
                site = null;
                ChangeState(CompanionState.Waiting);
            }
        }

        internal void Hold()
        {
            if (IsRidden)
                TryDismount(force: true);
            pickupOnArrival = false;
            site = null;
            ChangeState(CompanionState.Held);
        }

        // Mid-size creatures are carried, never held, so picking one up does not equip a hand tool.
        private void PickUp() => Hold();

        private void ChangeState(CompanionState next, string reason = null)
        {
            CompanionState previous = State;
            State = next;
            Reason = reason;
            double now = Time.timeAsDouble;
            route.Reset(now);
            deadline = now + RouteTimeLimit;
            detourSign = 1;
            followCheck = transform.position;
            followCheckAt = now;
            followStalls = 0;
            strikeStart = nextTick = now;
            swimUntil = 0d;
            contact = false;
            if (ring != null)
                beacon.enabled = ring.enabled = next is CompanionState.MovingToTarget or CompanionState.Digging;
            if (next == CompanionState.Returning)
                hasRecallGround = false;
            if (IsHeld)
                hopping = false;
            if (model != null)
                model.SetActive(!IsHeld);
            interaction.enabled = !IsHeld;
            if ((previous == CompanionState.Held) != IsHeld && owner != null && owner.Tool != null)
                owner.Tool.CompanionAvailabilityChanged(Growth.kind, IsHeld);
            if (reason != null)
                owner.Report(reason == "Dolu" ? $"{Species} dolu · {FillText}" : $"{Species} · {reason}");
#if UNITY_EDITOR || ATLANTIS_DEV
            if (previous != next)
                Debug.Log($"[CreatureCompanion] {Growth.id}: {previous} -> {next} {reason}", this);
#endif
        }

        private void Update()
        {
            if (IsHeld || Time.deltaTime <= 0f)
                return;

            double now = Time.timeAsDouble;
            posedWork = false;
            Vector3 previous = transform.position;
            bool swimming = hopping;
            AnimatePlacement(now);
            if (IsRidden)
                UpdateRide(now);
            else if (hopping)
                AdvanceHop(now);
            else
                UpdateGroundOrder(now);

            if (!IsHeld && !posedWork)
            {
                Vector3 travelled = transform.position - previous;
                float distance = Flat(travelled).sqrMagnitude > 0.000001f ? travelled.magnitude : 0f;
                visual.PoseCompanionMotion(distance, swimming || IsShortSwimming, Time.deltaTime);
            }
            if (IsRidden)
                SyncRiderToSeat();
            if (ring != null && ring.enabled && site != null && now >= nextMarkerUpdate)
            {
                ProjectRing();
                nextMarkerUpdate = now + 0.2d;
            }
        }

        private void UpdateGroundOrder(double now)
        {
            // Published excavation colliders can change between any two steps, including while waiting.
            Vector3 facing = State == CompanionState.Digging && Flat(workPoint - transform.position).sqrMagnitude > 0.01f
                ? workPoint - transform.position : transform.forward;
            if (TryGround(transform.position + Vector3.up * MaxStep, 120f, out var ground))
                PlaceOn(ground, facing);
            else if (State != CompanionState.Waiting)
                ChangeState(CompanionState.Waiting, Unreachable);

            if (State != CompanionState.Digging && visual.FinishingCompanionSuction)
                return;
            switch (State)
            {
                case CompanionState.Following:
                    // The follow goal moves with the player: no stall abort; a far-behind companion catches up near the player.
                    route.Reset(now);
                    deadline = now + RouteTimeLimit;
                    // If catch-up finds no free ground beside the player, keep walking instead of freezing.
                    bool far = Flat(owner.transform.position - transform.position).sqrMagnitude > CatchUpDistance * CatchUpDistance;
                    if (far && TryPlace())
                        break;
                    bool arrived = MoveTo(PlayerGroundGoal(FollowDistance), now);
                    if (arrived || Flat(transform.position - followCheck).sqrMagnitude > FollowStallDistance * FollowStallDistance)
                    {
                        followCheck = transform.position;
                        followCheckAt = now;
                        followStalls = 0;
                    }
                    else if (now - followCheckAt >= FollowStallSeconds)
                    {
                        // Pressed against a wall or ledge: try the other side first, then rejoin the diver.
                        followCheck = transform.position;
                        followCheckAt = now;
                        detourSign *= -1;
                        if (++followStalls >= 2 && TryPlace())
                            followStalls = 0;
                    }
                    break;
                case CompanionState.Returning:
                    UpdateRecall(now);
                    break;
                case CompanionState.MovingToTarget:
                    if (MoveTo(workPoint, now, Growth.kind == ExcavationToolKind.Shovel ? 0.48f : 0.34f))
                        ChangeState(CompanionState.Digging);
                    break;
                case CompanionState.Digging:
                    TickDig(now);
                    break;
                case CompanionState.Waiting:
                    break;
            }
        }

        public bool TryMount(out string message) => TryMount(out message, fromDeveloper: false);

        private bool TryMount(out string message, bool fromDeveloper)
        {
            message = "Canlı şu anda binmeye hazır değil";
            if (!IsRideable || IsRidden || !isActiveAndEnabled || owner.Mounted != null || (IsHeld && !fromDeveloper))
                return false;

            var player = owner.gameObject;
            var interactor = player.GetComponent<PlayerInteractor>();
            var vitals = player.GetComponent<PlayerVitals>();
            var swim = player.GetComponent<PlayerSwimController>();
            var capsule = player.GetComponent<CharacterController>();
            var look = player.GetComponent<FirstPersonLook>();
            var input = player.GetComponent<PlayerInputReader>();
            var camera = player.GetComponentInChildren<Camera>();
            bool developerMenu = false;
#if UNITY_EDITOR || ATLANTIS_DEV
            developerMenu = fromDeveloper && input != null && input.Menu == PlayerMenu.Developer &&
                input.SwimmingSuspendedByMenu;
#endif
            if (interactor == null || interactor.Override != null || vitals?.Vitals?.IsDead != false ||
                swim == null || capsule == null || !capsule.enabled || look == null ||
                input == null || !input.isActiveAndEnabled || camera == null ||
                ((input.HasMenu || !swim.enabled) && !developerMenu))
                return false;

            bool placed = IsHeld;
            if (placed && !owner.TryDeploy(Growth, out string placementMessage))
            {
                message = placementMessage;
                return false;
            }

            Physics.SyncTransforms();
            Vector3 entry = player.transform.position;
            if (seat == null || (fromDeveloper ? !FindExit(capsule, out entry) : !owner.InPickupRange(this)))
            {
                if (placed)
                    Hold();
                if (fromDeveloper && seat != null)
                    message = CannotDismount;
                return false;
            }

            riderInteractor = interactor;
            riderVitals = vitals;
            riderSwim = swim;
            riderController = capsule;
            riderLook = look;
            rideInput = input;
            riderCamera = camera;
            riderVisual = player.GetComponent<IRiderVisual>();
            preRidePosition = entry;
            savedCameraPosition = camera.transform.localPosition;
            savedCameraRotation = camera.transform.localRotation;
            savedCameraMask = camera.cullingMask;
            savedPitch = look.Pitch;
            cameraVelocity = Vector3.zero;
            rideCameraReady = false;
            climbPressed = rideStrike = rideSuctionHeld = false;
            climbUntil = 0d;
            rideFeedback = null;
            hopping = false;
            pickupOnArrival = false;
            site = null;
            owner.Mounted = this;
            riderVitals.Died += ExitOnDeath;
            riderVitals.Respawned += ExitAtCheckpoint;
            riderVitals.ReturnedToCheckpoint += ExitAtCheckpoint;
            riderInteractor.Override = this;
            rideInput.SetRideControls(true);
            riderController.enabled = false;
            riderLook.SetMountedView(true, Mathf.Max(12f, savedPitch));
            riderCamera.cullingMask |= LayerMask.GetMask(FirstPersonLook.CharacterHeadLayer);
            owner.Tool.ResetAfterMountChange();
            ChangeState(CompanionState.Ridden);
            UpdateRiderView();
            message = Summary;
            return true;
        }

        public bool TryDismount(bool force = false)
        {
            if (!IsRidden)
                return false;
            Physics.SyncTransforms();
            if (riderController != null && FindExit(riderController, out Vector3 position))
                riderController.transform.position = position;
            else if (!force)
            {
                owner.Report(CannotDismount);
                return false;
            }
            else if (riderController != null)
                riderController.transform.position = CanOccupy(riderController, preRidePosition)
                    ? preRidePosition : riderVitals != null ? riderVitals.CheckpointPosition : riderController.transform.position;
            ReleaseRider();
            return true;
        }

        private void ExitOnDeath() => TryDismount(force: true);
        private void ExitAtCheckpoint() => ReleaseRider();

        private void ReleaseRider()
        {
            if (!IsRidden)
                return;
            if (riderVitals != null)
            {
                riderVitals.Died -= ExitOnDeath;
                riderVitals.Respawned -= ExitAtCheckpoint;
                riderVitals.ReturnedToCheckpoint -= ExitAtCheckpoint;
            }
            if (riderInteractor != null && ReferenceEquals(riderInteractor.Override, this))
                riderInteractor.Override = null;
            if (riderLook != null)
                riderLook.SetMountedView(false, savedPitch);
            if (riderCamera != null)
            {
                riderCamera.transform.SetLocalPositionAndRotation(savedCameraPosition, savedCameraRotation);
                riderCamera.cullingMask = savedCameraMask;
            }
            if (riderController != null)
                riderController.enabled = true;
            if (rideInput != null && rideInput.isActiveAndEnabled)
                rideInput.SetRideControls(false);
            else if (riderSwim != null)
                riderSwim.enabled = true;
            RideSuctionActive = false;
            climbUntil = 0d;
#if UNITY_EDITOR || ATLANTIS_DEV
            autoDriveUntil = 0d;
#endif
            if (owner != null)
            {
                owner.Mounted = null;
                if (owner.Tool != null)
                    owner.Tool.ResetAfterMountChange();
            }
            ChangeState(CompanionState.Waiting);
        }

        private bool FindExit(CharacterController capsule, out Vector3 position)
        {
            Vector3 origin = seat != null ? seat.position : transform.position + Vector3.up * 1.2f;
            float reach = CollisionRadius + capsule.radius + 0.75f;
            Quaternion yaw = Quaternion.LookRotation(Flat(transform.forward));
            foreach (Vector3 direction in ExitDirections)
            {
                Vector3 candidate = origin + yaw * direction * reach;
                if (CanOccupy(capsule, candidate) && ClearExitPath(capsule, origin, candidate))
                {
                    position = candidate;
                    return true;
                }
            }
            position = default;
            return false;
        }

        private bool CanOccupy(CharacterController capsule, Vector3 position)
        {
            PlayerCapsule(capsule, position, out Vector3 lower, out Vector3 upper, out float radius);
            if (!InsideBoundary(position, radius) ||
                TryGround(upper + Vector3.up * radius, capsule.height + radius, out var ground) &&
                ground.point.y >= lower.y - radius)
                return false;
            int count;
            while ((count = Physics.OverlapCapsuleNonAlloc(lower, upper, radius, overlaps,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == overlaps.Length)
                Array.Resize(ref overlaps, overlaps.Length * 2);
            for (int i = 0; i < count; i++)
                if (!overlaps[i].transform.IsChildOf(capsule.transform))
                    return false;
            return true;
        }

        private bool ClearExitPath(CharacterController capsule, Vector3 origin, Vector3 candidate)
        {
            PlayerCapsule(capsule, origin, out Vector3 lower, out Vector3 upper, out float radius);
            Vector3 path = candidate - origin;
            int count;
            while ((count = Physics.CapsuleCastNonAlloc(lower, upper, radius, path.normalized, hits, path.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == hits.Length)
                Array.Resize(ref hits, hits.Length * 2);
            for (int i = 0; i < count; i++)
                if (!hits[i].transform.IsChildOf(capsule.transform))
                    return false;
            return true;
        }

        private static void PlayerCapsule(CharacterController capsule, Vector3 position,
            out Vector3 lower, out Vector3 upper, out float radius)
        {
            Vector3 scale = capsule.transform.lossyScale;
            radius = capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            Vector3 extent = Vector3.up * Mathf.Max(0f, capsule.height * Mathf.Abs(scale.y) * 0.5f - radius);
            Vector3 center = position + capsule.transform.TransformVector(capsule.center);
            lower = center - extent;
            upper = center + extent;
        }

        private bool InsideBoundary(Vector3 point, float margin) =>
            owner.Boundary == null || owner.Boundary.Contains(point, margin);

        private void LateUpdate()
        {
            if (IsRidden)
                UpdateRiderView();
        }

        private void SyncRiderToSeat()
        {
            if (riderLook != null && seat != null)
                riderLook.transform.position = seat.position;
        }

        private void UpdateRiderView()
        {
            if (riderLook == null || riderCamera == null || seat == null)
                return;
            SyncRiderToSeat();
            Vector3 focus = seat.position + Vector3.up * (riderVisual?.SeatedEyeHeight ?? FallbackSeatedEyeHeight);
            Quaternion orbit = Quaternion.Euler(riderLook.Pitch, riderLook.transform.eulerAngles.y, 0f);
            Vector3 desired = focus + orbit * (Vector3.back * 6.5f) + Vector3.up * 1.1f;
            Vector3 visible = ShortenCameraArm(focus, desired);
            // Smooth extension; retract immediately when geometry moves into the arm.
            Vector3 eye = rideCameraReady && (visible - desired).sqrMagnitude < 0.0001f
                ? Vector3.SmoothDamp(lastCameraPosition, visible, ref cameraVelocity, 0.12f)
                : visible;
            eye = ShortenCameraArm(focus, eye);
            if ((eye - desired).sqrMagnitude > 0.0001f && (visible - desired).sqrMagnitude > 0.0001f)
                cameraVelocity = Vector3.zero;
            riderCamera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye, Vector3.up));
            lastCameraPosition = eye;
            rideCameraReady = true;
        }

        private Vector3 ShortenCameraArm(Vector3 focus, Vector3 eye)
        {
            Vector3 arm = eye - focus;
            float length = arm.magnitude;
            if (length < 0.001f)
                return eye;
            Vector3 direction = arm / length;
            int count;
            while ((count = Physics.SphereCastNonAlloc(focus, CameraRadius, direction, hits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == hits.Length)
                Array.Resize(ref hits, hits.Length * 2);
            for (int i = 0; i < count; i++)
                if (!hits[i].transform.IsChildOf(owner.transform))
                    length = Mathf.Min(length, Mathf.Max(0.05f, hits[i].distance - 0.05f));
            return focus + direction * length;
        }

        private void UpdateRide(double now)
        {
            if (rideInput == null || !rideInput.isActiveAndEnabled || riderLook == null)
            {
                TryDismount(force: true);
                return;
            }
            bool enabledInput = !rideInput.HasMenu && !rideInput.WheelCapturesInput;
            Vector2 move = enabledInput ? rideInput.MoveInput : Vector2.zero;
            bool climb = enabledInput && rideInput.VerticalInput > 0f;
            bool held = enabledInput && rideInput.IsUseToolHeld;
            bool pressed = enabledInput && rideInput.RideToolPressed;
#if UNITY_EDITOR || ATLANTIS_DEV
            if (enabledInput && now < autoDriveUntil)
            {
                if (move != Vector2.zero || climb || held || pressed)
                    autoDriveUntil = 0d;
                else
                {
                    move = Vector2.up;
                    pressed = held = true;
                }
            }
#endif
            Vector3 direction = riderLook.transform.rotation * new Vector3(move.x, 0f, move.y);
            Drive(direction, climb, enabledInput && riderSwim.SprintInput, now);
            if (enabledInput && IsRidden)
                TickRideDig(now, pressed, held);
            else
                rideStrike = rideSuctionHeld = RideSuctionActive = false;
        }

        private void Drive(Vector3 direction, bool climb, bool sprint, double now)
        {
            if (!climb)
                climbPressed = false;
            if (hopping)
            {
                AdvanceHop(now);
                return;
            }

            Vector3 start = transform.position;
            Vector3 heading = Flat(transform.forward).normalized;
            float dt = Mathf.Min(Time.deltaTime, 0.06f);
            float magnitude = Mathf.Clamp01(direction.magnitude);
            if (magnitude > 0.01f)
                heading = Vector3.RotateTowards(heading, direction.normalized, RideTurnSpeed * Mathf.Deg2Rad * dt, 0f);

            bool hasGround = TryRideGround(start, out var ground);
            bool grounded = hasGround && IsRideSupport(ground) &&
                Mathf.Abs(start.y - ground.point.y - FootClearance) <= 0.08f;
            if (grounded && now >= climbUntil)
            {
                climbUntil = 0d;
                if (climb && !climbPressed)
                {
                    climbPressed = true;
                    climbStartPosition = start;
                    climbUntil = now + RideClimbSeconds;
                }
            }

            float step = stats.walkSpeed * (sprint ? 1.3f : 1f) * magnitude * dt;
            Vector3 next = start + heading * step;
            if (now < climbUntil)
            {
                float rise = Mathf.Clamp(climbStartPosition.y + RideClimbHeight - start.y, 0f, RideClimbRiseSpeed * dt);
                Vector3 lifted = start + Vector3.up * rise;
                if (Blocked(start, lifted, ground.collider))
                    lifted = start;
                next.y = lifted.y;
                if (!InsideBoundary(next, CollisionRadius) || !TryRideGround(next, out var surface) ||
                    !IsRideSupport(surface) || next.y < surface.point.y + FootClearance || Blocked(lifted, next))
                    next = lifted;
                transform.SetPositionAndRotation(next, Quaternion.LookRotation(heading));
                return;
            }

            float descent = dt * 5f;
            if (InsideBoundary(next, CollisionRadius) && TryRideGround(next, out var landing) && IsRideSupport(landing))
            {
                float desiredY = landing.point.y + FootClearance;
                // After a climb, a drop of more than a step must fit the capsule at the arrival point. Normal
                // walking keeps the step-by-step descent, so the creature can still enter its own trench.
                if (climbUntil > 0d && start.y - desiredY > RideStepHeight &&
                    RimAboveStep(new Vector3(next.x, desiredY, next.z), landing.normal))
                {
                    RecoverClimbLanding(start, heading);
                    return;
                }
                next.y = Mathf.Max(desiredY, start.y - descent);
                if (desiredY - start.y <= RideStepHeight && !Blocked(start, next, landing.collider))
                {
                    if (next.y <= desiredY + 0.005f)
                        PlaceOn(landing, heading);
                    else
                    {
                        swimUntil = now + 0.08d;
                        transform.SetPositionAndRotation(next, Quaternion.LookRotation(heading));
                    }
                    return;
                }
            }
            if (grounded && step > 0f && InsideBoundary(start + heading * HopReach, CollisionRadius) &&
                TryStartHop(heading, HopReach, now))
                return;

            // Settle vertically if horizontal movement is blocked or the previous bite removed ground.
            // Never rise more than a step: the tall ground probe can see an overhang above the creature.
            if (hasGround && IsRideSupport(ground) && ground.point.y + FootClearance <= start.y + RideStepHeight)
            {
                if (climbUntil > 0d && start.y - (ground.point.y + FootClearance) > RideStepHeight &&
                    RimAboveStep(new Vector3(start.x, ground.point.y + FootClearance, start.z), ground.normal))
                {
                    RecoverClimbLanding(start, heading);
                    return;
                }
                next = new Vector3(start.x, Mathf.Max(ground.point.y + FootClearance, start.y - descent), start.z);
                if (!Blocked(start, next, ground.collider))
                {
                    if (next.y <= ground.point.y + FootClearance + 0.005f)
                        PlaceOn(ground, heading);
                    else
                        transform.SetPositionAndRotation(next, Quaternion.LookRotation(heading));
                    return;
                }
            }

            if (climbUntil > 0d)
                RecoverClimbLanding(start, heading);
        }

        private void RecoverClimbLanding(Vector3 start, Vector3 heading)
        {
            climbUntil = 0d;
            Physics.SyncTransforms();
            if (TryClimbLanding(start, heading) || TryClimbLanding(climbStartPosition, heading))
                return;

            for (int ring = 1; ring <= 2; ring++)
            {
                float distance = ring * CollisionRadius;
                for (int angle = 0; angle < 360; angle += 45)
                {
                    Vector3 offset = Quaternion.AngleAxis(angle, Vector3.up) * heading * distance;
                    if (TryClimbLanding(start + offset, heading))
                        return;
                }
            }
            // If there is no clear landing nearby, collect the creature through the normal forced exit.
            Hold();
        }

        private bool TryClimbLanding(Vector3 point, Vector3 heading)
        {
            if (!InsideBoundary(point, CollisionRadius) || !TryRideGround(point, out var ground) || !IsRideSupport(ground))
                return false;

            Vector3 landing = ground.point + Vector3.up * FootClearance;
            Vector3 start = transform.position;
            Vector3 aboveLanding = new(landing.x, start.y, landing.z);
            // Move sideways at climb height before dropping, so an obstacle directly below can be cleared.
            if (landing.y > Mathf.Min(start.y, point.y) + RideStepHeight || Blocked(start, aboveLanding) ||
                Blocked(aboveLanding, landing, ground.collider) || RimAboveStep(landing, ground.normal))
                return false;

            PlaceOn(ground, heading);
            return true;
        }

        // The drop cast measures its step tolerance from the air. At the arrival point, a capsule raised by one
        // step must touch nothing, ground included: support under the feet is allowed, a dug rim or ridge cutting
        // into the body is not, and a walkable slope under the raised capsule still fits.
        private bool RimAboveStep(Vector3 feet, Vector3 supportNormal)
        {
            float radius = CollisionRadius;
            // On a slope the support plane itself rises under the sphere; clear it by the slope, not just a step.
            // The 0.05 m margin covers PhysX contact offsets in overlap queries.
            float slopeClearance = radius / Mathf.Max(supportNormal.y, MinWalkableNormalY) + 0.05f;
            float lowHeight = Mathf.Max(RideStepHeight + radius, slopeClearance);
            Vector3 low = feet + Vector3.up * lowHeight;
            Vector3 high = feet + Vector3.up * Mathf.Max(lowHeight, CollisionHeight - radius);
            int count;
            while ((count = Physics.OverlapCapsuleNonAlloc(low, high, radius, overlaps,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == overlaps.Length)
                Array.Resize(ref overlaps, overlaps.Length * 2);
            for (int i = 0; i < count; i++)
                if (!overlaps[i].transform.IsChildOf(owner.transform) && !overlaps[i].transform.IsChildOf(transform))
                    return true;
            return FootprintAboveSupport(feet, supportNormal);
        }

        // The raised capsule cannot see a ridge on the same ground mesh beside the feet. Reject any ground under
        // the footprint that stands more than a step above both the feet and the support plane through them.
        // Dug ground is a height field: every grid vertex under the footprint is checked exactly, so no ridge
        // falls between samples. Other ground uses ring samples.
        private bool FootprintAboveSupport(Vector3 feet, Vector3 supportNormal)
        {
            Vector3 normal = supportNormal.y > 0.01f ? supportNormal.normalized : Vector3.up;
            bool TooHigh(Vector3 offset, float height) =>
                height + FootClearance > Mathf.Max(feet.y, feet.y - (normal.x * offset.x + normal.z * offset.z) / normal.y) +
                    RideStepHeight;

            ExcavationSite dug = TryRideGround(feet, out var under) ? ExcavationSite.OwnerOf(under.collider) : null;
            if (dug != null && dug.State != null)
            {
                var grid = dug.State.Grid;
                float spacing = grid.Spacing, reach = CollisionRadius;
                Vector3 local = dug.ToLocal(feet);
                int minX = Mathf.Max(0, Mathf.FloorToInt((local.x - reach) / spacing));
                int maxX = Mathf.Min(grid.CellsX, Mathf.CeilToInt((local.x + reach) / spacing));
                int minZ = Mathf.Max(0, Mathf.FloorToInt((local.z - reach) / spacing));
                int maxZ = Mathf.Min(grid.CellsZ, Mathf.CeilToInt((local.z + reach) / spacing));
                for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                {
                    var offset = new Vector3(x * spacing - local.x, 0f, z * spacing - local.z);
                    // Read the published collider, not the authority grid, which can run ahead of physics.
                    Vector3 vertex = feet + offset;
                    if (offset.sqrMagnitude <= reach * reach &&
                        dug.TryPublishedGroundHeight(new Ray(vertex + Vector3.up * RideGroundProbeHeight, Vector3.down),
                            out float published) && TooHigh(offset, published))
                        return true;
                }
            }

            for (int ring = 1; ring <= FootprintRings; ring++)
            {
                float distance = CollisionRadius * ring / FootprintRings;
                for (int i = 0; i < FootprintRays; i++)
                {
                    Vector3 offset = Quaternion.AngleAxis(i * 360f / FootprintRays, Vector3.up) * Vector3.forward * distance;
                    // Rings cover natural ground and other sites; the grid scan above already covered this site.
                    if (TryRideGround(feet + offset, out var ground) &&
                        (dug == null || ExcavationSite.OwnerOf(ground.collider) != dug) && TooHigh(offset, ground.point.y))
                        return true;
                }
            }
            return false;
        }

        private void TickRideDig(double now, bool pressed, bool held)
        {
            bool crab = Tool.mode == ExcavationToolMode.Press;
            if (!crab)
                rideSuctionHeld = held && (pressed || rideSuctionHeld);
            if (crab ? !pressed && !rideStrike : !rideSuctionHeld)
            {
                RideSuctionActive = false;
                rideFeedback = null;
                return;
            }
            if (Stock.Free == 0 && !(crab && rideStrike && contact && now < strikeStart + stats.digInterval))
            {
                ReportRideWork($"Dolu · {FillText}");
                rideStrike = RideSuctionActive = false;
                return;
            }

            if (crab && (!rideStrike || contact && now >= strikeStart + stats.digInterval))
            {
                rideStrike = pressed || (rideStrike && held);
                if (!rideStrike)
                    return;
                strikeStart = now;
                contact = false;
            }
            float stroke = (float)Math.Clamp((now - strikeStart) / stats.digInterval, 0d, 1d);
            bool bite = crab && !contact && stroke >= ShovelStroke.BiteProgress;
            Vector3 ahead = transform.position + Flat(transform.forward).normalized * (CollisionRadius + 0.65f);
            Vector3 work = ahead;
            if (TryGround(ahead + Vector3.up * 1.1f, 4f, out var surface))
                work = surface.point;
            posedWork = true;
            bool ready = visual.PoseCompanionWork(stroke, strikeStart, bite, work, Time.deltaTime);
            RideSuctionActive = false;
            if (!ready || (!crab && now < nextTick))
            {
                if (!crab && ready)
                    RideSuctionActive = rideFeedback == null;
                return;
            }

            contact = true;
            nextTick = now + stats.digInterval;
            Vector3 tip = WorkSocket != null ? WorkSocket.position : ahead;
            Vector3 heading = Flat(transform.forward).normalized;
            if (!Physics.Raycast(tip + Vector3.up * 0.7f, Vector3.down, out var hit, 4f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                ReportRideWork(owner.Tool.TargetHint(ExcavationTarget.Outside));
                return;
            }
            ExcavationTarget target = owner.Tool.DescribeCompanionGround(hit, Tool, Stock, out var patch, out var point, heading);
            if (target != ExcavationTarget.Diggable)
            {
                ReportRideWork(target == ExcavationTarget.Full ? $"Dolu · {FillText}" : owner.Tool.TargetHint(target));
                return;
            }

            DigOutcome result = patch.Dig(point, Tool, heading, Stock);
            if (result.Result == DigResult.Dug)
            {
                rideFeedback = null;
                RideSuctionActive = !crab;
                owner.Tool.NotifyRideDig(this, result, point, hit.normal);
                if (Stock.Free == 0)
                {
                    RideSuctionActive = false;
                    ReportRideWork($"Dolu · {FillText}");
                }
            }
            else
                ReportRideWork(result.Result == DigResult.Full ? $"Dolu · {FillText}" :
                    owner.Tool.TargetHint(ExcavationTool.Describe(result.Result)));
        }

        private void ReportRideWork(string message)
        {
            if (rideFeedback == message)
                return;
            rideFeedback = message;
            owner.Report($"{Species} · {message}");
        }

#if UNITY_EDITOR || ATLANTIS_DEV
        internal bool DeveloperMount(out string message) => TryMount(out message, fromDeveloper: true);

        internal void DeveloperAutoDrive(float seconds)
        {
            if (IsRidden)
                autoDriveUntil = Time.timeAsDouble + seconds;
        }
#endif

        private void UpdateRecall(double now)
        {
            Transform player = owner.transform;
            Vector3 heading = Flat(player.forward).normalized;
            if (!hasRecallGround || Flat(player.position - recallPosition).sqrMagnitude > 0.25f ||
                Vector3.Dot(heading, recallHeading) < 0.9f)
            {
                recallPosition = player.position;
                recallHeading = heading;
                hasRecallGround = FindRecallGround();
            }
            if (!hasRecallGround || !TryGround(recallGround.point + Vector3.up * MaxStep, MaxStep * 2f, out var ground) ||
                ground.normal.y < MinWalkableNormalY)
            {
                ChangeState(CompanionState.Waiting, Unreachable);
                return;
            }

            float heightError = Mathf.Abs(transform.position.y - (ground.point.y + FootClearance));
            if (!MoveTo(ground.point, now, heightError <= RecallHeightTolerance ? 0.08f : 0f))
                return;

            if (heightError > RecallHeightTolerance)
                ChangeState(CompanionState.Waiting, Unreachable);
            else if (pickupOnArrival && owner.InPickupRange(this))
                PickUp();
            else
                ChangeState(CompanionState.Waiting, pickupOnArrival ? "Toplamak için yaklaş" : null);
        }

        private bool FindRecallGround()
        {
            // Prefer the ordinary position behind the player. If it is in a cut, try the nearby rim.
            bool found = Sample(-recallHeading * RecallDistance, out recallGround);
            foreach (float angle in RecallBearings)
            {
                Vector3 offset = Quaternion.AngleAxis(angle, Vector3.up) * -recallHeading * RecallRimReach;
                if (Sample(offset, out var candidate) && (!found || candidate.point.y > recallGround.point.y + FootClearance))
                {
                    recallGround = candidate;
                    found = true;
                }
            }
            return found;

            bool Sample(Vector3 offset, out RaycastHit ground) =>
                TryGround(recallPosition + offset + Vector3.up * MaxStep, 120f, out ground) &&
                ground.normal.y >= MinWalkableNormalY &&
                !Blocked(ground.point + Vector3.up * 0.10f, ground.point + Vector3.up * FootClearance);
        }

        private Vector3 PlayerGroundGoal(float distance)
        {
            Transform player = owner.transform;
            // Player height never pulls the creature off the seabed.
            return player.position - Flat(player.forward).normalized * distance;
        }

        private bool MoveTo(Vector3 target, double now, float arrival = 0.24f)
        {
            Vector3 motion = Flat(target - transform.position);
            float distance = motion.magnitude;
            if (distance <= arrival + 0.002f)
                return true;
            RouteStatus progress = route.Update(distance, now);
            if (progress == RouteStatus.Abort || now >= deadline)
            {
                ChangeState(CompanionState.Waiting, Unreachable);
                return false;
            }
            if (progress == RouteStatus.Reorient)
                detourSign *= -1;

            float remaining = distance - arrival;
            float step = Mathf.Min(remaining, stats.walkSpeed * Mathf.Min(Time.deltaTime, 0.06f));
            foreach (float angle in Detours)
            {
                Vector3 heading = Quaternion.AngleAxis(angle * detourSign, Vector3.up) * (motion / distance);
                Vector3 next = transform.position + heading * step;
                if (IsRideable && !InsideBoundary(next, CollisionRadius))
                    continue;
                if (TryGround(next + Vector3.up * MaxStep, MaxStep * 2f, out var ground) &&
                    ground.normal.y >= MinWalkableNormalY)
                {
                    float rise = ground.point.y + FootClearance - transform.position.y;
                    if (Mathf.Abs(rise) <= Mathf.Max(0.035f, step * 1.18f) && !Blocked(transform.position, ground.point))
                    {
                        if (Mathf.Abs(rise) > 0.085f)
                            swimUntil = now + 0.15d;
                        PlaceOn(ground, heading);
                        break;
                    }
                }
                if (angle == 0f && TryStartHop(heading, Mathf.Min(remaining, HopReach), now))
                    break;
            }
            return false;
        }

        private bool TryStartHop(Vector3 heading, float reach, double now)
        {
            Vector3 start = transform.position;
            Vector3 point = start + heading * reach;
            if (reach < 0.25f || IsRideable && !InsideBoundary(point, CollisionRadius))
                return false;
            bool hasGround = IsRidden ? TryRideGround(point, out var ground) :
                TryGround(point + Vector3.up * MaxStep, MaxStep * 2f, out ground);
            if (!hasGround ||
                ground.normal.y < MinWalkableNormalY || Mathf.Abs(ground.point.y + FootClearance - start.y) > HopLift)
                return false;

            Vector3 end = ground.point + Vector3.up * FootClearance;
            Vector3 apex = (start + end) * 0.5f + Vector3.up * HopLift;
            // Check both legs of the arc before leaving the seabed.
            if (Blocked(start, apex) || Blocked(apex, end))
                return false;
            hopping = true;
            hopStart = start;
            hopHeading = heading;
            hopGround = ground;
            hopStarted = now;
            return true;
        }

        private void AdvanceHop(double now)
        {
            float progress = (float)Math.Clamp((now - hopStarted) / HopSeconds, 0d, 1d);
            Vector3 end = hopGround.point + Vector3.up * FootClearance;
            Vector3 next = Vector3.Lerp(hopStart, end, progress) +
                Vector3.up * (HopLift * (1f - Mathf.Abs(2f * progress - 1f)));
            bool hasSurface = IsRidden ? TryRideGround(next, out var surface) :
                TryGround(next + Vector3.up * MaxStep, MaxStep * 2f, out surface);
            if (Blocked(transform.position, next) ||
                (hasSurface && surface.point.y > next.y - FootClearance + 0.005f) ||
                (progress >= 1f && !hasSurface))
            {
                hopping = false;
                transform.position = hopStart;
                if (!IsRidden)
                    ChangeState(CompanionState.Waiting, Unreachable);
            }
            else if (progress >= 1f)
            {
                hopping = false;
                PlaceOn(surface, hopHeading);
            }
            else
                transform.SetPositionAndRotation(next, Quaternion.LookRotation(hopHeading, transform.up));
        }

        private bool TryGround(Vector3 origin, float length, out RaycastHit ground)
        {
            int count;
            while ((count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == hits.Length)
                Array.Resize(ref hits, hits.Length * 2);

            ground = default;
            float closest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.distance < closest && hit.normal.y > 0f && owner.IsGround(hit.collider))
                {
                    ground = hit;
                    closest = hit.distance;
                }
            }
            return ground.collider != null;
        }

        // A ray from below the rim misses the excavation surface and can hit the lower seabed behind it.
        private bool TryRideGround(Vector3 point, out RaycastHit ground) =>
            TryGround(point + Vector3.up * RideGroundProbeHeight, 120f + RideGroundProbeHeight, out ground);

        // Excavated walls are traversable at step height. Natural ground retains the slope limit.
        private static bool IsRideSupport(RaycastHit ground) =>
            ground.normal.y >= MinWalkableNormalY || ExcavationSite.OwnerOf(ground.collider) != null;

        private bool Blocked(Vector3 start, Vector3 end, Collider rideSupport = null)
        {
            Vector3 movement = end - start;
            float length = movement.magnitude;
            float radius = CollisionRadius;
            Vector3 low = Vector3.up * (radius + 0.08f);
            Vector3 high = Vector3.up * Mathf.Max(radius + 0.08f, CollisionHeight - radius);
            int count = 0;
            if (length >= 0.001f)
            {
                while ((count = Physics.CapsuleCastNonAlloc(start + low, start + high, radius, movement / length, hits, length,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == hits.Length)
                    Array.Resize(ref hits, hits.Length * 2);
                for (int i = 0; i < count; i++)
                {
                    var hit = hits[i];
                    if (hit.collider.transform.IsChildOf(owner.transform))
                        continue;
                    // Ride ground probes already check the foot height and slope. The wide capsule can
                    // touch that same surface ahead of the feet, within the permitted step height.
                    if (hit.collider == rideSupport &&
                        (hit.distance <= 0.001f || hit.point.y <= Mathf.Max(start.y, end.y) + RideStepHeight))
                        continue;
                    if (!owner.IsGround(hit.collider) || hit.normal.y < MinWalkableNormalY)
                        return true;
                }
            }
            while ((count = Physics.OverlapCapsuleNonAlloc(end + low, end + high, radius, overlaps,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == overlaps.Length)
                Array.Resize(ref overlaps, overlaps.Length * 2);
            for (int i = 0; i < count; i++)
                if (!overlaps[i].transform.IsChildOf(owner.transform) && !owner.IsGround(overlaps[i]))
                    return true;
            return false;
        }

        private void PlaceOn(RaycastHit ground, Vector3 heading)
        {
            Vector3 normal = Vector3.RotateTowards(Vector3.up, ground.normal, 30f * Mathf.Deg2Rad, 0f);
            Vector3 forward = Vector3.ProjectOnPlane(Flat(heading).normalized, normal);
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.ProjectOnPlane(Vector3.forward, normal);
            transform.SetPositionAndRotation(ground.point + Vector3.up * FootClearance, Quaternion.LookRotation(forward, normal));
        }

        private void TickDig(double now)
        {
            if (site == null || !site.isActiveAndEnabled)
            {
                ChangeState(CompanionState.Waiting, "Çalışma alanı yok");
                return;
            }
            if (site.IsLocked)
            {
                ChangeState(CompanionState.Waiting, owner.Tool.TargetHint(ExcavationTarget.Locked));
                return;
            }
            if (!site.State.HasDigCapacity(Stock))
            {
                ChangeState(CompanionState.Waiting, "Dolu");
                return;
            }

            bool crab = Tool.mode == ExcavationToolMode.Press;
            if (crab && contact && now >= strikeStart + stats.digInterval)
            {
                if (workTicks >= 3 && AdvanceWorkPoint())
                    return;
                strikeStart = now;
                contact = false;
            }
            float stroke = (float)Math.Clamp((now - strikeStart) / stats.digInterval, 0d, 1d);
            bool bite = crab && !contact && stroke >= ShovelStroke.BiteProgress;
            Vector3 workSurface = workPoint;
            if (site.TryGroundHeight(workPoint, out float height))
                workSurface.y = height;
            posedWork = true;
            bool ready = visual.PoseCompanionWork(stroke, strikeStart, bite, workSurface, Time.deltaTime);
            if (!ready || (!crab && now < nextTick))
                return;

            // Rock is checked where the tool bites, not under the body: the creature may stand on rock beside sand.
            if (Physics.Raycast(workSurface + Vector3.up * BodyHeight, Vector3.down, out var hit, BodyHeight + MaxStep,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<ExcavationRock>() != null)
            {
                if (!AdvanceWorkPoint())
                    ChangeState(CompanionState.Waiting, owner.Tool.TargetHint(ExcavationTarget.HardLayer));
                return;
            }

            contact = true;
            nextTick = now + stats.digInterval;
            DigOutcome result = site.Dig(workPoint, Tool, transform.forward, Stock);
            if (result.Result == DigResult.Dug)
            {
                if (result.ChangedSamples > 0)
                {
                    workTicks++;
                    idleSince = double.NaN;
                }
                // Fractional ticks can report Dug without changing the grid; bound the wait in time, not attempts.
                else if (double.IsNaN(idleSince))
                    idleSince = now;
                else if (now - idleSince >= MaxIdleSeconds)
                {
                    if (!AdvanceWorkPoint())
                        ChangeState(CompanionState.Waiting, "Çalışma alanı tamamlandı");
                    return;
                }
                if (!site.State.HasDigCapacity(Stock))
                    ChangeState(CompanionState.Waiting, "Dolu");
                else if (!crab && workTicks >= 3)
                    AdvanceWorkPoint();
                return;
            }

            if (result.Result == DigResult.NothingToDig && AdvanceWorkPoint())
                return;
            string reason = result.Result switch
            {
                DigResult.Full => "Dolu",
                DigResult.Locked => owner.Tool.TargetHint(ExcavationTarget.Locked),
                DigResult.Protected => owner.Tool.TargetHint(ExcavationTarget.Protected),
                DigResult.HardLayer => owner.Tool.TargetHint(ExcavationTarget.HardLayer),
                _ => "Çalışma alanı tamamlandı"
            };
            ChangeState(CompanionState.Waiting, reason);
        }

        private bool AdvanceWorkPoint()
        {
            while (sample < WorkPoints - 1)
            {
                Vector3 offset = Quaternion.AngleAxis(sample++ * 90f, Vector3.up) * Vector3.forward;
                Vector3 point = orderPoint + offset * (WorkRadius * 0.65f);
                if (!site.Contains(point))
                    continue;
                workPoint = point;
                workTicks = 0;
                idleSince = double.NaN;
                ChangeState(CompanionState.MovingToTarget);
                return true;
            }
            return false;
        }

        private void AnimatePlacement(double now)
        {
            float progress = (float)Math.Clamp((now - placedAt) / PlacementSeconds, 0d, 1d);
            const float peak = 0.72f;
            float scale = progress <= peak ? Mathf.SmoothStep(0.72f, 1.04f, progress / peak) :
                Mathf.SmoothStep(1.04f, 1f, (progress - peak) / (1f - peak));
            model.transform.localScale = modelScale * scale;
        }

        private void ShowRing()
        {
            if (ring == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null)
                    shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null)
                    return;
                markerMaterial = new Material(shader);
                markerMaterial.color = Growth.kind == ExcavationToolKind.Shovel
                    ? new Color(1f, 0.47f, 0.14f) : new Color(0.23f, 1f, 0.83f);
                ring = MarkerLine("Çalışma alanı", 0.075f, 32);
                ring.loop = true;
                beacon = MarkerLine("Kazı hedefi", 0.10f, 5);
            }
            ProjectRing();
        }

        private LineRenderer MarkerLine(string label, float width, int points)
        {
            var marker = new GameObject(label);
            marker.transform.SetParent(transform, false);
            var line = marker.AddComponent<LineRenderer>();
            line.sharedMaterial = markerMaterial;
            line.useWorldSpace = true;
            line.widthMultiplier = width;
            line.positionCount = points;
            line.numCapVertices = 4;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private void ProjectRing()
        {
            for (int i = 0; i < 32; i++)
            {
                float angle = i * (2f * Mathf.PI / 32f);
                Vector3 point = orderPoint + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (WorkRadius * 1.65f);
                ring.SetPosition(i, MarkerPoint(point));
            }
            Vector3 center = MarkerPoint(orderPoint);
            Vector3 side = Vector3.Cross(Vector3.up, Flat(center - owner.transform.position).normalized) * 0.25f;
            beacon.SetPosition(0, center + Vector3.up * 0.36f - side);
            beacon.SetPosition(1, center);
            beacon.SetPosition(2, center + Vector3.up * 0.36f + side);
            beacon.SetPosition(3, center);
            beacon.SetPosition(4, center + Vector3.up * 0.92f);
        }

        private Vector3 MarkerPoint(Vector3 point)
        {
            return TryGround(point + Vector3.up * 3f, 120f, out var ground)
                ? ground.point + Vector3.up * 0.07f : point + Vector3.up * 0.07f;
        }

        public string GetPrompt(PlayerInventory inventory) => State == CompanionState.Held ? null :
            IsRidden ? "İn" : IsRideable ? $"Bin · {Species}" : $"{Species} tortusunu al · {FillText}";

        public void Interact(PlayerInventory inventory)
        {
            if (IsHeld || inventory == null || inventory.gameObject != owner.gameObject)
                return;
            if (IsRidden)
                TryDismount();
            else if (IsRideable)
            {
                if (!TryMount(out string message))
                    owner.Report(message);
            }
            else if (owner.CanTransfer(this, inventory, fromMenu: false))
                owner.Report(TransferSediment(inventory));
        }

        internal string TransferSediment(PlayerInventory inventory)
        {
            long grams = Stock.TransferTo(owner.Tool.Stock);
            if (grams > 0)
                inventory.RequestSave();
            return grams > 0 ? $"{Species} · {grams / 1000f:0.###} L aktarıldı" :
                Stock.Grams == 0 ? $"{Species} boş" : "Tortu çantan dolu";
        }

        private static Vector3 Flat(Vector3 vector) => new(vector.x, 0f, vector.z);

        private void OnDisable()
        {
            if (IsRidden)
                TryDismount(force: true);
        }

        private void OnDestroy()
        {
            if (markerMaterial != null)
                Destroy(markerMaterial);
            if (Tool != null)
                Destroy(Tool);
        }
    }
}
