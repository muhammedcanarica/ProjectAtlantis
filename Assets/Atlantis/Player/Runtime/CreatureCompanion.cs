using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public interface ICreatureCompanionVisual
    {
        void PoseCompanion(CompanionState state, float strikeProgress, float deltaTime);
    }

    public sealed class CreatureCompanion : MonoBehaviour, IInteractable
    {
        private const float BodyRadius = 0.24f;
        private const float BodyHeight = 0.65f;
        private const float FootClearance = 0.025f;
        private const float MaxStep = 0.30f;
        private const float MinWalkableNormalY = 0.67f;
        private const float FollowDistance = 2.5f;
        private const double RouteTimeLimit = 14d;
        private const string Unreachable = "Hedefe ulaşılamıyor";
        private const int WorkPoints = 5;

        private static readonly float[] Detours = { 0f, 35f, -35f, 65f, -65f };
        private readonly RouteProgress route = new(1.25d, 3);
        private RaycastHit[] hits = new RaycastHit[16];

        private CreatureCompanionCommands owner;
        private CapsuleCollider interaction;
        private CreatureGrowthLevel stats;
        private GameObject model;
        private ICreatureCompanionVisual fallbackVisual;
        private Animator worldAnimator;
        private LineRenderer ring;
        private Material markerMaterial;
        private ExcavationSite site;
        private Vector3 orderPoint, workPoint;
        private int sample, workTicks, detourSign;
        private double deadline, nextTick, strikeStart;
        private bool contact, contactThisFrame, pickupOnArrival, moving;
        private double nextMarkerUpdate;
        private Collider[] overlaps = new Collider[8];
        private string playedClip;

        public CreatureGrowthDefinition Growth { get; private set; }
        public SedimentStock Stock { get; private set; }
        public CompanionState State { get; private set; }
        public string Reason { get; private set; }
        internal ExcavationToolDefinition Tool { get; private set; }
        internal Collider Interaction => interaction;
        internal bool IsHeld => State == CompanionState.Held;
        private string Species => Growth.kind == ExcavationToolKind.Shovel ? "Yengeç" : "Salyangoz";
        public string FillText => $"{Stock.Grams / 1000f:0.#}/{stats.companionCapacityLitres} L";
        public string Status => State switch
        {
            CompanionState.Following => "Takip ediyor",
            CompanionState.MovingToTarget => "Hedefe gidiyor",
            CompanionState.Digging => "Kazıyor",
            CompanionState.Returning => "Geri geliyor",
            CompanionState.Waiting => Reason ?? "Bekliyor",
            _ => "Elde"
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
            Vector3 side = Vector3.Cross(Vector3.up, Flat(player.forward)).normalized;
            if (Growth.kind == ExcavationToolKind.Shovel)
                side = -side;
            Vector3 point = player.position + side * 0.9f - Flat(player.forward).normalized * 0.5f;
            if (!TryGround(point + Vector3.up * 0.4f, 120f, out var ground) ||
                ground.normal.y < MinWalkableNormalY || Blocked(point + Vector3.up * 0.2f, ground.point))
                return false;

            if (model == null)
            {
                GameObject prefab = stats.prefab;
                bool fallback = prefab == null;
                if (fallback)
                    prefab = Growth.At(CreatureGrowthDefinition.LastHandLevel)?.prefab;
                if (prefab == null)
                    return false;
                model = Instantiate(prefab, transform);
                if (fallback)
                {
                    model.transform.localScale *= 1.25f; // T1 placeholder; T2/T3 supply the mid-size model.
                    fallbackVisual = model.GetComponentInChildren<ICreatureCompanionVisual>();
                }
                else
                    worldAnimator = model.GetComponentInChildren<Animator>();
                foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
                    collider.enabled = false;
                // Use the rest mesh once at deployment; skinned culling bounds also include raised poses.
                float bottom = float.PositiveInfinity;
                var restMesh = new Mesh();
                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
                {
                    if (renderer is SkinnedMeshRenderer skin)
                    {
                        skin.BakeMesh(restMesh);
                        foreach (Vector3 vertex in restMesh.vertices)
                            bottom = Mathf.Min(bottom, skin.transform.TransformPoint(vertex).y);
                    }
                    else
                        bottom = Mathf.Min(bottom, renderer.bounds.min.y);
                }
                Destroy(restMesh);
                if (float.IsFinite(bottom))
                    model.transform.localPosition += Vector3.up * (transform.position.y - bottom);
            }
            PlaceOn(ground, player.forward);
            return true;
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
                ShowRing();
            }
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

        private void ChangeState(CompanionState next, string reason = null)
        {
            CompanionState previous = State;
            State = next;
            Reason = reason;
            double now = Time.timeAsDouble;
            route.Reset(now);
            deadline = now + RouteTimeLimit;
            detourSign = 1;
            strikeStart = nextTick = now;
            contact = false;
            if (ring != null)
                ring.enabled = next is CompanionState.MovingToTarget or CompanionState.Digging;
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

            // Published excavation colliders can change between any two steps, including while waiting.
            if (TryGround(transform.position + Vector3.up * MaxStep, 120f, out var ground))
                PlaceOn(ground, transform.forward);
            else if (State != CompanionState.Waiting)
                ChangeState(CompanionState.Waiting, Unreachable);
            double now = Time.timeAsDouble;
            contactThisFrame = moving = false;
            switch (State)
            {
                case CompanionState.Following:
                    if (MoveTo(PlayerGroundGoal(FollowDistance), now))
                    {
                        route.Reset(now);
                        deadline = now + RouteTimeLimit;
                    }
                    break;
                case CompanionState.Returning:
                    if (pickupOnArrival && owner.InPickupRange(this))
                        Hold();
                    else if (MoveTo(PlayerGroundGoal(1.1f), now))
                    {
                        if (pickupOnArrival && owner.InPickupRange(this))
                            Hold();
                        else
                            ChangeState(CompanionState.Waiting, pickupOnArrival ? "Eline almak için yaklaş" : null);
                    }
                    break;
                case CompanionState.MovingToTarget:
                    if (MoveTo(workPoint, now))
                        ChangeState(CompanionState.Digging);
                    break;
                case CompanionState.Digging:
                    TickDig(now);
                    break;
                case CompanionState.Waiting:
                    break;
            }
            if (!IsHeld)
                Animate(now);
            if (ring != null && ring.enabled && site != null && now >= nextMarkerUpdate)
            {
                ProjectRing();
                nextMarkerUpdate = now + 0.2d;
            }
        }

        private Vector3 PlayerGroundGoal(float distance)
        {
            Transform player = owner.transform;
            // Player height never pulls the creature off the seabed.
            return player.position - Flat(player.forward).normalized * distance;
        }

        private bool MoveTo(Vector3 target, double now)
        {
            Vector3 motion = Flat(target - transform.position);
            float distance = motion.magnitude;
            if (distance <= 0.24f)
                return true;
            RouteStatus progress = route.Update(distance, now);
            if (progress == RouteStatus.Abort || now >= deadline)
            {
                ChangeState(CompanionState.Waiting, Unreachable);
                return false;
            }
            if (progress == RouteStatus.Reorient)
                detourSign *= -1;

            float step = Mathf.Min(distance, stats.walkSpeed * Mathf.Min(Time.deltaTime, 0.06f));
            foreach (float angle in Detours)
            {
                Vector3 heading = Quaternion.AngleAxis(angle * detourSign, Vector3.up) * (motion / distance);
                Vector3 next = transform.position + heading * step;
                if (!TryGround(next + Vector3.up * MaxStep, MaxStep * 2f, out var ground) ||
                    ground.normal.y < MinWalkableNormalY ||
                    Mathf.Abs(ground.point.y - transform.position.y) > Mathf.Max(0.035f, step * 1.18f) ||
                    Blocked(transform.position, ground.point))
                    continue;
                PlaceOn(ground, heading);
                moving = true;
                break;
            }
            return false;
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
            if (site == null || !site.isActiveAndEnabled || site.IsLocked)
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
            if (crab ? contact || now < strikeStart + stats.digInterval * ShovelStroke.BiteProgress : now < nextTick)
                return;

            if (Physics.Raycast(transform.position + Vector3.up * BodyHeight, Vector3.down, out var hit, BodyHeight + MaxStep,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<ExcavationRock>() != null)
            {
                ChangeState(CompanionState.Waiting, owner.Tool.TargetHint(ExcavationTarget.HardLayer));
                return;
            }

            contact = contactThisFrame = true;
            nextTick = now + stats.digInterval;
            DigOutcome result = site.Dig(workPoint, Tool, transform.forward, Stock);
            if (result.Result == DigResult.Dug)
            {
                if (result.ChangedSamples > 0)
                    workTicks++;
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
                Vector3 point = orderPoint + offset * (stats.width * 0.65f);
                if (!site.Contains(point))
                    continue;
                workPoint = point;
                workTicks = 0;
                ChangeState(CompanionState.MovingToTarget);
                return true;
            }
            return false;
        }

        private void Animate(double now)
        {
            float stroke = (float)Math.Clamp((now - strikeStart) / stats.digInterval, 0d, 1d);
            if (contactThisFrame)
                stroke = ShovelStroke.BiteProgress;
            CompanionState visualState = contactThisFrame && Tool.mode == ExcavationToolMode.Press
                ? CompanionState.Digging : State;
            fallbackVisual?.PoseCompanion(visualState, stroke, Time.deltaTime);
            if (worldAnimator == null || worldAnimator.runtimeAnimatorController == null)
                return;

            string clip = visualState switch
            {
                CompanionState.Digging => Tool.mode == ExcavationToolMode.Press ? "DigStrike" : "SuckLoop",
                CompanionState.Following or CompanionState.MovingToTarget when moving => "Walk",
                CompanionState.Returning when moving => "Return",
                _ => "Idle"
            };
            int hash = Animator.StringToHash("Base Layer." + clip);
            if (clip == "DigStrike" && worldAnimator.HasState(0, hash))
                worldAnimator.Play(hash, 0, stroke);
            else if (playedClip != clip && worldAnimator.HasState(0, hash))
                worldAnimator.CrossFade(hash, 0.12f);
            playedClip = clip;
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
                var marker = new GameObject("Çalışma alanı");
                marker.transform.SetParent(transform, false);
                ring = marker.AddComponent<LineRenderer>();
                ring.sharedMaterial = markerMaterial;
                ring.startColor = ring.endColor = Growth.kind == ExcavationToolKind.Shovel
                    ? new Color(1f, 0.52f, 0.24f) : new Color(0.29f, 1f, 0.79f);
                markerMaterial.color = ring.startColor;
                ring.useWorldSpace = true;
                ring.widthMultiplier = 0.045f;
                ring.positionCount = 37;
            }
            ProjectRing();
        }

        private void ProjectRing()
        {
            for (int i = 0; i <= 32; i++)
            {
                float angle = i * (2f * Mathf.PI / 32f);
                Vector3 point = orderPoint + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * stats.width;
                ring.SetPosition(i, MarkerPoint(point));
            }
            Vector3 center = MarkerPoint(orderPoint);
            ring.SetPosition(33, center);
            ring.SetPosition(34, center + Vector3.up * 0.55f);
            ring.SetPosition(35, center + Vector3.up * 0.35f + Vector3.right * 0.16f);
            ring.SetPosition(36, center + Vector3.up * 0.35f - Vector3.right * 0.16f);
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
