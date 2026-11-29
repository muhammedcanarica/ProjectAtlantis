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

        public bool ShowDigHint => input.isActiveAndEnabled || tool.HasDigProbe;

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
            if (input.HasMenu || !tool.isActiveAndEnabled ||
                active == null || site == null || site.Stock == null || vitals.Vitals?.IsDead == true)
                return;

            SedimentStock stock = site.Stock;
            bool collects = tool.HomeSite != null && tool.HomeSite.IsOceanPatch || active.CollectsSediment;
            long grams = collects ? stock.Grams : site.State.DispersedGrams;
            long capacity = collects ? stock.CapacityGrams : 0L;
            if (displayedTool != active || displayedGamepad != input.UsesGamepad)
            {
                displayedTool = active;
                displayedGamepad = input.UsesGamepad;
                string action = active.mode == ExcavationToolMode.Hold ? "Basılı tut" : "Bas / basılı tut";
                usage = $"{active.displayName} · {input.Hint("Sol tık", "RT")} {action} · {input.Hint("R", "RS")} Alet";
            }
            if (displayedGrams != grams || displayedCapacity != capacity)
            {
                displayedGrams = grams;
                displayedCapacity = capacity;
                string unit = site.UsesArcadeMasks ? "L" : "kg";
                string Format(long value) => site.UsesArcadeMasks
                    ? SedimentDepositZone.Litres(value, site.State.DensityKgPerM3) : SedimentDepositZone.Kilograms(value);
                amount = collects
                    ? $"Tortu {Format(grams)} / {Format(capacity)} {unit}"
                    : $"Dağıtılan tortu {Format(grams)} {unit}";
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
            string target = site.VisibleDrillStage > 0 ? $"Çatlak {site.VisibleDrillStage}/2" : TargetText(tool.Target);
            string title = ShowDigHint ? usage : active.displayName;
            float usageHeight = MeasureRow(title);
            float targetHeight = MeasureRow(target);
            float amountHeight = MeasureRow(amount);
            float gap = 4f * scale, barHeight = collects ? 8f * scale : 0f;
            float height = panel.padding.vertical + usageHeight + targetHeight + amountHeight +
                barHeight + (collects ? 3f : 2f) * gap;
            height = Mathf.Min(height, availableHeight);

            GUI.BeginGroup(new Rect(margin, Screen.height - height - margin, width, height));
            GUI.Box(new Rect(0f, 0f, width, height), GUIContent.none, panel);
            float y = panel.padding.top;
            DrawRow(title, usageHeight);
            DrawRow(target, targetHeight);
            DrawRow(amount, amountHeight);
            if (collects)
                DrawBar(new Rect(panel.padding.left, y, textWidth, barHeight), (float)grams / Mathf.Max(1f, capacity));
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
            ExcavationTarget.HardLayer => "Sert zemin — matkap gerekir",
            ExcavationTarget.Protected => "Eserin çevresinde kazı durdu",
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
