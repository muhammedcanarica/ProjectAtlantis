using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Atlantis.Presentation
{
    public sealed class CinematicCharacterSelection : MonoBehaviour
    {
        public const string SceneName = "CharacterSelection";
        private const float Span = 0.685f;
        private const float Slant = 0.28f;
        private const int StartControl = 2, BackControl = 3;

        [Serializable]
        public sealed class ChoiceLabel
        {
            public Text Name;
            public Image Marker;
            public Image Underline;
            public Color Accent;
        }

        [SerializeField] private CharacterSelectionStage[] stages;
        [SerializeField] private ChoiceLabel[] labels;
        [SerializeField] private RawImage composite;
        [SerializeField] private CanvasGroup picker, landing;
        [SerializeField] private Image landingButton;
        [SerializeField] private RectTransform startZone, backZone, enterZone, quitZone;
        [SerializeField] private Image startFill, startBorder;
        [SerializeField] private Text startLabel, backLabel, enterLabel, quitLabel;
        [SerializeField] private AudioSource ambience, sounds;
        [SerializeField] private string entryScene = "Prototype_CoralGardens";

        private static readonly int LeftTex = Shader.PropertyToID("_LeftTex");
        private static readonly int RightTex = Shader.PropertyToID("_RightTex");
        private static readonly int Clock = Shader.PropertyToID("_Clock");
        private static readonly int Aspect = Shader.PropertyToID("_Aspect");
        private static readonly int SideFade = Shader.PropertyToID("_SideFade");
        private static readonly int Dive = Shader.PropertyToID("_Dive");
        private static readonly int Landing = Shader.PropertyToID("_Landing");
        private static readonly Color Gold = new(0.99f, 0.89f, 0.69f);
        private static readonly Color Cream = new(0.91f, 0.89f, 0.85f);
        private static readonly Color Dim = new(0.61f, 0.70f, 0.74f);

        private Material display;
        private InputAction navigate, submit, cancel;
        private Vector2 previousPointer, parallax, easedParallax, attention, sceneDim;
        private Vector2Int previousDirection;
        private bool keyboardMode, title, transitioning;
        private int focus = -1, selected = -1;
        private float dive, landingBlend, nextHoverSound;

        internal int SelectedIndex => selected;
        internal int FocusedIndex => focus;
        internal bool IsLanding => title;
        internal bool IsTransitioning => transitioning;
        internal CharacterSelectionStage[] Stages => stages;

        public void Configure(CharacterSelectionStage[] previews, ChoiceLabel[] nameLabels, RawImage background,
            CanvasGroup choices, CanvasGroup titleScreen, RectTransform play, RectTransform back,
            RectTransform enter, RectTransform quit, Image buttonFill, Image buttonBorder,
            Image titleFill, Text playText, Text backText, Text enterText, Text quitText,
            AudioSource underwater, AudioSource oneShots)
        {
            stages = previews;
            labels = nameLabels;
            composite = background;
            picker = choices;
            landing = titleScreen;
            startZone = play;
            backZone = back;
            enterZone = enter;
            quitZone = quit;
            startFill = buttonFill;
            startBorder = buttonBorder;
            landingButton = titleFill;
            startLabel = playText;
            backLabel = backText;
            enterLabel = enterText;
            quitLabel = quitText;
            ambience = underwater;
            sounds = oneShots;
        }

        private void Awake()
        {
            display = new Material(composite.material);
            composite.material = display;
            display.SetFloat("_Slant", Slant);
            display.SetFloat("_Span", Span);
            previousPointer = Mouse.current?.position.ReadValue() ?? Vector2.zero;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            navigate = new InputAction("Selection navigation", InputActionType.Value, expectedControlType: "Vector2");
            navigate.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            navigate.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            navigate.AddBinding("<Gamepad>/dpad");
            navigate.AddBinding("<Gamepad>/leftStick");
            submit = new InputAction("Selection submit", InputActionType.Button);
            submit.AddBinding("<Keyboard>/enter");
            submit.AddBinding("<Keyboard>/numpadEnter");
            submit.AddBinding("<Keyboard>/space");
            submit.AddBinding("<Gamepad>/buttonSouth");
            cancel = new InputAction("Selection back", InputActionType.Button);
            cancel.AddBinding("<Keyboard>/escape");
            cancel.AddBinding("<Gamepad>/buttonEast");
            navigate.Enable();
            submit.Enable();
            cancel.Enable();

            var remembered = AtlanteanPlayerVisual.RememberedChoice;
            selected = Array.FindIndex(stages, stage => stage.Choice == remembered);
            ambience.clip = ProceduralAudio.Water;
            ambience.volume = 0f;
            ambience.Play();
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (!transitioning)
                ReadInput();

            float blend = 1f - Mathf.Exp(-6f * dt);
            float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
            landingBlend = Mathf.Lerp(landingBlend, title ? 1f : 0f, blend);
            if (!title || stages[0].gameObject.activeSelf && landingBlend < 0.995f)
                UpdateStageCameras(aspect, blend, dt);
            else if (landingBlend >= 0.995f && stages[0].gameObject.activeSelf)
                SetPreviewsActive(false);

            display.SetFloat(Clock, Time.unscaledTime);
            display.SetFloat(Aspect, aspect);
            display.SetFloat(Landing, landingBlend);
            display.SetFloat(Dive, dive);
            display.SetVector(SideFade, new Vector4(sceneDim.x, sceneDim.y, 0, 0));
            ambience.volume = Mathf.Lerp(ambience.volume, transitioning ? 0f : 0.12f, blend * 0.6f);
            picker.alpha = (1f - landingBlend) * (1f - Mathf.SmoothStep(0, 1, dive * 1.65f));
            landing.alpha = landingBlend;
            UpdateLabels(blend);
        }

        private void UpdateStageCameras(float aspect, float blend, float dt)
        {
            float heroOffset = Mathf.Clamp(0.242f / Mathf.Pow(aspect / (16f / 9f), 0.17f), 0.19f, 0.265f);
            float leftCentre = (0.5f - heroOffset) / Span - 0.5f;
            float rightCentre = -leftCentre;
            for (int side = 0; side < stages.Length; side++)
            {
                float emphasis = focus == side ? 1f : focus < 0 ? 0f : 0.12f;
                if (focus >= StartControl || focus < 0)
                    emphasis = selected == side ? 0.67f : 0f;
                if (transitioning)
                    emphasis = side == selected ? 1f : 0f;

                attention[side] = Mathf.Lerp(attention[side], emphasis, blend);
                sceneDim[side] = Mathf.Lerp(sceneDim[side], (focus is 0 or 1 && focus != side) ||
                    (selected >= 0 && selected != side && focus >= StartControl) ||
                    (transitioning && side != selected) ? 1f : 0f, blend);
            }

            // Render only the two regions that can survive the diagonal mask.
            int height = Mathf.Min(Screen.height, 1440);
            int width = Mathf.Max(1, Mathf.RoundToInt(height * aspect * Span));
            easedParallax = Vector2.Lerp(easedParallax, parallax, blend);
            for (int side = 0; side < stages.Length; side++)
            {
                var stage = stages[side];
                stage.Allocate(width, height);
                stage.Frame(side == 0 ? leftCentre : rightCentre, attention[side],
                    selected == side ? dive : 0f, easedParallax, dt);
                display.SetTexture(side == 0 ? LeftTex : RightTex, stage.Target);
                var label = labels[side].Name.rectTransform;
                float x = 0.5f + (side == 0 ? -heroOffset : heroOffset);
                label.parent.GetComponent<RectTransform>().anchorMin = new Vector2(x, 0.154f);
                label.parent.GetComponent<RectTransform>().anchorMax = new Vector2(x, 0.154f);
            }
        }

        private void UpdateLabels(float blend)
        {
            for (int side = 0; side < labels.Length; side++)
            {
                ChoiceLabel label = labels[side];
                bool chosen = selected == side;
                Color color = chosen ? Gold : focus == side ? label.Accent : Cream;
                label.Name.color = Color.Lerp(label.Name.color, color, blend);
                Color line = label.Accent;
                line.a = chosen ? 0.98f : focus == side ? 0.64f : 0.32f;
                label.Underline.color = Color.Lerp(label.Underline.color, line, blend);
                label.Marker.color = Color.Lerp(label.Marker.color,
                    chosen ? Gold : new Color(line.r, line.g, line.b, focus == side ? 0.42f : 0f), blend);
            }

            bool ready = selected >= 0;
            bool startFocus = ready && focus == StartControl;
            startLabel.color = Color.Lerp(startLabel.color, !ready ? Dim : startFocus ? Color.white : Gold, blend);
            startBorder.color = Color.Lerp(startBorder.color, !ready ? new Color(0.31f, 0.46f, 0.51f, 0.7f) :
                startFocus ? new Color(1f, 0.91f, 0.73f) : new Color(0.69f, 0.59f, 0.42f), blend);
            startFill.color = Color.Lerp(startFill.color, startFocus ? new Color(0.13f, 0.28f, 0.34f) :
                new Color(0.025f, 0.079f, 0.112f, 0.93f), blend);
            backLabel.color = Color.Lerp(backLabel.color, !title && focus == BackControl ? Gold : Cream, blend);
            enterLabel.color = Color.Lerp(enterLabel.color, title && focus != BackControl ? Gold : Cream, blend);
            quitLabel.color = Color.Lerp(quitLabel.color, title && focus == BackControl ? Gold : Dim, blend);
            landingButton.color = Color.Lerp(landingButton.color, title && focus != BackControl ?
                new Color(0.10f, 0.22f, 0.27f) : new Color(0.025f, 0.079f, 0.112f), blend);
        }

        private void ReadInput()
        {
            Vector2 move = navigate.ReadValue<Vector2>();
            Vector2Int direction = move.sqrMagnitude < 0.43f ? Vector2Int.zero :
                Mathf.Abs(move.x) > Mathf.Abs(move.y) ? new Vector2Int(Math.Sign(move.x), 0) :
                new Vector2Int(0, Math.Sign(move.y));

            if (cancel.WasPressedThisFrame())
            {
                if (title)
                    ShowPicker();
                else
                    Back();
                return;
            }

            if (direction != Vector2Int.zero && direction != previousDirection)
            {
                keyboardMode = true;
                if (title)
                    Focus(direction.y < 0 || direction.x < 0 ? BackControl : StartControl);
                else if (direction.y < 0)
                    Focus(focus == StartControl || selected < 0 ? BackControl : StartControl);
                else if (direction.y > 0)
                    Focus(focus == BackControl && selected >= 0 ? StartControl : Mathf.Max(selected, 0));
                else
                    Focus(direction.x < 0 ? 0 : 1);
            }
            previousDirection = direction;

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 point = mouse.position.ReadValue();
                bool click = mouse.leftButton.wasPressedThisFrame;
                if (click || (point - previousPointer).sqrMagnitude > 0.25f)
                {
                    keyboardMode = false;
                    Vector2 uv = new(point.x / Mathf.Max(1, Screen.width), point.y / Mathf.Max(1, Screen.height));
                    parallax = Vector2.ClampMagnitude((uv - Vector2.one * 0.5f) * 2f, 1f);
                    Focus(PointToControl(point, uv));
                    if (click)
                        ActivateFocus();
                }
                previousPointer = point;
            }

            if (submit.WasPressedThisFrame())
            {
                if (!keyboardMode)
                {
                    keyboardMode = true;
                    parallax = Vector2.zero;
                    if (focus < 0)
                        Focus(title || selected >= 0 ? StartControl : 0);
                }
                ActivateFocus();
            }
        }

        private int PointToControl(Vector2 point, Vector2 uv)
        {
            bool InZone(RectTransform zone) => RectTransformUtility.RectangleContainsScreenPoint(zone, point);

            if (title)
                return InZone(enterZone) ? StartControl : InZone(quitZone) ? BackControl : -1;
            if (InZone(backZone))
                return BackControl;
            if (InZone(startZone))
                return StartControl;
            if (uv.y < 0.135f || uv.y > 0.882f || uv.x is < 0f or > 1f)
                return -1;
            return uv.x < 0.5f + Slant * (uv.y - 0.5f) ? 0 : 1;
        }

        private void Focus(int control)
        {
            if (focus == control)
                return;
            focus = control;
            if (control < 0 || Time.unscaledTime < nextHoverSound)
                return;
            sounds.pitch = control == 1 ? 1.17f : 1.02f;
            sounds.PlayOneShot(ProceduralAudio.Pop, 0.10f);
            nextHoverSound = Time.unscaledTime + 0.12f;
        }

        private void ActivateFocus()
        {
            if (title)
            {
                if (focus == StartControl)
                    ShowPicker();
                else if (focus == BackControl)
                    Application.Quit();
                return;
            }

            switch (focus)
            {
                case 0:
                case 1:
                    if (selected != focus)
                    {
                        if (selected >= 0)
                            stages[selected].Rest();
                        selected = focus;
                        stages[selected].Celebrate();
                        sounds.pitch = selected == 1 ? 1.11f : 0.97f;
                        sounds.PlayOneShot(ProceduralAudio.Chime, 0.24f);
                        sounds.PlayOneShot(ProceduralAudio.Surface, 0.12f);
                    }
                    else if (keyboardMode)
                        Focus(StartControl);
                    break;
                case StartControl when selected >= 0:
                    StartCoroutine(Confirm());
                    break;
                case BackControl:
                    Back();
                    break;
            }
        }

        private IEnumerator Confirm()
        {
            if (!Application.CanStreamedLevelBeLoaded(entryScene))
            {
                Debug.LogError($"[ATL-ART05] '{entryScene}' is missing from build scenes.");
                yield break;
            }

            transitioning = true;
            AtlanteanPlayerVisual.ConfirmCharacter(stages[selected].Choice);
            sounds.pitch = 0.82f;
            sounds.PlayOneShot(ProceduralAudio.Whoosh, 0.22f);
            float start = Time.unscaledTime;
            while (Time.unscaledTime - start < 1.04f)
            {
                dive = Mathf.SmoothStep(0, 1, (Time.unscaledTime - start) / 1.04f);
                yield return null;
            }

            dive = 1;
            yield return null;
            CharacterSelectionTransition.Load(entryScene, display);
        }

        private void Back()
        {
            title = true;
            if (selected >= 0)
                stages[selected].Rest();
            Focus(keyboardMode ? StartControl : -1);
        }

        private void ShowPicker()
        {
            title = false;
            SetPreviewsActive(true);
            Focus(keyboardMode ? Mathf.Max(0, selected) : -1);
        }

        private void SetPreviewsActive(bool active)
        {
            foreach (var stage in stages)
                stage.gameObject.SetActive(active);
            if (!active)
            {
                display.SetTexture(LeftTex, Texture2D.blackTexture);
                display.SetTexture(RightTex, Texture2D.blackTexture);
            }
        }

        private void OnDestroy()
        {
            navigate?.Dispose();
            submit?.Dispose();
            cancel?.Dispose();
            if (display != null)
                Destroy(display);
        }
    }
}
