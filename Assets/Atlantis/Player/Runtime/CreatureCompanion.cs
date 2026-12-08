using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public interface ICreatureCompanionVisual
    {
        bool SupportsCompanion { get; }
        bool FinishingCompanionSuction { get; }
        bool PoseCompanionWork(float progress, double started, bool contact, Vector3 target, float deltaTime);
        void PoseCompanionMotion(float distance, bool swimming, float deltaTime);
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

        public CreatureGrowthDefinition Growth { get; private set; }
        public SedimentStock Stock { get; private set; }
        public CompanionState State { get; private set; }
        public string Reason { get; private set; }
        internal ExcavationToolDefinition Tool { get; private set; }
        internal Collider Interaction => interaction;
        internal bool IsHeld => State == CompanionState.Held;
        internal bool HasWorldVisual => stats.prefab != null &&
            stats.prefab.GetComponentInChildren<ICreatureCompanionVisual>() is { SupportsCompanion: true };
        public bool IsShortSwimming => !IsHeld && (hopping || Time.timeAsDouble < swimUntil);
        private string Species => Growth.kind == ExcavationToolKind.Shovel ? "Yengeç" : "Salyangoz";
        public string FillText => $"{Stock.Grams / 1000f:0.#}/{stats.companionCapacityLitres} L";
        public string Status => State switch
        {
            CompanionState.Following => "Takip ediyor",
            CompanionState.MovingToTarget => "Hedefe gidiyor",
            CompanionState.Digging => "Kazıyor",
            CompanionState.Returning => "Geri geliyor",
            CompanionState.Waiting => Reason ?? "Bekliyor",
            // Mid-size creatures are carried, never held in the hands (ATL-D06.2.1).
            _ => "Yanında"
        };
        public string Summary => $"{Species} · {Status} · {FillText}";

        internal void Initialize(CreatureCompanionCommands commands, CreatureGrowthDefinition growth)
        {
            owner = commands;
            Growth = growth;
            stats = growth.At(CreatureGrowthDefinition.CommandLevel);
            Stock = new SedimentStock(stats.CompanionCapacityGrams, allowsOverflow: false);
            Tool = owner.Tool.CompanionTool(growth, stats);
            interaction = gameObject.AddComponent<CapsuleCollider>();
            interaction.isTrigger = true;
            interaction.radius = BodyRadius + 0.12f;
            interaction.height = BodyHeight + 0.20f;
            interaction.center = Vector3.up * (BodyHeight * 0.5f);
            interaction.enabled = false;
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
                Vector3 point = player.position + side * offset.x + forward * offset.y;
                if (!TryGround(point + Vector3.up * 0.4f, 120f, out var ground) ||
                    ground.normal.y < MinWalkableNormalY || Blocked(point + Vector3.up * 0.2f, ground.point))
                    continue;

                if (model == null)
                {
                    if (!HasWorldVisual)
                        return false;
                    // Both L4 rigs are authored with their sole at Y=0.
                    model = Instantiate(stats.prefab, transform);
                    visual = model.GetComponentInChildren<ICreatureCompanionVisual>();
                    modelScale = model.transform.localScale;
                    foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
                        collider.enabled = false;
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
            if ((previous == CompanionState.Held) != IsHeld)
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
            if (hopping)
                AdvanceHop(now);
            else
                UpdateGroundOrder(now);

            if (!IsHeld && !posedWork)
            {
                Vector3 travelled = transform.position - previous;
                float distance = Flat(travelled).sqrMagnitude > 0.000001f ? travelled.magnitude : 0f;
                visual.PoseCompanionMotion(distance, swimming || IsShortSwimming, Time.deltaTime);
            }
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
            if (reach < 0.25f || !TryGround(point + Vector3.up * MaxStep, MaxStep * 2f, out var ground) ||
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
            bool hasSurface = TryGround(next + Vector3.up * MaxStep, MaxStep * 2f, out var surface);
            if (Blocked(transform.position, next) ||
                (hasSurface && surface.point.y > next.y - FootClearance + 0.005f) ||
                (progress >= 1f && !hasSurface))
            {
                hopping = false;
                transform.position = hopStart;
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

        private bool Blocked(Vector3 start, Vector3 end)
        {
            Vector3 movement = end - start;
            float length = movement.magnitude;
            if (length < 0.001f)
                return false;
            int count;
            while ((count = Physics.CapsuleCastNonAlloc(start + Vector3.up * (BodyRadius + 0.08f),
                start + Vector3.up * (BodyHeight - BodyRadius), BodyRadius, movement / length, hits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == hits.Length)
                Array.Resize(ref hits, hits.Length * 2);

            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.collider.transform.IsChildOf(owner.transform))
                    continue;
                if (!owner.IsGround(hit.collider) || hit.normal.y < MinWalkableNormalY)
                    return true;
            }
            Vector3 bottom = end + Vector3.up * (BodyRadius + 0.08f);
            Vector3 top = end + Vector3.up * (BodyHeight - BodyRadius);
            while ((count = Physics.OverlapCapsuleNonAlloc(bottom, top, BodyRadius, overlaps,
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

        public string GetPrompt(PlayerInventory inventory) => IsHeld ? null : $"{Species} tortusunu al · {FillText}";

        public void Interact(PlayerInventory inventory)
        {
            if (IsHeld || inventory == null || !owner.CanTransfer(this, inventory))
                return;
            long grams = Stock.TransferTo(owner.Tool.Stock);
            owner.Report(grams > 0 ? $"{Species} · {grams / 1000f:0.###} L aktarıldı" :
                Stock.Grams == 0 ? $"{Species} boş" : "Tortu çantan dolu");
            if (grams > 0)
                inventory.RequestSave();
        }

        private static Vector3 Flat(Vector3 vector) => new(vector.x, 0f, vector.z);

        private void OnDestroy()
        {
            if (markerMaterial != null)
                Destroy(markerMaterial);
            if (Tool != null)
                Destroy(Tool);
        }
    }
}
