using System;
using Atlantis.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Atlantis.Player
{
    public enum PlayerMenu
    {
        None, Map, Inventory, Pause, Workbench, MantaBond, Shark, ExpeditionResult, Terminal, CreatureCommands,
#if UNITY_EDITOR || ATLANTIS_DEV
        Developer
#endif
    }

    [DefaultExecutionOrder(-100)]
    public sealed class PlayerInputReader : MonoBehaviour
    {
        public const int ProfilePauseOption = 4;
        public const float EquipmentWheelDeadZone = 0.3f;
        [SerializeField] private InputActionAsset actions;
        [SerializeField] private PlayerSwimController swim;
        [SerializeField] private FirstPersonLook look;
        [SerializeField] private PlayerInteractor interactor;

        private InputActionMap gameplay;
        private InputAction move, lookDelta, analogLook, ascend, descend, sprint, interact, command, sonar;
        private InputAction mapAction, mark, shallower, deeper, inventory, pause, back, cancel, submit, navigate;
        private InputAction save, startPause, useTool, cycleExcavationTool, equipmentWheel, creatureCommands;
        private PlayerVitals vitals;
        private PlayerExploration exploration;
        private ExcavationTool excavation;
        private DiverEquipment equipment;
        private Action onClose;
        private Action<int> onSubmit;
        private int rowCount;
        private int menuChangeFrame = -1;
        private bool resumeSwimming;
        private int previousNavigation;
        private float previousTimeScale;
        private PlayerMenu activeMenu;
        private bool miniGame;
        private bool miniGamePaused;
        private int selectedRow, pauseRow;
        private bool wheelAwaitingRelease, mouseToolPress;
        private bool applicationFocused = true, applicationPaused, wheelUsesGamepad;
        private int wheelProbeSlot = -1;

        public bool IsEquipmentWheelOpen { get; private set; }
        internal bool WheelCapturesInput => IsEquipmentWheelOpen || wheelAwaitingRelease;
        public int HighlightedEquipmentSlot { get; private set; }
        public Vector2 EquipmentWheelPointer { get; private set; }
        public int EquipmentSlotCount => excavation != null ? excavation.EquipmentSlotCount : 0;
        public string EquipmentSlotName(int slot) => excavation.EquipmentSlotName(slot);
        public void HoldEquipmentWheelForProbe(int slot) => wheelProbeSlot = slot;
        public static Vector2 EquipmentSlotDirection(int slot, int count)
        {
            float angle = Mathf.PI * 2f * slot / count;
            return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
        }

        public static int EquipmentSlotFromDirection(Vector2 direction, int count, int currentSlot)
        {
            if (count < 2 || direction.sqrMagnitude < EquipmentWheelDeadZone * EquipmentWheelDeadZone)
                return currentSlot;
            float turns = Mathf.Atan2(direction.x, direction.y) / (2f * Mathf.PI);
            return (Mathf.RoundToInt(turns * count) + count) % count;
        }

        public PlayerMenu Menu => miniGamePaused ? PlayerMenu.Pause : activeMenu;
        public bool IsMapOpen => Menu == PlayerMenu.Map;
        public bool HasMenu => Menu != PlayerMenu.None;
        public int SelectedRow => miniGamePaused ? pauseRow : selectedRow;
        internal int CreatureMenuSpeciesDirection
        {
            get
            {
                Vector2 direction = navigate?.ReadValue<Vector2>() ?? Vector2.zero;
                return Mathf.Abs(direction.x) > Mathf.Max(0.5f, Mathf.Abs(direction.y)) ? Math.Sign(direction.x) : 0;
            }
        }
        public ExcavationSite ProfileSite => gameObject.scene.name == DigProfileArgument.SceneName &&
            excavation != null && excavation.HomeSite != null && excavation.HomeSite.Profile != null
                ? excavation.HomeSite : null;
        public int PauseOptionCount => ProfilePauseOption + (ProfileSite != null ? 1 : 0);
        public string ProfileSwitchSaveWarning { get; set; }
        public bool AwaitingProfileSwitchConfirmation
        {
            get => profileSwitchArmed;
            set
            {
                profileSwitchArmed = value;
                profileSwitchArmedFrame = value ? Time.frameCount : -1;
            }
        }
        // Two submits in the arming frame (keyboard + mouse) must not confirm before the warning is visible.
        public bool ProfileSwitchConfirmable => profileSwitchArmed && Time.frameCount > profileSwitchArmedFrame;
        private bool profileSwitchArmed;
        private int profileSwitchArmedFrame = -1;
        public bool MapAvailable { get; set; }
        public bool InventoryAvailable { get; set; }
        public string RowLabel(int row, string text) => row == SelectedRow ? "▶ " + text : text;
        public bool UsesGamepad { get; private set; }
        public string Hint(string keyboard, string gamepad) => UsesGamepad ? $"[{gamepad}]" : $"[{keyboard}]";
        public bool AppliedLook => look != null && look.AppliedLook;
        public Vector2 MoveInput => swim.MoveInput;
        public float VerticalInput => swim.VerticalInput;
        internal bool RideToolPressed { get; private set; }
        // The frame the ascend key went down. VerticalInput also changes when descend is released or a menu
        // closes over a held key; neither is a new press.
        internal bool AscendPressed { get; private set; }
        internal bool SwimmingSuspendedByMenu => HasMenu && resumeSwimming;
        public bool IsUseToolHeld => isActiveAndEnabled && !HasMenu && !WheelCapturesInput && menuChangeFrame != Time.frameCount &&
            excavation?.ExistingCompanions?.IsPlacingArea != true &&
            useTool?.IsPressed() == true;
        public bool CanUseResourceShortcut => GameplayRules.LegacySystems &&
            isActiveAndEnabled && !HasMenu && !WheelCapturesInput && useTool != null &&
            (equipment == null || equipment.Selected == DiverTool.Excavation);
        internal bool ReleasedUseToolThisFrame => useTool?.WasReleasedThisFrame() == true;
        public Gamepad ToolGamepad => useTool?.activeControl?.device as Gamepad;

        public event Action CommandPressed;
        public event Action SonarPressed;
        public event Action UseToolPressed;
        public event Action ManualSavePressed;
        public event Action ControlledExitPressed;
        public event Action<int> PauseOptionSelected;
        public event Action<int> MapLayerStepPressed;
        public event Action<float> MenuScrolled;

        public void RequestManualSave() => ManualSavePressed?.Invoke();
        public void RequestExit() => ControlledExitPressed?.Invoke();
        public void NotePointerInput()
        {
            if (Event.current?.rawType is EventType.MouseUp or EventType.ScrollWheel)
                UsesGamepad = false;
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

            TryGetComponent(out vitals);
            TryGetComponent(out exploration);
            TryGetComponent(out excavation);
            TryGetComponent(out equipment);
            if (vitals != null)
            {
                vitals.Died += CloseAllMenus;
                vitals.Respawned += CloseAllMenus;
            }
            foreach (InputAction action in gameplay.actions)
                action.performed += TrackDevice;
            gameplay.Enable();
            SetCursorLocked(true);
        }

        private void OnDisable()
        {
            if (vitals != null)
            {
                vitals.Died -= CloseAllMenus;
                vitals.Respawned -= CloseAllMenus;
            }
            CloseAllMenus();
            wheelAwaitingRelease = false;
            if (gameplay == null)
                return;
            foreach (InputAction action in gameplay.actions)
                action.performed -= TrackDevice;
            gameplay.Disable();
            ClearInput();
            SetCursorLocked(false);
        }

        public bool TryOpenMenu(PlayerMenu menu, int rows = 0, Action<int> select = null, Action close = null,
            bool isMiniGame = false)
        {
            if (HasMenu || menu == PlayerMenu.None || !isActiveAndEnabled)
                return false;
            if (menu == PlayerMenu.Map && (!MapAvailable || exploration == null || !exploration.isActiveAndEnabled))
                return false;
            if ((menu == PlayerMenu.Inventory && !GameplayRules.LegacySystems) ||
                ((menu == PlayerMenu.Inventory || menu == PlayerMenu.Pause) && !InventoryAvailable))
                return false;

            activeMenu = menu;
            IsEquipmentWheelOpen = false;
            miniGame = isMiniGame;
            rowCount = rows;
            selectedRow = 0;
            onSubmit = select;
            onClose = close;
            menuChangeFrame = Time.frameCount;
            previousNavigation = NavigationDirection();
            resumeSwimming = swim.enabled;
            if (resumeSwimming)
                swim.enabled = false;
            ClearInput();
            SetCursorLocked(false);
            if (menu == PlayerMenu.Pause)
            {
                previousTimeScale = Time.timeScale;
                Time.timeScale = 0f;
            }
            if (menu == PlayerMenu.Map)
                exploration?.RecordJournalViewed();
            return true;
        }

        // Menus whose rows change while open (boat terminals) keep the selection in range.
        public void SetMenuRows(int rows, int? selection = null)
        {
            if (!HasMenu || miniGamePaused)
                return;
            rowCount = Mathf.Max(0, rows);
            selectedRow = rowCount == 0 ? 0 : Mathf.Clamp(selection ?? selectedRow, 0, rowCount - 1);
        }

        public void CloseMenu(PlayerMenu menu)
        {
            if (Menu == menu)
                CloseMenu();
            else if (miniGamePaused && activeMenu == menu)
                CloseAllMenus();
        }

        internal void SetRideControls(bool riding)
        {
            if (HasMenu)
                resumeSwimming = !riding;
            swim.enabled = !riding && !HasMenu;
            RideToolPressed = false;
            ClearInput();
        }

        internal void CloseAllMenus()
        {
            IsEquipmentWheelOpen = false;
            if (miniGamePaused)
                CloseMenu();
            CloseMenu();
        }

        private void CloseMenu()
        {
            if (!HasMenu)
                return;

            if (Menu == PlayerMenu.Pause)
            {
                Time.timeScale = previousTimeScale;
                AwaitingProfileSwitchConfirmation = false;
            }
            menuChangeFrame = Time.frameCount;
            if (miniGamePaused)
            {
                miniGamePaused = false;
                previousNavigation = NavigationDirection();
                return;
            }
            activeMenu = PlayerMenu.None;
            miniGame = false;
            if (resumeSwimming && swim != null)
                swim.enabled = true;
            SetCursorLocked(isActiveAndEnabled);
            Action close = onClose;
            onClose = null;
            onSubmit = null;
            close?.Invoke();
        }

        private void Update()
        {
            RideToolPressed = AscendPressed = false;
            if (wheelProbeSlot >= 0)
            {
                ClearInput();
                IsEquipmentWheelOpen = true;
                HighlightedEquipmentSlot = wheelProbeSlot;
                EquipmentWheelPointer = EquipmentSlotDirection(wheelProbeSlot, EquipmentSlotCount);
                return;
            }
            if (menuChangeFrame == Time.frameCount)
                return;

            if (Pressed(save))
                RequestManualSave();
            if (HasMenu)
            {
                UpdateEquipmentWheel(canOpen: false);
                UpdateMenu();
                return;
            }

            var companions = excavation != null ? excavation.ExistingCompanions : null;
            if (companions != null && companions.IsPlacingArea)
            {
                ApplyLocomotionInputs();
                float resize = Mouse.current?.scroll.ReadValue().y ?? 0f;
                if (resize == 0f && Gamepad.current is Gamepad pad)
                    resize = (pad.dpad.up.wasPressedThisFrame ? 1f : 0f) - (pad.dpad.down.wasPressedThisFrame ? 1f : 0f);
                if (resize == 0f && navigate?.activeControl?.device is Keyboard && Pressed(navigate))
                    resize = navigate.ReadValue<Vector2>().y;
                companions.UpdateAreaPlacement(Pressed(useTool) || Pressed(submit) && submit.activeControl?.device is Gamepad,
                    Pressed(back) || Pressed(cancel) || Pressed(pause) ||
                    Pressed(startPause) || Pressed(creatureCommands), resize);
                if (!companions.IsPlacingArea && (equipmentWheel?.IsPressed() == true || WheelControlIsPressed()))
                    CancelWheelForInterruption();
                return;
            }

            if (Pressed(pause) || Pressed(startPause))
                TryOpenMenu(PlayerMenu.Pause, PauseOptionCount, SelectPauseOption);
            else if (Pressed(inventory))
                TryOpenMenu(PlayerMenu.Inventory);
            else if (Pressed(mapAction))
                TryOpenMenu(PlayerMenu.Map);
            if (HasMenu)
                return;

            bool riding = excavation?.IsMounted == true;
            if (UpdateEquipmentWheel(canOpen: !riding))
                return;
            if (Pressed(creatureCommands) && excavation != null && excavation.Companions.OpenMenu())
                return;

            ApplyLocomotionInputs();

            bool gamepadGuidePress = Gamepad.current?.rightStickButton.wasPressedThisFrame == true;
            bool guideDismissed = (gamepadGuidePress || Keyboard.current?.f1Key.wasPressedThisFrame == true) &&
                exploration?.TryDismissWhaleGuide() == true;

            if (riding)
            {
                if (Pressed(interact))
                    interactor?.Interact();
                else
                    RideToolPressed = Pressed(useTool);
                return;
            }

            if (Pressed(interact))
                interactor?.Interact();
            else if (Pressed(cycleExcavationTool) &&
                !(gamepadGuidePress && guideDismissed && cycleExcavationTool.activeControl?.device is Gamepad) &&
                excavation != null && excavation.SwitchTool())
            {
                // A fresh press can arrive alongside the cycle and belongs to the newly selected tool.
                // A button that was already held still has to be released after switching.
                if (Pressed(useTool))
                {
                    SetCursorLocked(true);
                    UseToolPressed?.Invoke();
                }
                return;
            }
            else if (Pressed(useTool))
            {
                SetCursorLocked(true);
                bool usedResource = CanUseResourceShortcut && interactor?.TryUseResource() == true;
                if (!HasMenu && !usedResource)
                    UseToolPressed?.Invoke();
            }
            if (!HasMenu && Pressed(command))
                CommandPressed?.Invoke();
            if (GameplayRules.LegacySystems && !HasMenu && Pressed(sonar))
                SonarPressed?.Invoke();
        }

        private void ApplyLocomotionInputs()
        {
            swim.MoveInput = move.ReadValue<Vector2>();
            AscendPressed = ascend.WasPressedThisFrame();
            swim.VerticalInput = (ascend.IsPressed() ? 1f : 0f) - (descend.IsPressed() ? 1f : 0f);
            swim.SprintInput = sprint.IsPressed();
            look.LookInput = lookDelta.ReadValue<Vector2>();
            look.AnalogInput = analogLook?.ReadValue<Vector2>() ?? Vector2.zero;
        }

        private bool UpdateEquipmentWheel(bool canOpen)
        {
            if (!applicationFocused || applicationPaused)
                return false;

            bool keyHeld = equipmentWheel?.IsPressed() == true;
            if (wheelAwaitingRelease)
            {
                ClearInput();
                // Focus changes can cancel the action while a bound button remains held.
                wheelAwaitingRelease = keyHeld || WheelControlIsPressed();
                if (!wheelAwaitingRelease && !HasMenu)
                    menuChangeFrame = Time.frameCount;
                return true;
            }

            if (!canOpen || (!keyHeld && !IsEquipmentWheelOpen))
                return false;
            if (excavation == null || !excavation.CanSelectEquipment || EquipmentSlotCount <= 1)
            {
                if (!IsEquipmentWheelOpen)
                    return false;
                IsEquipmentWheelOpen = false;
                return true;
            }

            if (!IsEquipmentWheelOpen)
            {
                IsEquipmentWheelOpen = true;
                HighlightedEquipmentSlot = excavation.EquipmentSlot;
                EquipmentWheelPointer = Vector2.zero;
            }
            ClearInput();
            // The wheel action no longer has an active control on release. Retain the held input source.
            if (keyHeld)
                wheelUsesGamepad = equipmentWheel.activeControl?.device is Gamepad;
            EquipmentWheelPointer = wheelUsesGamepad ? analogLook?.ReadValue<Vector2>() ?? Vector2.zero :
                Vector2.ClampMagnitude(EquipmentWheelPointer + lookDelta.ReadValue<Vector2>() * 0.05f, 1f);
            int centerSlot = wheelUsesGamepad ? HighlightedEquipmentSlot : excavation.EquipmentSlot;
            HighlightedEquipmentSlot = EquipmentSlotFromDirection(EquipmentWheelPointer, EquipmentSlotCount, centerSlot);
            if (!keyHeld || (!wheelUsesGamepad && Pressed(useTool) && mouseToolPress))
            {
                wheelAwaitingRelease = keyHeld;
                CommitEquipmentWheel();
            }
            return true;
        }

        private bool WheelControlIsPressed()
        {
            if (equipmentWheel == null)
                return false;
            foreach (InputControl control in equipmentWheel.controls)
                if (control is ButtonControl { isPressed: true })
                    return true;
            return false;
        }

        private void CommitEquipmentWheel()
        {
            IsEquipmentWheelOpen = false;
            excavation.SelectEquipmentSlot(HighlightedEquipmentSlot);
            menuChangeFrame = Time.frameCount;
        }

        public bool MenuSubmitPressed => HasMenu && menuChangeFrame != Time.frameCount && Pressed(submit);

        private void UpdateMenu()
        {
            if (!miniGamePaused && miniGame && InventoryAvailable && Pressed(startPause))
            {
                previousTimeScale = Time.timeScale;
                Time.timeScale = 0f;
                miniGamePaused = true;
                pauseRow = 0;
                menuChangeFrame = Time.frameCount;
                previousNavigation = NavigationDirection();
                return;
            }
            if (Pressed(back) || Pressed(cancel) || (Menu == PlayerMenu.Pause && Pressed(startPause)) ||
                (Menu == PlayerMenu.CreatureCommands && Pressed(creatureCommands)) ||
                (IsMapOpen && Pressed(mapAction)) || (Menu == PlayerMenu.Inventory && Pressed(inventory)) ||
                (Menu is PlayerMenu.Workbench or PlayerMenu.Terminal && Pressed(interact) && interact.activeControl?.device is Keyboard))
            {
                CloseMenu();
                return;
            }

            if (IsMapOpen || Menu == PlayerMenu.Inventory)
            {
                float scroll = analogLook?.ReadValue<Vector2>().y ?? 0f;
                if (Mathf.Abs(scroll) > 0.15f)
                    MenuScrolled?.Invoke(-scroll * 600f * Time.unscaledDeltaTime);
            }

            if (IsMapOpen)
            {
                if (Pressed(mark))
                    exploration.PlaceMarker();
                int step = (Pressed(deeper) ? 1 : 0) - (Pressed(shallower) ? 1 : 0);
                if (step != 0)
                    MapLayerStepPressed?.Invoke(step);
                return;
            }

            int direction = NavigationDirection();
            int rows = miniGamePaused ? PauseOptionCount : rowCount;
            if (rows > 0 && direction != 0 && direction != previousNavigation)
            {
                int next = (SelectedRow + direction + rows) % rows;
                if (miniGamePaused)
                    pauseRow = next;
                else
                    selectedRow = next;
            }
            previousNavigation = direction;
            if (MenuSubmitPressed)
            {
                if (miniGamePaused)
                    SelectPauseOption(pauseRow);
                else
                    onSubmit?.Invoke(selectedRow);
            }
        }

        private int NavigationDirection()
        {
            Vector2 direction = navigate?.ReadValue<Vector2>() ?? Vector2.zero;
            if (direction.sqrMagnitude < 0.25f)
                return 0;
            if (Menu == PlayerMenu.CreatureCommands && Mathf.Abs(direction.x) > Mathf.Abs(direction.y))
                return 0;
            float axis = Mathf.Abs(direction.y) >= Mathf.Abs(direction.x) ? -direction.y : direction.x;
            return axis > 0f ? 1 : -1;
        }
        public void SelectPauseOption(int row)
        {
            if (Menu != PlayerMenu.Pause)
                return;
            if (row == 0)
                CloseMenu();
            else
                PauseOptionSelected?.Invoke(row);
        }
        private static bool Pressed(InputAction action) => action?.WasPressedThisFrame() == true;
        private void TrackDevice(InputAction.CallbackContext context)
        {
            InputAction action = context.action;
            if (action == useTool)
                mouseToolPress = context.control.device is Mouse mouse && context.control == mouse.leftButton;
            bool used = action == save || (!HasMenu && action != navigate && action != submit &&
                action != back && action != cancel && action != shallower && action != deeper && action != mark &&
                (action != mapAction || MapAvailable) && (action != cycleExcavationTool || excavation != null) &&
                ((action != inventory && action != pause && action != startPause) || InventoryAvailable));
            if (HasMenu)
            {
                used |= action == back || action == cancel ||
                    (action == startPause && InventoryAvailable && (miniGame || Menu == PlayerMenu.Pause)) ||
                    ((miniGamePaused || rowCount > 0) && (action == submit ||
                        (action == navigate && context.ReadValue<Vector2>().sqrMagnitude >= 0.25f))) ||
                    (IsMapOpen && (action == mapAction || action == mark || action == shallower || action == deeper)) ||
                    (Menu == PlayerMenu.Inventory && action == inventory) ||
                    ((IsMapOpen || Menu == PlayerMenu.Inventory) && action == analogLook &&
                        Mathf.Abs(context.ReadValue<Vector2>().y) > 0.15f) ||
                    (Menu is PlayerMenu.Workbench or PlayerMenu.Terminal && action == interact && context.control.device is Keyboard);
            }
            if (used)
                UsesGamepad = context.control.device is Gamepad;
        }

        private void ClearInput()
        {
            AscendPressed = false;
            if (swim != null)
            {
                swim.MoveInput = Vector2.zero;
                swim.VerticalInput = 0f;
                swim.SprintInput = false;
            }
            if (look != null)
                look.LookInput = look.AnalogInput = Vector2.zero;
        }

        private bool CacheActions()
        {
            InputActionMap map = actions != null ? actions.FindActionMap("Gameplay") : null;
            if (map == null)
            {
                Debug.LogError("PlayerInputReader requires an Input Action Asset with a Gameplay map.", this);
                return false;
            }
            move = map?.FindAction("Move");
            lookDelta = map?.FindAction("Look");
            ascend = map?.FindAction("Ascend");
            descend = map?.FindAction("Descend");
            sprint = map?.FindAction("Sprint");
            if (move == null || lookDelta == null || ascend == null || descend == null || sprint == null)
            {
                Debug.LogError("PlayerInputReader requires Swim and Look actions in the Gameplay map.", this);
                return false;
            }

            analogLook = map.FindAction("AnalogLook");
            interact = map.FindAction("Interact");
            command = map.FindAction("Command");
            creatureCommands = map.FindAction("CreatureCommands");
            sonar = map.FindAction("Sonar");
            mapAction = map.FindAction("Map");
            mark = map.FindAction("Mark");
            shallower = map.FindAction("ShallowerMapLayer");
            deeper = map.FindAction("DeeperMapLayer");
            inventory = map.FindAction("Inventory");
            pause = map.FindAction("Pause");
            back = map.FindAction("Back");
            cancel = map.FindAction("Cancel");
            submit = map.FindAction("Submit");
            navigate = map.FindAction("Navigate");
            save = map.FindAction("ManualSave");
            startPause = map.FindAction("StartPause");
            useTool = map.FindAction("UseTool");
            cycleExcavationTool = map.FindAction("CycleExcavationTool");
            equipmentWheel = map.FindAction("EquipmentWheel");
            gameplay = map;
            return true;
        }

        private static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void OnApplicationFocus(bool focused)
        {
            applicationFocused = focused;
            if (!focused)
                CancelWheelForInterruption();
            if (focused && isActiveAndEnabled)
                SetCursorLocked(!HasMenu);
        }

        private void OnApplicationPause(bool paused)
        {
            applicationPaused = paused;
            if (paused)
                CancelWheelForInterruption();
        }

        private void CancelWheelForInterruption()
        {
            if (wheelProbeSlot >= 0 || excavation == null)
                return;
            IsEquipmentWheelOpen = false;
            HighlightedEquipmentSlot = -1;
            EquipmentWheelPointer = Vector2.zero;
            wheelAwaitingRelease = true;
            ClearInput();
        }
    }
}
