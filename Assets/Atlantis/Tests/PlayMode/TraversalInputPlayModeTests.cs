#if UNITY_EDITOR
using System.Collections;
using Atlantis.Player;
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
        private ReadOnlyArray<InputDevice>? previousDevices;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisibility;

        [UnityTest]
        public IEnumerator TraversalPlayerSwimsAndStopsUsingOnlyTestKeyboard()
        {
            previousCursorLock = Cursor.lockState;
            previousCursorVisibility = Cursor.visible;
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

            PlayerInputReader reader = null;
            foreach (GameObject root in traversalScene.GetRootGameObjects())
            {
                reader = root.GetComponentInChildren<PlayerInputReader>();
                if (reader != null)
                    break;
            }

            Assert.That(reader, Is.Not.Null, "The traversal scene must contain a player input reader.");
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
