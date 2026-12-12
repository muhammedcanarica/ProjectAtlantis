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
        public const float ScannerRange = 14f, ScanCooldown = 2.5f, ScanDuration = 6f;
        public const float MagnetRange = 4.5f, CutterRange = 3.25f, TowAttachRange = 4.5f;
        internal const float TowSwimSpeed = 1.75f;
        private const float MagnetSpeed = 6.5f, TowSpeed = 2f;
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
        private ExcavationTool excavation;
        private DiverInstruments instruments;
        private PlayerInteractor interactor;
        private Transform view;
        private SalvageObject magnetItem, towed;
        private SalvageWorld towWorld;
        private Bounds towShape;
        private bool pressed, usingTool, probeUse, cutDirty, towMoved;
        private float nextScan, contactsUntil, nextHint, nextAimHint;
        private bool wasActive;
        private RaycastHit aimedSurface;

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
        public string ContextHint { get; private set; }
        public bool HasValidTarget { get; private set; }
        public EquipmentKind? AimedEquipment { get; private set; }
        public string AimHint { get; private set; }
        public int OpenedBarriers { get; private set; }
        public int TowAttachments { get; private set; }
        public int TowReleases { get; private set; }
        public bool TowMoving { get; private set; }
        public bool MagnetRunning => Selected == DiverTool.Magnet && usingTool;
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
            excavation = GetComponent<ExcavationTool>();
            instruments = GetComponent<DiverInstruments>();
            interactor = GetComponent<PlayerInteractor>();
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
            if (!GameplayRules.LegacySystems && tool != DiverTool.Excavation)
                return;
            Stop();
            if (!Allows(tool))
            {
                tool = DiverTool.Excavation;
                excavation?.SetExcavationTool(0);
            }
            Selected = tool;
        }

        public bool Allows(DiverTool tool) => tool == DiverTool.Excavation || GameplayRules.LegacySystems &&
            (excavation != null ? excavation.Allows(tool) : tool == DiverTool.Detector);

        public static string ToolName(DiverTool tool) => tool switch
        {
            DiverTool.Detector => "Metal dedektörü",
            DiverTool.Scanner => "Zemin tarayıcı",
            DiverTool.Magnet => "Manyetik toplayıcı",
            DiverTool.Cutter => "Metal kesici",
            DiverTool.Winch => "Halatlı çekici",
            _ => "Kazı"
        };

        private void Press() => pressed = Selected != DiverTool.Excavation;
        internal void StopForMount() => Stop();
        public void SetProbeUse(bool held)
        {
            if (held && !probeUse)
                Press();
            probeUse = held;
        }

        private void Update()
        {
            if (excavation?.IsMounted == true || Selected == DiverTool.Excavation || input.HasMenu || vitals.Vitals?.IsDead != false ||
                (!input.isActiveAndEnabled && !probeUse))
            {
                if (wasActive)
                    Stop();
                return;
            }

            wasActive = true;
            if (Selected == DiverTool.Scanner && contacts.Count > 0 && Time.time >= contactsUntil)
                contacts.Clear();
            if (input.WheelCapturesInput)
            {
                pressed = usingTool = Cutting = TowMoving = false;
                ReleaseMagnet();
                SaveCut();
                return;
            }

            bool press = pressed;
            pressed = false;
            usingTool = (probeUse || input.IsUseToolHeld) && (usingTool || press);
            bool refreshHint = press || Time.time >= nextHint;
            if (refreshHint)
                nextHint = Time.time + 0.1f;
            bool detector = Selected == DiverTool.Detector;
            switch (Selected)
            {
                case DiverTool.Scanner:
                    SetHint(ScanCooldownRemaining > 0f ? "Tarayıcı şarj oluyor" : "Zemini tara",
                        ScanCooldownRemaining <= 0f);
                    if (press && SalvageWorld.Find(gameObject.scene) is SalvageWorld scanWorld)
                        Scan(scanWorld);
                    break;
                case DiverTool.Magnet:
                    if ((magnetItem != null || refreshHint) && SalvageWorld.Find(gameObject.scene) is SalvageWorld magnetWorld)
                        UpdateMagnet(magnetWorld, usingTool);
                    else if (magnetItem != null)
                        ReleaseMagnet();
                    break;
                case DiverTool.Cutter:
                    UpdateCutter();
                    break;
                case DiverTool.Winch:
                    if ((towed != null || refreshHint) && SalvageWorld.Find(gameObject.scene) is SalvageWorld towScene)
                        UpdateWinch(towScene, press);
                    break;
            }
            if (press && !HasValidTarget && !detector && ContextHint != null)
                inventory.Report(ContextHint);
            if (press && detector)
                inventory.Report("Dedektör otomatik çalışır. Bip hızlandıkça hedefe yaklaşırsın.");
        }

        private void SetHint(string hint, bool valid)
        {
            ContextHint = hint;
            HasValidTarget = valid;
        }

        private void LateUpdate()
        {
            if (excavation == null || !excavation.isActiveAndEnabled || !input.isActiveAndEnabled ||
                input.HasMenu || vitals.Vitals?.IsDead != false)
            {
                SetAimHint(null, null);
                aimedSurface = default;
                nextAimHint = 0f;
                return;
            }
            if (input.WheelCapturesInput || Time.time < nextAimHint)
                return;
            nextAimHint = Time.time + 0.1f;
            RefreshAimHint();
        }

        private void RefreshAimHint()
        {
            SetAimHint(null, null);
            aimedSurface = default;
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            if (interactor?.Current is ExcavatedEntrance { Opened: false })
            {
                SetAimHint(EquipmentKind.Shovel, interactor.CurrentPrompt);
                return;
            }
            if (interactor?.Current is SalvageObject operation && operation.HasLiftSockets &&
                world?.Authority.Get(operation.SalvageId)?.Status == SalvageStatus.InWorld)
            {
                SetAimHint(operation.NeedsExcavation ? EquipmentKind.Shovel : EquipmentKind.LiftBalloon,
                    interactor.CurrentPrompt);
                return;
            }
            if (carrier != null && interactor?.Current is SalvageObject salvage && !salvage.AccessBlocked &&
                world?.Authority.Get(salvage.SalvageId) is { Status: SalvageStatus.InWorld, TowOwner: null } load &&
                (load.Methods & SalvageTransport.Balloon) != 0 &&
                ((load.Methods & (SalvageTransport.Carry | SalvageTransport.CoopCarry)) == 0 ||
                    carrier.LiftCapacityKg < load.RequiredLiftKg && load.Carriers.Count == 0))
            {
                SetAimHint(EquipmentKind.LiftBalloon, carrier.BalloonCapacityKg <= 0f
                    ? "Balon gerekli · tekne rafından al"
                    : carrier.BalloonCapacityKg < load.RequiredLiftKg
                        ? "Bu yük için daha güçlü balon al" : "Balonu bağla, yükü yüzeye çıkar");
                return;
            }

            bool aimed = Physics.Raycast(view.position, view.forward, out RaycastHit hit, ScannerRange,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.collider.gameObject.scene == gameObject.scene;
            if (aimed)
                aimedSurface = hit;
            if (aimed && Allows(DiverTool.Cutter) && hit.distance <= CutterRange &&
                hit.collider.GetComponentInParent<CuttableBarrier>() is { Opened: false })
                SetAimHint(EquipmentKind.Cutter, "Metal kapıyı kes");
            else if (aimed && world != null && hit.collider.GetComponentInParent<SalvageObject>() is SalvageObject item &&
                TrySuggestSalvage(world, item, hit.distance))
                return;
            else if (instruments?.DetectorTarget is { } signal &&
                IsPointingAt(signal.DetectorPosition))
                SetAimHint(EquipmentKind.Detector, "Metal sinyali · bip sesini izle");
            else if (aimed && Allows(DiverTool.Scanner) && world != null && TrySuggestBuried(world, hit.point))
                return;
            else if (aimed && hit.collider.GetComponentInParent<EquipmentPracticeStatue>() != null &&
                excavation.InspectAim(hit, EquipmentKind.Jet) == ExcavationTarget.Diggable)
                SetAimHint(EquipmentKind.Jet, "Heykeldeki tortuyu yıka");
            else if (aimed && excavation.InspectAim(hit, EquipmentKind.Vacuum) == ExcavationTarget.Diggable)
                SetAimHint(EquipmentKind.Vacuum, "Yumuşak kumu geniş alanda em");
            else if (aimed && excavation.InspectAim(hit, EquipmentKind.Shovel) == ExcavationTarget.Diggable)
                SetAimHint(EquipmentKind.Shovel, "Yumuşak kumu kaz");
            else if (aimed && excavation.InspectAim(hit, EquipmentKind.Drill) == ExcavationTarget.Diggable)
                SetAimHint(EquipmentKind.Drill, "Sert zemini kır");
        }

        private bool TrySuggestBuried(SalvageWorld world, Vector3 surface)
        {
            // Match the surface being aimed at. The scanner still owns the approximate contact, size and depth.
            float nearest = 1f;
            float detectorRange = instruments != null ? instruments.DetectorRange : 0f;
            EquipmentKind? suggested = null;
            foreach (IMetalDetectorTarget target in world.DetectorTargets)
            {
                if (!target.CanDetect || target is not Component component ||
                    (component.transform.position - surface).sqrMagnitude > 9f)
                    continue;
                Vector3 point = target.DetectorPosition;
                float distance = (point - surface).sqrMagnitude;
                if (distance > nearest)
                    continue;
                SalvageDefinition definition = BuriedDefinition(target);
                bool scan = definition != null && EquipmentRules.CanScan(definition.weightClass, exposed: false) &&
                    (point - view.position).sqrMagnitude <= ScannerRange * ScannerRange;
                bool metal = target is BuriedSalvage mound ? mound.ContainsMetal : definition?.isMetal == true;
                if (scan)
                    suggested = EquipmentKind.Scanner;
                else if (metal && (point - transform.position).sqrMagnitude <= detectorRange * detectorRange)
                    suggested = EquipmentKind.Detector;
                else
                    continue;
                nearest = distance;
            }
            if (!suggested.HasValue)
                return false;
            SetAimHint(suggested, suggested == EquipmentKind.Scanner
                ? "Boyut ve derinlik için zemini tara" : "Metal sinyali · bip sesini izle");
            return true;
        }

        private bool IsPointingAt(Vector3 point) => Vector3.Dot(view.forward, (point - view.position).normalized) >= 0.8f;

        private bool TrySuggestSalvage(SalvageWorld world, SalvageObject item, float distance)
        {
            if (Allows(DiverTool.Winch) && distance <= TowAttachRange && item.isActiveAndEnabled && item.Towable && !item.AccessBlocked &&
                world.Authority.Get(item.SalvageId) is { Status: SalvageStatus.InWorld, TowOwner: null })
                SetAimHint(EquipmentKind.Winch, "Halatla bağla ve ağır yükü çek");
            else if (Allows(DiverTool.Magnet) && distance <= MagnetRange && CanMagnetPull(world, item))
                SetAimHint(EquipmentKind.Magnet, "Küçük metal parçayı çek");
            return AimedEquipment.HasValue;
        }

        private void SetAimHint(EquipmentKind? kind, string hint)
        {
            AimedEquipment = kind;
            AimHint = hint;
        }

        public string WheelTargetHint(EquipmentKind kind)
        {
            if (AimedEquipment == kind)
                return AimHint;
            if (HasValidTarget && excavation.EquipmentSlotKind(excavation.EquipmentSlot) == kind)
                return ContextHint;
            return (kind is EquipmentKind.Shovel or EquipmentKind.Vacuum or EquipmentKind.Jet or EquipmentKind.Drill) &&
                aimedSurface.collider != null && excavation.InspectAim(aimedSurface, kind) == ExcavationTarget.Diggable
                ? "Kazılabilir zemin" : null;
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
                SalvageDefinition definition = BuriedDefinition(buried);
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
            if (contacts.Count == 0)
                inventory.Report("Tarama konisinde büyük gömülü nesne yok");
        }

        private static SalvageDefinition BuriedDefinition(IMetalDetectorTarget target) => target switch
        {
            BuriedSalvage mound => mound.Definition,
            BuriedExcavationObject item => item.Definition,
            _ => null
        };

        public bool CanMagnetPull(SalvageWorld world, SalvageObject item) =>
            item != null && item.isActiveAndEnabled && !item.AccessBlocked && item.Definition != null &&
            !string.IsNullOrEmpty(item.Definition.inventoryItemId) &&
            (!item.TryGetComponent(out BuriedExcavationObject buried) || buried.IsExposed) &&
            world.Authority.Get(item.SalvageId) is SalvageRecord record &&
            EquipmentRules.CanMagnetCollect(item.Definition.weightClass, record.Methods, item.Definition.isMetal,
                exposed: true, status: record.Status);

        private void UpdateMagnet(SalvageWorld world, bool pull)
        {
            if (inventory.State.Bag.Total >= inventory.State.Bag.Capacity || carrier.Held != null)
            {
                ReleaseMagnet();
                SetHint(carrier.Held != null ? "Önce taşıdığın yükü bırak" : "Çanta dolu", false);
                return;
            }
            if (magnetItem != null && (!pull || !Reachable(magnetItem)))
                ReleaseMagnet();
            SalvageObject best = magnetItem;
            if (magnetItem == null)
            {
                float closest = MagnetRange;
                foreach (SalvageObject item in world.Objects)
                {
                    if (item == null || !item.isActiveAndEnabled)
                        continue;
                    float distance = Vector3.Distance(view.position, item.transform.position);
                    if (distance >= closest)
                        continue;
                    if (!Reachable(item))
                        continue;
                    best = item;
                    closest = distance;
                }
                if (best == null)
                {
                    SalvageObject aimed = Aim<SalvageObject>(MagnetRange * 2f, out RaycastHit hit);
                    SetHint(aimed != null && aimed.TryGetComponent(out BuriedExcavationObject buried) && !buried.IsExposed
                        ? "Gömülü nesne çekilemez" : aimed != null && hit.distance > MagnetRange
                        ? "Menzil dışı" : "Açıkta küçük metal parça gerekli", false);
                    return;
                }
                SetHint("Metal parçayı çek", true);
                if (!pull)
                    return;
                magnetItem = best;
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
            CuttableBarrier aimed = Aim<CuttableBarrier>(CutterRange * 2f, out RaycastHit hit);
            CutTarget = hit.distance <= CutterRange ? aimed : null;
            CutPoint = hit.point;
            SetHint(carrier.Held != null ? "Önce taşıdığın yükü bırak" :
                CutTarget != null ? "Kes: metal kapı" :
                aimed != null ? "Menzil dışı" : "Metal kapıya nişan al",
                CutTarget != null && carrier.Held == null);
            Cutting = usingTool && carrier.Held == null && CutTarget != null && CutTarget.Cut(Time.deltaTime);
            cutDirty |= Cutting;
            if (Cutting && CutTarget.Opened)
            {
                OpenedBarriers++;
                inventory.Report("Metal kapı açıldı");
            }
            if (cutDirty && (!Cutting || CutTarget.Opened))
                SaveCut();
        }

        private void UpdateWinch(SalvageWorld world, bool press)
        {
            TowMoving = false;
            SalvageObject item = null;
            if (towed == null)
            {
                item = Aim<SalvageObject>(TowAttachRange * 2f, out RaycastHit hit);
                bool canTow = item != null && item.Towable && item.isActiveAndEnabled && !item.AccessBlocked &&
                    world.Authority.Get(item.SalvageId) is { Status: SalvageStatus.InWorld, TowOwner: null };
                SetHint(carrier.Held != null ? "Önce taşıdığın yükü bırak" :
                    canTow ? hit.distance <= TowAttachRange ? "Halatı bağla: ağır yük" : "Menzil dışı" :
                    item != null && item.TryGetComponent(out BuriedExcavationObject buried) && !buried.IsExposed
                        ? "Gömülü nesne çekilemez" : "Ağır yüke nişan al",
                    carrier.Held == null && canTow && hit.distance <= TowAttachRange);
            }
            else
                SetHint("Halatı bırak · yükü sürüklemek için geri yüz", true);
            if (press)
            {
                if (towed != null)
                {
                    ReleaseTow();
                    return;
                }
                if (HasValidTarget && item != null &&
                    world.Authority.TryBeginTow(carrier.PlayerId, item.SalvageId))
                {
                    towed = item;
                    towWorld = world;
                    towShape = item.Footprint;
                    towShape.center -= item.transform.position;
                    TowAttachments++;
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
            TowMoving = true;
            towMoved = true;
        }

        private static Vector3 TowPoint(Bounds bounds) => bounds.center + Vector3.up * bounds.extents.y * 0.6f;

        private T Aim<T>(float distance, out RaycastHit hit) where T : Component =>
            Physics.Raycast(view.position, view.forward, out hit, distance, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) && hit.collider.gameObject.scene == gameObject.scene
                ? hit.collider.GetComponentInParent<T>() : null;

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
            TowMoving = false;
            if (towed != null)
            {
                TowReleases++;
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

#if UNITY_EDITOR || ATLANTIS_DEV
        internal void ReleaseDeveloperTow() => ReleaseTow();
#endif

        private void SaveCut()
        {
            if (cutDirty)
                inventory.RequestSave();
            cutDirty = false;
        }

        private void Stop()
        {
            wasActive = false;
            pressed = usingTool = Cutting = false;
            CutTarget = null;
            SetHint(null, false);
            nextHint = 0f;
            contacts.Clear();
            ReleaseMagnet();
            ReleaseTow();
            SaveCut();
        }

        internal void ResetPracticeSelection(int slot, SalvageObject[] targets, CuttableBarrier barrier)
        {
            if (slot == 5)
            {
                contacts.Clear();
                nextScan = 0f;
            }
            if (CutTarget != null && CutTarget == barrier ||
                magnetItem != null && System.Array.IndexOf(targets, magnetItem) >= 0 ||
                towed != null && System.Array.IndexOf(targets, towed) >= 0)
                Stop();
        }
    }
}
