using System;
using System.Collections.Generic;
using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Creatures
{
    [DefaultExecutionOrder(50)]
    [RequireComponent(typeof(CharacterController))]
    public sealed class SharkCreature : MonoBehaviour, IInteractable
    {
        private const float TargetMargin = 0.5f;

        [SerializeField] private string creatureId;
        [SerializeField] private CreatureDefinition definition;
        [SerializeField] private GameContent content;
        [SerializeField] private WaypointRoute route;
        [SerializeField] private Transform homePoint;
        [SerializeField] private Material pulseMaterial;
        [SerializeField] private WorldBoundary worldBoundary;
        [SerializeField, Min(0f)] private float scanChargeSeconds = 1f;
        [SerializeField, Min(0f)] private float moveToRange = 40f;

        private static readonly Dictionary<PlayerInventory, SharkCreature> OwnedSharks = new();
        private static readonly (CreatureCommand Command, string Label)[] MenuCommands =
        {
            (CreatureCommand.Follow, "Takip et"),
            (CreatureCommand.Wait, "Bekle"),
            (CreatureCommand.MoveTo, "Hedefe git"),
            (CreatureCommand.Scan, "Sonar taraması"),
            (CreatureCommand.Return, "Geri dön")
        };

        private readonly RouteProgress routeProgress = new();
        private readonly List<SonarSignal> revealedSignals = new();
        private CharacterController controller;
        private int waypointIndex;
        private Vector3 spawnPosition;
        private Vector3 moveTarget;
        private Vector3 returnTarget;
        private bool returningToFallback;
        private Vector3 lastSafePosition;
        private Vector3 avoidanceDirection;
        private double avoidanceUntil;
        private Vector3? previousFollowTarget;
        private float followTargetShift;

        private PlayerInventory owner;
        private PlayerInputReader ownerReader;
        private PlayerVitals ownerVitals;
        private ItemDefinition sonarItem;
        private LineRenderer pulse;
        private double scanAt;
        private double pulseStartedAt;

        private PlayerInventory menuPlayer;
        private PlayerInputReader menuReader;
        private PlayerVitals menuVitals;
        private double feedingStartedAt;

        public CreatureState State { get; private set; }
        public BondingSession Bonding { get; private set; }
        public CreatureCommand CurrentCommand { get; private set; } = CreatureCommand.Follow;
        public SonarScanner Sonar { get; private set; }
        public IReadOnlyList<SonarSignal> RevealedSignals => revealedSignals;
        public bool HasSonar => Sonar != null;
        public string EquipmentSlot => definition != null ? definition.requiredEquipmentId : null;

        public void ApplySavedState(PlayerInventory player, CreatureSaveData saved)
        {
            if (string.IsNullOrEmpty(saved.ownerId))
                return;

            player.TryGetComponent(out PlayerInputReader reader);
            player.TryGetComponent(out PlayerVitals vitals);
            AssignOwner(player, reader, vitals);
            SetCommand(CreatureCommand.Wait);
            if (saved.equipped.Length == 1 && State.TryEquip(saved.equipped[0], player.State.Equipment))
                InstallSonar(content.FindItem(saved.equipped[0]));
        }

        private void AssignOwner(PlayerInventory player, PlayerInputReader reader, PlayerVitals vitals)
        {
            owner = player;
            ownerReader = reader;
            ownerVitals = vitals;
            State.Bond(owner.GetEntityId().ToString());
            OwnedSharks.Add(owner, this);
            if (isActiveAndEnabled)
                SubscribeToOwner();
        }

        private void InstallSonar(ItemDefinition item)
        {
            sonarItem = item;
            Sonar = new SonarScanner(item.sonarCooldown, item.signalDuration);
        }

        private Vector3 HomePosition => homePoint != null ? homePoint.position :
            route != null && route.points is { Length: > 0 } && route.points[0] != null
                ? route.points[0].position : spawnPosition;

        public static SharkCreature FindOwnedBy(PlayerInventory player) =>
            player != null && OwnedSharks.TryGetValue(player, out SharkCreature shark) && shark.isActiveAndEnabled
                ? shark : null;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            controller.minMoveDistance = 0f;
            spawnPosition = transform.position;
            lastSafePosition = HomePosition;
            State = new CreatureState(creatureId);
            if (definition != null)
                Bonding = new BondingSession(definition.bondSteps, definition.bondTimeout, definition.retryCooldown);
            if (!GameplayRules.LegacySystems)
                gameObject.SetActive(false);
        }

        private void OnEnable() => SubscribeToOwner();

        private void OnDisable()
        {
            UnsubscribeFromOwner();
            CloseMenu();
            if (CurrentCommand == CreatureCommand.Scan)
                SetCommand(CreatureCommand.Wait);
            if (pulse != null)
                pulse.enabled = false;
        }

        private void OnDestroy()
        {
            if (!ReferenceEquals(owner, null))
                OwnedSharks.Remove(owner);
            if (pulse != null)
                Destroy(pulse.gameObject);
        }

        private void Update()
        {
            double now = Time.timeAsDouble;
            UpdateMenu(now);
            UpdatePulse(now);
            if (definition == null || !controller.enabled)
                return;

            if (!State.IsBonded)
            {
                if (Bonding.State != BondingState.Active)
                    Wander(now);
                return;
            }

            switch (CurrentCommand)
            {
                case CreatureCommand.Follow:
                    if (owner != null && owner.isActiveAndEnabled)
                        Navigate(GetFollowTarget(owner), now);
                    else
                        BeginReturn();
                    break;
                case CreatureCommand.MoveTo:
                    Navigate(moveTarget, now);
                    break;
                case CreatureCommand.Scan:
                    if (now >= scanAt)
                        CompleteScan(now);
                    break;
                case CreatureCommand.Return:
                    Navigate(returnTarget, now);
                    break;
            }
        }

        public string GetPrompt(PlayerInventory player)
        {
            if (Bonding == null)
                return string.Empty;
            if (Bonding.State == BondingState.Active)
                return "Bağ kuruluyor";
            if (!State.IsBonded)
            {
                double remaining = Bonding.CooldownRemaining(Time.timeAsDouble);
                return remaining > 0 ? RetryMessage(remaining) : "Köpek balığıyla bağ kur";
            }
            if (!IsOwner(player))
                return "Köpek balığının sahibi var";
            return HasSonar ? "Canlı komutları" : "Sonar tak";
        }

        public void Interact(PlayerInventory player)
        {
            if (!isActiveAndEnabled || Bonding == null || player == null || !player.isActiveAndEnabled ||
                !player.TryGetComponent(out PlayerInteractor interactor) ||
                interactor.Override != null || !interactor.IsInRange(controller))
                return;

            if (!State.IsBonded)
            {
                StartBonding(player);
                return;
            }
            if (!IsOwner(player))
            {
                player.Report("Köpek balığının sahibi var");
                return;
            }
            if (HasSonar)
            {
                OpenCommandMenu();
                return;
            }

            ItemDefinition item = content != null ? content.FindItem(definition.requiredEquipmentId) : null;
            if (item == null || item.kind != ItemKind.Equipment || item.sonarRadius <= 0f ||
                !State.TryEquip(item.id, player.State.Equipment))
            {
                player.Report("Sonar gerekli");
                return;
            }

            InstallSonar(item);
            player.Report("Sonar takıldı");
            player.CompleteTutorial("equip_sonar");
            player.RequestSave();
        }

        public bool TryCommand(PlayerInventory player, CreatureCommand command)
        {
            if (!isActiveAndEnabled || !IsOwner(player) || !player.isActiveAndEnabled)
                return false;

            switch (command)
            {
                case CreatureCommand.MoveTo:
                    moveTarget = GetMoveTarget(player);
                    if (worldBoundary != null)
                        moveTarget = worldBoundary.ClampInside(moveTarget, controller.radius + TargetMargin);
                    break;
                case CreatureCommand.Scan:
                    if (!BeginScan(player))
                        return false;
                    player.CompleteTutorial("command");
                    return true;
                case CreatureCommand.Return:
                    BeginReturn();
                    player.CompleteTutorial("command");
                    return true;
                case CreatureCommand.Follow:
                case CreatureCommand.Wait:
                    break;
                default:
                    return false;
            }
            SetCommand(command);
            player.CompleteTutorial("command");
            return true;
        }

        public bool CancelTask(PlayerInventory player)
        {
            if (!isActiveAndEnabled || !IsOwner(player) || !player.isActiveAndEnabled ||
                CurrentCommand == CreatureCommand.Wait)
                return false;
            SetCommand(CreatureCommand.Wait);
            player.CompleteTutorial("command");
            return true;
        }

        private bool IsOwner(PlayerInventory player) =>
            player != null && State?.OwnerId == player.GetEntityId().ToString();

        private void SubscribeToOwner()
        {
            if (ownerReader != null)
            {
                ownerReader.CommandPressed += OpenCommandMenu;
                ownerReader.SonarPressed += ScanFromInput;
            }
            if (owner != null && owner.TryGetComponent(out DiverInstruments instruments))
                instruments.CompanionSonar = HandlesSonarKey;
            if (ownerVitals != null)
                ownerVitals.Died += OnOwnerDied;
        }

        private void UnsubscribeFromOwner()
        {
            if (ownerReader != null)
            {
                ownerReader.CommandPressed -= OpenCommandMenu;
                ownerReader.SonarPressed -= ScanFromInput;
            }
            if (owner != null && owner.TryGetComponent(out DiverInstruments instruments) &&
                instruments.CompanionSonar == (System.Func<bool>)HandlesSonarKey)
                instruments.CompanionSonar = null;
            if (ownerVitals != null)
                ownerVitals.Died -= OnOwnerDied;
        }

        private void OpenCommandMenu()
        {
            if (IsOwner(owner))
                TryOpenMenu(owner);
        }

        // One sonar key, one sonar: a sonar-equipped shark close to its owner takes the key, otherwise the diver's
        // hand sonar does (DiverInstruments asks this same rule).
        private const float CompanionSonarDistance = 30f;

        private bool HandlesSonarKey() => HasSonar && IsOwner(owner) && isActiveAndEnabled &&
            (owner.transform.position - transform.position).sqrMagnitude <= CompanionSonarDistance * CompanionSonarDistance;

        private void ScanFromInput()
        {
            if (HandlesSonarKey())
                TryCommand(owner, CreatureCommand.Scan);
        }

        private void OnOwnerDied()
        {
            CloseMenu();
            BeginReturn();
        }

        private void StartBonding(PlayerInventory player)
        {
            if (OwnedSharks.ContainsKey(player))
            {
                player.Report("Zaten bir köpek balığı yardımcın var");
                return;
            }

            double now = Time.timeAsDouble;
            double cooldown = Bonding.CooldownRemaining(now);
            if (cooldown > 0)
            {
                player.Report(RetryMessage(cooldown));
                return;
            }
            if (Bonding.State == BondingState.Active || !TryOpenMenu(player))
                return;
            if (!Bonding.TryStart(now))
            {
                CloseMenu();
                return;
            }

            feedingStartedAt = now;
        }

        private bool TryOpenMenu(PlayerInventory player)
        {
            if (player == null || !player.isActiveAndEnabled || menuPlayer != null ||
                !player.TryGetComponent(out PlayerInputReader reader) || !reader.isActiveAndEnabled ||
                !player.TryGetComponent(out PlayerSwimController swim) ||
                (!swim.isActiveAndEnabled && (!State.IsBonded || GetMount(player) == null)) ||
                !player.TryGetComponent(out PlayerVitals vitals) || !vitals.isActiveAndEnabled)
                return false;

            if (!reader.TryOpenMenu(PlayerMenu.Shark, State.IsBonded ? MenuCommands.Length + 2 : 1,
                SelectMenuRow, ClearMenu, isMiniGame: !State.IsBonded))
                return false;
            menuPlayer = player;
            menuReader = reader;
            menuVitals = vitals;
            return true;
        }

        private void CloseMenu() => menuReader?.CloseMenu(PlayerMenu.Shark);

        private void ClearMenu()
        {
            Bonding.Cancel();
            menuPlayer = null;
            menuReader = null;
            menuVitals = null;
        }

        private void SelectMenuRow(int row)
        {
            if (menuPlayer == null || menuReader.Menu != PlayerMenu.Shark)
                return;

            if (!State.IsBonded)
            {
                Feed(Time.timeAsDouble);
                return;
            }

            if (row < MenuCommands.Length)
                TryCommand(menuPlayer, MenuCommands[row].Command);
            else if (row == MenuCommands.Length)
                CancelTask(menuPlayer);
            CloseMenu();
        }

        private void UpdateMenu(double now)
        {
            if (ReferenceEquals(menuPlayer, null))
                return;
            if (menuPlayer == null || !menuPlayer.isActiveAndEnabled)
            {
                CloseMenu();
                return;
            }
            if (State.IsBonded)
                return;

            Bonding.Update(now);
            if (Bonding.State == BondingState.Failed)
                FinishFeeding(now);
        }

        private void Feed(double now)
        {
            double elapsed = now - feedingStartedAt;
            bool valid = FeedingTiming.IsInWindow(elapsed, definition.feedingPeriod,
                definition.feedingWindowStart, definition.feedingWindowEnd);
            // BondingSession ignores repeated IDs before it checks whether the submission was valid.
            Bonding.Submit(FeedingTiming.GetCycle(elapsed, definition.feedingPeriod), valid, now);
            FinishFeeding(now);
        }

        private void FinishFeeding(double now)
        {
            if (Bonding.State == BondingState.Succeeded)
            {
                AssignOwner(menuPlayer, menuReader, menuVitals);
                owner.CompleteTutorial("shark");
                owner.RequestSave();
                SetCommand(CreatureCommand.Follow);
                owner.Report("Köpek balığıyla bağ kuruldu");
                CloseMenu();
            }
            else if (Bonding.State == BondingState.Failed)
            {
                menuPlayer.Report("Bağ kurulamadı. " + RetryMessage(Bonding.CooldownRemaining(now)));
                CloseMenu();
            }
        }

        private static string RetryMessage(double remaining) =>
            $"Tekrar denemek için {Math.Ceiling(remaining):0} sn bekle";

        private void OnGUI()
        {
            if (menuPlayer == null || menuReader.Menu != PlayerMenu.Shark)
                return;

            float width = Mathf.Min(410f, Screen.width - 24f);
            float height = State.IsBonded ? 242f : 176f;
            GUILayout.BeginArea(new Rect((Screen.width - width) / 2f, (Screen.height - height) / 2f, width, height),
                GUI.skin.box);
            if (State.IsBonded)
                DrawCommands();
            else
                DrawFeeding();
            GUILayout.EndArea();
        }

        private void DrawCommands()
        {
            GUILayout.Label("Köpek balığı komutları");
            for (int row = 0; row < MenuCommands.Length; row++)
                if (GUILayout.Button(menuReader.RowLabel(row, MenuCommands[row].Label)))
                {
                    menuReader.NotePointerInput();
                    SelectMenuRow(row);
                    return;
                }
            if (GUILayout.Button(menuReader.RowLabel(MenuCommands.Length, "Görevi iptal et")))
            {
                menuReader.NotePointerInput();
                SelectMenuRow(MenuCommands.Length);
            }
            else if (GUILayout.Button(menuReader.RowLabel(MenuCommands.Length + 1, "Kapat " + menuReader.Hint("Esc", "B"))))
            {
                menuReader.NotePointerInput();
                CloseMenu();
            }
        }

        private void DrawFeeding()
        {
            double now = Time.timeAsDouble;
            GUILayout.Label("Köpek balığıyla bağ kur");
            GUILayout.Label($"Güven {Bonding.Progress}/{definition.bondSteps}    " +
                $"Kalan süre {Math.Ceiling(Bonding.TimeRemaining(now)):0} sn");

            Rect bar = GUILayoutUtility.GetRect(10f, 20f);
            GUI.Box(bar, GUIContent.none);
            float phase = (float)((now - feedingStartedAt) % definition.feedingPeriod / definition.feedingPeriod);
            float start = definition.feedingWindowStart * bar.width;
            float end = definition.feedingWindowEnd * bar.width;
            Color color = GUI.color;
            GUI.color = new Color(0.4f, 0.9f, 0.55f);
            GUI.DrawTexture(new Rect(bar.x + start, bar.y + 2f, end - start, bar.height - 4f),
                Texture2D.whiteTexture);
            GUI.color = color;
            GUI.DrawTexture(new Rect(bar.x + phase * (bar.width - 2f), bar.y, 2f, bar.height),
                Texture2D.whiteTexture);
            GUILayout.Label(phase >= definition.feedingWindowStart && phase <= definition.feedingWindowEnd
                ? "Şimdi besle" : "Güvenli aralığı bekle");
            GUILayout.Label(menuReader.Hint("Esc", "B") + " İptal");
            if (GUILayout.Button("Besle " + menuReader.Hint("Space", "A")))
            {
                menuReader.NotePointerInput();
                Feed(now);
            }
        }

        private void SetCommand(CreatureCommand command)
        {
            CurrentCommand = command;
            ResetRoute(Time.timeAsDouble);
        }

        private void ResetRoute(double now)
        {
            routeProgress.Reset(now);
            avoidanceUntil = now;
            previousFollowTarget = null;
            followTargetShift = 0f;
        }

        private Vector3 GetFollowTarget(PlayerInventory player)
        {
            Vector3 origin = player.transform.position;
            Vector3 direction = -player.transform.forward;
            float distance = definition.followDistance;
            if (distance <= 0f)
                return origin;

            MantaCreature mount = GetMount(player);
            foreach (RaycastHit hit in Physics.SphereCastAll(origin, controller.radius, direction, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (IsTargetObstacle(hit.collider, player, mount))
                    distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - TargetMargin));
            }
            return origin + direction * distance;
        }

        private Vector3 GetMoveTarget(PlayerInventory player)
        {
            Camera camera = player.GetComponentInChildren<Camera>();
            Transform view = camera != null ? camera.transform : player.transform;
            float distance = moveToRange;
            float clearance = controller.radius + TargetMargin;
            Vector3 target = view.position + view.forward * distance;
            MantaCreature mount = GetMount(player);
            foreach (RaycastHit hit in Physics.RaycastAll(view.position, view.forward, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance <= distance && IsTargetObstacle(hit.collider, player, mount))
                {
                    distance = hit.distance;
                    target = hit.point + hit.normal * clearance;
                }
            }
            if (player.TryGetComponent(out PlayerVitals vitals) && vitals.Vitals != null)
                target.y = Mathf.Min(target.y, vitals.Vitals.Settings.waterSurfaceY - clearance);
            return target;
        }

        private static MantaCreature GetMount(PlayerInventory player) =>
            player.TryGetComponent(out PlayerInteractor interactor) ? interactor.Override as MantaCreature : null;

        private bool IsTargetObstacle(Collider collider, PlayerInventory player, MantaCreature mount) =>
            !collider.transform.IsChildOf(transform) && !collider.transform.IsChildOf(player.transform) &&
            (mount == null || !collider.transform.IsChildOf(mount.transform));

        private void BeginReturn()
        {
            returnTarget = HomePosition;
            returningToFallback = false;
            SetCommand(CreatureCommand.Return);
        }

        private void Wander(double now)
        {
            if (route == null || route.points == null || route.points.Length == 0)
                return;
            waypointIndex %= route.points.Length;
            Transform waypoint = route.points[waypointIndex];
            if (waypoint == null)
            {
                AdvanceWaypoint(now);
                return;
            }

            Vector3 offset = waypoint.position - transform.position;
            if (offset.magnitude <= definition.arriveDistance)
            {
                lastSafePosition = waypoint.position;
                AdvanceWaypoint(now);
                return;
            }
            if (routeProgress.Update(offset.magnitude, now) == RouteStatus.Abort)
                AdvanceWaypoint(now);
            else
                Swim(offset, definition.wanderSpeed, now);
        }

        private void AdvanceWaypoint(double now)
        {
            waypointIndex = (waypointIndex + 1) % route.points.Length;
            ResetRoute(now);
        }

        private void Navigate(Vector3 target, double now)
        {
            if (worldBoundary != null)
                target = worldBoundary.ClampInside(target, controller.radius + TargetMargin);

            Vector3 offset = target - transform.position;
            float distance = offset.magnitude;
            if (distance <= definition.arriveDistance)
            {
                if (CurrentCommand == CreatureCommand.Follow)
                    ResetRoute(now);
                else
                    SetCommand(CreatureCommand.Wait);
                return;
            }

            float progressDistance = distance;
            if (CurrentCommand == CreatureCommand.Follow)
            {
                // A moving owner should not count as lost progress while the shark is swimming toward them.
                if (previousFollowTarget.HasValue)
                    followTargetShift += distance - Vector3.Distance(transform.position, previousFollowTarget.Value);
                previousFollowTarget = target;
                progressDistance -= followTargetShift;
            }

            switch (routeProgress.Update(progressDistance, now))
            {
                case RouteStatus.Abort:
                    if (CurrentCommand == CreatureCommand.Follow)
                        ResetRoute(now);
                    else
                        HandleBlockedRoute();
                    return;
                case RouteStatus.Reorient:
                    avoidanceUntil = now;
                    break;
            }
            Swim(offset, definition.swimSpeed, now);
        }

        private void Swim(Vector3 offset, float speed, double now)
        {
            if (Time.deltaTime <= 0f)
                return;

            Vector3 desired = offset.normalized;
            float remaining = offset.magnitude - definition.arriveDistance;
            float lookAhead = Mathf.Min(remaining, Mathf.Max(controller.radius, speed * 0.4f));
            Vector3 direction = desired;
            if (IsBlocked(direction, lookAhead))
            {
                if (now < avoidanceUntil && !IsBlocked(avoidanceDirection, lookAhead))
                    direction = avoidanceDirection;
                else if (!TryAvoid(desired, lookAhead, now, out direction))
                    return;
            }

            Vector3 up = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.99f ? transform.right : Vector3.up;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction, up),
                definition.turnSpeedDegrees * Time.deltaTime);
            if (Vector3.Dot(transform.forward, direction) >= 0.8f)
                controller.Move(direction * Mathf.Min(speed * Time.deltaTime, remaining));
        }

        private bool TryAvoid(Vector3 forward, float distance, double now, out Vector3 direction)
        {
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            if (right.sqrMagnitude < 0.01f)
                right = transform.right;
            Vector3 up = Vector3.Cross(forward, right);
            // Change the first direction tried after each stall.
            for (int i = 0; i < 4; i++)
            {
                Vector3 alternate = ((i + routeProgress.Attempts) % 4) switch
                {
                    0 => up,
                    1 => -right,
                    2 => right,
                    _ => -up
                };
                direction = (forward * 0.35f + alternate).normalized;
                if (IsBlocked(direction, distance))
                    continue;
                avoidanceDirection = direction;
                avoidanceUntil = now + 0.75;
                return true;
            }
            direction = Vector3.zero;
            return false;
        }

        private bool IsBlocked(Vector3 direction, float distance) =>
            (worldBoundary != null && !worldBoundary.Contains(transform.position + direction *
                Mathf.Max(distance, definition.swimSpeed * Time.deltaTime), controller.radius)) ||
            Physics.SphereCast(transform.TransformPoint(controller.center), controller.radius, direction, out _,
                distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        private void HandleBlockedRoute()
        {
            if (CurrentCommand != CreatureCommand.Return)
            {
                owner?.Report("Rota engelli, köpek balığı geri dönüyor");
                BeginReturn();
                return;
            }
            if (!returningToFallback && (returnTarget - lastSafePosition).sqrMagnitude > 0.01f)
            {
                returningToFallback = true;
                returnTarget = lastSafePosition;
                ResetRoute(Time.timeAsDouble);
                return;
            }

            // Both return attempts failed. Recover only to a clear, known safe point.
            controller.enabled = false;
            bool recovered = TryRecoverAt(lastSafePosition) || TryRecoverAt(HomePosition);
            controller.enabled = true;
            SetCommand(CreatureCommand.Wait);
            owner?.Report(recovered ? "Köpek balığı güvenli noktaya döndü" : "Güvenli dönüş noktası kapalı");
        }

        private bool TryRecoverAt(Vector3 position)
        {
            Vector3 center = position + transform.TransformVector(controller.center);
            if (Physics.CheckSphere(center, controller.radius, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore))
                return false;
            transform.position = position;
            return true;
        }

        private bool BeginScan(PlayerInventory player)
        {
            if (!HasSonar)
            {
                player.Report("Sonar gerekli");
                return false;
            }
            if (CurrentCommand == CreatureCommand.Scan)
                return false;

            double now = Time.timeAsDouble;
            double remaining = Sonar.CooldownRemaining(now);
            if (remaining > 0)
            {
                player.Report($"Sonar için {Math.Ceiling(remaining):0} sn bekle");
                return false;
            }
            scanAt = now + scanChargeSeconds;
            SetCommand(CreatureCommand.Scan);
            return true;
        }

        private void CompleteScan(double now)
        {
            SetCommand(CreatureCommand.Wait);
            if (!Sonar.TryScan(now))
                return;

            Vector3 center = transform.position;
            float radiusSquared = sonarItem.sonarRadius * sonarItem.sonarRadius;
            revealedSignals.RemoveAll(signal => signal == null || !Sonar.IsVisible(signal.signalId, now));
            PlayerExploration exploration = owner != null ? owner.GetComponent<PlayerExploration>() : null;
            foreach (SonarSignal signal in FindObjectsByType<SonarSignal>(FindObjectsSortMode.None))
            {
                if (!signal.isActiveAndEnabled || string.IsNullOrWhiteSpace(signal.signalId) ||
                    (signal.transform.position - center).sqrMagnitude > radiusSquared)
                    continue;
                Sonar.Reveal(signal.signalId, now);
                exploration?.MarkSignal(signal.signalId);
                if (!revealedSignals.Contains(signal))
                    revealedSignals.Add(signal);
            }
            StartPulse(center, now);
        }

        private void StartPulse(Vector3 center, double now)
        {
            if (pulseMaterial == null)
                return;
            if (pulse == null)
            {
                pulse = new GameObject("Shark Sonar Pulse").AddComponent<LineRenderer>();
                pulse.sharedMaterial = pulseMaterial;
                pulse.loop = true;
                pulse.useWorldSpace = false;
                pulse.widthMultiplier = 0.15f;
                pulse.positionCount = 64;
                for (int i = 0; i < pulse.positionCount; i++)
                {
                    float angle = i * 2f * Mathf.PI / pulse.positionCount;
                    pulse.SetPosition(i, new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)));
                }
            }
            pulse.transform.position = center;
            pulseStartedAt = now;
            pulse.enabled = true;
            UpdatePulse(now);
        }

        private void UpdatePulse(double now)
        {
            if (pulse == null || !pulse.enabled)
                return;
            float phase = Mathf.Clamp01((float)(now - pulseStartedAt));
            pulse.enabled = phase < 1f;
            pulse.transform.localScale = Vector3.one * Mathf.Max(0.01f, sonarItem.sonarRadius * phase);
            pulse.startColor = pulse.endColor = new Color(0.35f, 0.9f, 1f, 0.65f * (1f - phase));
        }
    }
}
