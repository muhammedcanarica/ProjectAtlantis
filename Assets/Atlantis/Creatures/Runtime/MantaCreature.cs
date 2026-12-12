using System;
using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Atlantis.Creatures
{
    [DefaultExecutionOrder(50)]
    [RequireComponent(typeof(CharacterController))]
    public sealed class MantaCreature : MonoBehaviour, IInteractable
    {
        [SerializeField] private string creatureId;
        [SerializeField] private CreatureDefinition definition;
        [SerializeField] private GameContent content;
        [SerializeField] private WaypointRoute route;
        [SerializeField] private Transform seat;
        [SerializeField, Min(0.01f)] private float mountAcceleration = 6f;
        [SerializeField, Min(0.01f)] private float mountDeceleration = 5f;
        [SerializeField, Min(0f)] private float dismountDistance = 2.5f;

        private CharacterController controller;
        private Vector3 homePosition;
        private int waypointIndex;
        private float bestWaypointDistance = float.PositiveInfinity;
        private float timeWithoutProgress;

        private PlayerInventory bondingPlayer;
        private PlayerInputReader bondingReader;
        private bool[] parasiteTargets;
        private bool[] cleanedTargets;

        private PlayerInventory rider;
        private PlayerInteractor riderInteractor;
        private PlayerSwimController riderSwim;
        private CharacterController riderController;
        private PlayerVitals riderVitals;
        private WorldBoundary riderBoundary;
        private Vector3 mountVelocity;
        private float mountSpeed;

        public CreatureState State { get; private set; }
        public BondingSession Bonding { get; private set; }
        public bool IsMounted => rider != null;
        public string EquipmentSlot => definition != null ? definition.requiredMountItemId : null;

        public void ApplySavedState(PlayerInventory player, CreatureSaveData saved)
        {
            if (string.IsNullOrEmpty(saved.ownerId))
                return;

            State.Bond(OwnerId(player));
            foreach (string item in saved.equipped)
                State.TryEquip(item, player.State.Equipment);
        }
        public float CurrentSpeed { get; private set; }

        private void Awake()
        {
            homePosition = transform.position;
            controller = GetComponent<CharacterController>();
            controller.minMoveDistance = 0f;
            State = new CreatureState(creatureId);
            if (definition != null)
                Bonding = new BondingSession(definition.bondSteps, definition.bondTimeout, definition.retryCooldown);
            if (!GameplayRules.LegacySystems)
                gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!ReferenceEquals(rider, null))
            {
                if (rider == null || !rider.isActiveAndEnabled || !controller.enabled)
                    ReleaseRider();
                else
                    MoveWithRider();
                return;
            }

            if (!ReferenceEquals(bondingPlayer, null))
            {
                if (bondingPlayer == null || !bondingPlayer.isActiveAndEnabled)
                {
                    CloseBonding();
                    return;
                }

                Bonding.Update(Time.timeAsDouble);
                FinishBonding();
                return;
            }

            if (definition != null && !State.IsBonded && controller.enabled)
                Wander();
        }

        private void LateUpdate()
        {
            if (rider != null)
                rider.transform.position = seat.position;
        }

        private void OnDisable()
        {
            CloseBonding();
            ReleaseRider();
        }

        public string GetPrompt(PlayerInventory inventory)
        {
            if (definition == null || State == null)
                return string.Empty;
            if (rider != null)
                return rider == inventory ? $"İn · Vatoz — hız {CurrentSpeed:0.0} m/sn" : "Koltuk dolu";
            if (Bonding.State == BondingState.Active)
                return "Bağ kuruluyor";
            if (!State.IsBonded)
            {
                double remaining = Bonding.CooldownRemaining(Time.timeAsDouble);
                return remaining > 0 ? RetryMessage(remaining) : "Vatozla bağ kur";
            }
            if (inventory != null && State.OwnerId != OwnerId(inventory))
                return "Vatoz başka bir oyuncuya bağlı";

            return State.Equipped.Contains(definition.requiredMountItemId) ? "Vatoza bin" : "Eyer tak";
        }

        public void Interact(PlayerInventory inventory)
        {
            if (inventory == null || !inventory.isActiveAndEnabled || !isActiveAndEnabled || definition == null)
                return;

            if (rider == inventory)
            {
                TryDismount();
                return;
            }

            if (rider != null || Bonding.State == BondingState.Active)
            {
                inventory.Report(rider != null ? "Koltuk dolu" : "Vatozla bağ kuruluyor");
                return;
            }

            if (!inventory.TryGetComponent(out PlayerVitals vitals) || !vitals.isActiveAndEnabled ||
                vitals.Vitals == null || vitals.Vitals.IsDead ||
                !inventory.TryGetComponent(out PlayerSwimController swim) || !swim.isActiveAndEnabled ||
                !inventory.TryGetComponent(out CharacterController playerController) || !playerController.enabled ||
                !inventory.TryGetComponent(out PlayerInteractor interactor) || !interactor.isActiveAndEnabled ||
                interactor.Override != null || !controller.enabled || !interactor.IsInRange(controller))
            {
                inventory.Report("Vatozla şu anda etkileşime girilemez");
                return;
            }

            if (!State.IsBonded)
            {
                if (inventory.TryGetComponent(out PlayerInputReader reader) && reader.isActiveAndEnabled)
                    OpenBonding(inventory, reader);
                return;
            }

            if (State.OwnerId != OwnerId(inventory))
            {
                inventory.Report("Vatoz başka bir oyuncuya bağlı");
                return;
            }

            if (!State.Equipped.Contains(definition.requiredMountItemId))
            {
                EquipSaddle(inventory);
                return;
            }

            ItemDefinition saddle = content != null ? content.FindItem(definition.requiredMountItemId) : null;
            if (seat == null || saddle == null || !float.IsFinite(saddle.mountSpeed) || saddle.mountSpeed <= 0f)
            {
                inventory.Report("Binek bilgisi eksik");
                return;
            }

            Physics.SyncTransforms();
            GetPlayerCapsule(playerController, seat.position, out Vector3 bottom, out Vector3 top, out float radius);
            if (!IsCapsuleClear(bottom, top, radius, playerController.transform))
            {
                inventory.Report("Burada binilemez");
                return;
            }

            rider = inventory;
            riderInteractor = interactor;
            riderSwim = swim;
            riderController = playerController;
            riderVitals = vitals;
            riderBoundary = inventory.GetComponent<WorldBoundary>();
            mountSpeed = saddle.mountSpeed;
            riderVitals.Died += ReleaseRider;
            riderVitals.Respawned += ReleaseRider;
            riderVitals.ReturnedToCheckpoint += ReturnMountHome;
            riderSwim.enabled = false;
            riderController.enabled = false;
            riderInteractor.Override = this;
            rider.transform.position = seat.position;
            inventory.CompleteTutorial("mount");
        }

        private static string OwnerId(PlayerInventory player) => player.GetEntityId().ToString();

        private void EquipSaddle(PlayerInventory inventory)
        {
            string itemId = definition.requiredMountItemId;
            if (!inventory.State.Equipment.Contains(itemId))
            {
                inventory.Report("Eyer gerekli");
                return;
            }

            foreach (MantaCreature manta in FindObjectsByType<MantaCreature>(FindObjectsInactive.Include,
                FindObjectsSortMode.None))
            {
                if (manta != this && manta.State?.OwnerId == State.OwnerId && manta.State.Equipped.Contains(itemId))
                {
                    inventory.Report("Eyer başka bir vatoza takılı");
                    return;
                }
            }

            if (State.TryEquip(itemId, inventory.State.Equipment))
            {
                inventory.Report("Eyer takıldı");
                inventory.CompleteTutorial("equip_saddle");
                inventory.RequestSave();
            }
        }

        private void OpenBonding(PlayerInventory inventory, PlayerInputReader reader)
        {
            if (reader.HasMenu)
                return;

            double now = Time.timeAsDouble;
            if (!Bonding.TryStart(now))
            {
                inventory.Report(RetryMessage(Bonding.CooldownRemaining(now)));
                return;
            }

            int parasiteCount = Mathf.Max(1, definition.bondSteps);
            parasiteTargets = new bool[parasiteCount + 2];
            cleanedTargets = new bool[parasiteTargets.Length];
            for (int i = 0; i < parasiteCount; i++)
                parasiteTargets[i] = true;
            for (int i = parasiteTargets.Length - 1; i > 0; i--)
            {
                int other = Random.Range(0, i + 1);
                (parasiteTargets[i], parasiteTargets[other]) = (parasiteTargets[other], parasiteTargets[i]);
            }

            if (!reader.TryOpenMenu(PlayerMenu.MantaBond, parasiteTargets.Length, SelectParasite, ClearBonding, isMiniGame: true))
            {
                Bonding.Cancel();
                return;
            }
            bondingPlayer = inventory;
            bondingReader = reader;
        }

        private void FinishBonding()
        {
            if (Bonding.State == BondingState.Succeeded)
            {
                State.Bond(OwnerId(bondingPlayer));
                bondingPlayer.CompleteTutorial("manta");
                bondingPlayer.Report("Vatozla bağ kuruldu");
                bondingPlayer.RequestSave();
                CloseBonding();
            }
            else if (Bonding.State == BondingState.Failed)
            {
                bondingPlayer.Report("Bağ kurulamadı. " + RetryMessage(Bonding.CooldownRemaining(Time.timeAsDouble)));
                CloseBonding();
            }
        }

        private static string RetryMessage(double remaining) =>
            $"Tekrar denemek için {Math.Ceiling(remaining):0} sn bekle";

        private void CloseBonding() => bondingReader?.CloseMenu(PlayerMenu.MantaBond);

        private void ClearBonding()
        {
            Bonding.Cancel();
            bondingPlayer = null;
            bondingReader = null;
        }

        private void SelectParasite(int index)
        {
            if (bondingPlayer == null || cleanedTargets[index])
                return;

            if (Bonding.Submit(index, parasiteTargets[index], Time.timeAsDouble))
                cleanedTargets[index] = parasiteTargets[index];
            FinishBonding();
        }

        private void OnGUI()
        {
            if (bondingPlayer == null || bondingReader.Menu != PlayerMenu.MantaBond)
                return;

            float scale = Mathf.Max(0.6f, Screen.height / 1080f);
            float width = Mathf.Min(460f * scale, Screen.width - 24f);
            float rowHeight = 36f * scale;
            float height = (parasiteTargets.Length + 4) * rowHeight;
            Rect panel = new((Screen.width - width) / 2f, (Screen.height - height) / 2f, width, height);
            GUI.Box(panel, "Vatozla bağ kur");
            GUI.Label(new Rect(panel.x + 12f, panel.y + rowHeight, width - 24f, rowHeight),
                $"Parazit {Bonding.Progress}/{parasiteTargets.Length - 2}    " +
                $"Kalan süre {Math.Ceiling(Bonding.TimeRemaining(Time.timeAsDouble)):0} sn");

            for (int i = 0; i < parasiteTargets.Length; i++)
            {
                Rect button = new(panel.x + 12f, panel.y + (i + 2) * rowHeight, width - 24f, rowHeight - 4f);
                if (cleanedTargets[i])
                {
                    GUI.Label(button, "Temizlendi");
                    continue;
                }

                if (!GUI.Button(button, bondingReader.RowLabel(i, parasiteTargets[i] ? "Paraziti temizle" : "Hassas nokta")))
                    continue;

                bondingReader.NotePointerInput();
                SelectParasite(i);
                return;
            }

            GUI.Label(new Rect(panel.x + 12f, panel.yMax - rowHeight, width - 24f, rowHeight),
                bondingReader.Hint("Esc", "B") + " İptal");
        }

        private void Wander()
        {
            Transform[] points = route != null ? route.points : null;
            if (points == null || points.Length == 0 || Time.deltaTime <= 0f)
                return;

            Transform target = points[waypointIndex % points.Length];
            if (target == null)
            {
                AdvanceWaypoint(points.Length);
                return;
            }

            Vector3 offset = target.position - transform.position;
            float distance = offset.magnitude;
            if (distance <= definition.arriveDistance)
            {
                AdvanceWaypoint(points.Length);
                return;
            }

            if (distance < bestWaypointDistance - 0.01f)
            {
                bestWaypointDistance = distance;
                timeWithoutProgress = 0f;
            }
            else if ((timeWithoutProgress += Time.deltaTime) >= 2f)
            {
                AdvanceWaypoint(points.Length);
                return;
            }

            TurnTowards(offset);
            controller.Move(Vector3.ClampMagnitude(offset, definition.wanderSpeed * Time.deltaTime));
        }

        private void AdvanceWaypoint(int count)
        {
            waypointIndex = (waypointIndex + 1) % count;
            bestWaypointDistance = float.PositiveInfinity;
            timeWithoutProgress = 0f;
        }

        private void MoveWithRider()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
                return;

            Vector3 desired = SwimMath.DesiredVelocity(riderSwim.MoveInput, riderSwim.VerticalInput,
                rider.transform.eulerAngles.y, mountSpeed);
            mountVelocity = SwimMath.StepVelocity(mountVelocity, desired, mountAcceleration, mountDeceleration, deltaTime);
            Vector3 start = transform.position;
            controller.Move(mountVelocity * deltaTime);
            Vector3 displacement = transform.position - start;
            CurrentSpeed = displacement.magnitude / deltaTime;
            TurnTowards(displacement);
            rider.transform.position = seat.position;
        }

        private void TurnTowards(Vector3 direction)
        {
            Vector3 horizontal = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (horizontal.sqrMagnitude > 0.000001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(horizontal),
                    definition.turnSpeedDegrees * Time.deltaTime);
        }

        private void TryDismount()
        {
            if (riderBoundary != null && !riderBoundary.Contains(transform.position, controller.radius))
            {
                rider.Report("İnmek için bölge sınırının içine dön");
                return;
            }

            Physics.SyncTransforms();
            Vector3 origin = seat.position;
            Vector3[] candidates =
            {
                origin + Vector3.up * dismountDistance,
                origin - transform.right * dismountDistance,
                origin + transform.right * dismountDistance,
                origin - transform.forward * dismountDistance
            };

            foreach (Vector3 position in candidates)
            {
                if (!CanDismountAt(origin, position))
                    continue;

                rider.transform.position = position;
                rider.CompleteTutorial("dismount");
                ReleaseRider();
                return;
            }

            rider.Report("Burada inilemez");
        }

        private bool CanDismountAt(Vector3 origin, Vector3 position)
        {
            GetPlayerCapsule(riderController, origin, out Vector3 bottom, out Vector3 top, out float radius);
            Vector3 offset = position - origin;
            Transform player = rider.transform;
            float highestPoint = Mathf.Max(bottom.y, top.y) + offset.y + radius;
            if ((riderBoundary != null && !riderBoundary.Contains(position, radius)) ||
                highestPoint > riderVitals.Vitals.Settings.waterSurfaceY ||
                !IsCapsuleClear(bottom + offset, top + offset, radius, player))
                return false;

            float distance = offset.magnitude;
            if (distance <= 0f)
                return false;

            RaycastHit[] hits = Physics.CapsuleCastAll(bottom, top, radius, offset / distance, distance,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            foreach (RaycastHit hit in hits)
            {
                if (BlocksPlayerCapsule(hit.collider, player))
                    return false;
            }

            return true;
        }

        private static void GetPlayerCapsule(CharacterController playerController, Vector3 position,
            out Vector3 bottom, out Vector3 top, out float radius)
        {
            Transform player = playerController.transform;
            Vector3 scale = player.lossyScale;
            radius = playerController.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float halfHeight = playerController.height * Mathf.Abs(scale.y) * 0.5f;
            Vector3 axis = player.up * Mathf.Max(0f, halfHeight - radius);
            Vector3 center = position + player.TransformVector(playerController.center);
            bottom = center - axis;
            top = center + axis;
        }

        private bool IsCapsuleClear(Vector3 bottom, Vector3 top, float radius, Transform player)
        {
            Collider[] hits = Physics.OverlapCapsule(bottom, top, radius,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            foreach (Collider hit in hits)
            {
                if (BlocksPlayerCapsule(hit, player))
                    return false;
            }

            return true;
        }

        private bool BlocksPlayerCapsule(Collider hit, Transform player) =>
            hit != controller && !hit.transform.IsChildOf(player);

        private void ReturnMountHome()
        {
            MoveToHome();
            ReleaseRider();
        }

        private void MoveToHome()
        {
            bool wasEnabled = controller.enabled;
            controller.enabled = false;
            transform.position = homePosition;
            controller.enabled = wasEnabled;
        }

        private void ReleaseRider()
        {
            if (ReferenceEquals(rider, null))
                return;

            if (riderBoundary != null && !riderBoundary.Contains(transform.position))
                MoveToHome();

            if (riderVitals != null)
            {
                riderVitals.Died -= ReleaseRider;
                riderVitals.Respawned -= ReleaseRider;
                riderVitals.ReturnedToCheckpoint -= ReturnMountHome;
            }
            if (riderInteractor != null && ReferenceEquals(riderInteractor.Override, this))
                riderInteractor.Override = null;
            if (riderController != null)
                riderController.enabled = true;
            if (riderSwim != null)
            {
                riderSwim.MoveInput = Vector2.zero;
                riderSwim.VerticalInput = 0f;
                riderSwim.SprintInput = false;
                riderSwim.enabled = true;
            }

            rider = null;
            riderInteractor = null;
            riderController = null;
            riderSwim = null;
            riderVitals = null;
            riderBoundary = null;
            mountVelocity = Vector3.zero;
            CurrentSpeed = 0f;
        }
    }
}
