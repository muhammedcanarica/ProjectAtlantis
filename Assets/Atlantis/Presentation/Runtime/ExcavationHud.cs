using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    [RequireComponent(typeof(ExcavationTool), typeof(PlayerInputReader))]
    public sealed class ExcavationHud : MonoBehaviour
    {
        private static readonly Color Track = new(0.1f, 0.14f, 0.18f, 0.9f);
        private static readonly Color Sediment = new(0.93f, 0.72f, 0.37f);

        private readonly GUIContent row = new();
        private ExcavationTool tool;
        private PlayerInputReader input;
        private ExcavationToolDefinition displayedTool;
        private bool displayedGamepad;
        private long displayedGrams = -1, displayedCapacity = -1;
        private string usage, amount;
        private PlayerVitals vitals;

        private void Awake()
        {
            tool = GetComponent<ExcavationTool>();
            input = GetComponent<PlayerInputReader>();
            vitals = GetComponent<PlayerVitals>();
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint)
                return;

            ExcavationSite site = tool.Site;
            ExcavationToolDefinition active = tool.ActiveTool;
            if (!input.isActiveAndEnabled || input.HasMenu || !tool.isActiveAndEnabled ||
                active == null || site == null || site.Stock == null || vitals.Vitals?.IsDead == true)
                return;

            SedimentStock stock = site.Stock;
            if (displayedTool != active || displayedGamepad != input.UsesGamepad)
            {
                displayedTool = active;
                displayedGamepad = input.UsesGamepad;
                string action = active.mode == ExcavationToolMode.Hold ? "Basılı tut" : "Bas";
                usage = $"{active.displayName} · {input.Hint("Sol tık", "RT")} {action}";
            }
            if (displayedGrams != stock.Grams || displayedCapacity != stock.CapacityGrams)
            {
                displayedGrams = stock.Grams;
                displayedCapacity = stock.CapacityGrams;
                amount = $"Tortu {SedimentDepositZone.Kilograms(displayedGrams)} / {SedimentDepositZone.Kilograms(displayedCapacity)} kg";
            }
            float scale = HudStyle.Scale;
            float margin = 16f * scale;
            float width = Mathf.Min(340f * scale, Screen.width * 0.36f);
            float availableHeight = Screen.height - 2f * margin;
            GUIStyle panel = HudStyle.Panel;
            float textWidth = width - panel.padding.horizontal;
            if (textWidth <= 0f || availableHeight <= 0f)
                return;

            GUIStyle label = HudStyle.Label;
            string target = TargetText(tool.Target);
            float usageHeight = MeasureRow(usage);
            float targetHeight = MeasureRow(target);
            float amountHeight = MeasureRow(amount);
            float gap = 4f * scale, barHeight = 8f * scale;
            float height = panel.padding.vertical + usageHeight + targetHeight + amountHeight +
                barHeight + 3f * gap;
            height = Mathf.Min(height, availableHeight);

            GUI.BeginGroup(new Rect(margin, Screen.height - height - margin, width, height));
            GUI.Box(new Rect(0f, 0f, width, height), GUIContent.none, panel);
            float y = panel.padding.top;
            DrawRow(usage, usageHeight);
            DrawRow(target, targetHeight);
            DrawRow(amount, amountHeight);
            DrawBar(new Rect(panel.padding.left, y, textWidth, barHeight),
                (float)stock.Grams / Mathf.Max(1f, stock.CapacityGrams));
            GUI.EndGroup();

            float MeasureRow(string text)
            {
                row.text = text;
                return Mathf.Ceil(label.CalcHeight(row, textWidth));
            }

            void DrawRow(string text, float rowHeight)
            {
                row.text = text;
                GUI.Label(new Rect(panel.padding.left, y, textWidth, rowHeight), row, label);
                y += rowHeight + gap;
            }
        }

        private static string TargetText(ExcavationTarget target) => target switch
        {
            ExcavationTarget.Diggable => "Kazılabilir zemin",
            ExcavationTarget.Floor => "Taban · kenarlardan genişlet",
            ExcavationTarget.Full => "Tortu dolu",
            ExcavationTarget.Locked => "Eski kayıt · kazı kilitli",
            ExcavationTarget.TooFar => "Çok uzak",
            _ => "Kazı alanı dışı"
        };

        private static void DrawBar(Rect bar, float fraction)
        {
            Color previous = GUI.color;
            GUI.color = Track;
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            bar.width *= Mathf.Clamp01(fraction);
            GUI.color = Sediment;
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
