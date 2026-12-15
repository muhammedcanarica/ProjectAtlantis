using System;
using System.Collections.Generic;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public sealed partial class WhaleCompanion : MonoBehaviour, IInteractable
    {
        private const float TransferInterval = 0.12f;
        private const float RouteStallSeconds = 8f;
        private const float RouteRetrySeconds = 24f;
        private const float Arrival = 0.8f;
        private const float DockHeadingTolerance = 14f;
        private const float CruiseSurfaceMargin = 0.35f;
        private const float RiderReverseSpeedFraction = 0.35f;
        private const string BlockedDelivery = "Teslim rotası kapalı";
        private static readonly int IdleClip = Animator.StringToHash("Base Layer.Idle");
        private static readonly int SwimClip = Animator.StringToHash("Base Layer.Swim");
        private static readonly int TurnClip = Animator.StringToHash("Base Layer.Turn");
        private static readonly int CollectClip = Animator.StringToHash("Base Layer.Collect");
        private static readonly int DeliverClip = Animator.StringToHash("Base Layer.Deliver");
        private readonly HashSet<CreatureCompanion> visited = new();
        private readonly RaycastHit[] groundHits = new RaycastHit[12];
        private readonly RaycastHit[] solidHits = new RaycastHit[12];
        private readonly Collider[] overlaps = new Collider[12];
        // Normalized envelopes sampled from the full-belly Swim and Turn takes in Blender.
        private static readonly Bounds[] HullSections =
        {
            new(new Vector3(0f, 0.122f, 0.35f), new Vector3(0.34f, 0.30f, 0.34f)),
            new(new Vector3(0f, 0.100f, -0.06f), new Vector3(0.63f, 0.37f, 0.51f)),
            new(new Vector3(0f, 0.146f, -0.435f), new Vector3(0.65f, 0.29f, 0.27f))
        };
        private static readonly Bounds OpenJaw = new(new Vector3(0f, -0.105f, 0.318f),
            new Vector3(0.31f, 0.162f, 0.27f));
        private static readonly float[] ServiceAngles = { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f };
        // X is the heading offset in degrees. Y selects a vertical escape.
        private static readonly Vector2[] Detours =
        {
            new(30f, 0f), new(-30f, 0f), new(60f, 0f), new(-60f, 0f),
            Vector2.down, Vector2.up,
            new(90f, 0f), new(-90f, 0f), new(135f, 0f), new(-135f, 0f), new(180f, 0f)
        };
        private static readonly float[] DiggerGaps = { 1.45f, 2.3f, 3f };
        private static readonly float[] ShellGaps = { 1.6f, 3f, 4.3f };
        private readonly Dictionary<string, double> diggerCooldowns = new(StringComparer.Ordinal);
        private readonly Dictionary<BoatSedimentProcessor, double> shellCooldowns = new();
        private static readonly Vector2[] PlacementDirections =
        {
            Vector2.right, Vector2.left, Vector2.up, Vector2.down,
            new(0.707f, 0.707f), new(-0.707f, 0.707f), new(0.707f, -0.707f), new(-0.707f, -0.707f)
        };
        private CreatureCompanionCommands owner;
        private FleetCreature identity;
        private CreatureGrowthLevel stats;
        private CreatureCompanion target;
        private BoatSedimentProcessor boat;
        private double phaseAt, retryAt, nextTransfer, stalledAt;
        private string routeIssue;
        private float remainingDistance;
        private long pickupBudget, movedInPickup;
        private bool autoRound;
        private bool retriedPickupPose;
        private GameObject model;
        private Animator animator;
        private SkinnedMeshRenderer skin;
        private int bellyIndex, animationState;
        private ParticleSystem sand;
        private Transform seat;
        private BoxCollider interaction;
        private Vector3 velocity;
        private float yaw, turnRate, turnVelocity;
        private Vector3 detourDirection, detourOrigin;
        private int nextDetour;
        private double lastSwimAt;
        private bool payoutAttempted;
        private bool placementValid, hasServicePose;
        private bool cruising;
        private int serviceAlternative;
        private double nextPoseSearch;
        private Vector3 serviceTarget, servicePosition;
        private float serviceYaw;
        private PlayerInteractor riderInteractor;
        private PlayerInputReader riderInput;
        private PlayerVitals riderVitals;
        private FirstPersonLook riderLook;
        private CharacterController riderCapsule;
        private Camera riderCamera;
        private Vector3 entryPosition, cameraPosition;
        private Quaternion cameraRotation;
        private float entryPitch, seatedEyeHeight;
        private int cameraMask;

        public CreatureGrowthDefinition Growth { get; private set; }
        public string CreatureId => identity.Id;
        public int Number => identity.Number;
        public int Level => identity.ExtraLevel;
        public string DisplayName => identity.DisplayName(Growth.displayName);
        public SedimentStock Stock { get; private set; }
        public WhalePhase Phase { get; private set; }
        public bool AutoHaul { get; private set; }
        internal bool CanReachWater => placementValid;
        public bool CanAutoHaul => stats.autoHaul;
        public string TargetDiggerId => target != null ? target.CreatureId : null;
        public string TargetName => target != null ? target.DisplayName :
            Phase is WhalePhase.GoingToShip or WhalePhase.Delivering ? "Gemi" : null;
        public string FillText => $"{Stock.Grams / 1000f:0.#}/{Stock.CapacityGrams / 1000f:0.#} L";
#if UNITY_EDITOR
        internal (int PoseSearches, int Detours, int InterruptedPickups, int ShellRetries) RouteMetrics { get; private set; }
#endif
        public string Status => routeIssue ?? (Phase switch
        {
            WhalePhase.Following => "Takip ediyor",
            WhalePhase.Recalling => "Geri geliyor",
            WhalePhase.GoingToDigger => "Kazıcıya gidiyor",
            WhalePhase.Collecting => "Kum topluyor",
            WhalePhase.GoingToShip => "Gemiye gidiyor",
            WhalePhase.Delivering => "Teslim ediyor",
            WhalePhase.Ridden => "Biniliyor",
            _ => "Bekliyor"
        });

        internal bool Ridden => riderCapsule != null;
        private float SurfaceLimit => owner.WaterSurfaceY - (0.35f + stats.size * 0.292f);
        private float CruiseHeight => SurfaceLimit - CruiseSurfaceMargin;
        private float FloorClearance => 0.25f + stats.size * 0.046f;
        private float TurnSpeed => Mathf.Lerp(115f, 36f, Mathf.InverseLerp(3f, 23f, stats.size));
        private Vector3 FollowPoint => owner.transform.position - owner.transform.forward * (2.4f + stats.size * 0.5f);
        private static double Now => Time.timeAsDouble;

        internal void Initialize(CreatureCompanionCommands commands, CreatureGrowthDefinition growth, FleetCreature creature)
        {
            owner = commands;
            Growth = growth;
            identity = creature;
            yaw = transform.eulerAngles.y;
            Stock = new SedimentStock(0, allowsOverflow: false);
            interaction = gameObject.AddComponent<BoxCollider>();
            interaction.isTrigger = true;
            RefreshLevel();
        }

        internal void RefreshLevel()
        {
            var level = Growth.At(Level);
            if (stats == level)
                return;
            if (Ridden)
                TryDismount(force: true);
            stats = level;
            Stock.CapacityGrams = level.CompanionCapacityGrams;
            if (model != null)
            {
                model.SetActive(false);
                Destroy(model);
            }
            animator = null;
            skin = null;
            sand = null;
            mouth = null;
            head = null;
            seat = null;
            animationState = 0;
            collectJawMayBeOpen = false;
            interruptedJawClosedAt = 0d;
            interaction.size = new Vector3(level.size * 0.38f, level.size * 0.22f, level.size);
            interaction.center = new Vector3(0f, interaction.size.y * 0.5f, 0f);
            if (level.prefab == null)
                return;
            model = Instantiate(level.prefab, transform, false);
            foreach (var collider in model.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            animator = model.GetComponentInChildren<Animator>();
            skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            bellyIndex = skin != null ? skin.sharedMesh.GetBlendShapeIndex("BellyFull") : -1;
            foreach (var socket in model.GetComponentsInChildren<Transform>())
                if (socket.name == "Seat")
                    seat = socket;
                else if (socket.name == "MouthTip")
                    mouth = socket;
                else if (socket.name == "Head")
                    head = socket;
            sand = model.GetComponentInChildren<ParticleSystem>();
            ConfigurePresentation();
            hasServicePose = false;
            PlaceInWater(transform.position);
        }

        internal bool CanVisit(CreatureCompanion digger, bool newRound) =>
            (newRound || !visited.Contains(digger)) && CooldownExpired(diggerCooldowns, digger.CreatureId);

        private static bool CooldownExpired<T>(Dictionary<T, double> cooldowns, T target)
        {
            if (!cooldowns.TryGetValue(target, out double until))
                return true;
            if (Now < until)
                return false;
            cooldowns.Remove(target);
            return true;
        }

        private bool CanVisitShell(BoatSedimentProcessor candidate) => CooldownExpired(shellCooldowns, candidate);

        internal bool Issue(WhaleOrder order, CreatureCompanion preferred, out string message)
        {
            message = DisplayName;
            if (order == WhaleOrder.ToggleAutoHaul && !CanAutoHaul)
            {
                message = "Otomatik taşıma Sv 4'te açılır";
                return false;
            }
            if (order == WhaleOrder.Deliver && Stock.Grams == 0 ||
                order == WhaleOrder.Collect && Stock.Free == 0)
            {
                message = FillText;
                return false;
            }
            CreatureCompanion pickup = null;
            if (order == WhaleOrder.Collect)
            {
                pickup = owner.FindHaulTarget(this, preferred, byFill: false, minimumFill: 0f, newRound: true);
                if (pickup == null)
                {
                    message = "Kum taşıyan uygun kazıcı yok";
                    return false;
                }
            }
            if (Ridden)
                TryDismount(force: true);
            ResetRoute();
            AutoHaul = order == WhaleOrder.ToggleAutoHaul && !AutoHaul;
            switch (order)
            {
                case WhaleOrder.Follow:
                    SetPhase(WhalePhase.Following);
                    break;
                case WhaleOrder.Recall:
                    SetPhase(WhalePhase.Recalling);
                    break;
                case WhaleOrder.Collect:
                    BeginPickup(pickup);
                    break;
                case WhaleOrder.Deliver:
                    BeginDelivery();
                    break;
            }
            message = $"{DisplayName} · {Status}";
            return true;
        }

        internal void OnDiggerUnavailable(CreatureCompanion digger)
        {
            if (!ReferenceEquals(target, digger))
                return;
            SkipTarget();
        }

        private bool FindPickup(bool first)
        {
            float minimumFill = autoRound ? Growth.haulFillThreshold : 0f;
            var digger = owner.FindHaulTarget(this, null, byFill: autoRound && first, minimumFill: minimumFill,
                preferWaiting: autoRound);
            if (digger == null && autoRound && minimumFill > 0f)
                digger = owner.FindHaulTarget(this, null, byFill: first, minimumFill: 0f);
            return BeginPickup(digger);
        }

        private bool BeginPickup(CreatureCompanion digger)
        {
            if (digger == null || !owner.TryReserveDigger(digger, this))
                return false;
            target = digger;
            hasServicePose = false;
            nextPoseSearch = 0d;
            serviceAlternative = 0;
            movedInPickup = 0L;
            retriedPickupPose = false;
            SetPhase(WhalePhase.GoingToDigger);
            return true;
        }

        private void StartCollecting()
        {
            SetPhase(WhalePhase.Collecting);
            nextTransfer = Now + CollectOpen;
            pickupBudget = Math.Min(target.Stock.Grams, Stock.Free);
            movedInPickup = 0;
        }

        private void BeginDelivery()
        {
            boat = null;
            retryAt = 0d;
            hasServicePose = false;
            nextPoseSearch = 0d;
            serviceAlternative = 0;
            SetPhase(WhalePhase.GoingToShip);
        }

        private void SetPhase(WhalePhase phase)
        {
            Phase = phase;
            routeIssue = null;
            if (phase == WhalePhase.Delivering)
                payoutAttempted = false;
            if (phase == WhalePhase.Collecting)
                pickupClosingAt = -1d;
            if (phase is WhalePhase.Collecting or WhalePhase.Delivering or WhalePhase.Ridden or WhalePhase.Waiting)
                velocity = Vector3.zero;
            phaseAt = stalledAt = lastSwimAt = Now;
            remainingDistance = float.PositiveInfinity;
            detourDirection = Vector3.zero;
            cruising = false;
        }

        private void ReleaseTarget(bool cancelled = false)
        {
            owner.ReleaseDigger(target, this, cancelled);
            target = null;
        }

        private void ResetRoute()
        {
            ReleaseTarget(cancelled: true);
            visited.Clear();
            autoRound = false;
            boat = null;
            retryAt = 0d;
            SetPhase(Ridden ? WhalePhase.Ridden : WhalePhase.Waiting);
        }

        private void SkipTarget()
        {
            if (!ReferenceEquals(target, null))
                diggerCooldowns[target.CreatureId] = Now + Math.Max(RouteRetrySeconds, Growth.haulWaitSeconds);
            if (!Ridden && !autoRound && !stats.multiPickup && movedInPickup == 0)
            {
                ReleaseTarget(cancelled: true);
                if (FindPickup(first: true))
                    return;
            }
            FinishPickup(cancelled: true);
        }

        private void FinishPickup(bool cancelled = false)
        {
            if (target != null)
                visited.Add(target);
            ReleaseTarget(cancelled);
            if (Ridden)
                SetPhase(WhalePhase.Ridden);
            else if ((autoRound || stats.multiPickup) && Stock.Free > 0 && FindPickup(first: !stats.multiPickup))
                return;
            else if ((autoRound || stats.multiPickup) && Stock.Grams > 0)
                BeginDelivery();
            else
            {
                ResetRoute();
                retryAt = Now + 0.5d;
            }
        }

        private void Update()
        {
            if (owner == null || stats == null)
                return;
            if (!placementValid)
            {
                if (Now >= retryAt)
                    PlaceInWater(transform.position);
                if (!placementValid)
                    return;
                routeIssue = null;
            }
            float dt = Time.deltaTime;
            turnRate = 0f;
            Vector3 start = transform.position;
            // On cancellation Present starts blending out of the last sampled Collect pose.
            if (Phase == WhalePhase.Collecting || !collectJawMayBeOpen && Now >= interruptedJawClosedAt)
            {
                if (Ridden && Phase == WhalePhase.Ridden)
                    Drive(dt);
                else
                    TickRoute(dt);
            }
            Present(dt, transform.position - start);
        }

        private void TickRoute(float dt)
        {
            switch (Phase)
            {
                case WhalePhase.Waiting:
                    if (AutoHaul && Now >= retryAt)
                    {
                        visited.Clear();
                        autoRound = true;
                        if (Stock.Free == 0 || !FindPickup(first: true) && Stock.Grams > 0)
                            BeginDelivery();
                        retryAt = Now + 0.5d;
                    }
                    break;
                case WhalePhase.Following:
                    if (SwimTo(FollowPoint, dt) || Now - lastSwimAt < 1d)
                        routeIssue = null;
                    else if (Now - lastSwimAt > RouteStallSeconds)
                        routeIssue = "Takip rotası kapalı";
                    break;
                case WhalePhase.Recalling:
                    Vector3 destination = FollowPoint;
                    bool cruise = NeedsCruise(destination);
                    if (!cruise)
                        FinishCruiseLeg();
                    Vector3 progressPoint = cruise ? CruiseToward(destination, dt) : destination;
                    if (!cruise && SwimTo(destination, dt))
                        ResetRoute();
                    else if (RouteStalled(progressPoint))
                    {
                        ResetRoute();
                        routeIssue = "Geri çağırma rotası kapalı";
                        owner.Report($"{DisplayName} · {routeIssue}");
                    }
                    break;
                case WhalePhase.GoingToDigger:
                case WhalePhase.Collecting:
                    UpdatePickup(dt);
                    break;
                case WhalePhase.GoingToShip:
                case WhalePhase.Delivering:
                    UpdateDelivery(dt);
                    break;
            }
        }

        private static Vector3 ServicePort(Vector3 point, bool shell) =>
            point + Vector3.up * (shell ? 0.36f : 0.65f);

        // Relative to the bind socket, measured at Collect frame 12 and Deliver frame 24.
        private Vector3 ServiceMouthOffset(bool shell) => mouthOffset + stats.size *
            (shell ? new Vector3(0f, 0.126f, -0.008f) : new Vector3(0f, -0.067f, -0.006f));

        internal bool InServiceRange(Vector3 point, bool shell = false)
        {
            Vector3 port = ServicePort(point, shell);
            Vector3 fromBow = port - transform.TransformPoint(ServiceMouthOffset(shell));
            Vector3 flat = Vector3.ProjectOnPlane(port - transform.position, Vector3.up);
            // Use the expected service socket so the prompt does not flicker as the head moves.
            return point.y < owner.WaterSurfaceY && fromBow.magnitude <= ServiceReach(shell) &&
                Vector3.Dot(transform.forward, flat) >= mouthOffset.z + (shell ? 0.9f : 0.65f) &&
                Vector3.Angle(transform.forward, flat) <= 25f;
        }

        private float ServiceReach(bool shell) => (shell ? 4.1f : 2.5f) + stats.size * (shell ? 0.11f : 0.09f);

        private bool CanService(Vector3 point, bool shell, bool animated = false)
        {
            if (!placementValid || !InServiceRange(point, shell) ||
                !HullFits(transform.position, yaw) ||
                !shell && !SectionFits(OpenJaw, transform.position, transform.rotation))
                return false;
            Vector3 mouthTip = animated ? MouthPosition : transform.TransformPoint(ServiceMouthOffset(shell));
            Vector3 port = ServicePort(point, shell);
            return Vector3.Distance(mouthTip, port) <= ServiceReach(shell) + stats.size * 0.025f &&
                ClearServicePath(mouthTip, port);
        }

        private bool ClearServicePath(Vector3 origin, Vector3 port)
        {
            Vector3 delta = port - origin;
            float distance = delta.magnitude;
            return distance < 0.001f || !HasSolidHit(Physics.RaycastNonAlloc(origin, delta / distance, solidHits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore));
        }

        private bool ApproachService(Vector3 point, bool shell, float dt, out bool blocked)
        {
            blocked = false;
            if (Now - phaseAt > 90d)
            {
                blocked = true;
                return false;
            }
            Vector3 towardPort = Vector3.ProjectOnPlane(point - transform.position, Vector3.up);
            // The sampled pose guides the swim. The live mouth, clearance and line of sight decide
            // whether we can stop, even if a working digger has moved away from that sampled point.
            if (Vector3.Angle(transform.forward, towardPort) < DockHeadingTolerance && CanService(point, shell))
                return true;

            // Long legs run above the seabed. Pick the precise service pose once we're close
            // enough to descend, using the bearing we actually arrived from.
            if (!hasServicePose && point.y < owner.WaterSurfaceY && NeedsCruise(point))
            {
                blocked = RouteStalled(CruiseToward(point, dt));
                return false;
            }
            FinishCruiseLeg();

            if (!hasServicePose || (point - serviceTarget).sqrMagnitude > 1f && Now >= nextPoseSearch)
            {
                if (Now < nextPoseSearch)
                    return false;
                if (TryGetServicePose(point, shell, serviceAlternative, out Vector3 revised, out float revisedYaw))
                {
                    if (hasServicePose && float.IsFinite(remainingDistance))
                        remainingDistance = Mathf.Max(0f, remainingDistance +
                            Vector3.Distance(transform.position, revised) - Vector3.Distance(transform.position, servicePosition));
                    hasServicePose = true;
                    serviceTarget = point;
                    servicePosition = revised;
                    serviceYaw = revisedYaw;
                }
                nextPoseSearch = Now + (hasServicePose ? 0.30d : 0.75d);
                if (!hasServicePose)
                {
                    blocked = Now - stalledAt > RouteStallSeconds;
                    return false;
                }
            }
            Vector3 offset = servicePosition - transform.position;
            if (offset.magnitude < Mathf.Max(2.6f, stats.size * 0.55f))
            {
                Vector3 approach = offset;
                if (shell && Level == CreatureGrowthDefinition.RideLevel && offset.y < 0f &&
                    (offset.x * offset.x + offset.z * offset.z > 0.75f * 0.75f ||
                        Mathf.Abs(Mathf.DeltaAngle(yaw, serviceYaw)) > 8f))
                    approach.y = 0f; // Align the long hull before descending into the shell's lower water column.
                Swim(Vector3.ClampMagnitude(approach * 2.5f, Mathf.Max(3f, stats.swimSpeed * 0.6f)),
                    dt, serviceYaw);
            }
            else
                SwimTo(servicePosition, dt);
            if (RouteStalled(servicePosition))
            {
                hasServicePose = false;
                detourDirection = Vector3.zero;
                nextPoseSearch = 0d;
                // A different dock pose can help during the final approach, but serves no purpose
                // when the obstruction is still out on the route.
                blocked = offset.magnitude > Mathf.Max(5f, stats.size * 0.85f) || ++serviceAlternative >= 3;
                if (!blocked)
                {
                    stalledAt = Now;
                    remainingDistance = float.PositiveInfinity;
                }
            }
            return false;
        }

        internal bool TryGetServicePose(Vector3 point, bool shell, int alternate, out Vector3 position, out float heading)
        {
#if UNITY_EDITOR
            var metrics = RouteMetrics;
            metrics.PoseSearches++;
            RouteMetrics = metrics;
#endif
            position = default;
            heading = 0f;
            if (point.y >= owner.WaterSurfaceY)
                return false;
            Vector3 toward = Vector3.ProjectOnPlane(point - transform.position, Vector3.up);
            float preferred = toward.sqrMagnitude > 0.01f ? Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg : yaw;
            Vector3 port = ServicePort(point, shell);
            Vector3 serviceMouth = ServiceMouthOffset(shell);
            int available = 0;
            foreach (float gap in shell ? ShellGaps : DiggerGaps)
            {
                foreach (float angle in ServiceAngles)
                {
                    heading = preferred + angle;
                    var rotation = Quaternion.Euler(0f, heading, 0f);
                    Vector3 root = port - rotation * (serviceMouth + Vector3.forward * gap);
                    if (!TryClampDepth(root, out Vector3 candidate) ||
                        Vector3.ProjectOnPlane(candidate - root, Vector3.up).sqrMagnitude > 0.01f)
                        continue;
                    for (int step = 0; step < 9; step++, candidate.y += Mathf.Max(0.35f, stats.size * 0.024f))
                    {
                        Vector3 tip = candidate + rotation * serviceMouth;
                        if (candidate.y > SurfaceLimit || Vector3.Distance(port, tip) > ServiceReach(shell))
                            break;
                        if (!HullFits(candidate, heading) || !shell && !SectionFits(OpenJaw, candidate, rotation) ||
                            !ClearServicePath(tip, port))
                            continue;
                        if (available++ == alternate)
                        {
                            position = candidate;
                            return true;
                        }
                        break;
                    }
                }
            }
            return false;
        }

        private void UpdatePickup(float dt)
        {
            double elapsed = Now - phaseAt;
            if (Phase == WhalePhase.Collecting && pickupClosingAt >= 0d)
            {
                if (Now - pickupClosingAt >= CollectCloseSeconds)
                {
                    PoseServiceAnimation(CollectClip, CollectClipSeconds, CollectClipSeconds);
                    FinishPickup(cancelled: movedInPickup < pickupBudget);
                }
                return;
            }
            if (!CreatureCompanionCommands.CanHaulFrom(target))
            {
                SkipTarget();
                return;
            }
            if (target.Stock.Grams == 0 || Stock.Free == 0)
            {
                if (Phase == WhalePhase.Collecting)
                    pickupClosingAt = Now;
                else
                    FinishPickup(cancelled: true);
                return;
            }

            Vector3 point = target.transform.position;
            if (Phase == WhalePhase.GoingToDigger)
            {
                if (ApproachService(point, false, dt, out bool blocked))
                    StartCollecting();
                else if (blocked)
                {
                    SkipTarget();
                    if (Phase == WhalePhase.Waiting)
                    {
                        routeIssue = "Toplama rotası kapalı";
                        owner.Report($"{DisplayName} · {routeIssue}");
                    }
                }
                return;
            }

            if (Now < nextTransfer)
                return;
            PoseServiceAnimation(CollectClip, CollectOpen, CollectClipSeconds);
            if (!CanService(point, false, animated: true))
            {
#if UNITY_EDITOR
                var metrics = RouteMetrics;
                metrics.InterruptedPickups++;
                RouteMetrics = metrics;
#endif
                if (Ridden)
                    FinishPickup(cancelled: true);
                else if (movedInPickup > 0)
                    pickupClosingAt = Now; // Keep the collected load and service another digger.
                else if (retriedPickupPose)
                    SkipTarget();
                else
                {
                    retriedPickupPose = true;
                    hasServicePose = false;
                    nextPoseSearch = 0d;
                    SetPhase(WhalePhase.GoingToDigger);
                }
                return;
            }

            long intended = (long)(pickupBudget * Math.Clamp((elapsed - CollectOpen) / CollectTransferSeconds, 0d, 1d));
            long moved = target.Stock.TransferTo(Stock, intended - movedInPickup);
            movedInPickup += moved;
            if (moved > 0)
                target.NotifyWhaleTransfer(MouthPosition);
            EmitSand(target.TransferSocket != null ? target.TransferSocket.position : ServicePort(point, false),
                MouthPosition, moved);
            nextTransfer = Now + TransferInterval;
            if (movedInPickup >= pickupBudget || Stock.Free == 0 || target.Stock.Grams == 0)
                pickupClosingAt = Now;
        }

        private void UpdateDelivery(float dt)
        {
            if (payoutAttempted && Phase == WhalePhase.Delivering)
            {
                if (Now - phaseAt < DeliverSeconds)
                    return;
                if (Stock.Grams == 0 || Ridden)
                    ResetRoute();
                else
                    SkipShell();
                return;
            }
            if (Stock.Grams == 0)
            {
                ResetRoute();
                return;
            }
            if (Now < retryAt)
                return;
            if (boat == null || !boat.TryGetDeliveryPoint(out Vector3 point))
            {
                if (Ridden)
                {
                    ResetRoute();
                    return;
                }
                if (!owner.TrySelectDeliveryTarget(transform.position, out boat, out point, CanVisitShell))
                {
                    routeIssue = shellCooldowns.Count > 0 ? BlockedDelivery : "Teslim kabuğu bekleniyor";
                    retryAt = Now + 1d;
                    return;
                }
                hasServicePose = false;
                nextPoseSearch = 0d;
                serviceAlternative = 0;
                bool retryingBlockedRoute = routeIssue == BlockedDelivery;
                SetPhase(WhalePhase.GoingToShip);
                if (retryingBlockedRoute)
                    routeIssue = BlockedDelivery;
            }
            if (Phase == WhalePhase.GoingToShip)
            {
                if (ApproachService(point, true, dt, out bool blocked))
                    SetPhase(WhalePhase.Delivering);
                else if (blocked)
                    SkipShell();
                return;
            }

            if (Now - phaseAt < DeliverRelease)
                return;
            PoseServiceAnimation(DeliverClip, DeliverRelease, DeliverSeconds);
            if (!CanService(point, true, animated: true))
            {
                hasServicePose = false;
                if (Ridden)
                    SetPhase(WhalePhase.Ridden);
                else
                    SkipShell();
                return;
            }
            payoutAttempted = true;
            var result = boat.DeliverFleetStock(Stock);
            EmitSand(MouthPosition, ServicePort(point, true), result.MovedGrams);
            if (result.Earned > 0)
                ShowPayment(point, result.Earned);
        }

        private void SkipShell()
        {
#if UNITY_EDITOR
            var metrics = RouteMetrics;
            metrics.ShellRetries++;
            RouteMetrics = metrics;
#endif
            bool alreadyReported = routeIssue == BlockedDelivery;
            shellCooldowns[boat] = Now + RouteRetrySeconds;
            boat = null;
            SetPhase(WhalePhase.GoingToShip);
            velocity = Vector3.zero;
            routeIssue = BlockedDelivery;
            if (!alreadyReported)
                owner.Report($"{DisplayName} · {routeIssue}");
        }

        private bool RouteStalled(Vector3 destination)
        {
            float distance = Vector3.Distance(transform.position, destination);
            if (remainingDistance - distance > 0.35f)
            {
                if (float.IsFinite(remainingDistance) && routeIssue == BlockedDelivery)
                    routeIssue = null;
                remainingDistance = distance;
                stalledAt = Now;
            }
            // A detour can spend a few seconds moving away from the destination. Bound both
            // a complete stop and a detour that never improves on the best distance reached.
            double stalledFor = Now - stalledAt;
            return stalledFor > 2d * RouteStallSeconds ||
                stalledFor > RouteStallSeconds && Now - lastSwimAt > 2d;
        }

        private bool NeedsCruise(Vector3 destination)
        {
            float descentRange = Mathf.Max(5f, 1.5f * stats.size);
            return Vector3.ProjectOnPlane(destination - transform.position, Vector3.up).sqrMagnitude >
                descentRange * descentRange;
        }

        private Vector3 CruiseToward(Vector3 destination, float dt)
        {
            cruising = true;
            Vector3 goal = new(destination.x, CruiseHeight, destination.z);
            if (owner.Boundary != null)
                goal = owner.Boundary.ClampInside(goal, BodyMargin);
            float climb = goal.y - transform.position.y;
            if (climb > 0.85f)
                Swim(Vector3.up * Mathf.Min(stats.swimSpeed, climb * 3f), dt);
            else
                SwimTo(goal, dt);
            return goal;
        }

        private void FinishCruiseLeg()
        {
            if (!cruising)
                return;
            cruising = false;
            remainingDistance = float.PositiveInfinity;
            stalledAt = Now;
        }

        private bool SwimTo(Vector3 destination, float dt)
        {
            Vector3 goal = owner.Boundary != null ? owner.Boundary.ClampInside(destination, BodyMargin) : destination;
            goal.y = Mathf.Min(goal.y, SurfaceLimit);
            Vector3 offset = goal - transform.position;
            bool arrived = offset.sqrMagnitude <= Arrival * Arrival;
            if (!arrived && Mathf.Abs(offset.y) > Arrival && offset.x * offset.x + offset.z * offset.z <= Arrival * Arrival &&
                TryClampDepth(goal, out Vector3 reachable))
            {
                // A shallow bank can keep the whale above the player's preferred follow depth.
                offset.y = reachable.y - transform.position.y;
                arrived = offset.sqrMagnitude <= Arrival * Arrival;
            }
            if (arrived)
                detourDirection = Vector3.zero;
            Swim(arrived ? Vector3.zero : offset.normalized * Mathf.Min(stats.swimSpeed, offset.magnitude * 3f), dt);
            return arrived;
        }

        private void Swim(Vector3 desired, float dt, float? serviceHeading = null)
        {
            if (dt <= 0f)
                return;
            // A ridden whale also has one camera sphere sweep in LateUpdate.
            int sweepsLeft = Ridden ? 1 : 2;
            if (detourDirection.sqrMagnitude > 0f)
            {
                SwimDetour(dt, ref sweepsLeft);
                return;
            }

            Vector3 flat = Vector3.ProjectOnPlane(desired, Vector3.up);
            float previousYaw = yaw;
            float heading = serviceHeading ?? (flat.sqrMagnitude > 0.01f
                ? Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg : yaw);
            float angularVelocity = turnVelocity;
            float nextYaw = Mathf.SmoothDampAngle(yaw, heading, ref angularVelocity, 0.22f, TurnSpeed, dt);
            if (serviceHeading == null && flat.sqrMagnitude > 0.01f)
            {
                float headingError = Mathf.Abs(Mathf.DeltaAngle(nextYaw, heading));
                float alignment = Mathf.Max(0f, Mathf.Cos(headingError * Mathf.Deg2Rad));
                desired = Quaternion.Euler(0f, nextYaw, 0f) * Vector3.forward * (flat.magnitude * alignment) +
                    Vector3.up * desired.y;
                // Leave room for the tail to swing before committing to a descent on a new course.
                if (!Ridden && headingError > 65f)
                    desired = Vector3.zero;
            }
            velocity = Vector3.MoveTowards(velocity, desired, dt * stats.swimSpeed * 4f);
            if (TrySwimStep(velocity * dt, nextYaw, ref sweepsLeft))
                turnVelocity = angularVelocity;
            else
            {
                velocity = Vector3.zero;
                turnVelocity = 0f;
                float smallTurn = Mathf.LerpAngle(yaw, nextYaw, 0.5f);
                if (Mathf.DeltaAngle(yaw, smallTurn) != 0f &&
                    TrySwimStep(Vector3.zero, smallTurn, ref sweepsLeft))
                    turnVelocity = Mathf.DeltaAngle(previousYaw, yaw) / dt;
                else if (!Ridden && (flat.sqrMagnitude > 0.01f || Mathf.Abs(desired.y) > 0.1f))
                {
#if UNITY_EDITOR
                    var metrics = RouteMetrics;
                    metrics.Detours++;
                    RouteMetrics = metrics;
#endif
                    // Try one direction per frame. Keep the hull aligned as it backs or moves sideways
                    // out of the obstruction, then resume turning toward the original destination.
                    Vector2 detour = Detours[nextDetour];
                    nextDetour = (nextDetour + 1) % Detours.Length;
                    detourDirection = detour.y == 0f ?
                        Quaternion.Euler(0f, heading + detour.x, 0f) * Vector3.forward : Vector3.up * detour.y;
                    detourOrigin = transform.position;
                    SwimDetour(dt, ref sweepsLeft);
                }
            }
            turnRate = Mathf.DeltaAngle(previousYaw, yaw) / dt;
        }

        private void SwimDetour(float dt, ref int sweepsLeft)
        {
            Vector3 step = detourDirection * (stats.swimSpeed * 0.55f * dt);
            float distance = Mathf.Abs(detourDirection.y) > 0.5f ?
                Mathf.Max(1.2f, stats.size * 0.12f) : Mathf.Max(2f, stats.size * 0.42f);
            if (!TrySwimStep(step, yaw, ref sweepsLeft) ||
                Vector3.Dot(transform.position - detourOrigin, detourDirection) >= distance)
                detourDirection = Vector3.zero;
        }

        private bool TrySwimStep(Vector3 step, float heading, ref int sweepsLeft)
        {
            Vector3 start = transform.position;
            Vector3 end = start;
            if (step.sqrMagnitude > 0f && !TryClampDepth(start + step, out end))
                return false;
            // Keep accelerating through a rounded-off step, including the first frame of a turn.
            if ((end - start).sqrMagnitude < 0.00000001f && Mathf.DeltaAngle(yaw, heading) == 0f)
                return step.sqrMagnitude < 0.00000001f;
            if (!ClearHullMove(start, end, heading, ref sweepsLeft))
                return false;
            lastSwimAt = Now;
            yaw = heading;
            transform.SetPositionAndRotation(end, Quaternion.Euler(0f, yaw, 0f));
            return true;
        }

        private void PlaceInWater(Vector3 preferred)
        {
            placementValid = TryPlaceNear(preferred) ||
                owner.TrySelectDeliveryTarget(preferred, out _, out Vector3 shell) && TryPlaceNear(shell);
            if (model != null)
                model.SetActive(placementValid);
            interaction.enabled = placementValid;
            if (!placementValid)
            {
                retryAt = Now + 1d;
                routeIssue = "Balina için yeterli su derinliği yok";
            }

            bool TryPlaceNear(Vector3 centre)
            {
                float spacing = Mathf.Max(2f, stats.size * 0.45f);
                if (TryPlace(centre))
                    return true;
                for (int ring = 1; ring <= 4; ring++)
                    foreach (Vector2 direction in PlacementDirections)
                        if (TryPlace(centre + ring * spacing * new Vector3(direction.x, 0f, direction.y)))
                            return true;
                return false;
            }

            bool TryPlace(Vector3 point)
            {
                if (!TryClampDepth(point, out Vector3 adjusted))
                    return false;
                for (int step = 0; step < 5; step++, adjusted.y += Mathf.Max(0.65f, stats.size * 0.055f))
                {
                    if (adjusted.y > SurfaceLimit)
                        break;
                    if (!HullFits(adjusted, yaw))
                        continue;
                    transform.position = adjusted;
                    velocity = Vector3.zero;
                    turnVelocity = 0f;
                    return true;
                }
                return false;
            }
        }

        private bool IsSolid(Collider collider) => collider.gameObject.scene == gameObject.scene &&
            !collider.transform.IsChildOf(owner.transform);

        private bool HasSolidHit(int count)
        {
            for (int i = 0; i < count; i++)
                if (IsSolid(solidHits[i].collider))
                    return true;
            return count == solidHits.Length;
        }

        private bool HullFits(Vector3 root, float heading, float turnPadding = 0f)
        {
            if (root.y > SurfaceLimit || owner.Boundary != null && !owner.Boundary.Contains(root, BodyMargin))
                return false;
            var rotation = Quaternion.Euler(0f, heading, 0f);
            foreach (Bounds section in HullSections)
                if (!SectionFits(section, root, rotation, turnPadding))
                    return false;
            return true;
        }

        private bool SectionFits(Bounds section, Vector3 root, Quaternion rotation, float turnPadding = 0f)
        {
            Vector3 center = root + rotation * (section.center * stats.size);
            Vector3 half = section.extents * stats.size + new Vector3(turnPadding, 0f, turnPadding);
            return !OverlapsSolidBox(center, half, rotation);
        }

        private bool OverlapsSolidBox(Vector3 center, Vector3 half, Quaternion rotation)
        {
            int count = Physics.OverlapBoxNonAlloc(center, half, overlaps, rotation, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (IsSolid(overlaps[i]))
                    return true;
            return count == overlaps.Length;
        }

        private float BodyMargin => stats.size * 0.66f;

        private bool ClearHullMove(Vector3 start, Vector3 end, float heading, ref int sweepsLeft)
        {
            if (end.y > SurfaceLimit || owner.Boundary != null && !owner.Boundary.Contains(end, BodyMargin))
                return false;

            float halfAngle = Mathf.Abs(Mathf.DeltaAngle(yaw, heading)) * Mathf.Deg2Rad * 0.5f;
            float sin = Mathf.Sin(halfAngle);
            float arc = 1f - Mathf.Cos(halfAngle);
            var rotation = Quaternion.Euler(0f, Mathf.LerpAngle(yaw, heading, 0.5f), 0f);
            Vector3 delta = end - start;
            float distance = delta.magnitude;
            Vector3 localTravel = Quaternion.Inverse(rotation) * delta;
            Vector3 travelExtent = new(Mathf.Abs(localTravel.x) * 0.5f, Mathf.Abs(localTravel.y) * 0.5f,
                Mathf.Abs(localTravel.z) * 0.5f);

            foreach (Bounds section in HullSections)
            {
                Vector3 localCenter = section.center * stats.size;
                Vector3 center = start + rotation * localCenter;
                Vector3 half = section.extents * stats.size;
                // Enclose each section's entire angular sweep around the middle heading.
                // The bow and stern need more padding than the box around the pivot.
                half += new Vector3(sin * (Mathf.Abs(localCenter.z) + half.z) + arc * Mathf.Abs(localCenter.x), 0f,
                    sin * (Mathf.Abs(localCenter.x) + half.x) + arc * Mathf.Abs(localCenter.z));
                if (!OverlapsSolidBox(center + delta * 0.5f, half + travelExtent, rotation))
                    continue;
                // The box above includes diagonal corners the whale may never occupy.
                // Refine only those candidates and share the cast budget across both movement attempts.
                if (distance < 0.0001f || sweepsLeft == 0 || OverlapsSolidBox(center, half, rotation) ||
                    OverlapsSolidBox(center + delta, half, rotation))
                    return false;
                sweepsLeft--;
                if (HasSolidHit(Physics.BoxCastNonAlloc(center, half, delta / distance, solidHits, rotation,
                    distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)))
                    return false;
            }
            return true;
        }

        private bool TryClampDepth(Vector3 point, out Vector3 adjusted)
        {
            if (owner.Boundary != null)
                point = owner.Boundary.ClampInside(point, BodyMargin);
            adjusted = point;
            float surface = owner.WaterSurfaceY;
            Vector3 origin = new(point.x, surface + 0.1f, point.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, 180f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            float floor = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = groundHits[i];
                if (owner.IsGround(hit.collider))
                    floor = Mathf.Max(floor, hit.point.y);
            }
            float minY = floor + FloorClearance;
            if (minY > SurfaceLimit)
                return false;
            adjusted.y = Mathf.Clamp(point.y, minY, SurfaceLimit);
            return true;
        }



        public FleetCreatureSaveData Capture()
        {
            Vector3 point = transform.position;
            string diggerId = TargetDiggerId;
            bool pickup = Phase is WhalePhase.GoingToDigger or WhalePhase.Collecting;
            WhalePhase savedPhase = Ridden || Phase == WhalePhase.Ridden || pickup && diggerId == null
                ? WhalePhase.Waiting : Phase;
            return new FleetCreatureSaveData
            {
                id = CreatureId, speciesId = Growth.id, number = Number, level = Level,
                position = new SavePosition { x = point.x, y = point.y, z = point.z },
                yaw = yaw, whalePhase = savedPhase, targetDiggerId = savedPhase == WhalePhase.Waiting ? null : diggerId,
                autoHaul = AutoHaul, autoHaulRound = autoRound
            };
        }

        internal void Restore(FleetCreatureSaveData saved)
        {
            ResetRoute();
            transform.rotation = Quaternion.Euler(0f, yaw = saved.yaw, 0f);
            if (saved.position is SavePosition point)
                PlaceInWater(new Vector3(point.x, point.y, point.z));
            AutoHaul = saved.autoHaul && CanAutoHaul;
            autoRound = saved.autoHaulRound && AutoHaul;
            switch (saved.whalePhase)
            {
                case WhalePhase.Following:
                case WhalePhase.Recalling:
                    SetPhase(saved.whalePhase);
                    break;
                case WhalePhase.GoingToDigger:
                case WhalePhase.Collecting:
                    if (!BeginPickup(owner.Get(saved.targetDiggerId)))
                    {
                        if (Stock.Grams > 0 && (autoRound || stats.multiPickup))
                            BeginDelivery();
                        break;
                    }
                    if (saved.whalePhase == WhalePhase.Collecting && CanService(target.transform.position, false))
                        StartCollecting();
                    break;
                case WhalePhase.GoingToShip:
                case WhalePhase.Delivering:
                    BeginDelivery();
                    break;
            }
        }

        public string GetPrompt(PlayerInventory actor)
        {
            if (Ridden)
            {
                if (TryNearbyShell(out _, out _))
                    return "Teslim et · Balina";
                return NearbyDigger() != null ? "Kum topla · Balina" : "İn · Balina";
            }
            return stats?.rideable == true ? $"Bin · {DisplayName}" : $"{DisplayName} · {FillText}";
        }

        public void Interact(PlayerInventory actor)
        {
            if (actor == null || actor.gameObject != owner.gameObject)
                return;
            if (!Ridden)
            {
                TryMount();
                return;
            }
            if (Phase != WhalePhase.Ridden)
                return;
            if (TryNearbyShell(out var processor, out var point))
            {
                if (CanServiceFromSeat(point, true))
                {
                    boat = processor;
                    SetPhase(WhalePhase.Delivering);
                }
                return;
            }
            var digger = NearbyDigger(requireClearance: true);
            if (digger != null)
            {
                if (BeginPickup(digger))
                    StartCollecting();
                return;
            }
            if (NearbyDigger() != null)
                owner.Report("Kum aktarımının önü kapalı");
            else
                TryDismount();
        }

        private bool CanServiceFromSeat(Vector3 point, bool shell)
        {
            if (CanService(point, shell))
                return true;
            owner.Report("Kum aktarımının önü kapalı");
            return false;
        }

        private CreatureCompanion NearbyDigger(bool requireClearance = false)
        {
            if (Stock.Free == 0)
                return null;
            return owner.FindHaulTarget(this, null, byFill: false, minimumFill: 0f, inServiceRange: true,
                requireClearance: requireClearance);
        }

        internal bool CanServiceDigger(Vector3 point) => CanService(point, shell: false);

        private bool TryNearbyShell(out BoatSedimentProcessor processor, out Vector3 point)
        {
            processor = null;
            point = default;
            return Stock.Grams > 0 && owner.TrySelectDeliveryTarget(MouthPosition, out processor, out point) &&
                InServiceRange(point, shell: true);
        }

        public bool TryMount()
        {
            if (stats?.rideable != true || seat == null || !placementValid || !isActiveAndEnabled || owner.IsMounted)
                return false;
            var player = owner.gameObject;
            var interactor = player.GetComponent<PlayerInteractor>();
            var input = player.GetComponent<PlayerInputReader>();
            var vitals = player.GetComponent<PlayerVitals>();
            var capsule = player.GetComponent<CharacterController>();
            var look = player.GetComponent<FirstPersonLook>();
            var camera = player.GetComponentInChildren<Camera>();
            Physics.SyncTransforms();
            if (interactor == null || interactor.Override != null || !interactor.IsInRange(interaction) ||
                input == null || input.HasMenu || vitals?.Vitals?.IsDead != false ||
                capsule == null || !capsule.enabled || look == null || camera == null)
                return false;

            ResetRoute();
            AutoHaul = false;
            riderCapsule = capsule;
            riderVitals = vitals;
            riderInteractor = interactor;
            riderInput = input;
            riderLook = look;
            riderCamera = camera;
            entryPosition = player.transform.position;
            entryPitch = look.Pitch;
            cameraPosition = camera.transform.localPosition;
            cameraRotation = camera.transform.localRotation;
            cameraMask = camera.cullingMask;
            camera.cullingMask |= LayerMask.GetMask(FirstPersonLook.CharacterHeadLayer);
            seatedEyeHeight = player.GetComponent<IRiderVisual>()?.SeatedEyeHeight ?? 0.45f;
            owner.MountedWhale = this;
            vitals.Died += ForceDismount;
            vitals.Respawned += ReleaseRider;
            vitals.ReturnedToCheckpoint += ReleaseRider;
            interactor.Override = this;
            input.SetRideControls(true);
            capsule.enabled = false;
            look.SetMountedView(true, 15f);
            look.SetView(yaw, 15f);
            owner.Tool.ResetAfterMountChange();
            SetPhase(WhalePhase.Ridden);
            SyncRider();
            return true;
        }

        private void Drive(float dt)
        {
            if (!riderInput.isActiveAndEnabled || riderInput.HasMenu)
                return;
            Vector2 move = riderInput.MoveInput;
            Vector3 vertical = Vector3.up * riderInput.VerticalInput;
            if (move.y < -Mathf.Abs(move.x))
            {
                turnVelocity = 0f;
                Vector3 reverse = transform.forward * (move.y * RiderReverseSpeedFraction);
                Swim(Vector3.ClampMagnitude(reverse + vertical, 1f) * stats.swimSpeed, dt, serviceHeading: yaw);
                return;
            }
            Vector3 steer = riderLook.transform.forward * move.y + riderLook.transform.right * move.x;
            Swim(Vector3.ClampMagnitude(steer + vertical, 1f) * stats.swimSpeed, dt);
        }

        private void LateUpdate()
        {
            if (Ridden)
                SyncRider();
            PresentLabels();
        }

        private void SyncRider()
        {
            if (riderLook == null || riderCamera == null || seat == null)
                return;
            riderLook.transform.position = seat.position;
            var camera = riderCamera.transform;
            Vector3 focus = seat.position + Vector3.up * seatedEyeHeight;
            Vector3 offset = camera.parent.rotation * new Vector3(0f, stats.size * 0.21f, -stats.size * 0.80f);
            offset.y = Mathf.Min(offset.y, owner.WaterSurfaceY - 0.28f - focus.y);
            int hits = Physics.SphereCastNonAlloc(focus, 0.24f, offset.normalized, solidHits, offset.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float distance = offset.magnitude;
            for (int i = 0; i < hits; i++)
                if (IsSolid(solidHits[i].collider))
                    distance = Mathf.Min(distance, Mathf.Max(0f, solidHits[i].distance - 0.12f));
            offset = offset.normalized * distance;
            Vector3 eye = focus + offset;
            if (offset.sqrMagnitude > 0.01f)
                camera.SetPositionAndRotation(eye, Quaternion.LookRotation(focus - eye, Vector3.up));
            else
                camera.SetPositionAndRotation(eye, camera.parent.rotation);
        }

        public bool TryDismount(bool force = false)
        {
            if (!Ridden)
                return false;
            float reach = stats.size * 0.24f + riderCapsule.radius;
            Vector3 side = transform.right * reach;
            Physics.SyncTransforms();
            if (!TryExit(seat.position + Vector3.up * 1.2f, checkPath: true) &&
                !TryExit(seat.position + side, checkPath: true) && !TryExit(seat.position - side, checkPath: true))
            {
                if (!force)
                {
                    owner.Report("Burada inilemez");
                    return false;
                }
                if (!TryExit(entryPosition))
                    riderCapsule.transform.position = riderVitals.CheckpointPosition;
            }
            ReleaseRider();
            return true;
        }

        private bool TryExit(Vector3 position, bool checkPath = false)
        {
            float radius = riderCapsule.radius;
            Vector3 center = position + riderCapsule.center;
            Vector3 axis = Vector3.up * Mathf.Max(0f, riderCapsule.height * 0.5f - radius);
            if (owner.Boundary != null && !owner.Boundary.Contains(position, radius) ||
                Physics.CheckCapsule(center - axis, center + axis, radius, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore))
                return false;
            if (checkPath)
            {
                Vector3 start = seat.position + riderCapsule.center;
                Vector3 delta = center - start;
                if (Physics.CapsuleCast(start - axis, start + axis, radius, delta.normalized, delta.magnitude,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    return false;
            }
            riderCapsule.transform.position = position;
            return true;
        }

        private void ForceDismount() => TryDismount(force: true);

#if UNITY_EDITOR || ATLANTIS_DEV
        internal void DeveloperPlace(Vector3 position, float heading)
        {
            transform.rotation = Quaternion.Euler(0f, yaw = heading, 0f);
            PlaceInWater(position);
        }
#endif

        private void ReleaseRider()
        {
            if (!Ridden)
                return;
            if (riderVitals != null)
            {
                riderVitals.Died -= ForceDismount;
                riderVitals.Respawned -= ReleaseRider;
                riderVitals.ReturnedToCheckpoint -= ReleaseRider;
            }
            if (riderInteractor != null && ReferenceEquals(riderInteractor.Override, this))
                riderInteractor.Override = null;
            if (riderCamera != null)
            {
                riderCamera.transform.SetLocalPositionAndRotation(cameraPosition, cameraRotation);
                riderCamera.cullingMask = cameraMask;
            }
            if (riderLook != null)
                riderLook.SetMountedView(false, entryPitch);
            riderCapsule.enabled = true;
            riderCapsule = null;
            if (riderInput != null && riderInput.isActiveAndEnabled)
                riderInput.SetRideControls(false);
            owner.MountedWhale = null;
            if (owner.Tool != null)
                owner.Tool.ResetAfterMountChange();
            ResetRoute();
        }

        private void OnDisable()
        {
            if (owner == null)
                return;
            ForceDismount();
            ResetRoute();
        }

        private void OnDestroy()
        {
            if (owner != null && identity != null)
                owner.Unregister(this);
        }
    }
}
