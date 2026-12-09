#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Atlantis.Tests.PlayMode
{
    internal sealed class PlayModeInputSettings
    {
        private InputSettings original;
        private InputSettings temporary;
        private HideFlags originalFlags;
        private readonly HashSet<InputDevice> ownedDevices = new();

        public unsafe void Apply()
        {
            original = InputSystem.settings;
            temporary = ScriptableObject.CreateInstance<InputSettings>();
            EditorUtility.CopySerialized(original, temporary);
            // Input System 1.20 destroys a replaced settings object flagged HideAndDontSave. Neither the original
            // nor the temporary copy may carry that flag while they are swapped; this class destroys its own copy.
            originalFlags = original.hideFlags;
            original.hideFlags = HideFlags.DontSave;
            temporary.hideFlags = HideFlags.DontSave;
            temporary.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            temporary.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = temporary;
            InputSystem.onDeviceCommand += KeepSyntheticStateOnSync;
        }

        public T AddDevice<T>() where T : InputDevice
        {
            T device = InputSystem.AddDevice<T>();
            ownedDevices.Add(device);
            return device;
        }

        private unsafe long? KeepSyntheticStateOnSync(InputDevice device, InputDeviceCommand* command)
        {
            // Editor reactivation requests sync before it checks IgnoreFocus. A failed sync resets held inputs.
            return ownedDevices.Contains(device) && command->type == RequestSyncCommand.Type
                ? InputDeviceCommand.GenericSuccess : (long?)null;
        }

        public unsafe void Restore()
        {
            if (temporary == null)
                return;

            try
            {
                InputSystem.settings = original;
                original.hideFlags = originalFlags;
            }
            finally
            {
                InputSystem.onDeviceCommand -= KeepSyntheticStateOnSync;
                ownedDevices.Clear();
                Object.Destroy(temporary);
                temporary = null;
            }
        }
    }
}
#endif
