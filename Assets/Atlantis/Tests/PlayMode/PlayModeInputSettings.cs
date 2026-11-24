#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Atlantis.Tests.PlayMode
{
    internal sealed class PlayModeInputSettings
    {
        private InputSettings original;
        private InputSettings temporary;

        public void Apply()
        {
            original = InputSystem.settings;
            temporary = ScriptableObject.CreateInstance<InputSettings>();
            EditorUtility.CopySerialized(original, temporary);
            temporary.hideFlags = HideFlags.HideAndDontSave;
            temporary.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            temporary.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = temporary;
        }

        public void Restore()
        {
            if (temporary == null)
                return;

            try
            {
                InputSystem.settings = original;
            }
            finally
            {
                Object.Destroy(temporary);
                temporary = null;
            }
        }
    }
}
#endif
