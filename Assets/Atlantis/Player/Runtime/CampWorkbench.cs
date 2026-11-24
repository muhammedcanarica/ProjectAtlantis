using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Atlantis.Player
{
    [DefaultExecutionOrder(120)]
    [RequireComponent(typeof(Collider))]
    public sealed class CampWorkbench : MonoBehaviour, IInteractable
    {
        private const string CampRequiredMessage = "Kamp ikmal alanında olmalısın";

        [SerializeField] private GameContent content;

        private Collider workbenchCollider;
        private PlayerInventory activeInventory;
        private PlayerInteractor interactor;
        private PlayerInputReader reader;
        private PlayerSwimController swim;
        private PlayerVitals vitals;
        private bool readerWasEnabled;
        private bool swimWasEnabled;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisibility;
        private int openedFrame;
        private Vector2 scroll;

        private void Awake() => workbenchCollider = GetComponent<Collider>();

        public string GetPrompt(PlayerInventory inventory) => "Kamp tezgâhını aç";

        public void Interact(PlayerInventory inventory)
        {
            if (activeInventory != null || content == null)
                return;

            if (!inventory.TryGetComponent(out PlayerInteractor targetInteractor) ||
                !inventory.TryGetComponent(out PlayerVitals targetVitals) ||
                !HasCampAccess(targetInteractor, targetVitals))
            {
                inventory.Report(CampRequiredMessage);
                return;
            }

            if (!inventory.TryGetComponent(out PlayerInputReader targetReader) || !targetReader.isActiveAndEnabled ||
                !inventory.TryGetComponent(out PlayerSwimController targetSwim) || !targetSwim.isActiveAndEnabled)
                return;

            activeInventory = inventory;
            interactor = targetInteractor;
            reader = targetReader;
            swim = targetSwim;
            vitals = targetVitals;
            vitals.Died += Close;

            readerWasEnabled = reader.enabled;
            swimWasEnabled = swim.enabled;
            previousCursorLock = Cursor.lockState;
            previousCursorVisibility = Cursor.visible;
            reader.enabled = false;
            swim.enabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            openedFrame = Time.frameCount;
            scroll = Vector2.zero;
        }

        private void Update()
        {
            if (ReferenceEquals(activeInventory, null))
                return;

            if (!CanUseWorkbench())
            {
                if (activeInventory != null)
                    activeInventory.Report(CampRequiredMessage);
                Close();
                return;
            }

            Keyboard keyboard = Keyboard.current;
            if (Time.frameCount != openedFrame && keyboard != null &&
                (keyboard.escapeKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame))
                Close();
        }

        private bool CanUseWorkbench() => activeInventory != null && activeInventory.isActiveAndEnabled &&
            HasCampAccess(interactor, vitals);

        private bool HasCampAccess(PlayerInteractor targetInteractor, PlayerVitals targetVitals) =>
            targetVitals != null && targetVitals.isActiveAndEnabled && targetVitals.IsRefilling &&
            targetInteractor != null && targetInteractor.isActiveAndEnabled && targetInteractor.IsInRange(workbenchCollider);

        private void OnDisable() => Close();

        private void Close()
        {
            if (ReferenceEquals(activeInventory, null))
                return;

            if (vitals != null)
                vitals.Died -= Close;
            if (swim != null)
                swim.enabled = swimWasEnabled;
            if (reader != null && readerWasEnabled)
                reader.ResumeAfterMenu();

            Cursor.lockState = previousCursorLock;
            Cursor.visible = previousCursorVisibility;

            activeInventory = null;
            interactor = null;
            vitals = null;
            swim = null;
            reader = null;
        }

        private void OnGUI()
        {
            if (!CanUseWorkbench())
                return;

            // Center the menu between the left and right HUD columns.
            float width = Mathf.Min(560f, Screen.width * 0.5f);
            float height = Mathf.Min(490f, Screen.height - 20f);
            GUILayout.BeginArea(new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f,
                width, height), GUI.skin.box);
            GUILayout.Label("Kamp tezgâhı");
            scroll = GUILayout.BeginScrollView(scroll);
            foreach (RecipeDefinition recipe in content.recipes)
                DrawRecipe(recipe);
            GUILayout.EndScrollView();

            bool previousEnabled = GUI.enabled;
            GUI.enabled = previousEnabled && activeInventory.State.Bag.Total > 0;
            if (GUILayout.Button("Bankaya yatır") && CanUseWorkbench())
            {
                int deposited = activeInventory.State.DepositAllToBank();
                activeInventory.Report($"Bankaya {deposited} kaynak yatırıldı", deposited > 0);
            }
            GUI.enabled = previousEnabled;

            string message = Time.unscaledTime - activeInventory.LastMessageTime < 3f
                ? activeInventory.LastMessage : string.Empty;
            GUILayout.Label(message ?? string.Empty);

            bool close = GUILayout.Button("Kapat");
            GUILayout.EndArea();
            if (close)
                Close();
        }

        private void DrawRecipe(RecipeDefinition recipe)
        {
            InventoryState state = activeInventory.State;
            var missing = new List<string>();
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(recipe.displayName);
            foreach (var cost in recipe.costs.GroupBy(cost => cost.itemId))
            {
                long required = cost.Sum(amount => (long)amount.amount);
                long owned = (long)state.Bag.Count(cost.Key) + state.Bank.Count(cost.Key);
                string name = content.DisplayName(cost.Key);
                GUILayout.Label($"{name} · gereken {required} / çanta + banka {owned}");
                if (owned < required)
                    missing.Add($"{name} {required - owned}");
            }

            string reason = state.Equipment.Contains(recipe.output.id) ? "Zaten var"
                : !string.IsNullOrEmpty(recipe.requiredPlanId) && !state.Plans.Contains(recipe.requiredPlanId) ? "Plan yok"
                : activeInventory.GetUpgradeError(recipe) ??
                    (missing.Count > 0 ? $"Eksik: {string.Join(", ", missing)}" : "");

            bool previousEnabled = GUI.enabled;
            GUI.enabled = previousEnabled && reason.Length == 0;
            if (GUILayout.Button("Üret") && CanUseWorkbench())
                activeInventory.TryCraft(recipe);
            GUI.enabled = previousEnabled;
            GUILayout.Label(reason);
            GUILayout.EndVertical();
        }
    }
}
