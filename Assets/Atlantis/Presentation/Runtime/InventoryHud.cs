using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    public sealed class InventoryHud : MonoBehaviour
    {
        [SerializeField] private PlayerInventory inventory;
        [SerializeField] private PlayerInteractor interactor;

        private GUIStyle label;
        private GUIStyle prompt;

        private void OnGUI()
        {
            InventoryState state = inventory != null ? inventory.State : null;
            if (state == null)
                return;

            float scale = Mathf.Max(0.6f, Screen.height / 1080f);
            label ??= new GUIStyle(GUI.skin.label) { wordWrap = true };
            prompt ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            label.fontSize = prompt.fontSize = Mathf.RoundToInt(20f * scale);
            float margin = 16f * scale;
            float width = Mathf.Min(440f * scale, Screen.width * 0.45f - margin);

            GUILayout.BeginArea(new Rect(Screen.width - width - margin, margin, width, Screen.height - 2f * margin));
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label($"Çanta {state.Bag.Total}/{state.Bag.Capacity}", label);
            foreach (var item in state.Bag.Items)
            {
                state.AtRisk.TryGetValue(item.Key, out int risk);
                string suffix = risk > 0 ? $" (risk {risk})" : "";
                GUILayout.Label($"{inventory.DisplayName(item.Key)} {item.Value}{suffix}", label);
            }
            GUILayout.Label($"Ekipman: {Names(state.Equipment)}", label);
            GUILayout.Label($"Planlar: {Names(state.Plans)}", label);
            string bank = state.Bank.Total > 0
                ? string.Join(", ", state.Bank.Items.Select(item => $"{inventory.DisplayName(item.Key)} {item.Value}"))
                : "—";
            GUILayout.Label($"Banka: {bank}", label);
            GUILayout.EndVertical();
            GUILayout.EndArea();

            if (Cursor.lockState != CursorLockMode.Locked)
                return;

            string currentPrompt = interactor != null ? interactor.CurrentPrompt : "";
            float centerWidth = Mathf.Min(600f * scale, Screen.width - 2f * margin);
            float centerX = (Screen.width - centerWidth) * 0.5f;
            float centerY = Screen.height * 0.5f;
            if (!string.IsNullOrEmpty(currentPrompt))
                GUI.Box(new Rect(centerX, centerY - 20f * scale, centerWidth, 40f * scale), $"[E] {currentPrompt}", prompt);
            if (!string.IsNullOrEmpty(inventory.LastMessage) && Time.unscaledTime - inventory.LastMessageTime < 3f)
                GUI.Box(new Rect(centerX, centerY + 28f * scale, centerWidth, 42f * scale), inventory.LastMessage, prompt);
        }

        private string Names(HashSet<string> ids) =>
            ids.Count == 0 ? "—" : string.Join(", ", ids.Select(inventory.DisplayName));
    }
}
