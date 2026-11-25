using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using UnityEngine;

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
        private PlayerVitals vitals;
        private Vector2 scroll;
        private int lastRevealedRow;

        private void Awake() => workbenchCollider = GetComponent<Collider>();

        public string GetPrompt(PlayerInventory inventory) => "Kamp tezgâhını aç";

        public void Interact(PlayerInventory inventory)
        {
            if (activeInventory != null || content?.recipes == null)
                return;

            if (!inventory.TryGetComponent(out PlayerInteractor targetInteractor) ||
                !inventory.TryGetComponent(out PlayerVitals targetVitals) ||
                !HasCampAccess(targetInteractor, targetVitals))
            {
                inventory.Report(CampRequiredMessage);
                return;
            }

            if (!inventory.TryGetComponent(out PlayerInputReader targetReader) || !targetReader.isActiveAndEnabled ||
                !inventory.TryGetComponent(out PlayerSwimController targetSwim) || !targetSwim.isActiveAndEnabled ||
                !targetReader.TryOpenMenu(PlayerMenu.Workbench, content.recipes.Length + 2, SelectRow, ClearMenu))
                return;

            activeInventory = inventory;
            interactor = targetInteractor;
            reader = targetReader;
            vitals = targetVitals;
            scroll = Vector2.zero;
            lastRevealedRow = -1;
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
        }

        private bool CanUseWorkbench() => activeInventory != null && activeInventory.isActiveAndEnabled &&
            HasCampAccess(interactor, vitals);

        private bool HasCampAccess(PlayerInteractor targetInteractor, PlayerVitals targetVitals) =>
            targetVitals != null && targetVitals.isActiveAndEnabled && targetVitals.IsRefilling &&
            targetInteractor != null && targetInteractor.isActiveAndEnabled && targetInteractor.IsInRange(workbenchCollider);

        private void OnDisable() => Close();

        private void Close() => reader?.CloseMenu(PlayerMenu.Workbench);

        private void ClearMenu()
        {
            activeInventory = null;
            interactor = null;
            vitals = null;
            reader = null;
        }

        private void SelectRow(int row)
        {
            if (!CanUseWorkbench())
                return;
            if (row < content.recipes.Length)
            {
                if (RecipeReason(content.recipes[row]).Length == 0)
                    activeInventory.TryCraft(content.recipes[row]);
            }
            else if (row == content.recipes.Length)
            {
                if (activeInventory.State.Bag.Total == 0)
                    return;
                int deposited = activeInventory.State.DepositAllToBank();
                activeInventory.Report($"Bankaya {deposited} kaynak yatırıldı", deposited > 0);
            }
            else
                Close();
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
            float viewportHeight = Mathf.Max(40f, height - 120f);
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(viewportHeight));
            for (int row = 0; row < content.recipes.Length; row++)
            {
                DrawRecipe(content.recipes[row], row);
                if (row == reader.SelectedRow && row != lastRevealedRow && Event.current.type == EventType.Repaint)
                {
                    Rect recipeBounds = GUILayoutUtility.GetLastRect();
                    scroll.y = Mathf.Max(0f, Mathf.Min(recipeBounds.y,
                        Mathf.Max(scroll.y, recipeBounds.yMax - viewportHeight)));
                    lastRevealedRow = row;
                }
            }
            GUILayout.EndScrollView();
            if (reader.SelectedRow >= content.recipes.Length)
                lastRevealedRow = -1;

            bool previousEnabled = GUI.enabled;
            GUI.enabled = previousEnabled && activeInventory.State.Bag.Total > 0;
            if (GUILayout.Button(reader.RowLabel(content.recipes.Length, "Bankaya yatır")))
            {
                reader.NotePointerInput();
                SelectRow(content.recipes.Length);
            }
            GUI.enabled = previousEnabled;

            string message = Time.unscaledTime - activeInventory.LastMessageTime < 3f
                ? activeInventory.LastMessage : string.Empty;
            GUILayout.Label(message ?? string.Empty);

            bool close = GUILayout.Button(reader.RowLabel(content.recipes.Length + 1, "Kapat"));
            GUILayout.EndArea();
            if (close)
            {
                reader.NotePointerInput();
                Close();
            }
        }

        private void DrawRecipe(RecipeDefinition recipe, int row)
        {
            InventoryState state = activeInventory.State;
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(recipe.displayName);
            foreach (var cost in recipe.costs.GroupBy(cost => cost.itemId))
            {
                long required = cost.Sum(amount => (long)amount.amount);
                long owned = (long)state.Bag.Count(cost.Key) + state.Bank.Count(cost.Key);
                string name = content.DisplayName(cost.Key);
                GUILayout.Label($"{name} · gereken {required} / çanta + banka {owned}");
            }

            string reason = RecipeReason(recipe);
            bool previousEnabled = GUI.enabled;
            GUI.enabled = previousEnabled && reason.Length == 0;
            if (GUILayout.Button(reader.RowLabel(row, "Üret")))
            {
                reader.NotePointerInput();
                SelectRow(row);
            }
            GUI.enabled = previousEnabled;
            GUILayout.Label(reason);
            GUILayout.EndVertical();
        }

        private string RecipeReason(RecipeDefinition recipe)
        {
            InventoryState state = activeInventory.State;
            if (state.Equipment.Contains(recipe.output.id))
                return "Zaten var";
            if (!string.IsNullOrEmpty(recipe.requiredPlanId) && !state.Plans.Contains(recipe.requiredPlanId))
                return "Plan yok";
            string error = activeInventory.GetUpgradeError(recipe);
            if (error != null)
                return error;

            var missing = new List<string>();
            foreach (var costs in recipe.costs.GroupBy(cost => cost.itemId))
            {
                long shortfall = costs.Sum(cost => (long)cost.amount) -
                    ((long)state.Bag.Count(costs.Key) + state.Bank.Count(costs.Key));
                if (shortfall > 0)
                    missing.Add($"{content.DisplayName(costs.Key)} {shortfall}");
            }
            return missing.Count == 0 ? "" : $"Eksik: {string.Join(", ", missing)}";
        }
    }
}
