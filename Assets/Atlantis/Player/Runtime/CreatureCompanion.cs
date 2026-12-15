using System;
using System.Collections.Generic;
using Atlantis.Core;
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Atlantis.Presentation")]
#if UNITY_EDITOR
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Atlantis.Tests.PlayMode")]
#endif

namespace Atlantis.Player
{
    public enum ContactMotion { Idle, Wait, Walk, Swim, Turn, Carry }

    public interface ICreatureCompanionVisual
    {
        bool SupportsCompanion { get; }
        bool FinishingCompanionSuction { get; }
        Transform CompanionToolSocket { get; }
        bool PoseCompanionWork(float progress, double started, bool contact, Vector3 target, float deltaTime,
            (float forwardDistance, float yawDegrees)? rideMotion = null);
        void PoseCompanionMotion(float distance, bool swimming, float deltaTime);
        void PoseRideMotion(float forwardDistance, float yawDegrees, float deltaTime);
        void PoseContactMotion(ContactMotion intent, float distance, float speed, float yawDegrees,
            CreatureGrowthLevel stats, float deltaTime);
        internal float ContactTurnSeconds { get; }
        internal (string Clip, float RunWeight, float Phase) ContactPlayback { get; }
        void PoseContactStroke(int points, float progress, bool field, float strokeSeconds, float deltaTime,
            bool recovering = false);
        float TransferSeconds { get; }
        void PoseTransfer(float elapsed);
        Transform MouthSocket { get; }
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
        internal const double RouteTimeLimit = 14d;
        private const string Unreachable = "Hedefe ulaşılamıyor";
        private const int WorkPoints = 5;
        private const float PlacementSeconds = 0.24f;
        private const float HopReach = 0.64f;
        private const float HopLift = 0.16f;
        private const float HopSeconds = 0.18f;
        private const float ContactRampSeconds = 0.35f;
        private const float ContactAreaRampSeconds = 0.12f;
        private const float ContactShortAreaDistance = 2.5f;
        private const float ContactSlowTurnAngle = 55f;
        private const float ContactPivotAngle = 90f;
        private const float ContactMaxTurnRate = 240f;
        private const float ContactWorkAngle = 5f;
        private const float RideTurnAcceleration = 400f;
        private const float RideAccelerationTime = 0.45f;
        private const float RideBrakeTime = 0.25f;
        private const float RideSprintMultiplier = 1.3f;
        private const float RideReverseMultiplier = 0.55f;
        private const float RideStepHeight = 0.42f;
        private const float RideGroundProbeHeight = ExcavationSite.LargeDigDepthMm / 1000f + RideStepHeight;
        private const float RideClimbHeight = 1.5f;
        // Ledge hop: path speed and the gap kept above the higher end of the path.
        private const float RideClimbSpeed = 5f;
        private const float RideClimbClearance = 0.12f;
        private const float CameraRadius = 0.3f;
        private const float RideCameraCenterSpeed = 90f;
        private const double RideCameraCenterDelay = 1d;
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
        private double whaleWaitUntil;
        private FleetCreature creature;
        private CreatureDigArea workArea;
        private (CompanionState Phase, Vector3 Position, float Yaw)? suspendedArea;
        private CompanionState? retryPhase;
        private double retryAt, nextGroundCheck;
        private int claimedCell = -1;
        private readonly List<int> claimedCells = new(CreatureGrowthLevel.MaxDigPoints);
        private int workedClaims, doneClaims, blockedClaims;
        // A cell under a movable obstruction is retried after this delay instead of being retired.
        private const double ObstructionRetrySeconds = 6d;
        private double transferStarted = double.NegativeInfinity, lastTransfer = double.NegativeInfinity;
        private double nextClaim;
        private Vector3 burrowTarget;
        private GameObject sandMound;
        private BoatSedimentProcessor deliveryBoat;
        private CapsuleCollider interaction;
        private BoxCollider rideInteraction;
        private CreatureGrowthLevel stats;
        private ExcavationToolDefinition[] partialStrokeTools;
        private GameObject model;
        private ICreatureCompanionVisual visual;
        private LineRenderer ring, beacon;
        private Vector3 modelScale, hopStart, hopFacing, hopRise, hopOver;
        private RaycastHit hopGround;
        private double placedAt, hopStarted, swimUntil, hopSeconds;
        private bool hopping, hopClimb;
        private Material markerMaterial;
        private ExcavationSite site;
        private Vector3 orderPoint, workPoint;
        private Vector3 recallPosition, recallHeading;
        private RaycastHit recallGround;
        private bool hasRecallGround;
        private int sample, workTicks, detourSign;
        private double deadline, nextTick, strikeStart;
        private double contactTurnTime, contactTurnSinceProgress;
        private Vector3 contactProgressPosition;
        private float contactSpeed;
        private bool contactDigAligned;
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
        private Vector3 preRidePosition, savedCameraPosition, cameraVelocity, lastCameraPosition, lastCameraFocus;
        private Quaternion savedCameraRotation;
        private int savedCameraMask;
        private float savedPitch;
        private float rideSpeed, rideYawSpeed, rideFacingYaw, rideCameraYawChange;
        private double rideMoveTimeWithoutLook;
        private bool rideStrike, rideSuctionHeld, rideCameraReady;
        private string rideFeedback;
#if UNITY_EDITOR || ATLANTIS_DEV
        private const double RideDemoDuration = 26d;
        private double developerRideUntil;
        private bool useRideDemo;
        private Vector2? developerRideMove;
        private bool developerCaptureDrive, developerRideReported;
#endif

        public CreatureGrowthDefinition Growth { get; private set; }
        internal (string Clip, float RunWeight, float Phase) ContactPlayback => visual.ContactPlayback;
        private float ContactTurnRate => visual.ContactTurnSeconds > 0f
            ? Mathf.Clamp(2.5f * stats.TurnDegrees / visual.ContactTurnSeconds, 90f, ContactMaxTurnRate) : 100f;
        private bool IsShortContactAreaMove => workArea != null &&
            (State is CompanionState.MovingToTarget or CompanionState.Digging) &&
            Flat(workPoint - transform.position).sqrMagnitude <= ContactShortAreaDistance * ContactShortAreaDistance;
        private Vector3 ContactWorkBearing => Flat(workPoint - transform.position);
        private bool IsFacingContactWork => ContactWorkBearing.sqrMagnitude <= 0.0001f ||
            Vector3.Angle(Flat(transform.forward), ContactWorkBearing) <= ContactWorkAngle;
        public string CreatureId => creature.Id;
        public string DisplayName { get; private set; }
        public int Level => creature.ResolveLevel(owner.Tool.Economy);
        public string AreaId => workArea?.Grid.Id;
        public string AreaName => workArea?.Name;
        internal (CompanionState Phase, Vector3 Position, float Yaw) SavePose =>
            suspendedArea ?? (retryPhase ?? State, transform.position, transform.eulerAngles.y);
        public int ClaimedCell => claimedCell;
        public IReadOnlyList<int> ClaimedCells => claimedCells;
        internal bool IsIdleForArea => IsHeld ||
            State == CompanionState.Waiting && (workArea == null || workArea.Grid.IsComplete);
        public bool IsBurrowing => State is CompanionState.BurrowingToCell or CompanionState.GoingToDelivery or
            CompanionState.ReturningToArea;
        public SedimentStock Stock { get; private set; }
        public CompanionState State { get; private set; }
        public string Reason { get; private set; }
        internal ExcavationToolDefinition Tool { get; private set; }
        internal Collider Interaction => IsRideable && rideInteraction != null ? (Collider)rideInteraction : interaction;
        internal bool IsHeld => State == CompanionState.Held;
        public bool IsRidden => State == CompanionState.Ridden;
        public bool IsRideable => stats?.rideable == true;
        public Transform WorkSocket => visual?.CompanionToolSocket;
        public Transform TransferSocket => Growth.UsesContactRig && model != null ? visual?.MouthSocket : null;
        public bool RideSuctionActive { get; private set; }
#if UNITY_EDITOR
        // The balance report only skips a stalled strip for an obstacle hit by the actual drive sweep.
        public Collider LastRideSweepBlocker { get; private set; }
#endif
        internal string WorkVerb => Growth.workVerb;
        internal bool HasWorldVisual => stats?.prefab != null &&
            stats.prefab.GetComponentInChildren<ICreatureCompanionVisual>() is { SupportsCompanion: true };
        public bool IsShortSwimming => !IsHeld && (hopping || Time.timeAsDouble < swimUntil);
        private float CollisionRadius => IsRideable ? Growth.rideBodyRadius : BodyRadius;
        private float CollisionHeight => IsRideable ? 2.6f : BodyHeight;
        private string Species => creature.IsPrimary && !string.IsNullOrEmpty(Growth.shortName) ? Growth.shortName : DisplayName;
        private long displayedGrams = -1, displayedCapacity = -1;
        private int displayedLevel;
        private string fillText, hudText, displayedStatus, displayedFill;
        public string FillText
        {
            get
            {
                long grams = Stock.Grams;
                long capacity = Stock.CapacityGrams;
                if (displayedGrams != grams || displayedCapacity != capacity)
                {
                    fillText = $"{grams / 1000f:0.#}/{capacity / 1000f:0.#} L";
                    displayedGrams = grams;
                    displayedCapacity = capacity;
                }
                return fillText;
            }
        }
        internal bool WaitingForWhale => whaleWaitUntil > Time.timeAsDouble;
        private bool PreserveFieldWindupOnHandoff =>
            workArea != null && Growth.UsesContactRig && Growth.waitForCurrentHaulRoundOnly;
        public string Status => suspendedArea.HasValue ? "Alan askıda" : WaitingForWhale ?
            "Balina bekleniyor" : State switch
        {
            CompanionState.Following => "Takip ediyor",
            CompanionState.MovingToTarget => "Hedefe gidiyor",
            CompanionState.Digging => "Kazıyor",
            CompanionState.Assigned => "Hücre bekliyor",
            CompanionState.BurrowingToCell => "Hücreye gidiyor",
            CompanionState.GoingToDelivery => "Teslime gidiyor",
            CompanionState.Delivering => "Teslim ediyor",
            CompanionState.ReturningToArea => "Alana dönüyor",
            CompanionState.Returning => "Geri geliyor",
            CompanionState.Ridden => "Biniliyor",
            CompanionState.Waiting => Reason ?? "Bekliyor",
            // Mid-size creatures are carried, never held in the hands (ATL-D06.2.1).
            _ => "Yanında"
        };
        public string Summary => $"{Species} · {Status} · {FillText}";
        public string HudSummary
        {
            get
            {
                int level = Level;
                string status = Status;
                string fill = FillText;
                if (displayedLevel != level || displayedStatus != status || displayedFill != fill)
                {
                    hudText = $"Sv {level} · {Species} · {status} · {fill}";
                    displayedLevel = level;
                    displayedStatus = status;
                    displayedFill = fill;
                }
                return hudText;
            }
        }

        internal void Initialize(CreatureCompanionCommands commands, CreatureGrowthDefinition growth, FleetCreature identity)
        {
            owner = commands;
            creature = identity;
            Growth = growth;
            DisplayName = creature.DisplayName(growth.displayName);
            Stock = new SedimentStock(0, allowsOverflow: false);
            interaction = gameObject.AddComponent<CapsuleCollider>();
            interaction.isTrigger = true;
            interaction.enabled = false;
            RefreshLevel();
        }

        internal void RefreshLevel()
        {
            var next = Growth.At(Mathf.Max(CreatureGrowthDefinition.CommandLevel, Level));
            if (next == null || stats == next)
                return;
            var (previous, position, yaw) = SavePose;
            var assignment = workArea;
            if (!IsHeld)
                Hold();
            else
                DetachArea();
            if (model != null)
                Destroy(model);
            model = null;
            visual = null;
            seat = null;
            if (Tool != null)
                Destroy(Tool);
            ClearPartialStrokeTools();
            stats = next;
            Stock.CapacityGrams = stats.CompanionCapacityGrams;
            Tool = owner.Tool.CompanionTool(Growth, stats);
            interaction.radius = CollisionRadius + 0.12f;
            interaction.height = Mathf.Max(interaction.radius * 2f, BodyHeight + 0.2f);
            interaction.center = Vector3.up * (interaction.height * 0.5f - 0.1f);
            if (Growth.UsesContactRig && IsRideable)
            {
                if (rideInteraction == null)
                {
                    rideInteraction = gameObject.AddComponent<BoxCollider>();
                    rideInteraction.isTrigger = true;
                    rideInteraction.enabled = false;
                }
                // Keep the interaction target over the body, including the sides swimmers mount from.
                float width = 2f * CollisionRadius;
                float length = Growth.id == CreatureGrowthDefinition.LobsterId ? width + 0.7f : width;
                rideInteraction.size = new Vector3(width, CollisionHeight, length);
                rideInteraction.center = Vector3.up * (0.5f * CollisionHeight);
            }
            if (assignment != null && Level >= CreatureGrowthDefinition.CommandLevel)
                RestoreArea(assignment, position, yaw, previous);
            else if (!creature.IsPrimary && previous != CompanionState.Held)
                RestoreField(position, yaw, previous);
        }

        internal bool TryPlace()
        {
            Transform player = owner.transform;
            Vector3 forward = Flat(player.forward).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            if (Growth.deployOnLeft)
                side = -side;

            foreach (Vector2 offset in PlacementOffsets)
            {
                float spacing = IsRideable ? 2.8f : 1f;
                Vector3 point = player.position + (side * offset.x + forward * offset.y) * spacing;
                if (!TryGround(point + Vector3.up * 0.4f, 120f, out var ground) ||
                    ground.normal.y < MinWalkableNormalY || Blocked(point + Vector3.up * 0.2f, ground.point) ||
                    IsRideable && !InsideBoundary(point, CollisionRadius))
                    continue;

                if (!EnsureModel())
                    return false;
                hopping = false;
                swimUntil = 0d;
                PlaceOn(ground, player.forward);
                placedAt = Time.timeAsDouble;
                if (Growth.UsesContactRig)
                    contactSpeed = 0f;
                model.transform.localScale = modelScale * 0.72f;
                return true;
            }
            return false;
        }

        internal void RestoreField(Vector3 position, float yaw, CompanionState state)
        {
            bool settledRideable = IsRideable && (state is CompanionState.Ridden or CompanionState.Waiting);
            if (!TryRideGround(position, out var ground) ||
                // Digging can steepen the cut under a creature; the live ground update keeps it there, so reload must too.
                !(settledRideable ? IsRideSupport(ground) :
                    ground.normal.y >= MinWalkableNormalY || ExcavationSite.OwnerOf(ground.collider) != null) ||
                IsRideable && !InsideBoundary(position, CollisionRadius) || !EnsureModel())
                return;

            PlaceOn(ground, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, preserveBearing: true);
            placedAt = Time.timeAsDouble - PlacementSeconds;
            model.transform.localScale = modelScale;
            ChangeState(state is CompanionState.Following or CompanionState.Returning ? state : CompanionState.Waiting);
        }

        internal bool TryGetManualDig(out ExcavationSite digSite, out Vector3 target)
        {
            digSite = site;
            target = orderPoint;
            return workArea == null && digSite != null && (State is CompanionState.MovingToTarget or CompanionState.Digging);
        }

        internal void RestoreManualDig(ExcavationSite digSite, Vector3 target, CompanionState phase)
        {
            if (IsHeld || Tool == null || digSite == null || !digSite.isActiveAndEnabled ||
                !digSite.TryGroundHeight(target, out target.y) ||
                phase is not (CompanionState.MovingToTarget or CompanionState.Digging))
                return;

            Issue(CompanionOrder.Dig, digSite, target, inRange: false);
            if (phase == CompanionState.Digging && Flat(target - transform.position).sqrMagnitude <= DigArrival * DigArrival)
            {
                ChangeState(CompanionState.Digging);
                if (Growth.UsesContactRig)
                    visual.PoseContactStroke(stats.DigPoints, 0f, field: true, stats.digInterval, 0f);
            }
        }

        private bool EnsureModel()
        {
            if (model != null)
                return true;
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
            return true;
        }

        internal bool Issue(CompanionOrder order, ExcavationSite digSite, Vector3 target, bool inRange)
        {
            if (order == CompanionOrder.Assign)
                return false;
            if (!CompanionOrders.TryResolve(State, order, inRange, out var next))
                return false;
            owner.CancelHaulFor(this);
            DetachArea();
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
            if (workArea?.Site == patch)
                CancelArea();
            if (site == patch && State is CompanionState.MovingToTarget or CompanionState.Digging)
            {
                site = null;
                ChangeState(CompanionState.Waiting);
            }
        }

        internal void Hold()
        {
            owner.CancelHaulFor(this);
            if (IsRidden)
                TryDismount(force: true);
            pickupOnArrival = false;
            DetachArea();
            site = null;
            ChangeState(CompanionState.Held);
        }

        // Mid-size creatures are carried, never held, so picking one up does not equip a hand tool.
        private void PickUp() => Hold();

        internal bool AssignArea(CreatureDigArea area, bool atArea = false)
        {
            if (!CompanionOrders.TryResolve(State, CompanionOrder.Assign, false, out _) || Tool == null)
                return false;
            if (workArea == area && State != CompanionState.Waiting)
                return true;
            if (IsHeld)
            {
                if (atArea || !TryPlace())
                    PlaceInArea(area, transform.eulerAngles.y);
                else
                    ChangeState(CompanionState.Waiting);
                if (IsHeld)
                    return false;
            }
            if (Growth.UsesContactRig)
                owner.CancelHaulFor(this);
            AttachArea(area);
            return true;
        }

        internal void RestoreArea(CreatureDigArea area, Vector3 position, float yaw, CompanionState phase)
        {
            if (GameplayRules.LegacySystems || !area.IsAvailable)
            {
                if (IsHeld)
                    RestoreField(position, yaw, CompanionState.Waiting);
                SetArea(area);
                SuspendArea((phase, position, yaw));
                return;
            }

            // A saved mound can be partway down a steep wall that the walking placement rules reject.
            if (phase is CompanionState.BurrowingToCell or CompanionState.GoingToDelivery or
                CompanionState.Delivering or CompanionState.ReturningToArea)
            {
                if (!EnsureModel())
                {
                    SetArea(area);
                    SuspendArea((phase, position, yaw));
                    return;
                }
                transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
                placedAt = Time.timeAsDouble - PlacementSeconds;
            }
            else
            {
                RestoreField(position, yaw, CompanionState.Waiting);
                if (IsHeld)
                    PlaceInArea(area, yaw);
                if (IsHeld)
                {
                    SetArea(area);
                    SuspendArea((phase, position, yaw));
                    return;
                }
            }
            AttachArea(area);
            if ((phase is CompanionState.GoingToDelivery or CompanionState.Delivering) && Stock.Grams > 0)
                StartDelivery(allowHaulWait: false);
            else if (phase == CompanionState.ReturningToArea)
                BeginBurrow(area.Centre, CompanionState.ReturningToArea);
        }

        private void PlaceInArea(CreatureDigArea area, float yaw)
        {
            RestoreField(area.Centre, yaw, CompanionState.Waiting);
            if (IsHeld)
                RestoreField(area.CellCentre(0), yaw, CompanionState.Waiting);
        }

        private void AttachArea(CreatureDigArea area)
        {
            SetArea(area);
            nextClaim = 0d;
            hopping = false;
            ChangeState(CompanionState.Assigned);
        }

        private void SetArea(CreatureDigArea area)
        {
            DetachArea();
            workArea = area;
            workArea.Workers++;
            site = area.Site;
        }

        private void SuspendArea((CompanionState Phase, Vector3 Position, float Yaw) pose)
        {
            ReleaseCell();
            suspendedArea = pose;
            retryPhase = null;
            retryAt = Time.timeAsDouble + 1d;
            hopping = false;
            ChangeState(IsHeld ? CompanionState.Held : CompanionState.Waiting);
        }

        internal void CancelArea()
        {
            owner.CancelHaulFor(this);
            if (workArea == null)
                return;
            DetachArea();
            site = null;
            hopping = false;
            if (!IsHeld)
                ChangeState(CompanionState.Waiting);
        }

        private void DetachArea()
        {
            whaleWaitUntil = 0d;
            if (workArea == null)
                return;
            ReleaseCell();
            workArea.Workers--;
            workArea = null;
            deliveryBoat = null;
            suspendedArea = null;
            retryPhase = null;
            hopping = false;
        }

        private void ReleaseCell(bool done = false, bool worked = false)
        {
            bool completed = false;
            for (int i = 0; i < claimedCells.Count; i++)
            {
                int bit = 1 << i;
                bool blocked = (blockedClaims & bit) != 0;
                completed |= workArea.Grid.Release(CreatureId, claimedCells[i],
                    !blocked && (done || (doneClaims & bit) != 0),
                    (worked && !Growth.UsesContactRig) || (workedClaims & bit) != 0,
                    blocked ? Time.timeAsDouble + ObstructionRetrySeconds : 0d);
            }
            claimedCells.Clear();
            workedClaims = doneClaims = blockedClaims = 0;
            claimedCell = -1;
            if (completed)
                owner.AreaCompleted(workArea);
        }

        private void FinishCell()
        {
            ReleaseCell(done: true);
            if (workArea.Grid.IsComplete && (!Growth.UsesContactRig || Stock.Grams == 0))
                ChangeState(CompanionState.Waiting, "Alan tamamlandı", report: false);
            else
                ChangeState(CompanionState.Assigned);
        }

        private void ClaimWork(double now)
        {
            if (workArea.Grid.IsComplete)
            {
                if (Growth.UsesContactRig && Stock.Grams > 0)
                {
                    StartDelivery(allowHaulWait: false);
                    return;
                }
                if (Mathf.Abs(transform.position.x - workArea.Grid.X) > workArea.Grid.SizeX * 0.5f ||
                    Mathf.Abs(transform.position.z - workArea.Grid.Z) > workArea.Grid.SizeZ * 0.5f)
                    BeginBurrow(workArea.Centre, CompanionState.ReturningToArea);
                else
                    ChangeState(CompanionState.Waiting, "Alan tamamlandı", report: false);
                return;
            }
            if (!site.State.HasDigCapacity(Stock))
            {
                StartDelivery();
                return;
            }
            // Stay put and claim-free while a whale is taking this creature's load (it frees space as it goes).
            if (owner.IsCollectingFrom(this))
                return;
            whaleWaitUntil = 0d;
            if (now < nextClaim)
                return;
            if (Growth.UsesContactRig && stats.DigPoints > 1)
            {
                Span<int> group = stackalloc int[CreatureGrowthLevel.MaxDigPoints];
                int count = workArea.Grid.ClaimGroup(CreatureId, transform.position.x, transform.position.z,
                    stats.DigPoints, stats.digReach, group, now);
                for (int i = 0; i < count; i++)
                    claimedCells.Add(group[i]);
                claimedCell = count > 0 ? group[0] : -1;
            }
            else
            {
                claimedCell = workArea.Grid.ClaimNearest(CreatureId, transform.position.x, transform.position.z, now);
                if (claimedCell >= 0)
                    claimedCells.Add(claimedCell);
            }
            if (claimedCell < 0)
            {
                nextClaim = now + 0.3d;
                return;
            }
            workPoint = workArea.CellCentre(claimedCell);
            workTicks = 0;
            ChangeState(CompanionState.MovingToTarget);
        }

        private void StartDelivery(bool allowHaulWait = true)
        {
            if (allowHaulWait && Stock.Grams > 0 && owner.TryGetHaulWait(this, out float waitSeconds))
            {
                if (whaleWaitUntil == 0d)
                    whaleWaitUntil = Time.timeAsDouble + waitSeconds;
                if (Time.timeAsDouble < whaleWaitUntil)
                {
                    idleSince = Time.timeAsDouble;
                    if (Growth.UsesContactRig && claimedCell >= 0)
                    {
                        ReleaseCell(worked: workTicks > 0);
                        ChangeState(CompanionState.Assigned);
                    }
                    return;
                }
            }
            whaleWaitUntil = 0d;
            owner.CancelHaulFor(this);
            // A cell dug until the stock filled counts as a worked pass, so the return trip picks a fresher cell.
            ReleaseCell(worked: workTicks > 0);
            if (Stock.Grams == 0)
            {
                BeginBurrow(workArea.Centre, CompanionState.ReturningToArea);
                return;
            }
            if (owner.TrySelectDeliveryTarget(transform.position, out deliveryBoat, out Vector3 point))
            {
                BeginBurrow(point, CompanionState.GoingToDelivery);
                return;
            }
            ScheduleAreaRetry(CompanionState.GoingToDelivery, "Teslim kabuğu hazır değil");
        }

        private void DeliverAndReturn()
        {
            if (deliveryBoat == null || !deliveryBoat.TryGetDeliveryPoint(out var point) ||
                Flat(point - transform.position).sqrMagnitude > 0.25f)
            {
                ScheduleAreaRetry(CompanionState.GoingToDelivery, "Teslim kabuğu hazır değil");
                return;
            }

            long moved = deliveryBoat.DeliverCompanion(Stock);
            if (moved == 0 && Stock.Grams > 0)
                ScheduleAreaRetry(CompanionState.GoingToDelivery, "Teslim bekleniyor");
            else
                BeginBurrow(workArea.Centre, CompanionState.ReturningToArea);
        }

        private void BeginBurrow(Vector3 destination, CompanionState phase)
        {
            retryPhase = null;
            burrowTarget = destination;
            hopping = false;
            if (sandMound == null && owner.BurrowMoundMaterial is Material material && material != null)
            {
                sandMound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sandMound.name = "Kum izi";
                sandMound.transform.SetParent(transform, worldPositionStays: false);
                sandMound.transform.localScale = new Vector3(0.85f, 0.18f, 0.65f);
                var collider = sandMound.GetComponent<Collider>();
                collider.enabled = false;
                Destroy(collider);
                var colour = new Color(0.80f, 0.68f, 0.43f);
                var properties = new MaterialPropertyBlock();
                properties.SetColor("_BaseColor", colour);
                properties.SetColor("_Color", colour);
                var renderer = sandMound.GetComponent<Renderer>();
                renderer.sharedMaterial = material;
                renderer.SetPropertyBlock(properties);
            }
            ChangeState(phase);
        }

        private void UpdateBurrow()
        {
            Vector3 position = transform.position;
            Vector3 motion = Flat(burrowTarget - position);
            float distance = motion.magnitude;
            float step = stats.walkSpeed * Time.deltaTime;
            bool arrives = distance <= step;
            Vector3 next = arrives ? burrowTarget : position + motion * (step / distance);
            Vector3 probe = new(next.x, Mathf.Max(position.y, burrowTarget.y) + 8f, next.z);
            bool grounded = TryGround(probe, 160f, out var ground, expandBuffer: false);
            if (grounded)
                next.y = ground.point.y + FootClearance;
            else
                next.y = position.y;
            transform.position = next;
            if (!arrives)
                return;
            if (!grounded)
            {
                ScheduleAreaRetry(State == CompanionState.BurrowingToCell ? CompanionState.Assigned : State, "Zemin bekleniyor");
                return;
            }
            PlaceOn(ground, distance > 0.01f ? motion : transform.forward);
            ChangeState(State switch
            {
                CompanionState.GoingToDelivery => CompanionState.Delivering,
                CompanionState.ReturningToArea => CompanionState.Assigned,
                _ => CompanionState.Digging
            });
        }

        private void ScheduleAreaRetry(CompanionState phase, string reason)
        {
            ReleaseCell();
            retryPhase = phase;
            retryAt = Time.timeAsDouble + 1d;
            ChangeState(CompanionState.Waiting, reason, report: false);
        }

        private void AbortRoute()
        {
            if (workArea != null && claimedCell >= 0 && State == CompanionState.MovingToTarget)
                BeginBurrow(workPoint, CompanionState.BurrowingToCell);
            else if (workArea != null && claimedCell >= 0)
                ScheduleAreaRetry(CompanionState.Assigned, "Zemin bekleniyor");
            else
                ChangeState(CompanionState.Waiting, Unreachable);
        }

        private void ChangeState(CompanionState next, string reason = null, bool report = true)
        {
            CompanionState previous = State;
            State = next;
            Reason = reason;
            double now = Time.timeAsDouble;
            nextGroundCheck = 0d;
            route.Reset(now);
            contactTurnTime = contactTurnSinceProgress = contactSpeed = 0f;
            contactProgressPosition = transform.position;
            deadline = now + RouteTimeLimit;
            detourSign = 1;
            followCheck = transform.position;
            followCheckAt = now;
            followStalls = 0;
            strikeStart = nextTick = now;
            contactDigAligned = Growth.UsesContactRig && next == CompanionState.Digging && IsFacingContactWork;
            if (workArea != null && next == CompanionState.Digging)
                idleSince = now;
            swimUntil = 0d;
            contact = false;
            if (ring != null)
                beacon.enabled = ring.enabled = workArea == null &&
                    (next is CompanionState.MovingToTarget or CompanionState.Digging);
            if (next == CompanionState.Returning)
                hasRecallGround = false;
            if (IsHeld)
                hopping = false;
            if (model != null)
                model.SetActive(!IsHeld && !IsBurrowing);
            if (sandMound != null)
                sandMound.SetActive(IsBurrowing);
            bool canInteract = !IsHeld && !IsBurrowing;
            Collider target = Interaction;
            interaction.enabled = canInteract && target == interaction;
            if (rideInteraction != null)
                rideInteraction.enabled = canInteract && target == rideInteraction;
            if (creature.IsPrimary && (previous == CompanionState.Held) != IsHeld && owner != null && owner.Tool != null)
                owner.Tool.CompanionAvailabilityChanged(Growth, IsHeld);
            if (reason != null && report)
                owner.Report(reason == "Dolu" ? $"{Species} dolu · {FillText}" : $"{Species} · {reason}");
#if UNITY_EDITOR || ATLANTIS_DEV
            if (previous != next && workArea == null)
                Debug.Log($"[CreatureCompanion] {CreatureId}: {previous} -> {next} {reason}", this);
#endif
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f)
                return;
            double now = Time.timeAsDouble;
            if (workArea != null)
            {
                if (GameplayRules.LegacySystems || !workArea.IsAvailable)
                {
                    if (!suspendedArea.HasValue)
                        SuspendArea(SavePose);
                    PoseSuspendedArea();
                    return;
                }
                if (suspendedArea is { } pose)
                {
                    if (now >= retryAt)
                        RestoreArea(workArea, pose.Position, pose.Yaw, pose.Phase);
                    PoseSuspendedArea();
                    return;
                }
            }
            if (IsHeld)
                return;
            if (IsBurrowing)
            {
                UpdateBurrow();
                return;
            }

            posedWork = false;
            Vector3 previous = transform.position;
            float previousYaw = Growth.UsesContactRig ? transform.eulerAngles.y : 0f;
            bool wasHopping = hopping;
            AnimatePlacement(now);
            float transferAge = (float)(now - transferStarted);
            bool showTransfer = Growth.UsesContactRig && !IsRidden && !hopping && transferAge < visual.TransferSeconds;
            bool preserveWindup = PreserveFieldWindupOnHandoff;
            if (preserveWindup && !hopping && (owner.IsCollectingFrom(this) || now - lastTransfer < 0.2d))
            {
                PauseFieldWindup(now);
                if (showTransfer)
                    visual.PoseTransfer(transferAge);
                else
                    PoseContactMotion(0f, 0f, false, waiting: true);
                posedWork = true;
            }
            else if (showTransfer && !preserveWindup)
            {
                // Finish the visible handoff before starting a new wind-up or leaving on a new route.
                strikeStart = now;
                contact = false;
                visual.PoseTransfer(transferAge);
                posedWork = true;
            }
            else if (IsRidden)
                UpdateRide(now, previous, wasHopping);
            else if (hopping)
                AdvanceHop(now);
            else
                UpdateGroundOrder(now);

            if (!IsHeld && !IsRidden && !IsBurrowing && !posedWork)
            {
                Vector3 travelled = transform.position - previous;
                bool swimming = wasHopping || IsShortSwimming;
                if (Growth.UsesContactRig)
                {
                    bool placed = placedAt == now;
                    PoseContactMotion(placed ? 0f : Flat(travelled).magnitude,
                        placed ? 0f : Mathf.DeltaAngle(previousYaw, transform.eulerAngles.y), swimming,
                        waiting: State is CompanionState.Waiting or CompanionState.Assigned || whaleWaitUntil > now ||
                            owner.IsCollectingFrom(this));
                }
                else
                    visual.PoseCompanionMotion(Flat(travelled).sqrMagnitude > 0.000001f ? travelled.magnitude : 0f,
                        swimming, Time.deltaTime);
            }
            if (IsRidden)
            {
                UpdateRiderLook();
                SyncRiderToSeat();
            }
            if (ring != null && ring.enabled && site != null && now >= nextMarkerUpdate)
            {
                ProjectRing();
                nextMarkerUpdate = now + 0.2d;
            }
        }

        private void PauseFieldWindup(double now)
        {
            int points = claimedCells.Count;
            if (points == 0)
                return;
            if (!site.State.HasDigCapacity(Stock))
            {
                ReleaseCell(worked: workTicks > 0);
                ChangeState(CompanionState.Assigned);
                return;
            }
            if (State != CompanionState.Digging || contact)
                return;

            // Preserve the unfinished wind-up with enough lead time to blend before the bite.
            float duration = CreatureDigStroke.FieldSeconds(Growth.id, stats, points);
            float biteSeconds = CreatureDigStroke.Bite(Growth.id, points, field: true) * duration;
            double earliestStart = now - Mathf.Max(0f, biteSeconds - CreatureDigStroke.BlendSeconds);
            strikeStart = Math.Clamp(strikeStart + Time.deltaTime, earliestStart, now);
        }

        private void PoseSuspendedArea()
        {
            if (Growth.UsesContactRig && suspendedArea.HasValue && !IsHeld)
                PoseContactMotion(0f, 0f, false, waiting: true);
        }

        private void PoseContactMotion(float distance, float yaw, bool swimming, bool waiting = false)
        {
            float dt = Time.deltaTime;
            float speed = dt > 0f ? Mathf.Abs(distance) / dt : 0f;
            ContactMotion intent;
            if (waiting)
                intent = ContactMotion.Wait;
            else if (swimming)
                intent = ContactMotion.Swim;
            else if (speed <= 0.10f && dt > 0f && Mathf.Abs(yaw) >= 12f * dt)
                intent = ContactMotion.Turn;
            else if (Mathf.Abs(distance) > 0.0001f)
                intent = Stock.Grams > 0 && Stock.Grams >= Stock.Free
                    ? ContactMotion.Carry : ContactMotion.Walk;
            else
                intent = ContactMotion.Idle;
            visual.PoseContactMotion(intent, distance, speed, yaw, stats, dt);
        }

        private void UpdateGroundOrder(double now)
        {
            if (retryPhase is CompanionState phase)
            {
                if (now >= retryAt)
                {
                    if (phase == CompanionState.ReturningToArea)
                        BeginBurrow(workArea.Centre, phase);
                    else if (phase == CompanionState.Assigned)
                    {
                        retryPhase = null;
                        ChangeState(phase);
                    }
                    else
                        StartDelivery(allowHaulWait: false);
                }
                return;
            }
            if (State == CompanionState.Assigned)
            {
                ClaimWork(now);
                return;
            }
            if (State == CompanionState.Delivering)
            {
                DeliverAndReturn();
                return;
            }
            // Settled creatures still follow ground changes without one physics query per frame.
            if (State == CompanionState.Waiting && !GameplayRules.LegacySystems)
            {
                if (now < nextGroundCheck)
                    return;
                nextGroundCheck = now + 0.25d;
            }
            Vector3 facing = State == CompanionState.Digging && Flat(workPoint - transform.position).sqrMagnitude > 0.01f
                ? workPoint - transform.position : transform.forward;
            if (TryGround(transform.position + Vector3.up * MaxStep, 120f, out var ground))
            {
                if (Growth.UsesContactRig && State == CompanionState.Digging)
                {
                    Vector3 bearing = ContactWorkBearing;
                    if (bearing.sqrMagnitude > 0.0001f)
                    {
                        Vector3 forward = Flat(transform.forward).normalized;
                        float turn = (IsShortContactAreaMove ? ContactMaxTurnRate : ContactTurnRate) * Time.deltaTime;
                        float yaw = Vector3.SignedAngle(forward, bearing, Vector3.up);
                        facing = Quaternion.AngleAxis(Mathf.Clamp(yaw, -turn, turn), Vector3.up) * forward;
                    }
                }
                PlaceOn(ground, facing, preserveBearing: Growth.UsesContactRig);
            }
            else if (State != CompanionState.Waiting)
            {
                AbortRoute();
                return;
            }

            if (State != CompanionState.Digging && visual.FinishingCompanionSuction)
                return;
            switch (State)
            {
                case CompanionState.Following:
                    // The follow goal moves with the player: no stall abort; a far-behind companion catches up near the player.
                    route.Reset(Growth.UsesContactRig ? now - contactTurnTime : now);
                    if (!Growth.UsesContactRig)
                        deadline = now + RouteTimeLimit;
                    // If catch-up finds no free ground beside the player, keep walking instead of freezing.
                    bool far = Flat(owner.transform.position - transform.position).sqrMagnitude > CatchUpDistance * CatchUpDistance;
                    if (far && TryPlace())
                    {
                        if (Growth.UsesContactRig)
                            deadline = now + RouteTimeLimit;
                        break;
                    }
                    bool arrived = MoveTo(PlayerGroundGoal(FollowDistance), now);
                    if (Growth.UsesContactRig && State != CompanionState.Following)
                        break;
                    if (arrived && Growth.UsesContactRig)
                    {
                        Vector3 bearing = Flat(owner.transform.position - transform.position);
                        if (bearing.sqrMagnitude > 0.01f)
                        {
                            float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y,
                                Mathf.Atan2(bearing.x, bearing.z) * Mathf.Rad2Deg, ContactTurnRate * Time.deltaTime);
                            PlaceOn(ground, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, preserveBearing: true);
                        }
                    }
                    if (arrived || Flat(transform.position - followCheck).sqrMagnitude > FollowStallDistance * FollowStallDistance)
                    {
                        followCheck = transform.position;
                        followCheckAt = now;
                        followStalls = 0;
                        if (Growth.UsesContactRig)
                            deadline = now + RouteTimeLimit;
                    }
                    else if (now - followCheckAt >= FollowStallSeconds)
                    {
                        // Pressed against a wall or ledge: try the other side first, then rejoin the diver.
                        followCheck = transform.position;
                        followCheckAt = now;
                        detourSign *= -1;
                        if (++followStalls >= 2 && TryPlace())
                        {
                            followStalls = 0;
                            if (Growth.UsesContactRig)
                                deadline = now + RouteTimeLimit;
                        }
                    }
                    break;
                case CompanionState.Returning:
                    UpdateRecall(now);
                    break;
                case CompanionState.MovingToTarget:
                    if (MoveTo(workPoint, now, DigArrival))
                        ChangeState(CompanionState.Digging);
                    break;
                case CompanionState.Digging:
                    TickDig(now);
                    break;
                case CompanionState.Waiting:
                    break;
            }
        }

        private float DigArrival => Growth.kind == ExcavationToolKind.Shovel ? 0.48f : 0.34f;

        public bool TryMount(out string message) => TryMount(out message, fromDeveloper: false);

        private bool TryMount(out string message, bool fromDeveloper)
        {
            message = "Canlı şu anda binmeye hazır değil";
            // A hop in progress owns the creature's position until it lands or returns.
            if (!IsRideable || IsRidden || IsBurrowing || hopping || !isActiveAndEnabled || owner.IsMounted ||
                (IsHeld && !fromDeveloper))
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
            if (placed && !owner.TryDeploy(CreatureId, out string placementMessage))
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
            rideSpeed = rideYawSpeed = rideCameraYawChange = 0f;
            rideFacingYaw = transform.eulerAngles.y;
            rideMoveTimeWithoutLook = 0d;
            rideStrike = rideSuctionHeld = false;
            rideFeedback = null;
            hopping = false;
            pickupOnArrival = false;
            site = null;
            owner.CancelHaulFor(this);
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
            bool wasAssigned = workArea != null;
            DetachArea();
            ChangeState(CompanionState.Ridden);
            if (wasAssigned)
                player.GetComponent<PlayerInventory>()?.RequestSave();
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
#if UNITY_EDITOR || ATLANTIS_DEV
            developerRideUntil = 0d;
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
            float reach = CollisionRadius + capsule.radius + 0.75f + Growth.rideExitClearance;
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

        // Apply the mount's turn before the seated character reads the player and creature bearings.
        private void UpdateRiderLook()
        {
            float facing = transform.eulerAngles.y;
            float yawChange = Mathf.DeltaAngle(rideFacingYaw, facing);
            rideFacingYaw = facing;
            float yaw = riderLook.transform.eulerAngles.y + yawChange;
            if (riderLook.ReceivedLookInput)
                rideMoveTimeWithoutLook = 0d;
            else if (rideSpeed != 0f || rideYawSpeed != 0f)
            {
                float deltaTime = Time.deltaTime;
                rideMoveTimeWithoutLook = Math.Min(rideMoveTimeWithoutLook + deltaTime, RideCameraCenterDelay);
                if (rideMoveTimeWithoutLook >= RideCameraCenterDelay)
                {
                    float centered = Mathf.MoveTowardsAngle(yaw, facing, RideCameraCenterSpeed * deltaTime);
                    yawChange += Mathf.DeltaAngle(yaw, centered);
                    yaw = centered;
                }
            }
            if (yawChange != 0f)
            {
                riderLook.SetView(yaw, riderLook.Pitch);
                rideCameraYawChange += yawChange;
            }
        }

        private void UpdateRiderView()
        {
            if (riderLook == null || riderCamera == null || seat == null)
                return;
            SyncRiderToSeat();
            Vector3 focus = seat.position + Vector3.up * (riderVisual?.SeatedEyeHeight ?? FallbackSeatedEyeHeight);
            // Carry the damped camera arm with the mount's yaw so the arm smoothing does not lag its turn.
            if (rideCameraReady && rideCameraYawChange != 0f)
            {
                Quaternion turn = Quaternion.AngleAxis(rideCameraYawChange, Vector3.up);
                lastCameraPosition = focus + turn * (lastCameraPosition - lastCameraFocus);
                cameraVelocity = turn * cameraVelocity;
            }
            lastCameraFocus = focus;
            rideCameraYawChange = 0f;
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

        private void UpdateRide(double now, Vector3 previous, bool wasHopping)
        {
            if (rideInput == null || !rideInput.isActiveAndEnabled || riderLook == null)
            {
                TryDismount(force: true);
                return;
            }
            bool enabledInput = !rideInput.HasMenu && !rideInput.WheelCapturesInput;
            Vector2 move = enabledInput ? rideInput.MoveInput : Vector2.zero;
            bool climb = enabledInput && rideInput.AscendPressed;
            bool sprint = enabledInput && riderSwim.SprintInput;
            bool held = enabledInput && rideInput.IsUseToolHeld;
            bool pressed = enabledInput && rideInput.RideToolPressed;
#if UNITY_EDITOR || ATLANTIS_DEV
            if (now < developerRideUntil)
            {
                bool liveInput = move != Vector2.zero || climb || held || pressed;
                if (!developerRideReported && (!enabledInput || liveInput))
                {
                    string reason = rideInput.HasMenu ? $"menu {rideInput.Menu}" : rideInput.WheelCapturesInput
                        ? $"equipment wheel input lock (focused={Application.isFocused})"
                        : $"live input (move={move}, climb={climb}, toolHeld={held}, toolPressed={pressed})";
                    ReportDeveloperRide(developerCaptureDrive ? "capture override" : liveInput ? "cancelled" : "ignored", reason);
                }
                if (developerCaptureDrive)
                {
                    // An unfocused capture can keep the wheel's release latch set for the entire burst.
                    enabledInput = true;
                    climb = sprint = false;
                }
                else if (liveInput)
                    developerRideUntil = 0d;

                bool driving = enabledInput && now < developerRideUntil;
                if (driving && useRideDemo)
                {
                    double elapsed = now - (developerRideUntil - RideDemoDuration);
                    // WASD uses 2DVector(mode=1) (Digital), so each diagonal component is still ±1.
                    move = elapsed switch
                    {
                        < 3d => Vector2.up,
                        < 4d => Vector2.zero,
                        < 7d => Vector2.down,
                        < 8d => Vector2.zero,
                        < 10d => Vector2.left,
                        < 12d => Vector2.right,
                        < 17d => new Vector2(-1f, 1f),
                        < 18d => Vector2.zero,
                        < 23d => Vector2.up,
                        _ => new Vector2(1f, -1f)
                    };
                    pressed = held = elapsed >= 20d && elapsed < 23d;
                    sprint = false;
                }
                else if (driving)
                {
                    move = developerRideMove ?? Vector2.up;
                    pressed = held = !developerRideMove.HasValue;
                }
                if (driving && hopping)
                    ReportDeveloperRide("ignored this frame", "hop in progress");
            }
#endif
            if (!enabledInput)
                rideSpeed = rideYawSpeed = 0f;
            float previousYaw = transform.eulerAngles.y;
            Drive(move, climb, sprint, now);
            if (!IsRidden)
                return;

            bool swimming = wasHopping || IsShortSwimming;
            Vector3 travelled = transform.position - previous;
            // Measure progress along the surface bearing independently of the vertical step correction.
            Vector3 groundForward = Flat(transform.forward);
            float forwardDistance = Vector3.Dot(travelled, groundForward) / groundForward.sqrMagnitude;
            float yawDegrees = Mathf.DeltaAngle(previousYaw, transform.eulerAngles.y);
            if (enabledInput)
                TickRideDig(now, pressed, held, swimming ? null : (forwardDistance, yawDegrees));
            else
                rideStrike = rideSuctionHeld = RideSuctionActive = false;
            if (!IsRidden || posedWork)
                return;
            if (Growth.UsesContactRig)
                PoseContactMotion(Vector3.Dot(travelled, groundForward.normalized), yawDegrees, swimming);
            else if (swimming)
                visual.PoseCompanionMotion(0f, true, Time.deltaTime);
            else
                visual.PoseRideMotion(forwardDistance, yawDegrees, Time.deltaTime);
        }

        private void Drive(Vector2 move, bool climb, bool sprint, double now)
        {
#if UNITY_EDITOR
            LastRideSweepBlocker = null;
#endif
            // climb is the frame Space went down; a press during a hop is dropped, not queued.
            if (hopping)
            {
                rideSpeed = rideYawSpeed = 0f;
                AdvanceHop(now);
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.06f);
            float throttle = Mathf.Clamp(move.y, -1f, 1f);
            float rotation = Mathf.Clamp(move.x, -1f, 1f);
            float turnSpeed = Growth.rideTurnSpeed;
            rideYawSpeed = Mathf.MoveTowards(rideYawSpeed, rotation * turnSpeed, RideTurnAcceleration * dt);
            if (rideYawSpeed != 0f)
                transform.Rotate(Vector3.up, rideYawSpeed * dt, Space.World);

            float multiplier = throttle < 0f ? RideReverseMultiplier : sprint ? RideSprintMultiplier : 1f;
            float targetSpeed = throttle * stats.walkSpeed * multiplier;
            if (rideSpeed * targetSpeed < 0f)
                targetSpeed = 0f;
            float rampTime = Mathf.Abs(targetSpeed) > Mathf.Abs(rideSpeed) ? RideAccelerationTime : RideBrakeTime;
            rideSpeed = Mathf.MoveTowards(rideSpeed, targetSpeed, stats.walkSpeed * dt / rampTime);

            Vector3 start = transform.position;
            Vector3 heading = Flat(transform.forward).normalized;

            bool hasGround = TryRideGround(start, out var ground);
            bool grounded = hasGround && IsRideSupport(ground) &&
                Mathf.Abs(start.y - ground.point.y - FootClearance) <= 0.08f;
            // Space can launch from rest. A reverse command or reverse motion cannot launch a forward hop.
            if (grounded && climb && throttle >= 0f && rideSpeed >= 0f && TryStartLedgeHop(heading, now))
                return;

            float step = rideSpeed * dt;
            Vector3 next = start + heading * step;
            float descent = dt * 5f;
            if (InsideBoundary(next, CollisionRadius) && TryRideGround(next, out var landing) && IsRideSupport(landing))
            {
                float desiredY = landing.point.y + FootClearance;
                next.y = Mathf.Max(desiredY, start.y - descent);
                if (desiredY - start.y <= RideStepHeight && !Blocked(start, next, landing.collider, sharedExcavationSupport: true))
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
            if (grounded && throttle * step > 0f && TryStartHop(step < 0f ? -heading : heading, heading, HopReach, now))
                return;

            rideSpeed = 0f;
            // Settle vertically if horizontal movement is blocked or the previous bite removed ground.
            // Never rise more than a step: the tall ground probe can see an overhang above the creature.
            if (hasGround && IsRideSupport(ground) && ground.point.y + FootClearance <= start.y + RideStepHeight)
            {
                next = new Vector3(start.x, Mathf.Max(ground.point.y + FootClearance, start.y - descent), start.z);
                if (!Blocked(start, next, ground.collider, sharedExcavationSupport: true))
                {
                    if (next.y <= ground.point.y + FootClearance + 0.005f)
                        PlaceOn(ground, heading);
                    else
                        transform.SetPositionAndRotation(next, Quaternion.LookRotation(heading));
                }
            }
        }

        // Space hops onto a ledge up to RideClimbHeight above the feet. The landing and the whole path (up, across,
        // down) are checked before the creature leaves the ground, so it never searches for a landing in the air.
        // If nothing fits, it stays where it is.
        private bool TryStartLedgeHop(Vector3 heading, double now)
        {
            Vector3 start = transform.position;
            float radius = CollisionRadius;
            float probe = RideClimbHeight + RideStepHeight;
            for (float reach = radius; reach <= 2f * radius + 1f; reach += 0.25f)
            {
                Vector3 point = start + heading * reach;
                if (!InsideBoundary(point, radius) || !TryGround(point + Vector3.up * probe, probe + RideStepHeight, out var ground))
                    continue;
                Vector3 end = ground.point + Vector3.up * FootClearance;
                float rise = end.y - start.y;
                if (rise <= RideStepHeight || rise > RideClimbHeight || ground.normal.y < MinWalkableNormalY)
                    continue;
                // Land with the body on the ledge, not balanced on its edge.
                Vector3 behind = start + heading * (reach - 0.5f * radius);
                if (!TryGround(behind + Vector3.up * probe, probe + RideStepHeight, out var inner) ||
                    end.y - (inner.point.y + FootClearance) > RideStepHeight || !LandingClear(end, ground.normal, heading))
                    continue;

                float apex = end.y + RideClimbClearance;
                Vector3 up = new(start.x, apex, start.z), over = new(end.x, apex, end.z);
                // Up and across, nothing may touch the body, ground included. The short final drop is covered by
                // LandingClear above a step and by the landing support below it.
                if (Blocked(start, up, strict: true) || Blocked(up, over, strict: true) ||
                    Blocked(over, end, ground.collider))
                    continue;
                hopping = hopClimb = true;
                hopStart = start;
                hopRise = up;
                hopOver = over;
                hopFacing = heading;
                hopGround = ground;
                hopStarted = now;
                hopSeconds = ((apex - start.y) + Flat(over - up).magnitude + RideClimbClearance) / RideClimbSpeed;
                return true;
            }
            return false;
        }

        // Nothing may stand more than a step above the landing's support plane inside the creature's footprint and
        // body height. Ground counts too: a ridge or a dug rim beside the feet would cut into the body. The box is
        // the square around the round footprint, so it errs on the side of refusing a landing.
        private bool LandingClear(Vector3 feet, Vector3 supportNormal, Vector3 heading)
        {
            Vector3 normal = supportNormal.normalized;
            Vector3 forward = Vector3.ProjectOnPlane(heading, normal);
            Quaternion frame = Quaternion.LookRotation(forward.sqrMagnitude > 0.0001f ? forward : Vector3.ProjectOnPlane(Vector3.forward, normal), normal);
            float radius = CollisionRadius, height = CollisionHeight - RideStepHeight;
            Vector3 center = feet + frame * Vector3.up * (RideStepHeight + 0.5f * height);
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(center, new Vector3(radius, 0.5f * height, radius), overlaps, frame,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == overlaps.Length)
                Array.Resize(ref overlaps, overlaps.Length * 2);
            for (int i = 0; i < count; i++)
                if (!overlaps[i].transform.IsChildOf(owner.transform) && !overlaps[i].transform.IsChildOf(transform))
                    return false;
            return true;
        }

        private void TickRideDig(double now, bool pressed, bool held,
            (float forwardDistance, float yawDegrees)? rideMotion)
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
                ReportRideFull();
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
            if (Growth.UsesContactRig)
            {
                TickContactRide(stroke);
                return;
            }
            bool bite = crab && !contact && stroke >= ShovelStroke.BiteProgress;
            Vector3 ahead = transform.position + Flat(transform.forward).normalized * (CollisionRadius + 0.65f);
            Vector3 work = ahead;
            if (TryGround(ahead + Vector3.up * 1.1f, 4f, out var surface))
                work = surface.point;
            posedWork = true;
            bool ready = visual.PoseCompanionWork(stroke, strikeStart, bite, work, Time.deltaTime, rideMotion);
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
                if (target == ExcavationTarget.Full)
                    ReportRideFull();
                else
                    ReportRideWork(owner.Tool.TargetHint(target));
                return;
            }

            DigOutcome result = patch.Dig(point, Tool, heading, Stock);
            if (result.Result == DigResult.Dug)
            {
                bool saturated = !patch.State.HasDigCapacity(Stock);
                rideFeedback = null;
                RideSuctionActive = !crab;
                owner.Tool.NotifyRideDig(this, result, point, hit.normal);
                if (saturated)
                {
                    RideSuctionActive = false;
                    ReportRideFull();
                }
            }
            else if (result.Result == DigResult.Full)
                ReportRideFull();
            else
                ReportRideWork(owner.Tool.TargetHint(ExcavationTool.Describe(result.Result)));
        }

        private void TickContactRide(float stroke)
        {
            float bite = CreatureDigStroke.Bite(Growth.id, stats.DigPoints, field: true);
            posedWork = true;
            visual.PoseContactStroke(stats.DigPoints, !contact && stroke >= bite ? bite : stroke, field: true,
                stats.digInterval, Time.deltaTime);
            if (contact || stroke < bite)
                return;

            contact = true;
            Vector3 heading = Flat(transform.forward).normalized;
            Vector3 aim = Growth.id == CreatureGrowthDefinition.LobsterId
                ? transform.position + heading * (stats.digReach * 1.8f) : transform.position;
            Span<CreatureDigStroke.Contact> contacts = stackalloc CreatureDigStroke.Contact[CreatureGrowthLevel.MaxDigPoints];
            contacts = contacts[..CreatureDigStroke.Layout(aim, heading, stats, contacts)];
            // Each arm or claw resolves its own patch: the body may stand outside while a contact reaches sand.
            ExcavationSite patch = null;
            DigResult result = DigResult.NothingToDig;
            for (int i = 0; i < contacts.Length; i++)
            {
                ExcavationSite contactPatch = owner.Boundary?.ExcavationAt(contacts[i].Point);
                if (contactPatch == null && TryGround(contacts[i].Point + Vector3.up * 1.1f, 4f, out var hit))
                    contactPatch = ExcavationSite.OwnerOf(hit.collider);
                if (contactPatch?.State == null)
                {
                    contacts[i].Outcome = new DigOutcome(DigResult.NothingToDig);
                    continue;
                }
                patch = contactPatch;
                DigResult cut = CreatureDigStroke.Evaluate(patch, Tool, heading, Stock, contacts.Slice(i, 1), commit: true);
                if (cut == DigResult.Dug || result == DigResult.NothingToDig)
                    result = cut;
            }
            if (patch == null)
            {
                ReportRideWork(owner.Tool.TargetHint(ExcavationTarget.Outside));
                return;
            }
            PublishContactCuts(contacts, ridden: true);
            if (!patch.State.HasDigCapacity(Stock))
                ReportRideFull();
            else if (result == DigResult.Dug)
                rideFeedback = null;
            else
                ReportRideWork(owner.Tool.TargetHint(ExcavationTool.Describe(result)));
        }

        private void ReportRideFull()
        {
#if UNITY_EDITOR || ATLANTIS_DEV
            DeveloperRideSaturated = true;
#endif
            ReportRideWork($"Dolu · {FillText}");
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

        internal double DeveloperAutoDriveUntil => useRideDemo ? 0d : developerRideUntil;
        internal bool DeveloperRideSaturated { get; private set; }

        internal void DeveloperAutoDrive(float seconds, Vector2? move = null, bool capture = false)
        {
            developerRideReported = false;
            if (IsRidden)
            {
                useRideDemo = false;
                developerCaptureDrive = capture && Growth.UsesContactRig;
                developerRideMove = Growth.UsesContactRig ? move : null;
                DeveloperRideSaturated = false;
                developerRideUntil = Time.timeAsDouble + seconds;
            }
            else
                ReportDeveloperRide("ignored", "creature is not ridden");
        }

        private void ReportDeveloperRide(string outcome, string reason)
        {
            if (developerRideReported)
                return;
            developerRideReported = true;
            Debug.Log($"[DeveloperAutoDrive] {DisplayName}: {outcome}, {reason}.");
        }

        internal void CancelDeveloperAutoDrive(double until)
        {
            if (DeveloperAutoDriveUntil == until)
            {
                developerRideUntil = 0d;
                rideStrike = rideSuctionHeld = RideSuctionActive = false;
            }
        }

        internal void DeveloperRideDemo()
        {
            if (IsRidden)
            {
                useRideDemo = true;
                developerCaptureDrive = developerRideReported = false;
                developerRideUntil = Time.timeAsDouble + RideDemoDuration;
            }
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
            {
                if (Growth.UsesContactRig)
                    contactSpeed = 0f;
                return true;
            }
            float remaining = distance - arrival;
            if (Growth.UsesContactRig)
                return MoveContactRig(motion / distance, distance, remaining, now);
            RouteStatus progress = route.Update(distance, now);
            if (progress == RouteStatus.Abort || now >= deadline)
            {
                AbortRoute();
                return false;
            }
            if (progress == RouteStatus.Reorient)
                detourSign *= -1;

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
                if (angle == 0f && TryStartHop(heading, heading, Mathf.Min(remaining, HopReach), now))
                    break;
            }
            return false;
        }

        private bool MoveContactRig(Vector3 direction, float distance, float remaining, double now)
        {
            if (now >= deadline)
            {
                AbortRoute();
                return false;
            }

            float frameTime = Time.deltaTime;
            float dt = Mathf.Min(frameTime, 0.06f);
            // Keep step clearance at the nominal walk distance while the stride ramps up or slows to turn.
            float maxRise = Mathf.Max(0.035f, stats.walkSpeed * dt * 1.18f);
            bool shortAreaMove = IsShortContactAreaMove;
            float acceleration = stats.walkSpeed / (shortAreaMove ? ContactAreaRampSeconds : ContactRampSeconds);
            float rampSpeed = Mathf.Min(Mathf.MoveTowards(contactSpeed, stats.walkSpeed, acceleration * dt),
                Mathf.Sqrt(2f * acceleration * remaining));
            float step = Mathf.Min(remaining, rampSpeed * dt);
            Vector3 facing = Flat(transform.forward).normalized;
            Vector3 desired = direction;
            float turnRate = shortAreaMove ? ContactMaxTurnRate : ContactTurnRate;
            float turnStep = turnRate * frameTime;
            if (Vector3.Dot(Flat(transform.position - contactProgressPosition), direction) >= 0.05f)
            {
                contactProgressPosition = transform.position;
                contactTurnSinceProgress = 0d;
            }

            bool direct = TryContactStep(direction, step, maxRise, out var landing);
            float directBearing = Vector3.SignedAngle(facing, direction, Vector3.up);
            bool checkedRoute = !direct && Mathf.Abs(directBearing) <= turnStep;
            if (checkedRoute)
            {
                if (!ContinueContactRoute(distance, now))
                    return false;
                if (TryStartHop(direction, direction, Mathf.Min(remaining, HopReach), now))
                {
                    transform.Rotate(Vector3.up, directBearing, Space.World);
                    contactSpeed = 0f;
                    return false;
                }
            }

            bool hasLanding = direct;
            if (!hasLanding)
            {
                foreach (float angle in Detours)
                {
                    if (angle == 0f)
                        continue;
                    Vector3 detour = Quaternion.AngleAxis(angle * detourSign, Vector3.up) * direction;
                    if (!TryContactStep(detour, step, maxRise, out landing))
                        continue;
                    desired = detour;
                    hasLanding = true;
                    break;
                }
            }

            float bearing = Vector3.SignedAngle(facing, desired, Vector3.up);
            float angleError = Mathf.Abs(bearing);
            bool pivoting = angleError > ContactPivotAngle;
            if (pivoting)
            {
                // A planted turn may pause the stall clocks for at most half a revolution per advance.
                double pause = Math.Min(frameTime, Math.Max(0d, 180d / turnRate - contactTurnSinceProgress));
                contactTurnSinceProgress += pause;
                contactTurnTime += pause;
                followCheckAt += pause;
            }
            if (!checkedRoute && !ContinueContactRoute(distance, now))
                return false;

            transform.Rotate(Vector3.up, Mathf.Clamp(bearing, -turnStep, turnStep), Space.World);
            if (pivoting)
            {
                contactSpeed = 0f;
                return false;
            }
            facing = Flat(transform.forward).normalized;
            float steeringSpeed = 1f - 0.5f * Mathf.InverseLerp(ContactSlowTurnAngle, ContactPivotAngle, angleError);
            step *= steeringSpeed;
            // Reuse the probe once fully aligned and moving the full step.
            bool reuseLanding = angleError <= turnStep && steeringSpeed == 1f;
            if (step > 0f && (reuseLanding ? hasLanding : TryContactStep(facing, step, maxRise, out landing)))
            {
                if (Mathf.Abs(landing.point.y + FootClearance - transform.position.y) > 0.085f)
                    swimUntil = now + 0.15d;
                PlaceOn(landing, facing, preserveBearing: true);
                contactSpeed = rampSpeed;
            }
            else
                contactSpeed = 0f;
            return false;
        }

        private bool ContinueContactRoute(float distance, double now)
        {
            RouteStatus progress = route.Update(distance, now - contactTurnTime);
            if (progress == RouteStatus.Abort)
            {
                AbortRoute();
                return false;
            }
            if (progress == RouteStatus.Reorient)
                detourSign *= -1;
            return true;
        }

        private bool TryContactStep(Vector3 heading, float step, float maxRise, out RaycastHit ground)
        {
            Vector3 next = transform.position + heading * step;
            ground = default;
            if (IsRideable && !InsideBoundary(next, CollisionRadius))
                return false;
            return TryGround(next + Vector3.up * MaxStep, MaxStep * 2f, out ground) &&
                ground.normal.y >= MinWalkableNormalY &&
                Mathf.Abs(ground.point.y + FootClearance - transform.position.y) <= maxRise &&
                !Blocked(transform.position, ground.point);
        }

        private bool TryStartHop(Vector3 direction, Vector3 facing, float reach, double now)
        {
            Vector3 start = transform.position;
            Vector3 point = start + direction * reach;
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
            hopClimb = false;
            hopStart = start;
            hopFacing = facing;
            hopGround = ground;
            hopStarted = now;
            return true;
        }

        private void AdvanceHop(double now)
        {
            float progress = (float)Math.Clamp((now - hopStarted) / (hopClimb ? hopSeconds : HopSeconds), 0d, 1d);
            Vector3 end = hopGround.point + Vector3.up * FootClearance;
            Vector3 next = hopClimb ? AlongClimb(end, progress) : Vector3.Lerp(hopStart, end, progress) +
                Vector3.up * (HopLift * (1f - Mathf.Abs(2f * progress - 1f)));
            bool hasSurface = IsRidden ? TryRideGround(next, out var surface) :
                TryGround(next + Vector3.up * MaxStep, MaxStep * 2f, out surface);
            // Sweep the last step to where PlaceOn will actually put the creature, not to the planned height.
            if (hopClimb && progress >= 1f && hasSurface)
                next = surface.point + Vector3.up * FootClearance;
            // A ledge landing may have been dug away or changed during the hop: check it again before settling.
            bool landingChanged = hopClimb && progress >= 1f && hasSurface &&
                (Mathf.Abs(surface.point.y - hopGround.point.y) > 0.05f || surface.normal.y < MinWalkableNormalY ||
                 !LandingClear(surface.point + Vector3.up * FootClearance, surface.normal, hopFacing));
            // A ledge hop checked its whole path against the ground before it started; only moving obstacles remain.
            if (Blocked(transform.position, next, ignoreGround: hopClimb) ||
                (hasSurface && surface.point.y > next.y - FootClearance + 0.005f) ||
                (progress >= 1f && !hasSurface) || landingChanged)
            {
                bool climbed = hopClimb;
                hopping = hopClimb = false;
                // The start was clear when the hop began; something may have moved into it since. This holds with
                // or without a rider: a dismounted creature finishes the hop on its own.
                if (climbed && !StartStillFits())
                {
                    Hold();
                    return;
                }
                transform.position = hopStart;
                if (!IsRidden)
                    AbortRoute();
            }
            else if (progress >= 1f)
            {
                hopping = hopClimb = false;
                PlaceOn(surface, hopFacing);
            }
            else
                transform.SetPositionAndRotation(next, Quaternion.LookRotation(hopFacing, transform.up));
        }

        // Digging only lowers ground, so the start needs its support back and no object inside the body.
        private bool StartStillFits()
        {
            Physics.SyncTransforms();
            return TryRideGround(hopStart, out var ground) && IsRideSupport(ground) &&
                Mathf.Abs(hopStart.y - ground.point.y - FootClearance) <= 0.08f &&
                !Blocked(hopStart, hopStart);
        }

        // Up from the start, across above the ledge, then down onto it, at constant speed along the path.
        private Vector3 AlongClimb(Vector3 end, float progress)
        {
            float rise = hopRise.y - hopStart.y, across = Vector3.Distance(hopRise, hopOver), drop = hopOver.y - end.y;
            float distance = progress * (rise + across + drop);
            if (distance <= rise)
                return Vector3.MoveTowards(hopStart, hopRise, distance);
            if (distance <= rise + across)
                return Vector3.MoveTowards(hopRise, hopOver, distance - rise);
            return Vector3.MoveTowards(hopOver, end, distance - rise - across);
        }

        private bool TryGround(Vector3 origin, float length, out RaycastHit ground, bool expandBuffer = true)
        {
            int count;
            while ((count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == hits.Length && expandBuffer)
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

        // strict: any contact blocks, ground included, except what the body already touches at the start.
        private bool Blocked(Vector3 start, Vector3 end, Collider rideSupport = null, bool ignoreGround = false,
            bool strict = false, bool sharedExcavationSupport = false)
        {
            const float capsuleClearance = 0.08f;
            Vector3 movement = end - start;
            float length = movement.magnitude;
            float radius = CollisionRadius;
            Vector3 low = Vector3.up * (radius + capsuleClearance);
            Vector3 high = Vector3.up * Mathf.Max(radius + capsuleClearance, CollisionHeight - radius);
            if (length >= 0.001f)
            {
                Vector3 direction = movement / length;
                int count = QueryCapsuleSweep(start + low, start + high, radius, direction, length);
                ExcavationSite rideSite = sharedExcavationSupport && count > 0 ? ExcavationSite.OwnerOf(rideSupport) : null;
                float stepTop = Mathf.Max(start.y, end.y) + RideStepHeight;
                bool checkStepClearance = false;
                for (int i = 0; i < count; i++)
                {
                    var hit = hits[i];
                    bool initialContact = hit.distance <= 0.001f;
                    if (hit.collider.transform.IsChildOf(owner.transform) || ignoreGround && owner.IsGround(hit.collider) ||
                        strict && initialContact)
                        continue;
                    // Ride ground probes already check the foot height and slope. The wide capsule can
                    // touch that same surface ahead of the feet, within the permitted step height.
                    if (hit.collider == rideSupport && (initialContact || hit.point.y <= stepTop))
                        continue;
                    if (strict || !owner.IsGround(hit.collider))
                    {
#if UNITY_EDITOR
                        if (sharedExcavationSupport && (movement.x != 0f || movement.z != 0f))
                            LastRideSweepBlocker = hit.collider;
#endif
                        return true;
                    }
                    if (hit.normal.y >= MinWalkableNormalY)
                        continue;
                    // The feet can be on one chunk while the body touches another from the same site.
                    if (rideSite == null || ExcavationSite.OwnerOf(hit.collider) != rideSite ||
                        !initialContact && hit.point.y > stepTop)
                        return true;
                    checkStepClearance = true;
                }
                if (checkStepClearance)
                {
                    // A low first hit can hide a higher ridge on the same mesh. Check above the step along the full move.
                    Vector3 lift = Vector3.up * (RideStepHeight - capsuleClearance);
                    count = QueryCapsuleSweep(start + low + lift, start + high + lift, radius, direction, length);
                    for (int i = 0; i < count; i++)
                        if (ExcavationSite.OwnerOf(hits[i].collider) == rideSite)
                            return true;
                    count = QueryCapsuleOverlaps(end + low + lift, end + high + lift, radius);
                    for (int i = 0; i < count; i++)
                        if (ExcavationSite.OwnerOf(overlaps[i]) == rideSite)
                            return true;
                }
            }
            int endCount = QueryCapsuleOverlaps(end + low, end + high, radius);
            for (int i = 0; i < endCount; i++)
                if (!overlaps[i].transform.IsChildOf(owner.transform) && (strict || !owner.IsGround(overlaps[i])))
                    return true;
            return false;
        }

        private int QueryCapsuleSweep(Vector3 low, Vector3 high, float radius, Vector3 direction, float length)
        {
            int count;
            while ((count = Physics.CapsuleCastNonAlloc(low, high, radius, direction, hits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == hits.Length)
                Array.Resize(ref hits, hits.Length * 2);
            return count;
        }

        private int QueryCapsuleOverlaps(Vector3 low, Vector3 high, float radius)
        {
            int count;
            while ((count = Physics.OverlapCapsuleNonAlloc(low, high, radius, overlaps,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == overlaps.Length)
                Array.Resize(ref overlaps, overlaps.Length * 2);
            return count;
        }

        private void PlaceOn(RaycastHit ground, Vector3 heading, bool preserveBearing = false)
        {
            Vector3 normal = Vector3.RotateTowards(Vector3.up, ground.normal, 30f * Mathf.Deg2Rad, 0f);
            Vector3 horizontal = Flat(heading).normalized;
            // Adjust pitch to the support plane while keeping the steering bearing on a cross-slope.
            Vector3 forward = IsRidden || preserveBearing ? horizontal - Vector3.up * (Vector3.Dot(horizontal, normal) / normal.y)
                : Vector3.ProjectOnPlane(horizontal, normal);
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
                if (workArea != null)
                    FinishCell();
                else
                    ChangeState(CompanionState.Waiting, owner.Tool.TargetHint(ExcavationTarget.Locked));
                return;
            }
            if (!site.State.HasDigCapacity(Stock))
            {
                StopAtFullStock();
                return;
            }
            whaleWaitUntil = 0d;
            if (Growth.UsesContactRig)
            {
                TickContactDig(now);
                return;
            }
            if (workArea != null && now - idleSince >= MaxIdleSeconds)
            {
                FinishCell();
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
                if (workArea != null)
                    FinishCell();
                else if (!AdvanceWorkPoint())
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
                    idleSince = workArea != null ? now : double.NaN;
                }
                // Fractional ticks can report Dug without changing the grid; bound the wait in time, not attempts.
                else if (double.IsNaN(idleSince))
                    idleSince = now;
                else if (now - idleSince >= MaxIdleSeconds)
                {
                    if (workArea != null)
                        FinishCell();
                    else if (!AdvanceWorkPoint())
                        ChangeState(CompanionState.Waiting, "Çalışma alanı tamamlandı");
                    return;
                }
                if (!site.State.HasDigCapacity(Stock))
                    StopAtFullStock();
                else if (!crab && workTicks >= (workArea != null ? 12 : 3))
                    AdvanceWorkPoint();
                return;
            }

            if (workArea != null)
            {
                if (result.Result == DigResult.Full)
                    StartDelivery();
                else if (result.Result is DigResult.NothingToDig or DigResult.Locked or DigResult.HardLayer or DigResult.Protected)
                    FinishCell();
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

        private void TickContactDig(double now)
        {
            int points = workArea != null ? claimedCells.Count : stats.DigPoints;
            if (points == 0)
            {
                ChangeState(CompanionState.Assigned);
                return;
            }

            // Hold position for the handoff. Resume from a fresh stroke after its last transfer tick.
            bool preserveWindup = PreserveFieldWindupOnHandoff;
            if (!preserveWindup && (now - lastTransfer < 0.2d || owner.IsCollectingFrom(this)))
            {
                strikeStart = now;
                contact = false;
                return;
            }
            float duration = CreatureDigStroke.FieldSeconds(Growth.id, stats, points);
            if (contact && now >= strikeStart + duration)
            {
                if (workTicks >= 3 && AdvanceWorkPoint())
                    return;
                contact = false;
                contactDigAligned = false;
            }
            if (!contact && !IsFacingContactWork)
            {
                contactDigAligned = false;
                return;
            }
            if (!contactDigAligned)
            {
                contactDigAligned = true;
                strikeStart = now;
            }
            float progress = Mathf.Clamp01((float)((now - strikeStart) / duration));
            float bite = CreatureDigStroke.Bite(Growth.id, points, field: true);
            // A late frame still shows the contact pose on the frame that commits the cut.
            if (!contact && progress >= bite)
                progress = bite;
            posedWork = true;
            visual.PoseContactStroke(points, progress, field: true, duration, Time.deltaTime,
                recovering: preserveWindup && contact);
            if (contact || progress < bite)
                return;

            contact = true;
            Span<CreatureDigStroke.Contact> contacts = stackalloc CreatureDigStroke.Contact[CreatureGrowthLevel.MaxDigPoints];
            if (workArea != null)
            {
                contacts = contacts[..points];
                for (int i = 0; i < points; i++)
                    contacts[i] = new CreatureDigStroke.Contact { Point = workArea.CellCentre(claimedCells[i]) };
            }
            else
                contacts = contacts[..CreatureDigStroke.Layout(workPoint, transform.forward, stats, contacts)];

            var strokeTool = Tool;
            if (duration < stats.digInterval)
            {
                // Partial groups use a shorter authored stroke and proportionally less power per bite.
                partialStrokeTools ??= new ExcavationToolDefinition[stats.DigPoints];
                strokeTool = partialStrokeTools[points] ??=
                    owner.Tool.CompanionTool(Growth, stats.WithPowerScale(duration / stats.digInterval));
            }
            DigResult result = CreatureDigStroke.Evaluate(site, strokeTool, transform.forward, Stock, contacts, commit: true);
            for (int i = 0; i < contacts.Length && workArea != null; i++)
            {
                var cut = contacts[i].Outcome;
                if (cut.ChangedSamples > 0)
                    workedClaims |= 1 << i;
                else if (contacts[i].Obstructed)
                    blockedClaims |= 1 << i;
                else if (cut.Result is DigResult.NothingToDig or DigResult.HardLayer or DigResult.Protected or DigResult.Locked)
                    doneClaims |= 1 << i;
            }

            int cuts = PublishContactCuts(contacts, ridden: false);
            if (cuts > 0)
                workTicks++;
            if (cuts > 0 || double.IsNaN(idleSince))
                idleSince = now;
            if (!site.State.HasDigCapacity(Stock))
                StopAtFullStock();
            else if (cuts == 0 && (result != DigResult.Dug || now - idleSince >= MaxIdleSeconds))
            {
                if (workArea != null)
                    FinishCell();
                else if (!AdvanceWorkPoint())
                    ChangeState(CompanionState.Waiting, "Çalışma alanı tamamlandı");
            }
        }

        private int PublishContactCuts(ReadOnlySpan<CreatureDigStroke.Contact> contacts, bool ridden)
        {
            int cuts = 0;
            foreach (var cut in contacts)
            {
                if (cut.Outcome.Result != DigResult.Dug || cut.Outcome.ChangedSamples == 0)
                    continue;
                owner.Tool.NotifyCreatureContact(cut.Outcome, cut.Point, first: cuts == 0);
                if (ridden)
                    owner.Tool.NotifyRideDig(this, cut.Outcome, cut.Point, Vector3.up);
                cuts++;
            }
            return cuts;
        }

        internal void CancelWhaleTransfer() => transferStarted = lastTransfer = double.NegativeInfinity;

        internal void NotifyWhaleTransfer(Vector3 destination)
        {
            if (!Growth.UsesContactRig || visual == null)
                return;
            double now = Time.timeAsDouble;
            if (now - lastTransfer > 0.3d)
                transferStarted = now;
            lastTransfer = now;
            Vector3 facing = Flat(destination - transform.position);
            if (facing.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(facing), 360f * Time.deltaTime);
        }

        private void StopAtFullStock()
        {
            if (workArea != null)
                StartDelivery();
            else
                ChangeState(CompanionState.Waiting, "Dolu");
        }

        private bool AdvanceWorkPoint()
        {
            if (workArea != null)
            {
                // Move on after a few strokes so the area deepens evenly instead of one steep pit per creature.
                ReleaseCell(worked: true);
                ChangeState(CompanionState.Assigned);
                return true;
            }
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
                markerMaterial.color = Growth.workMarkerColor;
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

        public string GetPrompt(PlayerInventory inventory) => IsHeld || IsBurrowing ? null :
            IsRidden ? "İn" : IsRideable ? $"Bin · {Species}" : $"{Species} tortusunu al · {FillText}";

        public void Interact(PlayerInventory inventory)
        {
            if (IsHeld || IsBurrowing || inventory == null || inventory.gameObject != owner.gameObject)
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
            whaleWaitUntil = 0d;
            owner?.CancelHaulFor(this);
            if (IsRidden)
                TryDismount(force: true);
            if (workArea != null && claimedCell >= 0)
            {
                ReleaseCell();
                hopping = false;
                nextClaim = 0d;
                ChangeState(CompanionState.Assigned);
            }
        }

        private void OnDestroy()
        {
            DetachArea();
            if (owner != null && creature != null)
                owner.Unregister(this);
            if (markerMaterial != null)
                Destroy(markerMaterial);
            if (Tool != null)
                Destroy(Tool);
            ClearPartialStrokeTools();
        }

        private void ClearPartialStrokeTools()
        {
            if (partialStrokeTools == null)
                return;
            foreach (var tool in partialStrokeTools)
                if (tool != null)
                    Destroy(tool);
            partialStrokeTools = null;
        }
    }
}
