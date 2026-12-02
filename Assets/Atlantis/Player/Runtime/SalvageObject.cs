using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [RequireComponent(typeof(Collider))]
    public sealed class SalvageObject : MonoBehaviour, IInteractable
    {
        private const float TowGroundClearance = 0.035f;
        private const float LiftInflationSeconds = 0.8f;

        [SerializeField] private SalvageDefinition definition;
        [SerializeField] private string salvageId;
        [SerializeField] private float waterSurfaceY;
        [SerializeField, Min(0.1f)] private float liftSpeed = 1.5f;
        [SerializeField, Min(0f)] private float floatDepth = 0.6f;
        [SerializeField, Min(0.1f)] private float sinkSpeed = 1.5f;
        [SerializeField, Min(0.01f)] private float followSmoothTime = 0.2f;
        [Tooltip("Visual lift bag shown while the load hangs on a balloon; a plain sphere is used when empty.")]
        [SerializeField] private GameObject balloonPrefab;
        [SerializeField] private bool towable;
        [SerializeField] private CuttableBarrier accessBarrier;
        [SerializeField] private ExcavatedEntrance accessEntrance;
        [SerializeField] private GameObject[] readySocketMarkers;
        [SerializeField] private GameObject[] filledSocketMarkers;
        [SerializeField] private WorldBoundary recoveryBoundary;
        [SerializeField] private Vector2 surfaceRecoveryPoint;

        // Visual hook: a load let go by its carriers has settled on the seabed.
        public static event Action<SalvageObject> Landed;
        private bool droppedFromHands;
        internal bool PulledByMagnet { get; set; }
        internal bool TowedPositionChanged { get; set; }

        private Collider body;
        private BuriedExcavationObject burial;
        private SalvageWorld world;
        private Vector3 followVelocity;
        private float? settleY;
        private SalvageStatus lastStatus = SalvageStatus.InWorld;
        private GameObject balloon;
        private GameObject[] socketBalloons;
        private int displayedAttachments = -1;
        private float liftStartsAt;
        private float nextRecoveryCheck;
        private RaycastHit[] groundHits = new RaycastHit[16];
        private string infoText;
        private int displayedExposure = -1;
        private string excavationPrompt;
        private (SalvageStatus Status, float Offered, float Attached, int Sockets, bool Holding,
            float Lift, int Carriers, float SharedLift) actionPromptState;
        private string actionPrompt;

        public SalvageDefinition Definition => definition;
        public string SalvageId => salvageId;
        // Renewable loot created by a SalvageSpawnPoint; its point, not the recovered-id list, persists it.
        public bool Spawned { get; internal set; }
        public Vector3 HomePosition { get; private set; }
        public float SurfaceRestY => waterSurfaceY - floatDepth;
        public bool Towable => towable && definition != null && definition.weightClass >= SalvageWeightClass.Heavy;
        public CuttableBarrier AccessBarrier => accessBarrier;
        public bool AccessBlocked => (accessBarrier != null && !accessBarrier.Opened) ||
            (accessEntrance != null && !accessEntrance.Opened);
        public bool HasLiftSockets => definition != null && definition.liftSockets?.Length > 0;
        public bool NeedsExcavation => HasLiftSockets && burial != null && !burial.IsExposed;
        internal Bounds Footprint => body.bounds;

        private SalvageRecord Record => world != null ? world.Authority.Get(salvageId) : null;

        public string InfoText
        {
            get
            {
                if (infoText != null)
                    return infoText;
                string story = definition.isStoryItem ? "\nHikâye eşyası — satılamaz" : string.Empty;
                return infoText = $"{definition.displayName.ToUpperInvariant()}\nAğırlık: {definition.weightKg:0.#} kg\n" +
                    $"Tahmini değer: {definition.baseValue}\nGerekli ekipman: {definition.EquipmentHint}{story}";
            }
        }

        private void Awake()
        {
            body = GetComponent<Collider>();
            burial = GetComponent<BuriedExcavationObject>();
            if (definition == null || string.IsNullOrWhiteSpace(salvageId))
            {
                Debug.LogError("SalvageObject requires a definition and a stable id.", this);
                enabled = false;
                return;
            }

            world = SalvageWorld.Find(gameObject.scene);
            if (world == null)
            {
                Debug.LogError("SalvageObject requires a SalvageWorld in the scene.", this);
                enabled = false;
                return;
            }
            if (Towable && !HasLiftSockets)
            {
                Physics.SyncTransforms();
                if (TryTowPosition(transform.position, body.bounds, world.Seabed, out Vector3 corrected))
                    transform.position = corrected;
            }
            HomePosition = transform.position;
            world.Register(this);
        }

        // A reloaded drop spot; the object settles onto the seabed from there. A spot that is now inside solid
        // geometry (e.g. an older save from before a wreck got its interior) falls back to the home position.
        public void RestorePosition(Vector3 position)
        {
            settleY = null;
            followVelocity = Vector3.zero;
            if (HasLiftSockets && Record?.IsFloating == true)
            {
                transform.position = position;
                return;
            }
            Seabed seabed = world != null ? world.Seabed : null;
            if (Towable)
            {
                TowedPositionChanged = true;
                Physics.SyncTransforms();
                Bounds current = body.bounds;
                if (TryTowPosition(position, current, seabed, out Vector3 corrected) ||
                    TryTowPosition(HomePosition, current, seabed, out corrected))
                    transform.position = corrected;
                return;
            }

            PlaceGrounded(position, seabed, restoring: true);
        }

        private void PlaceGrounded(Vector3 position, Seabed seabed, bool restoring)
        {
            Physics.SyncTransforms();
            Bounds footprint = body.bounds;
            if (!TryGroundPosition(position, footprint, seabed, restoring, out Vector3 corrected) &&
                !TryGroundPosition(HomePosition, footprint, seabed, restoring: true, out corrected))
                corrected = HomePosition;
            if (transform.position != corrected)
            {
                transform.position = corrected;
                Physics.SyncTransforms();
            }
        }

        private bool TryGroundPosition(Vector3 position, Bounds footprint, Seabed seabed, bool restoring, out Vector3 corrected)
        {
            footprint.center += position - transform.position;
            float rise = Mathf.Max(0f, SeabedSupportY(footprint, seabed) - footprint.min.y);
            corrected = position + Vector3.up * rise;
            if (rise <= 0f && !restoring)
                return true;

            // The floor is resolved by the support sweep. Check the whole lifted body for walls and overhangs.
            footprint.center += Vector3.up * rise;
            Vector3 extents = footprint.extents;
            if (rise > 0f)
            {
                const float contactSkin = 0.005f;
                footprint.center += Vector3.up * contactSkin;
                extents.y = Mathf.Max(0.001f, extents.y - contactSkin);
            }
            else
                extents *= 0.85f; // Preserve the clearance tolerance for ordinary poses beside wreck walls.
            foreach (Collider hit in Physics.OverlapBox(footprint.center, extents, Quaternion.identity, ~0,
                         QueryTriggerInteraction.Ignore))
                if (hit is not TerrainCollider && !IsExcavationGround(hit, seabed) && IsSolidSupport(hit))
                    return false;
            return true;
        }

        private void OnDestroy() => world?.Unregister(this);

        // The ground below changed (excavation); the resting height is searched again on the next frame.
        public void ResetGroundRest() => settleY = null;
        internal void ResetHomeToCurrentPosition() => HomePosition = transform.position;

        internal void ResetPracticeTarget(SalvageWorld world)
        {
            world.Authority.ResetPracticeTarget(salvageId);
            PulledByMagnet = TowedPositionChanged = false;
            OnStatusChanged(SalvageStatus.InWorld);
            droppedFromHands = false;
            transform.position = HomePosition;
            if (TryGetComponent(out BuriedExcavationObject buried))
                buried.ResetPracticeBurial();
            gameObject.SetActive(true);
        }

        public void Configure(SalvageDefinition salvage, string id, float surfaceY)
        {
            definition = salvage;
            salvageId = id;
            waterSurfaceY = surfaceY;
        }

        public void SetTowable() => towable = true;
        public void SealBehind(CuttableBarrier barrier) => accessBarrier = barrier;
        public void SealBehindEntrance(ExcavatedEntrance entrance) => accessEntrance = entrance;

        public void ConfigureLiftOperation(WorldBoundary boundary, Vector2 recoveryPoint,
            GameObject[] readyMarkers, GameObject[] filledMarkers)
        {
            recoveryBoundary = boundary;
            surfaceRecoveryPoint = recoveryPoint;
            readySocketMarkers = readyMarkers;
            filledSocketMarkers = filledMarkers;
        }

        internal string SelectFreeSocket()
        {
            if (HasLiftSockets && Record is { } record)
                foreach (LiftSocket socket in definition.liftSockets)
                    if (!record.Attachments.ContainsKey(socket.id))
                        return socket.id;
            return null;
        }

        private string ExcavationPrompt
        {
            get
            {
                int percent = Mathf.FloorToInt(burial.ExposureFraction * 100f);
                if (displayedExposure != percent)
                {
                    displayedExposure = percent;
                    excavationPrompt = $"Önce kazarak çıkar: %{percent:00} açık";
                }
                return excavationPrompt;
            }
        }

        public string GetPrompt(PlayerInventory inventory)
        {
            SalvageRecord record = Record;
            if (!isActiveAndEnabled || AccessBlocked || record == null || record.IsGone || inventory == null)
                return string.Empty;
            if (record.TowOwner != null)
                return "Vinç halatı bağlı";
            if (NeedsExcavation)
                return ExcavationPrompt;
            if (HasLiftSockets && record.Status == SalvageStatus.Lifting && Time.time < liftStartsAt)
                return "Şişiriliyor";

            inventory.TryGetComponent(out SalvageCarrier carrier);
            var state = (record.Status, carrier?.BalloonCapacityKg ?? 0f, record.BalloonCapacityKg,
                record.Attachments.Count, carrier?.Held == this, carrier?.LiftCapacityKg ?? 0f,
                record.Carriers.Count, record.CarryCapacityKg);
            if (actionPrompt == null || state != actionPromptState)
            {
                actionPromptState = state;
                actionPrompt = ActionText(record, carrier, definition);
            }
            return actionPrompt;
        }

        public static string ActionText(SalvageRecord record, SalvageCarrier carrier, SalvageDefinition definition)
        {
            string name = definition.displayName;
            bool holding = carrier != null && carrier.Held != null && carrier.Held.SalvageId == record.Id;
            if (holding)
                return record.Status == SalvageStatus.Held ? $"Bırak ({name}) — ikinci dalgıç bekleniyor" : $"Bırak ({name})";
            if ((record.Methods & SalvageTransport.Inventory) != 0)
                return $"Topla: {name}";
            if (record.SocketIds.Count > 0)
            {
                if (record.Status == SalvageStatus.Lifting)
                    return $"Yükseliyor · {name}";
                if (record.Status == SalvageStatus.Surfaced)
                    return $"Yüzeyde: tekneye çek · {name}";
                float offered = carrier?.BalloonCapacityKg ?? 0f;
                string action = offered <= 0f ? "Tekne rafından balon al" :
                    record.Attachments.Count + 1 == record.SocketIds.Count &&
                    record.BalloonCapacityKg + offered < record.RequiredLiftKg
                        ? CapacityMessage(record, offered) : "Balon bağla";
                return $"{action} · {SocketProgress(record)}";
            }
            if (record.Status == SalvageStatus.Lifting)
                return $"{name} yüzeye çıkıyor";
            if (record.Status == SalvageStatus.Surfaced)
                return $"Tut ve tekneye çek: {name}";

            float capacity = carrier != null ? carrier.LiftCapacityKg : 0f;
            if (UsesBalloon(record, carrier))
            {
                float balloon = carrier != null ? carrier.BalloonCapacityKg : 0f;
                if (balloon <= 0f)
                    return $"Kaldırma balonu gerekli ({record.RequiredLiftKg:0} kg)";
                return balloon < record.RequiredLiftKg
                    ? $"Yetersiz kaldırma kapasitesi (balon {balloon:0}/{record.RequiredLiftKg:0} kg)"
                    : "Kaldırma balonu bağla";
            }

            if ((record.Methods & SalvageTransport.CoopCarry) != 0)
            {
                if (record.Carriers.Count > 0)
                    return $"Birlikte taşı ({record.CarryCapacityKg + capacity:0}/{record.RequiredLiftKg:0} kg)";
                return capacity >= record.RequiredLiftKg ? $"Tut: {name}" :
                    (record.Methods & SalvageTransport.Balloon) != 0 ? $"Birlikte taşı veya balon al ({record.RequiredLiftKg:0} kg)" :
                    $"Birlikte taşı — tek başına yetersiz ({capacity:0}/{record.RequiredLiftKg:0} kg)";
            }

            if (record.Carriers.Count > 0)
                return $"{name} başka dalgıçta";
            return capacity >= record.RequiredLiftKg
                ? $"Tut: {name}"
                : $"Yetersiz kaldırma kapasitesi ({capacity:0}/{record.RequiredLiftKg:0} kg)";
        }

        public void Interact(PlayerInventory inventory)
        {
            SalvageRecord record = Record;
            if (!isActiveAndEnabled || AccessBlocked || world == null || record == null || record.IsGone || inventory == null ||
                inventory.gameObject.scene != gameObject.scene || !inventory.TryGetComponent(out SalvageCarrier carrier))
                return;

            if (carrier.Held == this)
            {
                carrier.Release();
                carrier.Report($"Bırakıldı: {definition.displayName}");
                return;
            }

            // The authority would also reject it, but distance is only known on this side.
            if (inventory.TryGetComponent(out PlayerInteractor interactor) && !interactor.IsInRange(body))
                return;
            if (NeedsExcavation)
            {
                carrier.Report(ExcavationPrompt);
                return;
            }
            if (HasLiftSockets && record.Status == SalvageStatus.Lifting)
                return;

            SalvageResult result;
            if ((record.Methods & SalvageTransport.Inventory) != 0)
                result = Collect(world, carrier, inventory);
            else if (record.Status != SalvageStatus.Surfaced && UsesBalloon(record, carrier))
                result = carrier.TryAttachBalloon(this);
            else
                result = carrier.TryGrab(this);

            carrier.Report(Feedback(result, record, carrier));
        }

        private static bool UsesBalloon(SalvageRecord record, SalvageCarrier carrier) =>
            (record.Methods & SalvageTransport.Balloon) != 0 &&
            (record.SocketIds.Count > 0 || (record.Methods & (SalvageTransport.Carry | SalvageTransport.CoopCarry)) == 0 ||
                carrier?.BalloonCapacityKg >= record.RequiredLiftKg);

        private static string SocketProgress(SalvageRecord record) =>
            $"Bağlantı {record.Attachments.Count}/{record.SocketIds.Count} · " +
            $"{record.BalloonCapacityKg:0}/{record.RequiredLiftKg:0} kg · gereken {record.RequiredLiftKg:0} kg";

        private static string CapacityMessage(SalvageRecord record, float offered) =>
            $"Kapasite yetersiz: {record.BalloonCapacityKg + offered:0}/{record.RequiredLiftKg:0} kg";

        internal SalvageResult Collect(SalvageWorld world, SalvageCarrier carrier, PlayerInventory inventory)
        {
            InventoryState state = inventory.State;
            if (string.IsNullOrEmpty(definition.inventoryItemId) || state.Bag.Total >= state.Bag.Capacity)
                return SalvageResult.InsufficientCapacity;

            SalvageResult result = world.Authority.TryCollect(carrier.PlayerId, salvageId);
            if (result != SalvageResult.Success)
                return result;

            int stock = 1;
            state.Harvest(definition.inventoryItemId, ref stock, 0);
            world.Goals.Mark("collect_small");
            inventory.Report($"Toplandı: {definition.displayName}", changed: true);
            inventory.RequestSave();
            return result;
        }

        private string Feedback(SalvageResult result, SalvageRecord record, SalvageCarrier carrier)
        {
            string name = definition.displayName;
            switch (result)
            {
                case SalvageResult.Success:
                    if (HasLiftSockets && record.Status == SalvageStatus.InWorld)
                        return SocketProgress(record);
                    return record.Status switch
                    {
                        SalvageStatus.Collected => $"Toplandı: {name}",
                        SalvageStatus.Lifting => $"Kaldırma balonu bağlandı: {name}",
                        SalvageStatus.Held => $"{name} tutuluyor — kaldırmak için ikinci dalgıç gerekli",
                        _ => $"Taşınıyor: {name}"
                    };
                case SalvageResult.InsufficientCapacity:
                    if ((record.Methods & SalvageTransport.Inventory) != 0)
                        return "Çanta dolu";
                    if (HasLiftSockets && carrier.BalloonCapacityKg > 0f)
                        return CapacityMessage(record, carrier.BalloonCapacityKg);
                    return (record.Methods & SalvageTransport.Balloon) != 0 && carrier.BalloonCapacityKg <= 0f
                        ? "Önce kaldırma balonu al"
                        : "Yetersiz kaldırma kapasitesi";
                case SalvageResult.AlreadyHolding:
                    return "Elin dolu — önce taşıdığını bırak";
                case SalvageResult.SocketOccupied:
                    return "Bu bağlantı dolu";
                case SalvageResult.Unavailable:
                    return $"{name} şu an alınamaz";
                case SalvageResult.WrongMethod:
                    return $"{name} bu yöntemle taşınamaz";
                default:
                    return $"{name} ile etkileşim reddedildi";
            }
        }

        private void LateUpdate()
        {
            SalvageRecord record = Record;
            if (record == null)
                return;

            if (record.IsGone)
            {
                gameObject.SetActive(false);
                return;
            }

            if (NeedsExcavation)
                return;
            if (record.Status != lastStatus)
                OnStatusChanged(record.Status);
            if (HasLiftSockets)
            {
                RefreshSocketVisuals(record);
                if (record.IsFloating && RecoverStrandedLoad(record))
                    return;
            }

            float dt = Time.deltaTime;
            switch (record.Status)
            {
                case SalvageStatus.Carried:
                    Vector3 target = CarrierCenter(record);
                    transform.position = Vector3.SmoothDamp(transform.position, target, ref followVelocity,
                        followSmoothTime, 8f, dt);
                    break;
                case SalvageStatus.Lifting:
                    if (Time.time < liftStartsAt)
                        break;
                    float y = Mathf.MoveTowards(transform.position.y, SurfaceRestY, liftSpeed * dt);
                    transform.position = new Vector3(transform.position.x, y, transform.position.z);
                    if (Mathf.Approximately(y, SurfaceRestY))
                        world.Authority.MarkSurfaced(salvageId);
                    break;
                case SalvageStatus.Surfaced:
                    // Gentle bob that never rises above the rest height plus a few centimetres.
                    float bob = SurfaceRestY + Mathf.Sin(Time.time * 1.3f) * 0.05f;
                    transform.position = new Vector3(transform.position.x, bob, transform.position.z);
                    break;
                default:
                    if (record.TowOwner == null && !PulledByMagnet)
                        Settle(dt);
                    break;
            }
        }

        private void OnStatusChanged(SalvageStatus status)
        {
            droppedFromHands = status == SalvageStatus.InWorld &&
                (lastStatus == SalvageStatus.Carried || lastStatus == SalvageStatus.Held);
            lastStatus = status;
            followVelocity = Vector3.zero;
            settleY = null;
            // A carried load must not shove its own carriers around.
            body.isTrigger = status == SalvageStatus.Carried;
            bool floating = Record?.IsFloating == true;
            if (status == SalvageStatus.Lifting && HasLiftSockets)
            {
                liftStartsAt = Time.time + (Record.Attachments.Count > 0 ? LiftInflationSeconds : 0f);
                nextRecoveryCheck = liftStartsAt + 1.5f;
            }
            if (floating && Record.Attachments.Count == 0 && balloon == null)
                balloon = CreateBalloon();
            if (balloon != null)
                balloon.SetActive(floating);
        }

        private Vector3 CarrierCenter(SalvageRecord record)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (SalvageCarrier carrier in world.Carriers)
            {
                if (carrier.Held == this)
                {
                    sum += carrier.HoldPoint;
                    count++;
                }
            }
            Vector3 center = count > 0 ? sum / count : transform.position;
            // Towed floating loads stay at the surface.
            if (record.IsFloating)
                center.y = SurfaceRestY;
            return center;
        }

        private void Settle(float dt)
        {
            if (Towable && settleY == null)
                PrepareTowRest();
            else if (droppedFromHands && settleY == null)
                PlaceGrounded(transform.position, world.Seabed, restoring: false);
            settleY ??= GroundRestY();
            Vector3 position = transform.position;
            float y = Mathf.MoveTowards(position.y, settleY.Value, sinkSpeed * dt);
            if (Towable && y < position.y)
                y = SweepTowDescent(position.y, y);
            transform.position = new Vector3(position.x, y, position.z);
            if (droppedFromHands && Mathf.Approximately(y, settleY.Value))
            {
                droppedFromHands = false;
                Landed?.Invoke(this);
            }
        }

        private float SweepTowDescent(float currentY, float nextY)
        {
            // Start below any overhang above the load, even when it shares the deck's collider.
            Physics.SyncTransforms();
            Bounds bounds = body.bounds;
            float travel = currentY - nextY;
            int count = SweepDown(bounds.center, bounds.extents, travel + TowGroundClearance);
            float closest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
                if (IsSolidSupport(groundHits[i].collider))
                    closest = Mathf.Min(closest, groundHits[i].distance);

            if (float.IsPositiveInfinity(closest))
                return nextY;
            float landingY = currentY - Mathf.Clamp(closest - TowGroundClearance, 0f, travel);
            settleY = landingY;
            return landingY;
        }

        private float GroundRestY()
        {
            Bounds bounds = body.bounds;
            Seabed seabed = world != null ? world.Seabed : null;
            float support = Mathf.Max(CentreSupportY(bounds, seabed), SeabedSupportY(bounds, seabed));
            return float.IsNegativeInfinity(support) ? transform.position.y : transform.position.y + support - bounds.min.y;
        }

        private void PrepareTowRest()
        {
            Physics.SyncTransforms();
            Bounds current = body.bounds;
            Seabed seabed = world != null ? world.Seabed : null;
            float support = TowSupportY(current, seabed, includePlatforms: true);
            if (!float.IsNegativeInfinity(support))
            {
                Vector3 shift = Vector3.up * (support - current.min.y);
                Bounds resting = current;
                resting.center += shift;
                if (TowPoseClear(resting))
                {
                    settleY = transform.position.y + shift.y;
                    if (shift.y > 0f)
                        transform.position += shift;
                    return;
                }
            }

            if (!TowPoseClear(current) && TryTowPosition(HomePosition, current, seabed, out Vector3 fallback))
                transform.position = fallback;
            settleY = transform.position.y;
        }

        private bool TryTowPosition(Vector3 position, Bounds bounds, Seabed seabed, out Vector3 corrected)
        {
            bounds.center += position - transform.position;
            // Test the lifted pose before touching the Transform (it may hit a wreck overhang).
            Vector3 lift = Vector3.up * Mathf.Max(0f, TowSupportY(bounds, seabed) - bounds.min.y);
            bounds.center += lift;
            corrected = position + lift;
            return TowPoseClear(bounds);
        }

        private bool TowPoseClear(Bounds bounds)
        {
            foreach (Collider hit in Physics.OverlapBox(bounds.center, bounds.extents, Quaternion.identity,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (IsSolidSupport(hit))
                    return false;
            return true;
        }

        private float CentreSupportY(Bounds bounds, Seabed seabed)
        {
            // A bulkhead and its deck can share one mesh. A centre ray reaches the deck when a sweep
            // would first hit the wall beside the load.
            Vector3 origin = bounds.center + Vector3.up * 50f;
            int count;
            while ((count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, 250f, Physics.DefaultRaycastLayers,
                       QueryTriggerInteraction.Ignore)) == groundHits.Length)
                Array.Resize(ref groundHits, groundHits.Length * 2);

            float best = float.NegativeInfinity;
            float limit = bounds.min.y + 0.05f;
            for (int i = 0; i < count; i++)
            {
                RaycastHit contact = groundHits[i];
                Collider hit = contact.collider;
                if (contact.point.y <= limit && hit != body && hit is not TerrainCollider && hit is not CharacterController &&
                    !IsExcavationGround(hit, seabed) && hit.GetComponentInParent<SalvageObject>() == null)
                    best = Mathf.Max(best, contact.point.y);
            }
            return best;
        }

        private float SeabedSupportY(Bounds bounds, Seabed seabed) =>
            FootprintSupportY(bounds, seabed, includePlatforms: false);

        internal float TowSupportY(Bounds bounds, Seabed seabed, bool includePlatforms = false) =>
            FootprintSupportY(bounds, seabed, includePlatforms) + TowGroundClearance;

        private float FootprintSupportY(Bounds bounds, Seabed seabed, bool includePlatforms)
        {
            // Start above the load so the sweep also finds a cut rim already intersecting its footprint.
            const float halfThickness = 0.01f;
            float startY = Mathf.Max(bounds.max.y, waterSurfaceY) + 50f;
            float distance = Mathf.Max(250f, startY - bounds.min.y + 50f);
            Vector3 origin = new(bounds.center.x, startY + halfThickness, bounds.center.z);
            Vector3 halfExtents = new(bounds.extents.x, halfThickness, bounds.extents.z);
            int count = SweepDown(origin, halfExtents, distance);

            float best = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit contact = groundHits[i];
                if (contact.distance <= 0f)
                    continue;
                Collider hit = contact.collider;
                float y = startY - contact.distance;
                if (IsExcavationGround(hit, seabed) || hit is TerrainCollider ||
                    (includePlatforms && y <= bounds.min.y + 0.05f && IsSolidSupport(hit)))
                    best = Mathf.Max(best, y);
            }
            return best;
        }

        private int SweepDown(Vector3 origin, Vector3 halfExtents, float distance)
        {
            int count;
            while ((count = Physics.BoxCastNonAlloc(origin, halfExtents, Vector3.down, groundHits,
                       Quaternion.identity, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) ==
                   groundHits.Length)
                Array.Resize(ref groundHits, groundHits.Length * 2);
            return count;
        }

        private bool IsSolidSupport(Collider hit) => !hit.transform.IsChildOf(transform) &&
            hit is not CharacterController && hit.GetComponentInParent<SalvageObject>() == null;

        private static bool IsExcavationGround(Collider collider, Seabed seabed) =>
            ExcavationSite.OwnerOf(collider) != null || (seabed != null && seabed.IsTransition(collider));

        private void RefreshSocketVisuals(SalvageRecord record)
        {
            if (displayedAttachments == record.Attachments.Count)
                return;
            displayedAttachments = record.Attachments.Count;
            socketBalloons ??= new GameObject[definition.liftSockets.Length];
            for (int i = 0; i < socketBalloons.Length; i++)
            {
                LiftSocket socket = definition.liftSockets[i];
                bool filled = record.Attachments.ContainsKey(socket.id);
                if (readySocketMarkers != null && i < readySocketMarkers.Length && readySocketMarkers[i] != null)
                    readySocketMarkers[i].SetActive(!filled && !record.IsFloating);
                if (filledSocketMarkers != null && i < filledSocketMarkers.Length && filledSocketMarkers[i] != null)
                    filledSocketMarkers[i].SetActive(filled);
                if (filled && socketBalloons[i] == null)
                {
                    Vector3 offset = Vector3.up * 0.35f;
                    if (socketBalloons.Length > 1)
                        offset += Quaternion.Euler(socket.localEulerAngles) * Vector3.forward * 0.6f;
                    var anchor = new GameObject($"Lift socket {socket.id}").transform;
                    anchor.SetParent(transform, false);
                    anchor.localPosition = socket.localPosition;
                    socketBalloons[i] = CreateBalloon(anchor, offset);
                }
                if (socketBalloons[i] != null)
                    socketBalloons[i].SetActive(filled);
            }
        }

        private bool RecoverStrandedLoad(SalvageRecord record)
        {
            Vector3 position = transform.position;
            bool outside = !float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z) ||
                position.y < HomePosition.y - 4f || position.y > waterSurfaceY + 1f ||
                (recoveryBoundary != null && !recoveryBoundary.Contains(position, 1f));
            if (!outside)
            {
                if (Time.time < nextRecoveryCheck)
                    return false;
                nextRecoveryCheck = Time.time + 1f;
                Physics.SyncTransforms();
                if (TowPoseClear(body.bounds))
                    return false;
            }

            foreach (SalvageCarrier carrier in world.Carriers)
                if (carrier.Held == this)
                    carrier.Release();
            Vector2 recovery = recoveryBoundary != null ? surfaceRecoveryPoint : new Vector2(HomePosition.x, HomePosition.z);
            transform.position = new Vector3(recovery.x, SurfaceRestY, recovery.y);
            followVelocity = Vector3.zero;
            if (record.Status == SalvageStatus.Lifting)
                world.Authority.MarkSurfaced(salvageId);
            return true;
        }

        private GameObject CreateBalloon(Transform socketAnchor = null, Vector3 offset = default)
        {
            Transform parent = socketAnchor != null ? socketAnchor : transform;
            if (balloonPrefab != null)
            {
                GameObject bag = Instantiate(balloonPrefab, parent);
                bag.name = "Lift Balloon";
                bag.transform.localPosition = socketAnchor != null ? offset :
                    Vector3.up * (body.bounds.max.y - transform.position.y + 0.35f);
                return bag;
            }
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Lift Balloon";
            Destroy(sphere.GetComponent<Collider>());
            sphere.transform.SetParent(parent, false);
            sphere.transform.localPosition = socketAnchor != null ? offset + Vector3.up * 0.85f :
                Vector3.up * (body.bounds.extents.y / Mathf.Max(0.01f, transform.lossyScale.y) + 1.2f);
            sphere.transform.localScale = new Vector3(1.4f, 1.8f, 1.4f) / Mathf.Max(0.01f, transform.lossyScale.x);
            Renderer renderer = sphere.GetComponent<Renderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader != null)
                renderer.material = new Material(shader) { color = new Color(0.95f, 0.62f, 0.12f) };
            return sphere;
        }
    }
}
