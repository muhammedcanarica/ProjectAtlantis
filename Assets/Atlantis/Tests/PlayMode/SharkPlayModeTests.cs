#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using Atlantis.Core;
using Atlantis.Creatures;
using Atlantis.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Atlantis.Tests.PlayMode
{
    public class SharkPlayModeTests
    {
        internal const string SonarId = "item.shark_sonar";
        internal const string ActionsPath = "Assets/Atlantis/Player/Input/AtlantisControls.inputactions";
        private static readonly Vector3 Start = new(150f, -10f, 0f);
        private static readonly Vector3 PlayerStart = Start + Vector3.back * 2.5f;
        private static readonly Vector3 AimStart = Start + Vector3.forward * 3f;
        private static readonly Vector3 MoveTarget = AimStart + Vector3.forward * 12f;

        private readonly PlayModeInputSettings inputSettings = new();
        private GameObject arena;
        private CreatureDefinition definition;
        private ItemDefinition sonarItem;
        private GameContent content;
        private VitalsProfile profile;
        private InputActionAsset actions;
        private Keyboard keyboard;
        private Mouse mouse;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisible;

        private PlayerInventory owner;
        private PlayerInputReader reader;
        private SharkCreature shark;
        private Transform home;
        private WaypointRoute route;

        private bool previousLegacySystems;

        [SetUp]
        public void SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
            previousCursorLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            Assert.That(Time.timeScale, Is.EqualTo(1f), "P04 uses normal game time.");
            // Fixed frame time keeps timing windows independent of editor frame hitches.
            Time.captureDeltaTime = 1f / 60f;

            arena = new GameObject("Shark test arena");
            definition = ScriptableObject.CreateInstance<CreatureDefinition>();
            definition.requiredEquipmentId = SonarId;
            definition.wanderSpeed = 2f;
            definition.swimSpeed = 5f;
            definition.turnSpeedDegrees = 120f;
            definition.followDistance = 4f;
            definition.arriveDistance = 0.25f;

            sonarItem = ScriptableObject.CreateInstance<ItemDefinition>();
            sonarItem.id = SonarId;
            sonarItem.kind = ItemKind.Equipment;
            sonarItem.sonarRadius = 40f;
            sonarItem.sonarCooldown = 8f;
            sonarItem.signalDuration = 15f;
            content = ScriptableObject.CreateInstance<GameContent>();
            content.items = new[] { sonarItem };
            profile = ScriptableObject.CreateInstance<VitalsProfile>();

            var source = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
            Assert.That(source, Is.Not.Null, ActionsPath);
            actions = Object.Instantiate(source);
            inputSettings.Apply();
            keyboard = inputSettings.AddDevice<Keyboard>();
            mouse = inputSettings.AddDevice<Mouse>();
            actions.devices = new InputDevice[] { keyboard, mouse };

            home = CreateObject("Home", Start).transform;
            route = CreateObject("Route", Start).AddComponent<WaypointRoute>();
            CreateOwnerAndShark();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameplayRules.LegacySystems = previousLegacySystems;
            try
            {
                if (arena != null)
                    Object.Destroy(arena);
                yield return null;
            }
            finally
            {
                Time.captureDeltaTime = 0f;
                if (keyboard != null && keyboard.added)
                    InputSystem.RemoveDevice(keyboard);
                if (mouse != null && mouse.added)
                    InputSystem.RemoveDevice(mouse);
                foreach (Object asset in new Object[] { actions, profile, content, sonarItem, definition })
                    if (asset != null)
                        Object.Destroy(asset);
                Cursor.lockState = previousCursorLock;
                Cursor.visible = previousCursorVisible;
                inputSettings.Restore();
            }
        }

        [UnityTest]
        public IEnumerator WildSharkVisitsWaypointsInOrderAndLoops()
        {
            PlaceDiver(owner, Start + Vector3.back * 10f, Quaternion.identity);
            route.points = new[]
            {
                CreateObject("First", Start + new Vector3(0f, 0f, 3f)).transform,
                CreateObject("Second", Start + new Vector3(3f, 1f, 5f)).transform,
                CreateObject("Third", Start + new Vector3(4f, 0f, 0f)).transform
            };

            for (int i = 0; i <= route.points.Length; i++)
            {
                Transform waypoint = route.points[i % route.points.Length];
                yield return WaitUntil(
                    () => Vector3.Distance(shark.transform.position, waypoint.position) <= definition.arriveDistance + 0.01f,
                    6, $"Wild shark did not reach waypoint {waypoint.name} on visit {i + 1}.");
            }
            Assert.That(shark.State.IsBonded, Is.False);
        }

        [UnityTest]
        public IEnumerator P04BondsEquipsScansAndCancelsAcrossFiveFreshAttempts()
        {
            for (int attempt = 1; attempt <= 5; attempt++)
            {
                if (attempt > 1)
                    CreateOwnerAndShark();

                Assert.That(owner.State.Equipment, Is.Empty, $"Attempt {attempt}");
                Assert.That(shark.State.IsBonded, Is.False, $"Attempt {attempt}");
                yield return BondShark(shark, owner, keyboard);
                EquipSonar();
                var signal = CreateSignal($"signal.completed_{attempt}", shark.transform.position + Vector3.right * 10f);
                var bag = owner.State.Bag.Total;

                Assert.That(shark.TryCommand(owner, CreatureCommand.Scan), Is.True, $"Attempt {attempt}");
                Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Scan));
                Assert.That(shark.Sonar.WasRevealed(signal.signalId), Is.False, "Charging must not reveal signals.");
                yield return WaitUntil(() => shark.Sonar.WasRevealed(signal.signalId), 2,
                    $"Attempt {attempt}: scan did not reveal the signal.");
                Assert.That(shark.RevealedSignals, Does.Contain(signal));
                Assert.That(owner.State.Bag.Total, Is.EqualTo(bag));

                yield return WaitUntil(() => shark.Sonar.CooldownRemaining(Time.timeAsDouble) == 0, 9,
                    $"Attempt {attempt}: sonar did not recharge.");
                var cancelledSignal = CreateSignal($"signal.cancelled_{attempt}", signal.transform.position);
                Assert.That(shark.TryCommand(owner, CreatureCommand.Scan), Is.True, $"Attempt {attempt}");
                double chargeStarted = Time.timeAsDouble;
                Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Scan));
                yield return null;
                Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Scan), "Cancel during the charge.");
                Assert.That(shark.CancelTask(owner), Is.True);
                Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Wait));
                yield return WaitUntil(() => Time.timeAsDouble >= chargeStarted + 1.25, 2,
                    "The cancelled scan's original charge time must elapse.");
                Assert.That(shark.Sonar.WasRevealed(cancelledSignal.signalId), Is.False, $"Attempt {attempt}");
                Assert.That(shark.RevealedSignals, Has.No.Member(cancelledSignal));
                Assert.That(shark.Sonar.CooldownRemaining(Time.timeAsDouble), Is.Zero);
                Assert.That(shark.TryCommand(owner, CreatureCommand.Scan), Is.True, "Cancellation permits immediate retry.");
                Assert.That(shark.CancelTask(owner), Is.True);

                Object.Destroy(shark.gameObject);
                Object.Destroy(owner.gameObject);
                Object.Destroy(signal.gameObject);
                Object.Destroy(cancelledSignal.gameObject);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator MistimedFeedingAllowsRetryAfterTenSecondsWithoutPenalty()
        {
            int stock = 3;
            Assert.That(owner.State.Harvest("item.scrap", ref stock, 1).Accepted, Is.EqualTo(3));
            Assert.That(owner.State.Bank.TryAdd("item.fiber", 2), Is.EqualTo(2));
            owner.State.Equipment.Add(SonarId);

            shark.Interact(owner);
            Assert.That(shark.Bonding.State, Is.EqualTo(BondingState.Active));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
            yield return WaitUntil(() => shark.Bonding.State == BondingState.Failed, 0.7,
                "Feeding just after opening should miss the first timing window.");
            double failedAt = Time.timeAsDouble;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Assert.That(shark.State.IsBonded, Is.False);
            Assert.That(reader.enabled, Is.True);
            Assert.That(shark.Bonding.CooldownRemaining(failedAt), Is.EqualTo(10).Within(0.25));
            AssertBondingInventory();

            yield return WaitUntil(() => Time.timeAsDouble >= failedAt + 9.25, 10, "Wait inside the retry window.");
            shark.Interact(owner);
            Assert.That(shark.Bonding.State, Is.EqualTo(BondingState.Failed));
            yield return WaitUntil(() => Time.timeAsDouble >= failedAt + 10, 2, "Wait until the retry window ends.");
            yield return BondShark(shark, owner, keyboard);
            AssertBondingInventory();
        }

        [UnityTest]
        public IEnumerator ScanRequiresSonarAndEveryCommandRequiresTheOwner()
        {
            yield return BondShark(shark, owner, keyboard);
            shark.Interact(owner);
            Assert.That(shark.HasSonar, Is.False, "Interaction without the item must not equip sonar.");
            Assert.That(shark.TryCommand(owner, CreatureCommand.Scan), Is.False);
            EquipSonar();

            GameObject other = CreateObject("Other diver", Start + Vector3.right * 10f, active: false);
            other.AddComponent<CharacterController>();
            var vitals = other.AddComponent<PlayerVitals>();
            SetReference(vitals, "profile", profile);
            var otherInventory = other.AddComponent<PlayerInventory>();
            other.SetActive(true);
            otherInventory.State.Equipment.Add(SonarId);
            foreach (CreatureCommand command in Enum.GetValues(typeof(CreatureCommand)))
                Assert.That(shark.TryCommand(otherInventory, command), Is.False, command.ToString());

            Assert.That(shark.TryCommand(owner, CreatureCommand.Scan), Is.True);
            Assert.That(shark.CancelTask(otherInventory), Is.False);
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Scan));
            Assert.That(shark.CancelTask(owner), Is.True);
        }

        [UnityTest]
        public IEnumerator OnlyOneFeedingCountsPerCycleAndExtraPressesCannotFailIt()
        {
            shark.Interact(owner);
            double started = Time.timeAsDouble;
            yield return PressFeedAt(started + 0.9);
            Assert.That(shark.Bonding.Progress, Is.EqualTo(1));
            yield return PressFeedAt(started + 1.05);
            yield return PressFeedAt(started + 1.4);
            Assert.That(shark.Bonding.Progress, Is.EqualTo(1));
            Assert.That(shark.Bonding.State, Is.EqualTo(BondingState.Active));

            yield return PressFeedAt(started + 2.9);
            Assert.That(shark.Bonding.Progress, Is.EqualTo(2));
            yield return PressFeedAt(started + 4.4);
            Assert.That(shark.Bonding.State, Is.EqualTo(BondingState.Failed),
                "A mistimed first press in a new cycle must still fail.");
        }

        private IEnumerator PressFeedAt(double when)
        {
            yield return WaitUntil(() => Time.timeAsDouble >= when, 3, "Wait for the intended feeding phase.");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
            yield return WaitUntil(() => keyboard.spaceKey.isPressed, 0.5, "Deliver Space.");
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return WaitUntil(() => !keyboard.spaceKey.isPressed, 0.5, "Release Space.");
        }

        [UnityTest]
        public IEnumerator SonarUsesSharkCenterAndExpiresAtEightAndFifteenSeconds()
        {
            yield return BondShark(shark, owner, keyboard);
            EquipSonar();
            Assert.That(shark.TryCommand(owner, CreatureCommand.Wait), Is.True);
            Vector3 center = shark.transform.position;
            var inside = CreateSignal("signal.tablet_cave", center + Vector3.right * 39f);
            inside.hiddenUntilScanned = true;
            var boundary = CreateSignal("signal.at_limit", center + Vector3.forward * 40f);
            var outside = CreateSignal("signal.too_far", center + Vector3.left * 41f);
            PlaceDiver(owner, center + Vector3.left * 8f, Quaternion.identity);
            Assert.That(Vector3.Distance(owner.transform.position, inside.transform.position), Is.GreaterThan(40f));
            Assert.That(Vector3.Distance(owner.transform.position, outside.transform.position), Is.LessThan(40f));
            Assert.That(shark.Sonar.IsVisible(inside.signalId, Time.timeAsDouble), Is.False);
            Assert.That(shark.RevealedSignals, Is.Empty);

            Assert.That(shark.TryCommand(owner, CreatureCommand.Scan), Is.True);
            yield return WaitUntil(() => shark.Sonar.WasRevealed(inside.signalId), 2, "39 m shark-centered signal.");
            double revealedAt = Time.timeAsDouble;
            Assert.That(shark.RevealedSignals, Is.EquivalentTo(new[] { inside, boundary }));
            Assert.That(shark.Sonar.IsVisible(inside.signalId, revealedAt), Is.True);
            Assert.That(shark.Sonar.WasRevealed(outside.signalId), Is.False);
            Assert.That(shark.TryCommand(owner, CreatureCommand.Scan), Is.False);

            yield return WaitUntil(() => Time.timeAsDouble >= revealedAt + 6.75, 8, "Wait inside cooldown tolerance.");
            Assert.That(shark.TryCommand(owner, CreatureCommand.Scan), Is.False);
            yield return WaitUntil(() => Time.timeAsDouble >= revealedAt + 9, 3, "Wait past the expected cooldown.");
            Assert.That(shark.TryCommand(owner, CreatureCommand.Scan), Is.True);
            Assert.That(shark.CancelTask(owner), Is.True, "Keep the original signal lifetime under observation.");

            yield return WaitUntil(() => Time.timeAsDouble >= revealedAt + 13.75, 6, "Wait near the end of visibility.");
            Assert.That(shark.Sonar.IsVisible(inside.signalId, Time.timeAsDouble), Is.True);
            yield return WaitUntil(() => Time.timeAsDouble >= revealedAt + 16, 3, "Wait beyond the visible period.");
            Assert.That(shark.Sonar.IsVisible(inside.signalId, Time.timeAsDouble), Is.False);
            Assert.That(shark.Sonar.WasRevealed(inside.signalId), Is.True);
            Assert.That(shark.Sonar.IsVisible(outside.signalId, Time.timeAsDouble), Is.False);
        }

        [UnityTest]
        public IEnumerator FollowStopsBehindOwnerAndWaitHoldsPosition()
        {
            yield return BondShark(shark, owner, keyboard);
            Assert.That(shark.TryCommand(owner, CreatureCommand.Follow), Is.True);
            Vector3 destination = Start + Vector3.forward * 12f;
            PlaceDiver(owner, destination, Quaternion.identity);
            Vector3 behind = destination + Vector3.back * 4f;
            yield return WaitUntil(() => Vector3.Distance(shark.transform.position, behind) <= 0.251f, 6,
                "Shark did not settle at the follow offset.");
            Assert.That(Vector3.Distance(shark.transform.position, destination), Is.EqualTo(4f).Within(0.27f));
            Vector3 stopped = shark.transform.position;
            yield return new WaitForSeconds(0.4f);
            Assert.That(Vector3.Distance(shark.transform.position, stopped), Is.LessThan(0.01f));

            Assert.That(shark.TryCommand(owner, CreatureCommand.Wait), Is.True);
            PlaceDiver(owner, destination + Vector3.forward * 8f, Quaternion.identity);
            yield return new WaitForSeconds(0.5f);
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Wait));
            Assert.That(Vector3.Distance(shark.transform.position, stopped), Is.LessThan(0.01f));
        }

        [UnityTest]
        public IEnumerator MoveToArrivesAtAimTargetAndReturnArrivesAtHomePoint()
        {
            yield return BondShark(shark, owner, keyboard);
            home.position = Start + Vector3.back * 4f;
            BeginMove();
            yield return AssertArrival(MoveTarget, "MoveTo target");

            Assert.That(shark.TryCommand(owner, CreatureCommand.Return), Is.True);
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Return));
            yield return AssertArrival(home.position, "explicit home point");
        }

        [UnityTest]
        public IEnumerator FollowShortensItsTargetAtAWallAndStaysInFollowIfStalled()
        {
            yield return BondShark(shark, owner, keyboard);
            Vector3 wallCenter = Start + Vector3.forward * 2.5f;
            BoxCollider wall = CreateBox(wallCenter, new Vector3(10f, 6f, 0.5f));
            // Face away from the wall so the desired follow point lies beyond it.
            PlaceDiver(owner, Start + Vector3.back * 1.4f, Quaternion.Euler(0f, 180f, 0f));
            Assert.That(shark.TryCommand(owner, CreatureCommand.Follow), Is.True);
            float clearance = shark.GetComponent<CharacterController>().radius + 0.5f;
            Vector3 expected = wall.bounds.ClosestPoint(Start) - Vector3.forward * clearance;
            yield return WaitUntil(() => Vector3.Distance(shark.transform.position, expected) <= 0.27f, 4,
                "Follow should settle on the owner's side of the wall.");
            yield return new WaitForSeconds(0.5f);
            Assert.That(Vector3.Distance(shark.transform.position, expected), Is.LessThanOrEqualTo(0.27f));

            // Hold the shark in place while the owner moves, simulating an unreachable follow point.
            definition.swimSpeed = 0f;
            PlaceDiver(owner, Start + Vector3.left * 3f, Quaternion.identity);
            yield return new WaitForSeconds(6.5f);
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Follow));
        }

        [UnityTest]
        public IEnumerator MoveToLeavesClearanceFromTheHitWallAndWaterSurface()
        {
            yield return BondShark(shark, owner, keyboard);
            float clearance = shark.GetComponent<CharacterController>().radius + 0.5f;
            BoxCollider wall = CreateBox(AimStart + Vector3.forward * 6f, new Vector3(8f, 8f, 1f));
            PlaceDiver(owner, AimStart, Quaternion.identity);
            Assert.That(shark.TryCommand(owner, CreatureCommand.MoveTo), Is.True);
            PlaceDiver(owner, AimStart + Vector3.right * 6f, Quaternion.identity);
            Vector3 wallTarget = new(AimStart.x, AimStart.y, wall.bounds.min.z - clearance);
            yield return AssertArrival(wallTarget, "wall clearance");

            PlaceDiver(owner, AimStart, Quaternion.Euler(-90f, 0f, 0f));
            Assert.That(shark.TryCommand(owner, CreatureCommand.MoveTo), Is.True);
            PlaceDiver(owner, AimStart + Vector3.right * 6f, Quaternion.identity);
            float surface = owner.GetComponent<PlayerVitals>().Vitals.Settings.waterSurfaceY;
            yield return AssertArrival(new Vector3(AimStart.x, surface - clearance, AimStart.z), "surface clearance");
        }

        [UnityTest]
        public IEnumerator ImpassableRouteReportsFailureReturnsAndPermitsSameCommandAgain()
        {
            yield return BondShark(shark, owner, keyboard);
            BeginMove();
            double commandedAt = Time.timeAsDouble;
            // Assign the target before obstructing it so the command ray still selects the far point.
            BoxCollider obstruction = CreateBox(MoveTarget, new Vector3(6f, 6f, 5f));
            string messageBefore = owner.LastMessage;
            yield return WaitUntil(() => shark.CurrentCommand != CreatureCommand.MoveTo, 16,
                "A boxed-in destination must eventually abort.");
            Assert.That(Time.timeAsDouble - commandedAt, Is.GreaterThanOrEqualTo(5.9));
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Return));
            Assert.That(owner.LastMessage, Is.Not.Empty.And.Not.EqualTo(messageBefore));
            yield return AssertArrival(home.position, "home after abort");

            obstruction.enabled = false;
            BeginMove();
            yield return AssertArrival(MoveTarget, "same MoveTo target after clearing the obstruction");
        }

        [UnityTest]
        public IEnumerator MoveToNavigatesAroundSingleWall()
        {
            yield return BondShark(shark, owner, keyboard);
            BeginMove();
            Vector3 origin = shark.transform.position;
            Vector3 offset = MoveTarget - origin;
            BoxCollider wall = CreateBox(origin + offset * 0.4f, new Vector3(1.5f, 1.5f, 0.5f));
            Assert.That(wall.Raycast(new Ray(origin, offset.normalized), out _, offset.magnitude), Is.True);
            yield return AssertArrival(MoveTarget, "MoveTo target behind a single wall", 12);
        }

        [UnityTest]
        public IEnumerator CommandAndSonarInputsAreGatedByMenuFocus()
        {
            int commands = 0;
            int scans = 0;
            reader.CommandPressed += () => commands++;
            reader.SonarPressed += () => scans++;

            Cursor.lockState = CursorLockMode.Locked;
            yield return PressCommandAndSonar();
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.Locked));
            Assert.That(commands, Is.EqualTo(1));
            Assert.That(scans, Is.EqualTo(1));

            Assert.That(reader.TryOpenMenu(PlayerMenu.Workbench), Is.True);
            yield return PressCommandAndSonar();
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
            Assert.That(commands, Is.EqualTo(1));
            Assert.That(scans, Is.EqualTo(1));
        }

        private IEnumerator PressCommandAndSonar()
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q));
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right));
            yield return WaitUntil(() => keyboard.qKey.isPressed && mouse.rightButton.isPressed, 1,
                "The virtual keyboard and mouse must both deliver their events.");
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return WaitUntil(() => !keyboard.qKey.isPressed && !mouse.rightButton.isPressed, 1,
                "Release both virtual controls before the next press.");
        }

        private void CreateOwnerAndShark()
        {
            GameObject diver = CreateObject("Test diver", PlayerStart, active: false);
            CharacterController diverController = diver.AddComponent<CharacterController>();
            diverController.height = 2f;
            diverController.radius = 0.5f;
            var swim = diver.AddComponent<PlayerSwimController>();
            var look = diver.AddComponent<FirstPersonLook>();
            Transform view = new GameObject("View pivot").transform;
            view.SetParent(diver.transform, false);
            var vitals = diver.AddComponent<PlayerVitals>();
            owner = diver.AddComponent<PlayerInventory>();
            var interactor = diver.AddComponent<PlayerInteractor>();
            reader = diver.AddComponent<PlayerInputReader>();
            SetReference(look, "cameraPivot", view);
            SetReference(vitals, "profile", profile);
            SetReference(interactor, "view", view);
            SetReference(reader, "actions", actions);
            SetReference(reader, "swim", swim);
            SetReference(reader, "look", look);
            SetReference(reader, "interactor", interactor);
            diver.SetActive(true);

            GameObject sharkObject = CreateObject("Test shark", Start, active: false);
            var controller = sharkObject.AddComponent<CharacterController>();
            controller.height = 1.5f;
            controller.radius = 0.75f;
            controller.stepOffset = 0f;
            shark = sharkObject.AddComponent<SharkCreature>();
            using var serialized = new SerializedObject(shark);
            serialized.FindProperty("creatureId").stringValue = "creature.shark.test";
            serialized.FindProperty("definition").objectReferenceValue = definition;
            serialized.FindProperty("content").objectReferenceValue = content;
            serialized.FindProperty("route").objectReferenceValue = route;
            serialized.FindProperty("homePoint").objectReferenceValue = home;
            serialized.FindProperty("moveToRange").floatValue = 12f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            sharkObject.SetActive(true);
            Physics.SyncTransforms();
        }

        private GameObject CreateObject(string name, Vector3 position, bool active = true)
        {
            var instance = new GameObject(name);
            instance.SetActive(active);
            instance.transform.SetParent(arena.transform, false);
            instance.transform.position = position;
            return instance;
        }

        private SonarSignal CreateSignal(string id, Vector3 position)
        {
            var signal = CreateObject(id, position).AddComponent<SonarSignal>();
            signal.signalId = id;
            return signal;
        }

        private BoxCollider CreateBox(Vector3 center, Vector3 size)
        {
            var collider = CreateObject("Route obstruction", center).AddComponent<BoxCollider>();
            collider.size = size;
            Physics.SyncTransforms();
            return collider;
        }

        private void EquipSonar()
        {
            owner.State.Equipment.Add(SonarId);
            shark.Interact(owner);
            Assert.That(shark.HasSonar, Is.True);
            Assert.That(shark.State.Equipped, Is.EquivalentTo(new[] { SonarId }));
            Assert.That(owner.State.Equipment, Is.EquivalentTo(new[] { SonarId }));
        }

        private void AssertBondingInventory()
        {
            Assert.That(owner.State.Bag.Count("item.scrap"), Is.EqualTo(3));
            Assert.That(owner.State.Bank.Count("item.fiber"), Is.EqualTo(2));
            Assert.That(owner.State.Equipment, Is.EquivalentTo(new[] { SonarId }));
        }

        private void BeginMove()
        {
            PlaceDiver(owner, AimStart, Quaternion.identity);
            // Aim from in front of the shark, then clear the corridor before it starts moving.
            Assert.That(Physics.RaycastAll(AimStart, Vector3.forward, 12f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore).Any(hit => !hit.transform.IsChildOf(owner.transform)), Is.False);
            Assert.That(shark.TryCommand(owner, CreatureCommand.MoveTo), Is.True);
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.MoveTo));
            PlaceDiver(owner, AimStart + Vector3.right * 3f, Quaternion.identity);
        }

        private IEnumerator AssertArrival(Vector3 target, string label, double timeout = 8)
        {
            yield return WaitUntil(() => shark.CurrentCommand == CreatureCommand.Wait, timeout,
                $"Shark did not finish route to {label}.");
            Assert.That(Vector3.Distance(shark.transform.position, target), Is.LessThanOrEqualTo(0.27f), label);
        }

        internal static IEnumerator BondShark(SharkCreature candidate, PlayerInventory player, Keyboard device)
        {
            using var serialized = new SerializedObject(candidate);
            var data = (CreatureDefinition)serialized.FindProperty("definition").objectReferenceValue;
            Assert.That(data, Is.Not.Null);
            candidate.Interact(player);
            double started = Time.timeAsDouble;
            Assert.That(candidate.Bonding.State, Is.EqualTo(BondingState.Active));
            double windowMiddle = data.feedingPeriod * (data.feedingWindowStart + data.feedingWindowEnd) / 2.0;
            for (int step = 1; step <= 3; step++)
            {
                double pressAt = started + windowMiddle + (step - 1) * data.feedingPeriod;
                yield return WaitUntil(() => Time.timeAsDouble >= pressAt, data.feedingPeriod + 1,
                    $"Feeding step {step} did not reach its timing window.");
                InputSystem.QueueStateEvent(device, new KeyboardState(Key.Space));
                yield return WaitUntil(() => candidate.Bonding.Progress >= step ||
                    candidate.Bonding.State == BondingState.Failed, 0.75, $"Feeding step {step} did not register.");
                Assert.That(candidate.Bonding.Progress, Is.EqualTo(step), $"Feeding step {step} missed its window.");
                Assert.That(candidate.State.IsBonded, Is.EqualTo(step == 3));
                InputSystem.QueueStateEvent(device, new KeyboardState());
                yield return WaitUntil(() => !device.spaceKey.isPressed, 1, "Release Space between feedings.");
            }

            Assert.That(candidate.State.OwnerId, Is.EqualTo(player.GetEntityId().ToString()));
            Assert.That(SharkCreature.FindOwnedBy(player), Is.SameAs(candidate));
        }

        internal static IEnumerator WaitUntil(Func<bool> predicate, double timeout, string message)
        {
            double deadline = Time.timeAsDouble + timeout;
            while (!predicate() && Time.timeAsDouble < deadline)
                yield return null;
            Assert.That(predicate(), Is.True, message);
        }

        internal static void PlaceDiver(PlayerInventory player, Vector3 position, Quaternion rotation)
        {
            var controller = player.GetComponent<CharacterController>();
            bool enabled = controller.enabled;
            controller.enabled = false;
            player.transform.SetPositionAndRotation(position, rotation);
            controller.enabled = enabled;
            Physics.SyncTransforms();
        }

        private static void SetReference(Object target, string field, Object value)
        {
            using var serialized = new SerializedObject(target);
            serialized.FindProperty(field).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
