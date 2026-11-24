using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Atlantis.Player
{
    [DefaultExecutionOrder(-100)]
    public sealed class PlayerInputReader : MonoBehaviour
    {
        [SerializeField] private InputActionAsset actions;
        [SerializeField] private PlayerSwimController swim;
        [SerializeField] private FirstPersonLook look;

        [SerializeField] private PlayerInteractor interactor;

        private InputActionMap gameplay;
        private InputAction move;
        private InputAction lookDelta;
        private InputAction ascend;
        private InputAction descend;
        private InputAction sprint;
        private InputAction releaseCursor;
        private InputAction lockCursor;
        private InputAction interact;
        private InputAction command;
        private InputAction sonar;
        private int menuClosedFrame = -1;

        public event Action CommandPressed;
        public event Action SonarPressed;

        public void ResumeAfterMenu()
        {
            menuClosedFrame = Time.frameCount;
            enabled = true;
        }

        private void OnEnable()
        {
            if (swim == null || look == null)
            {
                Debug.LogError("PlayerInputReader requires Swim and Look component references.", this);
                enabled = false;
                return;
            }

            if (gameplay == null && !CacheActions())
            {
                enabled = false;
                return;
            }

            gameplay.Enable();
            if (Time.frameCount != menuClosedFrame)
                SetCursorLocked(true);
        }

        private void OnDisable()
        {
            if (gameplay == null)
                return;

            gameplay.Disable();
            if (swim != null)
            {
                swim.MoveInput = Vector2.zero;
                swim.VerticalInput = 0f;
                swim.SprintInput = false;
            }

            if (look != null)
                look.LookInput = Vector2.zero;

            SetCursorLocked(false);
        }

        private void Update()
        {
            if (Time.frameCount == menuClosedFrame)
                return;

            if (releaseCursor.WasPressedThisFrame())
                SetCursorLocked(false);
            else if (lockCursor.WasPressedThisFrame())
                SetCursorLocked(true);

            swim.MoveInput = move.ReadValue<Vector2>();
            swim.VerticalInput = (ascend.IsPressed() ? 1f : 0f) - (descend.IsPressed() ? 1f : 0f);
            swim.SprintInput = sprint.IsPressed();
            look.LookInput = Cursor.lockState == CursorLockMode.Locked
                ? lookDelta.ReadValue<Vector2>()
                : Vector2.zero;

            if (Cursor.lockState == CursorLockMode.Locked && interact?.WasPressedThisFrame() == true)
                interactor?.Interact();

            if (isActiveAndEnabled && Cursor.lockState == CursorLockMode.Locked && command?.WasPressedThisFrame() == true)
                CommandPressed?.Invoke();
            if (isActiveAndEnabled && Cursor.lockState == CursorLockMode.Locked && sonar?.WasPressedThisFrame() == true)
                SonarPressed?.Invoke();
        }

        private bool CacheActions()
        {
            InputActionMap map = actions != null ? actions.FindActionMap("Gameplay") : null;
            if (map == null)
            {
                Debug.LogError("PlayerInputReader requires an Input Action Asset with a Gameplay map.", this);
                return false;
            }

            move = map.FindAction("Move");
            lookDelta = map.FindAction("Look");
            ascend = map.FindAction("Ascend");
            descend = map.FindAction("Descend");
            sprint = map.FindAction("Sprint");
            releaseCursor = map.FindAction("ReleaseCursor");
            lockCursor = map.FindAction("LockCursor");
            interact = map.FindAction("Interact");
            command = map.FindAction("Command");
            sonar = map.FindAction("Sonar");
            if (move == null || lookDelta == null || ascend == null || descend == null ||
                sprint == null || releaseCursor == null || lockCursor == null)
            {
                Debug.LogError(
                    "PlayerInputReader requires Move, Look, Ascend, Descend, Sprint, ReleaseCursor, and LockCursor in Gameplay.",
                    this);
                return false;
            }

            gameplay = map;
            return true;
        }

        private static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
