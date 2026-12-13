using System;
using System.Collections.Generic;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public sealed class WhaleCompanion : MonoBehaviour, IInteractable
    {
        private const float CollectSeconds = 1.2f;
        private const float DeliverSeconds = 1.5f;
        private const float TransferInterval = 0.12f;
        private const float ServiceCheckInterval = 3f * TransferInterval;
        private const float ServicePortHeight = 0.35f;
        private const float RouteStallSeconds = 8f;
        private const float RouteRetrySeconds = 24f;
        private const float Arrival = 0.8f;
        private static readonly int IdleClip = Animator.StringToHash("Base Layer.Idle");
        private static readonly int SwimClip = Animator.StringToHash("Base Layer.Swim");
        private static readonly int TurnClip = Animator.StringToHash("Base Layer.Turn");
        private static readonly int CollectClip = Animator.StringToHash("Base Layer.Collect");
        private static readonly int DeliverClip = Animator.StringToHash("Base Layer.Deliver");
        private readonly HashSet<CreatureCompanion> visited = new();
        private readonly RaycastHit[] groundHits = new RaycastHit[12];
        private readonly RaycastHit[] solidHits = new RaycastHit[12];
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
        private double phaseAt, retryAt, nextTransfer, nextServiceCheck, stalledAt;
        private string routeIssue;
        private float remainingDistance;
        private long pickupBudget, movedInPickup;
        private bool autoRound;
        private GameObject model;
        private Animator animator;
        private SkinnedMeshRenderer skin;
        private int bellyIndex, animationState;
        private ParticleSystem sand;
        private Transform seat;
        private BoxCollider interaction;
        private Vector3 velocity;
        private float yaw, bank, turnRate, pitch;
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
        public bool CanAutoHaul => stats.autoHaul;
        public string TargetDiggerId => target != null ? target.CreatureId : null;
        public string TargetName => target != null ? target.DisplayName :
            Phase is WhalePhase.GoingToShip or WhalePhase.Delivering ? "Gemi" : null;
        public string FillText => $"{Stock.Grams / 1000f:0.#}/{Stock.CapacityGrams / 1000f:0.#} L";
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

        private bool Ridden => riderCapsule != null;
        private float PickupRange => Mathf.Max(2.5f, stats.size * 0.65f);
        private float SurfaceLimit => owner.WaterSurfaceY - Mathf.Max(0.75f, stats.size * 0.6f);
        private float CollisionRadius => Mathf.Clamp(stats.size * 0.14f, 0.18f, 0.9f);
        private float FloorClearance => 0.65f + stats.size * 0.12f;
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
            PlaceInWater(transform.position);
            if (model != null)
            {
                model.SetActive(false);
                Destroy(model);
            }
            animator = null;
            skin = null;
            sand = null;
            seat = null;
            animationState = 0;
            interaction.size = new Vector3(level.size * 0.75f, level.size * 0.48f, level.size);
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
            sand = model.GetComponentInChildren<ParticleSystem>();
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
            nextServiceCheck = 0d;
            movedInPickup = 0L;
            SetPhase(WhalePhase.GoingToDigger);
            return true;
        }

        private void StartCollecting(bool restartAnimation = false)
        {
            SetPhase(WhalePhase.Collecting);
            nextTransfer = Now + TransferInterval;
            nextServiceCheck = Now + ServiceCheckInterval;
            pickupBudget = Math.Min(target.Stock.Grams, Stock.Free);
            movedInPickup = 0;
            if (restartAnimation)
                animationState = 0;
        }

        private void BeginDelivery()
        {
            boat = null;
            retryAt = nextServiceCheck = 0d;
            SetPhase(WhalePhase.GoingToShip);
        }

        private void SetPhase(WhalePhase phase)
        {
            Phase = phase;
            routeIssue = null;
            if (phase is WhalePhase.Collecting or WhalePhase.Delivering or WhalePhase.Ridden or WhalePhase.Waiting)
                velocity = Vector3.zero;
            phaseAt = stalledAt = Now;
            remainingDistance = float.PositiveInfinity;
        }

        private void ReleaseTarget()
        {
            owner.ReleaseDigger(target, this);
            target = null;
        }

        private void ResetRoute()
        {
            ReleaseTarget();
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
                ReleaseTarget();
                if (FindPickup(first: true))
                    return;
            }
            FinishPickup();
        }

        private void FinishPickup()
        {
            if (target != null)
                visited.Add(target);
            ReleaseTarget();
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
            float dt = Time.deltaTime;
            turnRate = 0f;
            Vector3 start = transform.position;
            if (Ridden && Phase == WhalePhase.Ridden)
                Drive(dt);
            else
                TickRoute(dt);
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
                    SwimTo(FollowPoint, dt);
                    break;
                case WhalePhase.Recalling:
                    Vector3 destination = FollowPoint;
                    if (SwimTo(destination, dt))
                        ResetRoute();
                    else if (RouteStalled(destination))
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

        private Vector3 ServicePoint(Vector3 point) => point + Vector3.up * (FloorClearance + 0.35f);

        internal bool InServiceRange(Vector3 point)
        {
            if (point.y > owner.WaterSurfaceY)
                return false;
            Vector3 approach = ServicePoint(point);
            approach.y = Mathf.Min(approach.y, SurfaceLimit);
            Vector3 offset = approach - transform.position;
            return Mathf.Abs(offset.y) <= 2f && offset.sqrMagnitude <= PickupRange * PickupRange;
        }

        private bool CanStartService(Vector3 point)
        {
            if (Now < nextServiceCheck || !InServiceRange(point))
                return false;
            nextServiceCheck = Now + ServiceCheckInterval;
            return ClearServicePath(point);
        }

        private bool ClearServicePath(Vector3 point)
        {
            // Diggers and shells are anchored at the seabed. Check between their service heights.
            Vector3 origin = transform.position + Vector3.up * ServicePortHeight;
            Vector3 path = point + Vector3.up * ServicePortHeight - origin;
            float distance = path.magnitude;
            if (distance < 0.001f)
                return true;
            int count = Physics.RaycastNonAlloc(origin, path / distance, solidHits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!solidHits[i].transform.IsChildOf(owner.transform))
                    return false;
            return true;
        }

        private void UpdatePickup(float dt)
        {
            if (!CreatureCompanionCommands.CanHaulFrom(target))
            {
                SkipTarget();
                return;
            }
            if (target.Stock.Grams == 0 || Stock.Free == 0)
            {
                FinishPickup();
                return;
            }

            Vector3 point = target.transform.position;
            if (Phase == WhalePhase.GoingToDigger)
            {
                if (CanStartService(point))
                    StartCollecting();
                else
                {
                    SwimTo(ServicePoint(point), dt);
                    if (RouteStalled(ServicePoint(point)))
                        SkipTarget();
                }
                return;
            }

            double elapsed = Now - phaseAt;
            bool transferDue = Now >= nextTransfer || elapsed >= CollectSeconds;
            bool clear = InServiceRange(point);
            if (clear && transferDue && Now >= nextServiceCheck)
            {
                clear = ClearServicePath(point);
                nextServiceCheck = Now + ServiceCheckInterval;
            }
            if (!clear)
            {
                if (Ridden)
                    FinishPickup();
                else
                    SetPhase(WhalePhase.GoingToDigger);
                return;
            }

            if (transferDue)
            {
                long intended = (long)(pickupBudget * Math.Min(1d, elapsed / CollectSeconds));
                movedInPickup += target.Stock.TransferTo(Stock, intended - movedInPickup);
                nextTransfer = Now + TransferInterval;
            }
            if (elapsed >= CollectSeconds || Stock.Free == 0 || movedInPickup >= pickupBudget)
                FinishPickup();
        }

        private void UpdateDelivery(float dt)
        {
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
                    routeIssue = shellCooldowns.Count > 0 ? "Teslim rotası kapalı" : "Teslim kabuğu bekleniyor";
                    retryAt = Now + 1d;
                    return;
                }
                nextServiceCheck = 0d;
                SetPhase(WhalePhase.GoingToShip);
            }
            if (Phase == WhalePhase.GoingToShip)
            {
                if (CanStartService(point))
                    SetPhase(WhalePhase.Delivering);
                else
                {
                    SwimTo(ServicePoint(point), dt);
                    if (RouteStalled(ServicePoint(point)))
                    {
                        SkipShell();
                    }
                }
                return;
            }
            if (!InServiceRange(point))
            {
                SetPhase(Ridden ? WhalePhase.Ridden : WhalePhase.GoingToShip);
                return;
            }
            if (Now - phaseAt < DeliverSeconds * 0.5f)
                return;
            // The animation can outlast an open route. Check again before paying out.
            if (!ClearServicePath(point))
            {
                nextServiceCheck = Now + ServiceCheckInterval;
                SetPhase(Ridden ? WhalePhase.Ridden : WhalePhase.GoingToShip);
                return;
            }
            long moved = boat.DeliverCompanion(Stock);
            if (Stock.Grams == 0)
            {
                // Keep the delivery pose visible through the second half of the clip.
                retryAt = phaseAt + DeliverSeconds;
                visited.Clear();
                autoRound = false;
                Phase = Ridden ? WhalePhase.Ridden : WhalePhase.Waiting;
                return;
            }
            if (moved == 0 && !Ridden)
            {
                SkipShell();
                return;
            }
            SetPhase(Ridden ? WhalePhase.Ridden : WhalePhase.GoingToShip);
            retryAt = Now + 1d;
        }

        private void SkipShell()
        {
            shellCooldowns[boat] = Now + RouteRetrySeconds;
            boat = null;
            SetPhase(WhalePhase.GoingToShip);
            velocity = Vector3.zero;
            routeIssue = "Teslim rotası kapalı";
        }

        private bool RouteStalled(Vector3 destination)
        {
            float distance = Vector3.Distance(transform.position, destination);
            if (remainingDistance - distance > 0.35f)
            {
                remainingDistance = distance;
                stalledAt = Now;
            }
            return Now - stalledAt > RouteStallSeconds;
        }

        private bool SwimTo(Vector3 destination, float dt)
        {
            Vector3 goal = owner.Boundary != null ? owner.Boundary.ClampInside(destination, 0.5f) : destination;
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
            Swim(arrived ? Vector3.zero : offset.normalized * Mathf.Min(stats.swimSpeed, offset.magnitude * 3f), dt);
            return arrived;
        }

        private void Swim(Vector3 desired, float dt)
        {
            Vector3 start = transform.position;
            Vector3 flat = new(desired.x, 0f, desired.z);
            float previousYaw = yaw;
            if (flat.sqrMagnitude > 0.01f)
            {
                float heading = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                yaw = Mathf.MoveTowardsAngle(yaw, heading, 115f * dt);
                float alignment = Mathf.Max(0f, Mathf.Cos(Mathf.DeltaAngle(yaw, heading) * Mathf.Deg2Rad));
                Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                desired = forward * (flat.magnitude * alignment) + Vector3.up * desired.y;
            }
            turnRate = dt > 0f ? Mathf.DeltaAngle(previousYaw, yaw) / dt : 0f;
            velocity = Vector3.MoveTowards(velocity, desired, dt * stats.swimSpeed * 4f);
            Vector3 desiredPoint = start + velocity * dt;
            if (!TryClampDepth(desiredPoint, out Vector3 next) || !ClearSwimPath(start, next))
            {
                next = start;
                // Only consider a climb for autonomous horizontal travel, and sweep that step as well.
                if (!Ridden && flat.sqrMagnitude > 0.01f &&
                    TryClampDepth(start + Vector3.up * (stats.swimSpeed * dt * 0.85f), out Vector3 rise) &&
                    rise.y > start.y && ClearSwimPath(start, rise))
                    next = rise;
                velocity = Vector3.zero;
            }
            transform.SetPositionAndRotation(next, Quaternion.Euler(0f, yaw, 0f));
        }

        private bool ClearSwimPath(Vector3 start, Vector3 end)
        {
            Vector3 travel = end - start;
            float distance = travel.magnitude;
            if (distance < 0.001f)
                return true;
            SwimCapsule(start, out Vector3 lower, out Vector3 upper, out float radius);
            int count = Physics.CapsuleCastNonAlloc(lower, upper, radius, travel / distance, solidHits,
                distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (!solidHits[i].transform.IsChildOf(owner.transform))
                    return false;
            return true;
        }

        private void SwimCapsule(Vector3 root, out Vector3 lower, out Vector3 upper, out float radius)
        {
            radius = CollisionRadius;
            float bottom = radius + 0.1f;
            lower = root + Vector3.up * bottom;
            upper = root + Vector3.up * Mathf.Max(bottom, stats.size * 0.48f - radius);
        }

        private void PlaceInWater(Vector3 preferred)
        {
            if (!TryPlaceNear(preferred) && owner.TrySelectDeliveryTarget(preferred, out _, out Vector3 shell))
                TryPlaceNear(ServicePoint(shell));

            bool TryPlaceNear(Vector3 centre)
            {
                if (TryPlace(centre))
                    return true;
                float spacing = Mathf.Max(2f, stats.size * 0.75f);
                for (int ring = 1; ring <= 4; ring++)
                    foreach (Vector2 direction in PlacementDirections)
                        if (TryPlace(centre + ring * spacing * new Vector3(direction.x, 0f, direction.y)))
                            return true;
                return false;
            }

            bool TryPlace(Vector3 point)
            {
                if (!TryClampDepth(point, out var adjusted))
                    return false;
                SwimCapsule(adjusted, out Vector3 lower, out Vector3 upper, out float radius);
                if (Physics.CheckCapsule(lower, upper, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    return false;
                transform.position = adjusted;
                velocity = Vector3.zero;
                return true;
            }
        }

        private bool TryClampDepth(Vector3 point, out Vector3 adjusted)
        {
            if (owner.Boundary != null)
                point = owner.Boundary.ClampInside(point, 0.5f);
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

        private void Present(float dt, Vector3 travel)
        {
            if (model == null)
                return;
            float speed = dt > 0f ? travel.magnitude / dt : 0f;
            bool delivering = Phase == WhalePhase.Delivering ||
                Stock.Grams == 0 && Now < retryAt && animationState == DeliverClip;
            int state = Phase == WhalePhase.Collecting ? CollectClip : delivering ? DeliverClip :
                Mathf.Abs(turnRate) > 70f ? TurnClip : speed > 0.25f ? SwimClip : IdleClip;
            if (animator != null && state != animationState)
            {
                animator.CrossFadeInFixedTime(state, 0.12f, 0);
                animationState = state;
            }
            if (bellyIndex >= 0)
                skin.SetBlendShapeWeight(bellyIndex, 100f * (float)Stock.Grams / Math.Max(1L, Stock.CapacityGrams));
            bank = Mathf.MoveTowards(bank, Mathf.Clamp(-turnRate * 0.16f, -20f, 20f), 75f * dt);
            float angle = speed > 0.25f ? -Mathf.Asin(Mathf.Clamp(travel.y / travel.magnitude, -1f, 1f)) * Mathf.Rad2Deg : 0f;
            pitch = Mathf.MoveTowards(pitch, Mathf.Clamp(angle, -22f, 22f), 75f * dt);
            model.transform.localRotation = Quaternion.Euler(pitch, 0f, bank);

            if (sand != null)
            {
                bool collecting = Phase == WhalePhase.Collecting;
                bool streaming = (collecting && Now - phaseAt >= 0.25d) ||
                    (delivering && Now - phaseAt >= DeliverSeconds * 0.45f);
                sand.transform.localPosition = Vector3.forward * (collecting ? 1.4f : 0f);
                var velocityModule = sand.velocityOverLifetime;
                velocityModule.z = collecting ? -3f : 3f;
                if (streaming && !sand.isPlaying)
                    sand.Play();
                else if (!streaming && sand.isPlaying)
                    sand.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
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
            if (saved.position is SavePosition point)
                PlaceInWater(new Vector3(point.x, point.y, point.z));
            transform.rotation = Quaternion.Euler(0f, yaw = saved.yaw, 0f);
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
                    if (saved.whalePhase == WhalePhase.Collecting && CanStartService(target.transform.position))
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
                if (CanServiceFromSeat(point))
                {
                    boat = processor;
                    SetPhase(WhalePhase.Delivering);
                }
                return;
            }
            var digger = NearbyDigger();
            if (digger == null)
                TryDismount();
            else if (CanServiceFromSeat(digger.transform.position) && BeginPickup(digger))
                StartCollecting(restartAnimation: true);
        }

        private bool CanServiceFromSeat(Vector3 point)
        {
            if (ClearServicePath(point))
                return true;
            owner.Report("Kum aktarımının önü kapalı");
            return false;
        }

        private CreatureCompanion NearbyDigger()
        {
            if (Stock.Free == 0)
                return null;
            return owner.FindHaulTarget(this, null, byFill: false, minimumFill: 0f, inServiceRange: true);
        }

        private bool TryNearbyShell(out BoatSedimentProcessor processor, out Vector3 point)
        {
            processor = null;
            point = default;
            return Stock.Grams > 0 && owner.TrySelectDeliveryTarget(transform.position, out processor, out point) &&
                InServiceRange(point);
        }

        public bool TryMount()
        {
            if (stats?.rideable != true || seat == null || !isActiveAndEnabled || owner.IsMounted)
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
            Vector3 steer = riderLook.transform.forward * move.y + riderLook.transform.right * move.x;
            Swim(Vector3.ClampMagnitude(steer + Vector3.up * riderInput.VerticalInput, 1f) * stats.swimSpeed, dt);
        }

        private void LateUpdate()
        {
            if (Ridden)
                SyncRider();
        }

        private void SyncRider()
        {
            if (riderLook == null || riderCamera == null || seat == null)
                return;
            riderLook.transform.position = seat.position;
            var camera = riderCamera.transform;
            Vector3 focus = seat.position + Vector3.up * seatedEyeHeight;
            Vector3 offset = camera.parent.rotation * new Vector3(0f, 0.8f, -stats.size * 0.75f);
            if (Physics.Raycast(focus, offset.normalized, out var hit, offset.magnitude, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore))
                offset = offset.normalized * Mathf.Max(0f, hit.distance - 0.2f);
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
            float reach = stats.size * 0.4f + riderCapsule.radius;
            Vector3 side = transform.right * reach;
            Physics.SyncTransforms();
            if (!TryExit(seat.position + side, checkPath: true) && !TryExit(seat.position - side, checkPath: true) &&
                !TryExit(seat.position + Vector3.up * 1.2f, checkPath: true))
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
