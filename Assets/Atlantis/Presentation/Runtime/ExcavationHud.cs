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
        private string usage, amount, displayedHint;
        private string hintText;
        private bool hintGamepad;
        private GUIContent[] wheelLabels;
        private Vector2[] wheelDirections;
        private PlayerVitals vitals;
        private DiverEquipment equipment;
        private DiverInstruments instruments;
        private (DiverTool Tool, bool Gamepad) displayedEquipment;
        private (DiverTool Tool, int Value) displayedEquipmentStatus;
        private string equipmentTitle, equipmentStatus;
        [SerializeField] private BoatSedimentProcessor sedimentProcessor;
        private long displayedBoatGrams = -1;
        private string boatAmount;
        private readonly string[] stationText = new string[2];
        private readonly SedimentBatchSaveData[] displayedBatch = new SedimentBatchSaveData[2];
        private readonly int[] displayedProgress = { -2, -2 };

        public bool ShowDigHint => input.isActiveAndEnabled || tool.HasDigProbe;
        public void ConfigureSediment(BoatSedimentProcessor processor) => sedimentProcessor = processor;

        private void Awake()
        {
            tool = GetComponent<ExcavationTool>();
            input = GetComponent<PlayerInputReader>();
            vitals = GetComponent<PlayerVitals>();
            equipment = GetComponent<DiverEquipment>();
            instruments = GetComponent<DiverInstruments>();
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint)
                return;

            if (input.IsEquipmentWheelOpen)
            {
                DrawWheel();
                return;
            }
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
                string purpose = active.kind switch
                {
                    ExcavationToolKind.Vacuum => "Kumu em",
                    ExcavationToolKind.Jet => "İnce tortuyu yıka",
                    ExcavationToolKind.Drill => "Sert zemini kır",
                    _ => "Kumu kaz"
                };
                usage = $"{active.displayName} · {purpose}\n{input.Hint("Sol tık", "RT")} {action} · {WheelBinding()} Aletler";
            }
            if (displayedGrams != grams || displayedCapacity != capacity)
            {
                displayedGrams = grams;
                displayedCapacity = capacity;
                string unit = site.UsesArcadeMasks ? "L" : "kg";
                string Format(long value) => site.UsesArcadeMasks
                    ? SedimentDepositZone.Litres(value, site.State.DensityKgPerM3) : SedimentDepositZone.Kilograms(value);
                amount = capacity == EquipmentPlayground.SedimentCapacity ? $"Tortu {Format(grams)} {unit} · sınırsız" : collects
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
            string target = site.VisibleDrillStage switch
            {
                1 => "Çatlak 1/2",
                2 => "Çatlak 2/2",
                _ => ExcavationTool.TargetHint(tool.Target)
            };
            string title = ShowDigHint ? usage : active.displayName;
            float equipmentProgress = -1f;
            if (equipment != null && equipment.Selected != DiverTool.Excavation)
            {
                equipmentProgress = UpdateEquipmentText(equipment.Selected);
                title = equipmentTitle;
                target = equipmentStatus;
            }
            string validHint = equipment != null && equipment.Selected != DiverTool.Excavation
                ? equipment.HasValidTarget ? equipment.ContextHint : null
                : tool.Target != ExcavationTarget.Diggable ? null : active.kind switch
                {
                    ExcavationToolKind.Vacuum => "Em: kum",
                    ExcavationToolKind.Jet => "Yıka: ince tortu",
                    ExcavationToolKind.Drill => "Kır: sert zemin",
                    _ => "Kaz: kum"
                };
            if (!string.IsNullOrEmpty(validHint))
                DrawUseHint(validHint);
            float usageHeight = MeasureRow(title);
            float targetHeight = MeasureRow(target);
            float amountHeight = MeasureRow(amount);
            float gap = 4f * scale, barHeight = collects ? 8f * scale : 0f;
            float boatHeight = 0f, manualHeight = 0f, sluiceHeight = 0f;
            if (sedimentProcessor != null)
            {
                var state = sedimentProcessor.State;
                if (displayedBoatGrams != state.RawGrams)
                {
                    displayedBoatGrams = state.RawGrams;
                    boatAmount = $"Tekne deposu {sedimentProcessor.Format(state.RawGrams)} / {sedimentProcessor.Format(state.CapacityGrams)}";
                }
                boatHeight = MeasureRow(boatAmount);
                UpdateStationText(SedimentStation.Manual, "Elek");
                UpdateStationText(SedimentStation.Sluice, "Yıkama");
                if (stationText[0] != null)
                    manualHeight = MeasureRow(stationText[0]);
                if (stationText[1] != null)
                    sluiceHeight = MeasureRow(stationText[1]);
            }
            float height = panel.padding.vertical + usageHeight + targetHeight + amountHeight +
                barHeight + (collects ? 3f : 2f) * gap;
            if (equipmentProgress >= 0f)
                height += 8f * scale + gap;
            if (boatHeight > 0f) height += boatHeight + gap;
            if (manualHeight > 0f) height += manualHeight + gap;
            if (sluiceHeight > 0f) height += sluiceHeight + gap;
            height = Mathf.Min(height, availableHeight);

            GUI.BeginGroup(new Rect(margin, Screen.height - height - margin, width, height));
            GUI.Box(new Rect(0f, 0f, width, height), GUIContent.none, panel);
            float y = panel.padding.top;
            DrawRow(title, usageHeight);
            DrawRow(target, targetHeight);
            if (equipmentProgress >= 0f)
            {
                DrawBar(new Rect(panel.padding.left, y, textWidth, 8f * scale), equipmentProgress);
                y += 8f * scale + gap;
            }
            DrawRow(amount, amountHeight);
            if (boatHeight > 0f) DrawRow(boatAmount, boatHeight);
            if (manualHeight > 0f) DrawRow(stationText[0], manualHeight);
            if (sluiceHeight > 0f) DrawRow(stationText[1], sluiceHeight);
            if (collects)
                DrawBar(new Rect(panel.padding.left, y, textWidth, barHeight),
                    capacity == EquipmentPlayground.SedimentCapacity ? 0f : (float)grams / Mathf.Max(1f, capacity));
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

        private float UpdateEquipmentText(DiverTool selected)
        {
            var toolKey = (selected, input.UsesGamepad);
            if (displayedEquipment != toolKey)
            {
                displayedEquipment = toolKey;
                string use = input.Hint("Sol tık", "RT");
                string wheel = WheelBinding();
                equipmentTitle = selected switch
                {
                    DiverTool.Detector => $"Metal dedektörü · Gömülü metali bul\nOtomatik · {wheel} Aletler",
                    DiverTool.Scanner => $"Zemin tarayıcı · Boyut ve derinlik\n{use} Tara · {wheel} Aletler",
                    DiverTool.Magnet => $"Manyetik toplayıcı · Küçük metalleri çek\n{use} Basılı tut · {wheel} Aletler",
                    DiverTool.Cutter => $"Metal kesici · Metal kapıyı aç\n{use} Basılı tut · {wheel} Aletler",
                    _ => $"Halatlı çekici · Ağır yükü sürükle\n{use} Bağla / bırak · {wheel} Aletler"
                };
            }

            float fill = -1f;
            int value = -1;
            switch (selected)
            {
                case DiverTool.Detector:
                    fill = instruments != null ? instruments.DetectorStrength : 0f;
                    break;
                case DiverTool.Scanner:
                    value = Mathf.CeilToInt(equipment.ScanCooldownRemaining * 10f);
                    break;
                case DiverTool.Cutter when equipment.CutTarget != null:
                    fill = equipment.CutTarget.Progress;
                    value = Mathf.RoundToInt(fill * 100f);
                    break;
                case DiverTool.Winch when equipment.Towed != null:
                    float length = equipment.RopeLength;
                    fill = length / EquipmentRules.TowMaxLength;
                    value = Mathf.RoundToInt(length * 10f);
                    break;
            }

            var statusKey = (selected, value);
            if (displayedEquipmentStatus != statusKey)
            {
                displayedEquipmentStatus = statusKey;
                equipmentStatus = selected switch
                {
                    DiverTool.Detector => "Gömülü metal sinyali",
                    DiverTool.Scanner => value > 0 ? $"Şarj {value * 0.1f:0.0} sn" : "Büyük gömülü nesneler",
                    DiverTool.Magnet => "Yüzeydeki küçük metal parçalar · 4,5 m",
                    DiverTool.Cutter => value >= 0 ? $"Kesim %{value}" : "Metal panele nişan al",
                    _ => value >= 0 ? $"Halat {value * 0.1f:0.0} / {EquipmentRules.TowMaxLength:0} m" : "Ağır yük bağlantısı · 4,5 m"
                };
            }
            return fill;
        }

        private void UpdateStationText(SedimentStation station, string name)
        {
            int index = (int)station;
            var batch = sedimentProcessor.State.Batch(station);
            bool reveal = sedimentProcessor.CanReveal(station);
            int percent = batch == null ? -1 : reveal ? 101 : Mathf.Min(100, (int)(batch.Progress * 100f));
            if (ReferenceEquals(batch, displayedBatch[index]) && percent == displayedProgress[index])
                return;
            displayedBatch[index] = batch;
            displayedProgress[index] = percent;
            stationText[index] = batch == null ? null : reveal
                ? $"{name} · {sedimentProcessor.DescribeOutputs(batch)}"
                : $"{name} · %{percent} · {sedimentProcessor.Format(batch.Grams)}";
        }

        private string WheelBinding() => input.Hint("Z", "D-pad ↓");

        private void DrawUseHint(string hint)
        {
            if (hint != displayedHint || input.UsesGamepad != hintGamepad)
            {
                displayedHint = hint;
                hintGamepad = input.UsesGamepad;
                hintText = $"{input.Hint("Sol tık", "RT")} {hint}";
            }
            row.text = hintText;
            GUIStyle panel = HudStyle.Panel;
            Vector2 size = panel.CalcSize(row);
            GUI.Box(new Rect((Screen.width - size.x) * 0.5f, Screen.height * 0.55f, size.x, size.y), row, panel);
        }

        private void DrawWheel()
        {
            int count = input.EquipmentSlotCount;
            if (wheelLabels == null || wheelLabels.Length != count)
            {
                wheelLabels = new GUIContent[count];
                wheelDirections = new Vector2[count];
                for (int i = 0; i < count; i++)
                {
                    wheelLabels[i] = new GUIContent(input.EquipmentSlotName(i));
                    wheelDirections[i] = PlayerInputReader.EquipmentSlotDirection(i, count);
                }
            }
            float radiusX = Mathf.Min(Screen.width * 0.32f, 240f * HudStyle.Scale);
            float radiusY = Mathf.Min(Screen.height * 0.32f, 162f * HudStyle.Scale);
            Vector2 center = new(Screen.width * 0.5f, Screen.height * 0.5f);
            GUIStyle panel = HudStyle.Panel;
            Color color = GUI.color;
            for (int i = 0; i < count; i++)
            {
                GUI.color = i == input.HighlightedEquipmentSlot ? Sediment : color;
                Vector2 offset = Vector2.Scale(wheelDirections[i], new Vector2(radiusX, -radiusY));
                Vector2 size = panel.CalcSize(wheelLabels[i]);
                Rect bounds = new(center + offset - size * 0.5f, size);
                GUI.Box(bounds, wheelLabels[i], panel);
            }
            GUI.color = color;
            row.text = input.UsesGamepad ? "Sağ çubuk · D-pad ↓ bırak" : "Fareyle seç · Tıkla / Z bırak";
            Vector2 instructionSize = panel.CalcSize(row);
            GUI.Box(new Rect(center - instructionSize * 0.5f, instructionSize), row, panel);
        }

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
