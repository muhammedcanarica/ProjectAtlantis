using System.Collections.Generic;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public enum DiverTool { Excavation, Detector, Scanner, Magnet, Cutter, Winch }

    public readonly struct GroundContact
    {
        public GroundContact(Vector3 position, ScanSize size, ScanDepth depth)
        {
            Position = new Vector3(Mathf.Round(position.x), position.y, Mathf.Round(position.z));
            Size = size;
            Depth = depth;
        }

        public Vector3 Position { get; }
        public ScanSize Size { get; }
        public ScanDepth Depth { get; }
    }

    [DefaultExecutionOrder(125)]
    public sealed class DiverEquipment : MonoBehaviour
    {
        public const float ScannerRange = 12f, ScanCooldown = 3f, ScanDuration = 5f;
        public const float MagnetRange = 3.8f, CutterRange = 2.7f, TowAttachRange = 4f;
        internal const float TowSwimSpeed = 1.75f;
        private const float MagnetSpeed = 5f, TowSpeed = 2f;
        private const float TowColliderSkin = 0.008f;
        private const float ScanConeDot = 0.55f;
        private const int MaxContacts = 4;

        private readonly List<GroundContact> contacts = new(MaxContacts);
        private readonly RaycastHit[] blockers = new RaycastHit[24];
        private readonly Collider[] towOverlaps = new Collider[24];
        private PlayerInputReader input;
        private PlayerInventory inventory;
        private PlayerVitals vitals;
        private SalvageCarrier carrier;
        private Transform view;
        private SalvageObject magnetItem, towed;
        private SalvageWorld towWorld;
        private Bounds towShape;
        private bool pressed, usingTool, probeUse, cutDirty, towMoved;
        private float nextScan, contactsUntil;

        public DiverTool Selected { get; private set; }
        public IReadOnlyList<GroundContact> Contacts => contacts;
        public float ScanCooldownRemaining => Mathf.Max(0f, nextScan - Time.time);
        public int ScanCount { get; private set; }
        public int MagnetCollections { get; private set; }
        public SalvageObject Towed => towed;
        public SalvageObject MagnetItem => magnetItem;
        public CuttableBarrier CutTarget { get; private set; }
        public bool Cutting { get; private set; }
        public Vector3 CutPoint { get; private set; }
        public float RopeLength => towed != null ? Vector3.Distance(view.position, RopeEnd) : 0f;
        public Vector3 RopeEnd => towed != null ? TowPoint(TowBounds) : default;

        // While attached, only this tool translates the load. Base queries on its current transform even
        // when Physics has yet to synchronize the collider from the previous render frame.
        private Bounds TowBounds => new(towed.transform.position + towShape.center, towShape.size);

        private void Awake()
        {
            input = GetComponent<PlayerInputReader>();
            inventory = GetComponent<PlayerInventory>();
            vitals = GetComponent<PlayerVitals>();
            carrier = GetComponent<SalvageCarrier>();
            view = GetComponentInChildren<Camera>().transform;
        }

        private void OnEnable()
        {
            input.UseToolPressed += Press;
            vitals.Died += Stop;
            vitals.Respawned += Stop;
        }

        private void OnDisable()
        {
            input.UseToolPressed -= Press;
            vitals.Died -= Stop;
            vitals.Respawned -= Stop;
            Stop();
        }

        public void Select(DiverTool tool)
        {
            Stop();
            Selected = tool;
        }

        private void Press() => pressed = true;
        public void SetProbeUse(bool held)
        {
            if (held && !probeUse)
                Press();
            probeUse = held;
        }

        private void Update()
        {
            if (contacts.Count > 0 && Time.time >= contactsUntil)
                contacts.Clear();

            if (Selected == DiverTool.Excavation || input.HasMenu || vitals.Vitals?.IsDead != false ||
                (!input.isActiveAndEnabled && !probeUse))
            {
                Stop();
                return;
            }

            bool press = pressed;
            pressed = false;
            usingTool = (probeUse || input.IsUseToolHeld) && (usingTool || press);
            SalvageWorld world = SalvageWorld.Find();
            if (world == null)
                return;
            switch (Selected)
            {
                case DiverTool.Scanner:
                    if (press) Scan(world);
                    break;
                case DiverTool.Magnet:
                    UpdateMagnet(world);
                    break;
                case DiverTool.Cutter:
                    UpdateCutter();
                    break;
                case DiverTool.Winch:
                    UpdateWinch(world, press);
                    break;
            }
        }

        private void Scan(SalvageWorld world)
        {
            if (Time.time < nextScan)
                return;
            nextScan = Time.time + ScanCooldown;
            contactsUntil = Time.time + ScanDuration;
            contacts.Clear();
            ScanCount++;
            IReadOnlyList<IMetalDetectorTarget> targets = world.DetectorTargets;
            for (int i = 0; i < targets.Count && contacts.Count < MaxContacts; i++)
            {
                IMetalDetectorTarget buried = targets[i];
                if (!buried.CanDetect)
                    continue;
                SalvageDefinition definition = buried switch
                {
                    BuriedSalvage mound => mound.Definition,
                    BuriedExcavationObject item => item.Definition,
                    _ => null
                };
                if (definition == null || !EquipmentRules.CanScan(definition.weightClass, exposed: false))
                    continue;
                Vector3 surface = buried.DetectorPosition;
                float depth = buried is BuriedExcavationObject physical ? physical.RemainingDepth(surface) : 0f;
                Vector3 direction = surface - view.position;
                if (direction.sqrMagnitude > ScannerRange * ScannerRange ||
                    Vector3.Dot(view.forward, direction.normalized) < ScanConeDot)
                    continue;

                contacts.Add(new GroundContact(surface, EquipmentRules.Size(definition.weightClass), EquipmentRules.Depth(depth)));
            }
        }

        public bool CanMagnetPull(SalvageWorld world, SalvageObject item) =>
            item != null && item.isActiveAndEnabled && !item.AccessBlocked && item.Definition != null &&
            !string.IsNullOrEmpty(item.Definition.inventoryItemId) &&
            (!item.TryGetComponent(out BuriedExcavationObject buried) || buried.IsExposed) &&
            world.Authority.Get(item.SalvageId) is SalvageRecord record &&
            EquipmentRules.CanMagnetCollect(item.Definition.weightClass, record.Methods, item.Definition.isMetal,
                exposed: true, status: record.Status);

        private void UpdateMagnet(SalvageWorld world)
        {
            if (!usingTool || inventory.State.Bag.Total >= inventory.State.Bag.Capacity || carrier.Held != null)
            {
                ReleaseMagnet();
                return;
            }
            if (magnetItem != null && !Reachable(magnetItem))
                ReleaseMagnet();
            if (magnetItem == null)
            {
                float closest = MagnetRange;
                foreach (SalvageObject item in world.Objects)
                {
                    if (!Reachable(item))
                        continue;
                    float distance = Vector3.Distance(view.position, item.Footprint.center);
                    if (distance >= closest)
                        continue;
                    magnetItem = item;
                    closest = distance;
                }
                if (magnetItem == null)
                    return;
                magnetItem.PulledByMagnet = true;
            }

            Vector3 toHand = view.position + view.forward * 0.35f - view.up * 0.15f - magnetItem.Footprint.center;
            if (toHand.sqrMagnitude <= 0.36f)
            {
                if (magnetItem.Collect(world, carrier, inventory) == SalvageResult.Success)
                    MagnetCollections++;
                ReleaseMagnet();
                return;
            }
            Vector3 step = Vector3.ClampMagnitude(toHand, MagnetSpeed * Time.deltaTime);
            if (BodyBlocked(magnetItem, step))
            {
                ReleaseMagnet();
                return;
            }
            magnetItem.transform.position += step;

            bool Reachable(SalvageObject item)
            {
                if (!CanMagnetPull(world, item))
                    return false;
                Vector3 span = item.Footprint.center - view.position;
                return span.sqrMagnitude <= MagnetRange * MagnetRange &&
                    (item == magnetItem || Vector3.Dot(span.normalized, view.forward) >= 0.45f) &&
                    !LineBlocked(view.position, item.Footprint.center, item);
            }
        }

        private void UpdateCutter()
        {
            CutTarget = Aim<CuttableBarrier>(CutterRange, out RaycastHit hit);
            CutPoint = hit.point;
            Cutting = usingTool && carrier.Held == null && CutTarget != null && CutTarget.Cut(Time.deltaTime);
            cutDirty |= Cutting;
            if (cutDirty && (!Cutting || CutTarget.Opened))
                SaveCut();
        }

        private void UpdateWinch(SalvageWorld world, bool press)
        {
            if (press)
            {
                if (towed != null)
                {
                    ReleaseTow();
                    return;
                }
                SalvageObject item = Aim<SalvageObject>(TowAttachRange, out _);
                if (item != null && item.Towable && item.isActiveAndEnabled && !item.AccessBlocked &&
                    world.Authority.TryBeginTow(carrier.PlayerId, item.SalvageId))
                {
                    towed = item;
                    towWorld = world;
                    towShape = item.Footprint;
                    towShape.center -= item.transform.position;
                }
            }
            if (towed == null)
                return;
            if (!towed.isActiveAndEnabled || world.Authority.Get(towed.SalvageId)?.TowOwner != carrier.PlayerId)
            {
                ReleaseTow();
                return;
            }
            if (carrier.Held != null)
            {
                ReleaseTow();
                return;
            }
            Bounds bounds = TowBounds;
            Vector3 point = TowPoint(bounds);
            Vector3 span = view.position - point;
            float length = span.magnitude;
            if (EquipmentRules.BreakTow(length, LineBlocked(view.position, point, towed)))
            {
                BreakTow();
                return;
            }

            Vector3 horizontal = Vector3.ProjectOnPlane(span, Vector3.up);
            float pull = Mathf.Min(horizontal.magnitude, Mathf.Max(0f, length - EquipmentRules.TowSlack));
            float budget = TowSpeed * Time.deltaTime;
            Vector3 step = horizontal.normalized * Mathf.Min(pull, budget);
            if (step.sqrMagnitude < 0.000001f)
                return;
            Bounds destination = bounds;
            destination.center += step;
            float ground = towed.TowSupportY(destination, world.Seabed);
            if (!float.IsNegativeInfinity(ground))
                step.y = ground - destination.min.y;
            step = Vector3.ClampMagnitude(step, budget);
            if (TowBlocked(towed, bounds, step))
            {
                BreakTow();
                return;
            }
            towed.transform.position += step;
            towed.TowedPositionChanged = true;
            towMoved = true;
        }

        private static Vector3 TowPoint(Bounds bounds) => bounds.center + Vector3.up * bounds.extents.y * 0.6f;

        private T Aim<T>(float distance, out RaycastHit hit) where T : Component =>
            Physics.Raycast(view.position, view.forward, out hit, distance, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) ? hit.collider.GetComponentInParent<T>() : null;

        private bool LineBlocked(Vector3 from, Vector3 to, SalvageObject item)
        {
            Vector3 span = to - from;
            int count = Physics.RaycastNonAlloc(from, span.normalized, blockers, span.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            return HasBlocker(count, item);
        }

        private bool BodyBlocked(SalvageObject item, Vector3 step)
        {
            Bounds bounds = item.Footprint;
            int count = Physics.BoxCastNonAlloc(bounds.center, bounds.extents * 0.85f, step.normalized, blockers,
                Quaternion.identity, step.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            return HasBlocker(count, item);
        }

        private bool TowBlocked(SalvageObject item, Bounds bounds, Vector3 step)
        {
            Vector3 extents = Vector3.Max(bounds.extents - Vector3.one * TowColliderSkin, Vector3.one * TowColliderSkin);
            int count = Physics.BoxCastNonAlloc(bounds.center, extents, step.normalized, blockers,
                Quaternion.identity, step.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (HasBlocker(count, item))
                return true;

            // A sweep does not reliably report shapes it already overlaps. Check the whole destination too.
            count = Physics.OverlapBoxNonAlloc(bounds.center + step, bounds.extents, towOverlaps,
                Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == towOverlaps.Length)
                return true;
            for (int i = 0; i < count; i++)
                if (IsBlocker(towOverlaps[i], item))
                    return true;
            return false;
        }

        private bool HasBlocker(int count, SalvageObject item)
        {
            if (count == blockers.Length)
                return true;
            for (int i = 0; i < count; i++)
                if (IsBlocker(blockers[i].collider, item))
                    return true;
            return false;
        }

        private bool IsBlocker(Collider hit, SalvageObject item) =>
            !hit.transform.IsChildOf(transform) && !hit.transform.IsChildOf(item.transform);

        private void ReleaseMagnet()
        {
            if (magnetItem != null)
            {
                magnetItem.PulledByMagnet = false;
                magnetItem.ResetGroundRest();
            }
            magnetItem = null;
        }

        private void ReleaseTow()
        {
            if (towed != null)
            {
                if (towWorld != null)
                    towWorld.Authority.EndTow(carrier.PlayerId, towed.SalvageId);
                towed.ResetGroundRest();
            }
            towed = null;
            towWorld = null;
            if (towMoved)
                inventory.RequestSave();
            towMoved = false;
        }

        private void BreakTow()
        {
            ReleaseTow();
            inventory.Report("Vinç halatı koptu");
        }

        private void SaveCut()
        {
            if (cutDirty)
                inventory.RequestSave();
            cutDirty = false;
        }

        private void Stop()
        {
            pressed = usingTool = Cutting = false;
            CutTarget = null;
            contacts.Clear();
            ReleaseMagnet();
            ReleaseTow();
            SaveCut();
        }
    }
}
