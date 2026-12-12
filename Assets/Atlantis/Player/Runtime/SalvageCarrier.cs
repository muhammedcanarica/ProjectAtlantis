using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    // One diver's salvage hands: lift capacity, hold point, balloon slot and safe release on death or leave.
    public sealed class SalvageCarrier : MonoBehaviour
    {
        [Tooltip("Fallback when the content has no carry upgrade; otherwise the owned upgrade level sets it.")]
        [SerializeField, Min(1f)] private float liftCapacityKg = 50f;
        [SerializeField, Min(0.5f)] private float holdDistance = 1.8f;
        [SerializeField, Range(0.1f, 1f)] private float heaviestSpeedFactor = 0.45f;
        [SerializeField, Min(0.5f)] private float maxGripDistance = 4f;

        private PlayerInteractor interactor;
        private PlayerSwimController swim;
        private PlayerVitals vitals;
        private PlayerInventory inventory;
        private Transform view;
        private OperationEconomy economy;
        private Vector3? swimStart;

        public string PlayerId { get; private set; }
        public float LiftCapacityKg => liftCapacityKg;
        public float BalloonCapacityKg { get; private set; }
        // Balloon size the team owns; the boat rack hands out one balloon of this size.
        public float OwnedBalloonKg { get; private set; }
        public SalvageObject Held { get; private set; }

        public Vector3 HoldPoint
        {
            get
            {
                Transform origin = view != null ? view : transform;
                // Held below eye level so a chest or girder never blocks the middle of the view.
                return origin.position + origin.forward * holdDistance - Vector3.up * 0.85f;
            }
        }

        private void Awake()
        {
            PlayerId = "player." + GetEntityId();
            interactor = GetComponent<PlayerInteractor>();
            swim = GetComponent<PlayerSwimController>();
            vitals = GetComponent<PlayerVitals>();
            inventory = GetComponent<PlayerInventory>();
            Camera camera = GetComponentInChildren<Camera>();
            view = camera != null ? camera.transform : null;
        }

        private void OnEnable()
        {
            if (vitals != null)
                vitals.Died += LeaveSalvage;
            SalvageWorld.Find(gameObject.scene)?.Join(this);
            economy = SalvageWorld.Find(gameObject.scene)?.Economy;
            if (economy != null)
                economy.Changed += ApplyUpgrades;
        }

        private void Start() => ApplyUpgrades();

        // Applies the team's upgrade levels. Bag and oxygen only ever grow, so crafted upgrades are kept.
        public void ApplyUpgrades()
        {
            GameContent content = inventory != null ? inventory.Content : null;
            if (economy == null || content == null)
                return;

            liftCapacityKg = Mathf.Max(1f, Value(content, UpgradeStat.CarryCapacity, liftCapacityKg));
            OwnedBalloonKg = Value(content, UpgradeStat.BalloonCapacity, 0f);
            if (swim != null)
                swim.UpgradeSpeedMultiplier = Value(content, UpgradeStat.SwimSpeed, 1f);
            if (inventory.State != null)
                inventory.State.Bag.Capacity = Mathf.Max(inventory.State.Bag.Capacity,
                    Mathf.RoundToInt(Value(content, UpgradeStat.BagCapacity, 0f)));
            float oxygen = Value(content, UpgradeStat.OxygenCapacity, 0f);
            float safeDepth = Value(content, UpgradeStat.SafeDepth, 0f);
            if (vitals != null && vitals.Vitals != null &&
                (oxygen > vitals.Vitals.OxygenCapacity || safeDepth > vitals.Vitals.SafeDepth))
                vitals.Vitals.ApplyDepthTier(Mathf.Max(oxygen, vitals.Vitals.OxygenCapacity),
                    Mathf.Max(safeDepth, vitals.Vitals.SafeDepth));
        }

        private float Value(GameContent content, UpgradeStat stat, float fallback) =>
            content.UpgradeValue(economy, stat, fallback);

        // Disable/destroy stands in for a disconnect: nothing may stay locked to this diver.
        private void OnDisable()
        {
            if (vitals != null)
                vitals.Died -= LeaveSalvage;
            if (economy != null)
                economy.Changed -= ApplyUpgrades;
            SalvageWorld.Find(gameObject.scene)?.Leave(this);
            LeaveSalvage();
        }

        private void Update()
        {
            if (!GameplayRules.LegacySystems)
                return;
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            // First goal: swim a few metres. Only movement made with swim input counts, so a save-load
            // reposition or a respawn never completes it.
            if (world != null && inventory != null && swim != null && !world.Goals.IsDone("swim"))
            {
                if (swim.MoveInput.sqrMagnitude <= 0f && Mathf.Approximately(swim.VerticalInput, 0f))
                    swimStart = null;
                else
                {
                    swimStart ??= transform.position;
                    if ((transform.position - swimStart.Value).sqrMagnitude > 9f)
                        world.Goals.Mark("swim");
                }
            }
            SalvageRecord record = Held != null && world != null ? world.Authority.Get(Held.SalvageId) : null;
            if (Held != null && (record == null || world.Authority.HeldObject(PlayerId) != Held.SalvageId))
            {
                // The authority dropped the grip (delivery, balloon, another rule); mirror it locally.
                ClearHeld();
                record = null;
            }

            if (record != null && record.Status == SalvageStatus.Held &&
                (Held.transform.position - transform.position).sqrMagnitude > maxGripDistance * maxGripDistance)
            {
                // Waiting for a partner but swam away: let go instead of leaving a dangling grip.
                Release();
                Report("Yük bırakıldı");
                record = null;
            }

            if (swim != null)
                swim.SpeedMultiplier = record != null && record.Status == SalvageStatus.Carried
                    ? SpeedFactor(record.EffectiveLoadKg / Mathf.Max(1, record.Carriers.Count), liftCapacityKg,
                        heaviestSpeedFactor)
                    : 1f;
        }

        public static float SpeedFactor(float loadShareKg, float capacityKg, float heaviest) =>
            Mathf.Lerp(1f, heaviest, Mathf.Clamp01(loadShareKg / Mathf.Max(0.01f, capacityKg)));

        public void GiveBalloon(float capacityKg)
        {
            BalloonCapacityKg = Mathf.Max(0f, capacityKg);
            Report($"Kaldırma balonu alındı ({BalloonCapacityKg:0} kg)");
        }

        public SalvageResult TryGrab(SalvageObject item)
        {
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            if (world == null || item == null)
                return SalvageResult.UnknownObject;
            if (item.AccessBlocked || item.NeedsExcavation)
                return SalvageResult.Unavailable;

            SalvageResult result = world.Authority.TryGrab(PlayerId, item.SalvageId, liftCapacityKg);
            if (result == SalvageResult.Success)
            {
                Held = item;
                world.Goals.Mark("carry");
                if (interactor != null)
                    interactor.Override = item;
            }
            return result;
        }

        public SalvageResult TryAttachBalloon(SalvageObject item, string socketId = null)
        {
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            if (world == null || item == null)
                return SalvageResult.UnknownObject;
            if (item.AccessBlocked || item.NeedsExcavation)
                return SalvageResult.Unavailable;
            if (BalloonCapacityKg <= 0f)
                return SalvageResult.InsufficientCapacity;

            socketId ??= item.SelectFreeSocket();
            SalvageResult result = world.Authority.TryAttachBalloon(PlayerId, item.SalvageId, BalloonCapacityKg, socketId);
            if (result == SalvageResult.Success)
            {
                BalloonCapacityKg = 0f;
                if (item.HasLiftSockets)
                    inventory?.RequestSave();
            }
            return result;
        }

        public void Release()
        {
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            world?.Authority.Release(PlayerId);
            ClearHeld();
        }

        public void Report(string message)
        {
            if (inventory != null)
                inventory.Report(message);
        }

        private void LeaveSalvage()
        {
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            world?.Authority.PlayerLeft(PlayerId);
            ClearHeld();
        }

        private void ClearHeld()
        {
            if (interactor != null && Held != null && ReferenceEquals(interactor.Override, Held))
                interactor.Override = null;
            Held = null;
            if (swim != null)
                swim.SpeedMultiplier = 1f;
        }
    }
}
