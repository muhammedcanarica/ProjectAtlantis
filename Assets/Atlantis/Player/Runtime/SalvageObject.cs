using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [RequireComponent(typeof(Collider))]
    public sealed class SalvageObject : MonoBehaviour, IInteractable
    {
        private const float TowGroundClearance = 0.035f;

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

        // Visual hook: a load let go by its carriers has settled on the seabed.
        public static event Action<SalvageObject> Landed;
        private bool droppedFromHands;
        internal bool PulledByMagnet { get; set; }
        internal bool TowedPositionChanged { get; set; }

        private Collider body;
        private SalvageWorld world;
        private Vector3 followVelocity;
        private float? settleY;
        private SalvageStatus lastStatus = SalvageStatus.InWorld;
        private GameObject balloon;
        private RaycastHit[] groundHits = new RaycastHit[16];

        public SalvageDefinition Definition => definition;
        public string SalvageId => salvageId;
        // Renewable loot created by a SalvageSpawnPoint; its point, not the recovered-id list, persists it.
        public bool Spawned { get; internal set; }
        public Vector3 HomePosition { get; private set; }
        public float SurfaceRestY => waterSurfaceY - floatDepth;
        public bool Towable => towable && definition != null && definition.weightClass >= SalvageWeightClass.Heavy;
        public CuttableBarrier AccessBarrier => accessBarrier;
        public bool AccessBlocked => accessBarrier != null && !accessBarrier.Opened;
        internal Bounds Footprint => body.bounds;

        private SalvageRecord Record => world != null ? world.Authority.Get(salvageId) : null;

        public string InfoText
        {
            get
            {
                string story = definition.isStoryItem ? "\nHikâye eşyası — satılamaz" : string.Empty;
                return $"{definition.displayName.ToUpperInvariant()}\nAğırlık: {definition.weightKg:0.#} kg\n" +
                    $"Tahmini değer: {definition.baseValue}\nGerekli ekipman: {definition.EquipmentHint}{story}";
            }
        }

        private void Awake()
        {
            body = GetComponent<Collider>();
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
            if (Towable)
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

            transform.position = position;
            if (Blocked(seabed))
            {
                transform.position = HomePosition;
                Physics.SyncTransforms();
            }
            Bounds bounds = body.bounds;
            float support = ExcavationSupportY(bounds, seabed);
            if (support > bounds.min.y)
                transform.position += Vector3.up * (support - bounds.min.y);
        }

        private bool Blocked(Seabed seabed)
        {
            Collider body = GetComponent<Collider>();
            if (body == null)
                return false;
            Physics.SyncTransforms();
            Bounds bounds = body.bounds;
            foreach (Collider hit in Physics.OverlapBox(bounds.center, bounds.extents * 0.85f, Quaternion.identity, ~0,
                         QueryTriggerInteraction.Ignore))
                if (hit != body && hit is not TerrainCollider && !IsExcavationGround(hit, seabed) &&
                    hit.GetComponent<CharacterController>() == null &&
                    hit.GetComponentInParent<SalvageObject>() == null)
                    return true;
            return false;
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

        public string GetPrompt(PlayerInventory inventory)
        {
            SalvageRecord record = Record;
            if (!isActiveAndEnabled || AccessBlocked || record == null || record.IsGone || inventory == null)
                return string.Empty;
            if (record.TowOwner != null)
                return "Vinç halatı bağlı";

            inventory.TryGetComponent(out SalvageCarrier carrier);
            return ActionText(record, carrier, definition);
        }

        public static string ActionText(SalvageRecord record, SalvageCarrier carrier, SalvageDefinition definition)
        {
            string name = definition.displayName;
            bool holding = carrier != null && carrier.Held != null && carrier.Held.SalvageId == record.Id;
            if (holding)
                return record.Status == SalvageStatus.Held ? $"Bırak ({name}) — ikinci dalgıç bekleniyor" : $"Bırak ({name})";
            if ((record.Methods & SalvageTransport.Inventory) != 0)
                return $"Topla: {name}";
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
            ((record.Methods & (SalvageTransport.Carry | SalvageTransport.CoopCarry)) == 0 ||
                carrier?.BalloonCapacityKg >= record.RequiredLiftKg);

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
                    return (record.Methods & SalvageTransport.Balloon) != 0 && carrier.BalloonCapacityKg <= 0f
                        ? "Önce kaldırma balonu al"
                        : "Yetersiz kaldırma kapasitesi";
                case SalvageResult.AlreadyHolding:
                    return "Elin dolu — önce taşıdığını bırak";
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

            if (record.Status != lastStatus)
                OnStatusChanged(record.Status);

            float dt = Time.deltaTime;
            switch (record.Status)
            {
                case SalvageStatus.Carried:
                    Vector3 target = CarrierCenter(record);
                    transform.position = Vector3.SmoothDamp(transform.position, target, ref followVelocity,
                        followSmoothTime, 8f, dt);
                    break;
                case SalvageStatus.Lifting:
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
            bool floating = status == SalvageStatus.Lifting || status == SalvageStatus.Surfaced ||
                (status == SalvageStatus.Carried && Record?.BalloonCapacityKg > 0f);
            if (floating && balloon == null)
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
            if (record.BalloonCapacityKg > 0f)
                center.y = SurfaceRestY;
            return center;
        }

        private void Settle(float dt)
        {
            if (Towable && settleY == null)
                PrepareTowRest();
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
            float support = Mathf.Max(CentreSupportY(bounds, seabed), ExcavationSupportY(bounds, seabed));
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
                if (contact.point.y <= limit && hit != body && hit is not CharacterController &&
                    !IsExcavationGround(hit, seabed) && hit.GetComponentInParent<SalvageObject>() == null)
                    best = Mathf.Max(best, contact.point.y);
            }
            return best;
        }

        private float ExcavationSupportY(Bounds bounds, Seabed seabed) =>
            FootprintSupportY(bounds, seabed, includeTerrain: false, includePlatforms: false);

        internal float TowSupportY(Bounds bounds, Seabed seabed, bool includePlatforms = false) =>
            FootprintSupportY(bounds, seabed, includeTerrain: true, includePlatforms: includePlatforms) + TowGroundClearance;

        private float FootprintSupportY(Bounds bounds, Seabed seabed, bool includeTerrain, bool includePlatforms)
        {
            // Start above the load so the sweep also finds a cut rim already intersecting its footprint.
            const float halfThickness = 0.01f;
            float startY = bounds.max.y + 50f;
            if (includeTerrain)
                startY = Mathf.Max(startY, waterSurfaceY + 50f);
            float distance = includeTerrain ? Mathf.Max(250f, startY - bounds.min.y + 50f) : 250f;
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
                if (IsExcavationGround(hit, seabed) || (includeTerrain && hit is TerrainCollider) ||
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

        private GameObject CreateBalloon()
        {
            if (balloonPrefab != null)
            {
                GameObject bag = Instantiate(balloonPrefab, transform);
                bag.name = "Lift Balloon";
                bag.transform.localPosition = Vector3.up * (body.bounds.max.y - transform.position.y + 0.35f);
                return bag;
            }
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Lift Balloon";
            Destroy(sphere.GetComponent<Collider>());
            sphere.transform.SetParent(transform, false);
            sphere.transform.localPosition = Vector3.up * (body.bounds.extents.y / Mathf.Max(0.01f, transform.lossyScale.y) + 1.2f);
            sphere.transform.localScale = new Vector3(1.4f, 1.8f, 1.4f) / Mathf.Max(0.01f, transform.lossyScale.x);
            Renderer renderer = sphere.GetComponent<Renderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader != null)
                renderer.material = new Material(shader) { color = new Color(0.95f, 0.62f, 0.12f) };
            return sphere;
        }
    }
}
