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
        private readonly EquipmentWheelHud wheel = new();
        private ExcavationTool tool;
        private PlayerInputReader input;
        private GameContent content;
        private long displayedGrams = -1, displayedCapacity = -1;
        private string amount, displayedHint;
        private string hintText;
        private bool hintGamepad;
        private EquipmentKind hintedKind, holdingKind;
        private PlayerVitals vitals;
        private PlayerInteractor interactor;
        private DiverEquipment equipment;
        private DiverInstruments instruments;
        private (DiverTool Tool, int Value) displayedEquipmentStatus;
        private string equipmentStatus;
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
            content = GetComponent<PlayerInventory>()?.Content;
            vitals = GetComponent<PlayerVitals>();
            interactor = GetComponent<PlayerInteractor>();
            equipment = GetComponent<DiverEquipment>();
            instruments = GetComponent<DiverInstruments>();
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint)
                return;

            // Build label (task + commit, set at build time) so testers can see which build is running.
            GUI.Label(new Rect(6f, Screen.height - 20f, 400f, 18f), Application.version, GUI.skin.label);

            if (input.IsEquipmentWheelOpen)
            {
                int depth = GUI.depth;
                GUI.depth = -20;
                wheel.Draw(input, tool, equipment, content);
                GUI.depth = depth;
                return;
            }
            wheel.Close();
            ExcavationSite site = tool.DisplaySite;
            ExcavationToolDefinition active = tool.ActiveTool;
            if (input.HasMenu || !tool.isActiveAndEnabled || vitals.Vitals?.IsDead == true || tool.EquipmentSlotCount == 0)
                return;

            float scale = HudStyle.Scale;
            float margin = 16f * scale;
            float width = Mathf.Min(340f * scale, Screen.width * 0.36f);
            GUIStyle panel = HudStyle.Panel;
            float textWidth = width - panel.padding.horizontal;
            float usageHeight = 48f * scale;
            int slot = tool.EquipmentSlot;
            EquipmentKind current = tool.EquipmentSlotKind(slot);
            Texture2D icon = tool.EquipmentSlotIcon(slot);
            string name = tool.EquipmentSlotName(slot);
            bool deployed = tool.IsEquipmentSlotDeployed(slot);
            if (site == null || site.Stock == null)
            {
                float chipHeight = usageHeight + panel.padding.vertical;
                Rect bounds = new(margin, Screen.height - chipHeight - margin, width, chipHeight);
                GUI.Box(bounds, GUIContent.none, panel);
                wheel.DrawChip(new Rect(bounds.x + panel.padding.left, bounds.y + panel.padding.top, textWidth, usageHeight),
                    scale, input, icon, current, name, deployed);
                DrawCompanions(bounds, scale);
                return;
            }
            SedimentStock stock = site.Stock;
            bool collects = tool.HomeSite != null && tool.HomeSite.IsOceanPatch || active?.CollectsSediment == true;
            long grams = collects ? stock.Grams : site.State.DispersedGrams;
            long capacity = collects ? stock.CapacityGrams : 0L;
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
            float availableHeight = Screen.height - 2f * margin;
            if (textWidth <= 0f || availableHeight <= 0f)
                return;

            GUIStyle label = HudStyle.Label;
            string target = site.VisibleDrillStage switch
            {
                1 => "Çatlak 1/2",
                2 => "Çatlak 2/2",
                _ => tool.TargetHint(tool.Target)
            };
            float equipmentProgress = -1f;
            if (tool.ShowOverflowNotice)
                target = "Tortu dolu · fazla kum atılıyor";
            else if (equipment != null && equipment.Selected != DiverTool.Excavation)
            {
                equipmentProgress = UpdateEquipmentText(equipment.Selected);
                target = equipmentStatus;
            }
            const string largeDigName = "Geniş kazı alanı";
            bool largeDig = site.IsLargeDig;
            if (largeDig && target == tool.TargetHint(ExcavationTarget.Outside))
                target = string.Empty;
            if (ShowDigHint && !deployed)
                DrawContextHint(current);
            float regionHeight = largeDig ? MeasureRow(largeDigName) : 0f;
            float targetHeight = string.IsNullOrEmpty(target) ? 0f : MeasureRow(target);
            float amountHeight = MeasureRow(amount);
            float gap = 4f * scale, barHeight = collects ? 8f * scale : 0f;
            float boatHeight = 0f, manualHeight = 0f, sluiceHeight = 0f;
            if (GameplayRules.LegacySystems && sedimentProcessor != null)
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
            if (largeDig) height += regionHeight + gap;
            if (targetHeight == 0f) height -= gap;
            if (equipmentProgress >= 0f)
                height += 8f * scale + gap;
            if (boatHeight > 0f) height += boatHeight + gap;
            if (manualHeight > 0f) height += manualHeight + gap;
            if (sluiceHeight > 0f) height += sluiceHeight + gap;
            height = Mathf.Min(height, availableHeight);

            GUI.BeginGroup(new Rect(margin, Screen.height - height - margin, width, height));
            GUI.Box(new Rect(0f, 0f, width, height), GUIContent.none, panel);
            float y = panel.padding.top;
            wheel.DrawChip(new Rect(panel.padding.left, y, textWidth, usageHeight), scale, input, icon, current, name, deployed);
            y += usageHeight + gap;
            if (largeDig) DrawRow(largeDigName, regionHeight);
            if (targetHeight > 0f) DrawRow(target, targetHeight);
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
            DrawCompanions(new Rect(margin, Screen.height - height - margin, width, height), scale);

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

        private void DrawCompanions(Rect equipmentPanel, float scale)
        {
            var commands = tool.ExistingCompanions;
            if (commands == null || commands.ActiveCount == 0)
                return;

            var crab = commands.Get(ExcavationToolKind.Shovel);
            var snail = commands.Get(ExcavationToolKind.Vacuum);
            string crabText = Caption(crab);
            string snailText = Caption(snail);
            var current = commands.Mounted ?? (interactor?.Current as CreatureCompanion) ?? commands.SelectedDigger;
            if (current == null && tool.ActiveSpecies is { UsesContactRig: true } species)
                current = commands.Get(species.id);
            string currentText = current?.Growth is { UsesContactRig: true } ? Caption(current) : null;
            if (crabText == null && snailText == null && currentText == null)
                return;
            GUIStyle box = HudStyle.Panel;
            GUIStyle label = HudStyle.Label;
            float barWidth = 42f * scale;
            float gap = 8f * scale;
            // Size to the longest caption so "209/300 L" never wraps onto a second line.
            float textWidth = Mathf.Max(Mathf.Max(Width(crabText), Width(snailText)), Width(currentText));
            float width = Mathf.Min(Mathf.Max(equipmentPanel.width, textWidth + box.padding.horizontal + barWidth + gap + 2f),
                Screen.width - 2f * equipmentPanel.x);
            float labelWidth = width - box.padding.horizontal - barWidth - gap;
            float crabHeight = Measure(crabText);
            float snailHeight = Measure(snailText);
            float currentHeight = Measure(currentText);
            float rowGap = 4f * scale;
            int rows = (crabHeight > 0f ? 1 : 0) + (snailHeight > 0f ? 1 : 0) + (currentHeight > 0f ? 1 : 0);
            float height = box.padding.vertical + crabHeight + snailHeight + currentHeight + (rows - 1) * rowGap;
            var panel = new Rect(equipmentPanel.x, equipmentPanel.y - height - 10f * scale, width, height);
            GUI.Box(panel, GUIContent.none, box);
            float y = panel.y + box.padding.top;
            Draw(crab, crabText, crabHeight);
            if (crabHeight > 0f)
                y += crabHeight + rowGap;
            Draw(snail, snailText, snailHeight);
            if (snailHeight > 0f)
                y += snailHeight + rowGap;
            Draw(current, currentText, currentHeight);

            string Caption(CreatureCompanion companion) =>
                companion == null || companion.State == CompanionState.Held ? null :
                    companion.HudSummary;

            float Width(string text)
            {
                if (text == null)
                    return 0f;
                row.text = text;
                return Mathf.Ceil(label.CalcSize(row).x);
            }

            float Measure(string text)
            {
                if (text == null)
                    return 0f;
                row.text = text;
                return Mathf.Ceil(label.CalcHeight(row, labelWidth));
            }

            void Draw(CreatureCompanion companion, string text, float rowHeight)
            {
                if (rowHeight <= 0f)
                    return;
                row.text = text;
                GUI.Label(new Rect(panel.x + box.padding.left, y, labelWidth, rowHeight), row, label);
                float barHeight = 6f * scale;
                DrawBar(new Rect(panel.xMax - box.padding.right - barWidth, y + (rowHeight - barHeight) * 0.5f,
                    barWidth, barHeight), (float)companion.Stock.Grams / Mathf.Max(1f, companion.Stock.CapacityGrams));
            }
        }

        private float UpdateEquipmentText(DiverTool selected)
        {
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

        private void DrawContextHint(EquipmentKind current)
        {
            EquipmentKind suggested = equipment?.AimedEquipment ?? current;
            string hint = equipment?.AimHint;
            bool digging = current is EquipmentKind.Shovel or EquipmentKind.Vacuum or EquipmentKind.Jet or EquipmentKind.Drill;
            bool bothFitSand = (suggested is EquipmentKind.Shovel or EquipmentKind.Vacuum) &&
                (current is EquipmentKind.Shovel or EquipmentKind.Vacuum);
            if (digging && tool.Target == ExcavationTarget.Diggable && (hint == null || bothFitSand))
            {
                suggested = current;
                hint = current switch
                {
                    EquipmentKind.Vacuum => "Yumuşak kumu em",
                    EquipmentKind.Jet => "İnce tortuyu yıka",
                    EquipmentKind.Drill => "Sert zemini kır",
                    _ => "Yumuşak kumu kaz"
                };
            }
            else if (hint == null && equipment?.HasValidTarget == true)
                hint = equipment.ContextHint;
            if (hint != null)
                DrawUseHint(current, suggested, hint);
        }

        private void DrawUseHint(EquipmentKind current, EquipmentKind suggested, string hint)
        {
            if (hint != displayedHint || input.UsesGamepad != hintGamepad || current != holdingKind || suggested != hintedKind)
            {
                displayedHint = hint;
                hintGamepad = input.UsesGamepad;
                holdingKind = current;
                hintedKind = suggested;
                string use = EquipmentWheelHud.Use(input, suggested);
                string binding = EquipmentWheelHud.WheelBinding(input);
                hintText = suggested switch
                {
                    EquipmentKind.LiftBalloon => $"{hint} {use}",
                    EquipmentKind.Detector when current != suggested => $"Metal sinyali · dedektörü seç {binding}",
                    EquipmentKind.Shovel or EquipmentKind.Vacuum when current != suggested =>
                        $"Bu yüzey için {EquipmentWheelHud.ShortName(suggested)} daha uygun · {binding} Aletler",
                    _ when current != suggested => $"{EquipmentWheelHud.ShortName(suggested)} seç {binding} · {hint} {use}",
                    _ => $"{hint} · {use}"
                };
            }
            row.text = hintText;
            GUIStyle panel = HudStyle.Panel;
            Vector2 size = panel.CalcSize(row);
            GUI.Box(new Rect((Screen.width - size.x) * 0.5f, Screen.height * 0.55f, size.x, size.y), row, panel);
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
