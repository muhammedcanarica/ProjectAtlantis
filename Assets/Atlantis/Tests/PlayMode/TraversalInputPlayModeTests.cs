#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Atlantis.Player;
using Atlantis.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Atlantis.Tests.PlayMode
{
    public class TraversalInputPlayModeTests
    {
        private const string ScenePath = "Assets/Atlantis/Scenes/Test_Traversal.unity";
        private const string ActionsPath = "Assets/Atlantis/Player/Input/AtlantisControls.inputactions";

        private Scene traversalScene;
        private Keyboard keyboard;
        private InputActionAsset actions;
        private PlayerInputReader reader;
        private ReadOnlyArray<InputDevice>? previousDevices;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisibility;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            previousCursorLock = Cursor.lockState;
            previousCursorVisibility = Cursor.visible;
            previousDevices = null;
            Assert.That(Time.timeScale, Is.EqualTo(1f), "The traversal test requires normal game time.");

            actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
            Assert.That(actions, Is.Not.Null);
            if (actions.devices.HasValue)
                previousDevices = actions.devices.Value.ToArray();
            keyboard = InputSystem.AddDevice<Keyboard>();
            actions.devices = new InputDevice[] { keyboard };

            traversalScene = EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            Assert.That(traversalScene.isLoaded, Is.True, $"Could not load {ScenePath}.");

            reader = traversalScene.GetRootGameObjects()
                .Select(root => root.GetComponentInChildren<PlayerInputReader>())
                .FirstOrDefault(candidate => candidate != null);
            Assert.That(reader, Is.Not.Null, "The traversal scene must contain a player input reader.");
        }

        [UnityTest]
        public IEnumerator TraversalPlayerSwimsAndStopsUsingOnlyTestKeyboard()
        {
            Assert.That(reader.isActiveAndEnabled, Is.True);
            using var serializedReader = new SerializedObject(reader);
            Assert.That(serializedReader.FindProperty("actions").objectReferenceValue, Is.EqualTo(actions));
            PlayerSwimController swim = reader.GetComponent<PlayerSwimController>();
            Assert.That(swim, Is.Not.Null);
            Assert.That(swim.isActiveAndEnabled, Is.True);

            Transform player = swim.transform;
            Vector3 start = player.position;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            yield return new WaitForSeconds(0.8f);
            Assert.That(player.position.z - start.z, Is.GreaterThan(0.5f), "W should move the player along +Z.");

            float startY = player.position.y;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
            yield return new WaitForSeconds(0.8f);
            Assert.That(player.position.y - startY, Is.GreaterThan(0.5f), "Space should move the player along +Y.");

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return new WaitForSeconds(0.85f);
            Assert.That(swim.Velocity.magnitude, Is.LessThan(0.01f));

            Vector3 stoppedPosition = player.position;
            yield return new WaitForSeconds(0.25f);
            Assert.That(Vector3.Distance(player.position, stoppedPosition), Is.LessThanOrEqualTo(0.001f));
        }

        [UnityTest]
        public IEnumerator TraversalSceneWiresVitalsAndConsumesOxygenAfterLeavingCamp()
        {
            PlayerVitals vitals = reader.GetComponent<PlayerVitals>();
            Assert.That(vitals, Is.Not.Null);
            Assert.That(vitals.isActiveAndEnabled, Is.True);
            using var serializedVitals = new SerializedObject(vitals);
            Assert.That(serializedVitals.FindProperty("profile").objectReferenceValue, Is.InstanceOf<VitalsProfile>());
            Assert.That(vitals.Vitals, Is.Not.Null);

            GameObject[] roots = traversalScene.GetRootGameObjects();
            VitalsHud hud = roots.SelectMany(root => root.GetComponentsInChildren<VitalsHud>())
                .FirstOrDefault(candidate => candidate.isActiveAndEnabled);
            Assert.That(hud, Is.Not.Null, "The traversal scene must contain an active vitals HUD.");
            using var serializedHud = new SerializedObject(hud);
            Assert.That(serializedHud.FindProperty("vitals").objectReferenceValue, Is.EqualTo(vitals));

            int activeStations = roots.SelectMany(root => root.GetComponentsInChildren<RefillZone>())
                .Count(zone => zone.isActiveAndEnabled);
            Assert.That(activeStations, Is.GreaterThanOrEqualTo(2));
            Physics.SyncTransforms();
            bool hasDeepSurface = roots.SelectMany(root => root.GetComponentsInChildren<Collider>())
                .Any(HasSurfaceBelowThirtyMetres);
            Assert.That(hasDeepSurface, Is.True, "The scene needs a solid collider surface below 30 m.");

            Assert.That(vitals.IsRefilling, Is.True, "The player spawns inside the camp refill zone.");
            float fullOxygen = vitals.Vitals.Settings.oxygenCapacity;
            Assert.That(vitals.Vitals.Oxygen, Is.EqualTo(fullOxygen));

            CharacterController controller = vitals.GetComponent<CharacterController>();
            Assert.That(controller, Is.Not.Null);
            controller.enabled = false;
            vitals.transform.position = new Vector3(0f, -10f, 0f);
            controller.enabled = true;
            Physics.SyncTransforms();

            yield return new WaitForSeconds(0.25f);
            Assert.That(vitals.IsRefilling, Is.False, "The arena center is outside the refill zones.");
            Assert.That(vitals.Vitals.Oxygen, Is.LessThan(fullOxygen), "Oxygen should drain outside camp.");
        }

        private static bool HasSurfaceBelowThirtyMetres(Collider collider)
        {
            if (!collider.enabled || collider.isTrigger)
                return false;

            Bounds bounds = collider.bounds;
            Vector3 origin = new Vector3(bounds.center.x, bounds.max.y + 1f, bounds.center.z);
            return collider.Raycast(new Ray(origin, Vector3.down), out RaycastHit hit, bounds.size.y + 2f)
                && hit.point.y < -30f;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            try
            {
                if (traversalScene.IsValid() && traversalScene.isLoaded)
                {
                    // Unity needs a loaded scene to remain after unloading the scene loaded in Single mode.
                    Scene emptyScene = SceneManager.CreateScene("Traversal test cleanup");
                    SceneManager.SetActiveScene(emptyScene);
                    yield return SceneManager.UnloadSceneAsync(traversalScene);
                }
            }
            finally
            {
                if (actions != null)
                    actions.devices = previousDevices;
                if (keyboard != null && keyboard.added)
                    InputSystem.RemoveDevice(keyboard);

                Cursor.lockState = previousCursorLock;
                Cursor.visible = previousCursorVisibility;
            }
        }
    }
}
#endif
