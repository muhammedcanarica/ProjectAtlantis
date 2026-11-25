using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using Atlantis.Creatures;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    public sealed class InventoryHud : MonoBehaviour
    {
        [SerializeField] private PlayerInventory inventory;
        [SerializeField] private PlayerInteractor interactor;

        private PlayerInputReader input;
        private PlayerVitals vitals;
        private GUIStyle label;
        private GUIStyle prompt;

        private void Awake()
        {
            if (inventory != null)
            {
                input = inventory.GetComponent<PlayerInputReader>();
                vitals = inventory.GetComponent<PlayerVitals>();
            }
        }

        private void OnGUI()
        {
            InventoryState state = inventory != null ? inventory.State : null;
            if (state == null || (input != null && input.IsMapOpen))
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
            SharkCreature shark = SharkCreature.FindOwnedBy(inventory);
            if (shark != null)
                DrawSharkStatus(shark);
            GUILayout.EndVertical();
            GUILayout.EndArea();

            if (shark != null && shark.HasSonar)
                DrawSonarSignals(shark, inventory.GetComponentInChildren<Camera>(), scale, margin);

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

        private void DrawSharkStatus(SharkCreature shark)
        {
            string command = shark.CurrentCommand switch
            {
                CreatureCommand.Follow => "Takip",
                CreatureCommand.Wait => "Bekle",
                CreatureCommand.MoveTo => "Hedefe gidiyor",
                CreatureCommand.Scan => "Tarıyor",
                CreatureCommand.Return => "Dönüyor",
                _ => string.Empty
            };
            GUILayout.Label($"Köpek balığı: {command}", label);
            if (shark.HasSonar)
            {
                double remaining = shark.Sonar.CooldownRemaining(Time.timeAsDouble);
                GUILayout.Label(remaining > 0 ? $"Sonar: {System.Math.Ceiling(remaining):0} sn" : "Sonar hazır",
                    label);
            }
        }

        public static (float Bearing, float Distance, float Depth) MeasureSignal(Transform view, Vector3 world, float surfaceY)
        {
            Vector3 offset = world - view.position;
            Vector3 forward = Vector3.Cross(view.right, Vector3.up);
            float bearing = Vector3.SignedAngle(forward, Vector3.ProjectOnPlane(offset, Vector3.up), Vector3.up);
            return (bearing, offset.magnitude, Mathf.Max(0f, surfaceY - world.y));
        }

        private void DrawSonarSignals(SharkCreature shark, Camera camera, float scale, float margin)
        {
            if (camera == null || Event.current.type != EventType.Repaint)
                return;

            float width = Mathf.Min(530f * scale, Screen.width - 2f * margin);
            float height = 46f * scale;
            Vector2 center = new(Screen.width * 0.5f, Screen.height * 0.5f);
            Vector2 bounds = center - new Vector2(width * 0.5f + margin, height * 0.5f + margin);
            double now = Time.timeAsDouble;
            float surfaceY = vitals != null ? vitals.Vitals?.Settings.waterSurfaceY ?? 0f : 0f;
            foreach (SonarSignal signal in shark.RevealedSignals)
            {
                if (signal == null || !signal.isActiveAndEnabled || !shark.Sonar.IsVisible(signal.signalId, now))
                    continue;

                Vector3 world = signal.transform.position;
                Vector3 screen = camera.WorldToScreenPoint(world);
                Vector2 offset = new(screen.x - center.x, center.y - screen.y);
                string icon = "◆";
                if (screen.z <= 0f || Mathf.Abs(offset.x) > bounds.x || Mathf.Abs(offset.y) > bounds.y)
                {
                    if (screen.z <= 0f)
                    {
                        Vector3 local = camera.transform.InverseTransformPoint(world);
                        offset = new Vector2(local.x, -local.y);
                    }
                    if (offset.sqrMagnitude < 0.0001f)
                        offset = Vector2.up;

                    float horizontal = Mathf.Abs(offset.x) / Mathf.Max(1f, bounds.x);
                    float vertical = Mathf.Abs(offset.y) / Mathf.Max(1f, bounds.y);
                    icon = horizontal > vertical ? (offset.x < 0f ? "←" : "→") : (offset.y < 0f ? "↑" : "↓");
                    offset /= Mathf.Max(horizontal, vertical);
                }

                var (bearing, distance, depth) = MeasureSignal(camera.transform, world, surfaceY);
                Vector2 position = center + offset;
                GUI.Box(new Rect(position.x - width * 0.5f, position.y - height * 0.5f, width, height),
                    $"{icon} {signal.displayName} · Yön {bearing:+0;-0;0}° · {distance:0} m · Derinlik {depth:0} m", prompt);
            }
        }
    }
}
