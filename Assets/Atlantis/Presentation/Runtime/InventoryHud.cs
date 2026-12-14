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
        [SerializeField] private bool hideGoal;

        public void HideGoal() => hideGoal = true;

        private static readonly string[] PauseOptions = { "Devam", "Kaydet", "", "Çık" };
        private PlayerInputReader input;
        private PlayerVitals vitals;
        private PlayerExploration exploration;
        private WorldBoundary boundary;
        private DiverInstruments instruments;
        private ExcavationTool excavation;
        private Camera view;
        private string ownerId;
        private MantaCreature[] mantas;
        private Vector2 inventoryScroll;
        private (string Step, int Expedition, bool Underway, bool Skipped, bool RecoverBag, bool Gamepad)? goalState;
        private string goalText;
        private (string Binding, string Text) interactionPromptState;
        private string interactionPrompt;
        private GUIStyle label;
        private GUIStyle prompt;

        private void Awake()
        {
            if (inventory == null)
                return;
            input = inventory.GetComponent<PlayerInputReader>();
            vitals = inventory.GetComponent<PlayerVitals>();
            exploration = inventory.GetComponent<PlayerExploration>();
            boundary = inventory.GetComponent<WorldBoundary>();
            instruments = inventory.GetComponent<DiverInstruments>();
            excavation = inventory.GetComponent<ExcavationTool>();
            view = inventory.GetComponentInChildren<Camera>();
            ownerId = inventory.GetEntityId().ToString();
        }

        private void OnEnable()
        {
            if (input != null)
            {
                input.InventoryAvailable = true;
                input.PauseOptionSelected += SelectPauseOption;
                input.MenuScrolled += ScrollInventory;
            }
        }

        private void OnDisable()
        {
            if (input != null)
            {
                input.InventoryAvailable = false;
                input.PauseOptionSelected -= SelectPauseOption;
                input.MenuScrolled -= ScrollInventory;
                input.CloseMenu(PlayerMenu.Pause);
                input.CloseMenu(PlayerMenu.Inventory);
                input.CloseMenu(PlayerMenu.ExpeditionResult);
            }
        }

        private void Update()
        {
            if (input != null && input.Menu != PlayerMenu.Inventory)
                inventoryScroll = Vector2.zero;
            if (GameplayRules.LegacySystems && input != null && exploration != null && exploration.Tutorial.ResultPending && SalvageWorld.Find(gameObject.scene) == null &&
                input.TryOpenMenu(PlayerMenu.ExpeditionResult, 1, _ => input.CloseMenu(PlayerMenu.ExpeditionResult)))
                exploration.MarkExpeditionResultShown();
        }

        private bool CanShowWhaleGuide => input != null && !input.HasMenu && !input.IsEquipmentWheelOpen;

        private void LateUpdate()
        {
            if (CanShowWhaleGuide && inventory != null && inventory.State != null)
                exploration?.ShowPendingWhaleGuide();
        }

        private void ScrollInventory(float offset)
        {
            if (input.Menu == PlayerMenu.Inventory)
                inventoryScroll.y = Mathf.Max(0f, inventoryScroll.y + offset);
        }

        private void OnGUI()
        {
            InventoryState state = inventory != null ? inventory.State : null;
            if (state == null || input?.IsEquipmentWheelOpen == true)
                return;

            label = HudStyle.Label;
            prompt = HudStyle.Prompt;
            float scale = HudStyle.Scale;
            float margin = 16f * scale;
            SharkCreature shark = SharkCreature.FindOwnedBy(inventory);
            mantas ??= FindObjectsByType<MantaCreature>(FindObjectsSortMode.None);
            MantaCreature manta = null;
            foreach (MantaCreature candidate in mantas)
                if (candidate != null && candidate.State?.OwnerId == ownerId)
                {
                    manta = candidate;
                    break;
                }
            PlayerMenu menu = input != null ? input.Menu : PlayerMenu.None;
            DrawGoal(margin);
            if (menu == PlayerMenu.Map)
                return;

            DrawStatus(state, shark, manta, margin);
            if (menu == PlayerMenu.Inventory)
                DrawInventory(state, shark, manta);
            else if (menu == PlayerMenu.Pause)
                DrawPause();
            else if (menu == PlayerMenu.ExpeditionResult)
                DrawResult(shark, manta);
            if (menu != PlayerMenu.None)
                return;

            if (GameplayRules.LegacySystems)
            {
                if (shark != null && shark.HasSonar)
                    DrawSonarSignals(shark, view, scale, margin);
                DrawInstruments(scale, margin);
                DrawClue(scale);
            }

            string currentPrompt = interactor != null ? interactor.CurrentPrompt : "";
            float width = Mathf.Min(600f * scale, Screen.width - 2f * margin);
            float x = (Screen.width - width) * 0.5f;
            float y = Screen.height - 115f * scale;
            if (!string.IsNullOrEmpty(currentPrompt))
            {
                string binding = interactor.Current switch
                {
                    ExcavatedEntrance or SalvageObject { NeedsExcavation: true } => Hint("Sol fare", "RT"),
                    ResourceNode when input?.CanUseResourceShortcut == true => Hint("E Sol fare", "A RT"),
                    _ => Hint("E", "A")
                };
                var promptState = (binding, currentPrompt);
                if (promptState != interactionPromptState)
                {
                    interactionPromptState = promptState;
                    interactionPrompt = $"{binding} {currentPrompt}";
                }
                GUI.Box(new Rect(x, y, width, 40f * scale), interactionPrompt, prompt);
            }
            // Dig progress sits right above the prompt while aiming at a pinpointed mound.
            if (interactor != null && interactor.Current is BuriedSalvage buried &&
                (buried.Pinpointed || !buried.ContainsMetal) && SalvageWorld.Find(gameObject.scene) is { } digWorld)
                DrawBar(new Rect(x, y - 14f * scale, width, 8f * scale),
                    (float)digWorld.Expedition.DigProgress(buried.BuriedId) / buried.RequiredWork, DetectorColor);
            if (interactor != null && interactor.Current is SalvageObject salvage)
            {
                float infoHeight = (InfoLines(salvage) * 22f + 14f) * scale;
                GUI.Box(new Rect(x, y - infoHeight - 6f * scale, width, infoHeight), salvage.InfoText, prompt);
            }
            string message = boundary != null ? boundary.Warning : null;
            if (message == null && Time.unscaledTime - inventory.LastMessageTime < 3f)
                message = inventory.LastMessage;
            if (!string.IsNullOrEmpty(message))
                GUI.Box(new Rect(x, y + 44f * scale, width, 42f * scale), message, prompt);
        }

        // Hand sonar and metal detector, mid-left. Shown only while they have something to say: right after a
        // scan, while contacts are live, or while the detector hears metal.
        private void DrawInstruments(float scale, float margin)
        {
            if (instruments == null)
                return;
            bool recentScan = Time.time - instruments.LastScanTime < 12f;
            bool sonarActive = recentScan || instruments.CooldownRemaining > 0f || instruments.Contacts.Count > 0;
            if (!sonarActive && instruments.DetectorTarget == null && !instruments.CompanionHasSonarKey)
                return;
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            if (world == null)
                return;

            float width = Mathf.Min(460f * scale, Screen.width * 0.36f);
            GUILayout.BeginArea(new Rect(margin, Screen.height * 0.32f, width, Screen.height * 0.5f));
            GUILayout.BeginVertical(HudStyle.Panel);
            if (instruments.CompanionHasSonarKey)
                GUILayout.Label($"{Hint("Sağ fare", "LT")} köpek balığı sonarı · el sonarı için ondan uzaklaş", label);
            else if (sonarActive)
            {
                string ready = instruments.CooldownRemaining > 0f ? $"{instruments.CooldownRemaining:0.0} sn" : $"hazır {Hint("Sağ fare", "LT")}";
                GUILayout.Label($"SONAR {instruments.SonarRange:0} m · {ready}", label);
                Bar(1f - instruments.CooldownRemaining / 3f, SonarColor, scale);
                foreach (PointOfInterest point in instruments.Contacts)
                {
                    if (point == null)
                        continue;
                    PoiStatus status = world.Expedition.Status(point.Id);
                    // Contacts never reveal contents or value; the name only after a visit or a clue.
                    string name = status >= PoiStatus.Discovered || point.Definition.requiredClue != null
                        ? point.Definition.displayName : "Bilinmeyen sinyal";
                    if (instruments.InRange(point))
                    {
                        // Beyond range the contact is stale: no live bearing, only the pin left on the map.
                        GUILayout.Label($"{name}  {instruments.Bearing(point.transform.position)}", label);
                        Bar(instruments.Strength(point), SonarColor, scale);
                    }
                    else
                        GUILayout.Label($"{name} · menzil dışında, son konum haritada", label);
                }
                if (recentScan && instruments.Contacts.Count == 0)
                    GUILayout.Label("Menzilde sinyal yok", label);
            }
            if (instruments.DetectorTarget != null)
            {
                GUILayout.Label(instruments.DetectorTarget.Pinpointed ? "METAL DEDEKTÖRÜ · yer bulundu, kaz" : "METAL DEDEKTÖRÜ",
                    label);
                Bar(instruments.DetectorStrength, DetectorColor, scale);
            }
            GUILayout.EndVertical();
            GUILayout.EndArea();
        }

        private static readonly Color SonarColor = new(0.35f, 0.8f, 1f);
        private static readonly Color DetectorColor = new(1f, 0.65f, 0.2f);
        private static readonly Color LoadColor = new(0.95f, 0.85f, 0.4f);
        private static Texture2D white;

        // A thin progress bar laid out under the previous label.
        private static void Bar(float fraction, Color color, float scale)
        {
            Rect rect = GUILayoutUtility.GetRect(10f, 7f * scale, GUILayout.ExpandWidth(true));
            DrawBar(rect, fraction, color);
        }

        private static void DrawBar(Rect rect, float fraction, Color color)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            if (white == null)
                white = Texture2D.whiteTexture;
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.18f);
            GUI.DrawTexture(rect, white);
            GUI.color = color;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(fraction), rect.height), white);
            GUI.color = previous;
        }

        // A found Atlantis clue is shown in full for a few seconds; the map journal keeps it afterwards.
        private void DrawClue(float scale)
        {
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            if (world == null || world.LastClue == null || Time.unscaledTime - world.LastClueTime > 8f)
                return;
            float width = Mathf.Min(640f * scale, Screen.width * 0.6f);
            GUILayout.BeginArea(new Rect((Screen.width - width) * 0.5f, Screen.height * 0.18f, width, Screen.height * 0.5f));
            GUILayout.BeginVertical(HudStyle.Panel);
            GUILayout.Label("ATLANTİS İPUCU BULUNDU", label);
            GUILayout.Label(world.LastClue.title, label);
            GUILayout.Label(world.LastClue.description, label);
            GUILayout.EndVertical();
            GUILayout.EndArea();
        }

        private static int InfoLines(SalvageObject salvage) => salvage.Definition.isStoryItem ? 5 : 4;

        // Top-right status: the things a salvage diver checks at a glance. Lines appear only when they matter.
        private void DrawStatus(InventoryState state, SharkCreature shark, MantaCreature manta, float margin)
        {
            float scale = HudStyle.Scale;
            float width = Mathf.Min(380f * scale, Screen.width * 0.27f);
            GUILayout.BeginArea(new Rect(Screen.width - width - margin, margin, width, Screen.height - 2f * margin));
            GUILayout.BeginVertical(HudStyle.Panel);
            SalvageWorld salvageWorld = SalvageWorld.Find(gameObject.scene);
            if (salvageWorld != null)
            {
                OperationEconomy economy = salvageWorld.Economy;
                if (!balanceSeen)
                {
                    // The first frame (or a loaded save) is not a change worth animating.
                    shownBalance = economy.Balance;
                    balanceSeen = true;
                }
                if (economy.Balance != shownBalance)
                {
                    balanceDelta = economy.Balance - shownBalance;
                    balanceChangedAt = Time.unscaledTime;
                    shownBalance = economy.Balance;
                }
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Bakiye {economy.Balance}", label);
                float age = Time.unscaledTime - balanceChangedAt;
                if (age < 2.5f && balanceDelta != 0 && balanceChangedAt > 0f)
                {
                    // The change floats beside the balance for a moment: green for income, orange for spending.
                    Color previous = GUI.contentColor;
                    GUI.contentColor = new Color(balanceDelta > 0 ? 0.45f : 1f, balanceDelta > 0 ? 1f : 0.6f, 0.4f, 1f - age / 2.5f);
                    GUILayout.Label(balanceDelta > 0 ? $"+{balanceDelta}" : $"{balanceDelta}", label);
                    GUI.contentColor = previous;
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                if (GameplayRules.LegacySystems && economy.Cargo.Count > 0)
                    GUILayout.Label($"Teknede {economy.SellableCount} yük · ≈ {economy.SellableValue}", label);
            }
            if (GameplayRules.LegacySystems && inventory.TryGetComponent(out SalvageCarrier salvageCarrier))
            {
                SalvageRecord held = salvageCarrier.Held != null ? salvageWorld?.Authority.Get(salvageCarrier.Held.SalvageId) : null;
                if (held != null)
                {
                    float share = held.EffectiveLoadKg / Mathf.Max(1, held.Carriers.Count);
                    GUILayout.Label($"Yük {share:0}/{salvageCarrier.LiftCapacityKg:0} kg", label);
                    Bar(share / Mathf.Max(1f, salvageCarrier.LiftCapacityKg), LoadColor, scale);
                }
                else
                    GUILayout.Label($"Taşıma {salvageCarrier.LiftCapacityKg:0} kg", label);
                if (salvageCarrier.BalloonCapacityKg > 0f)
                    GUILayout.Label($"Balon hazır · {salvageCarrier.BalloonCapacityKg:0} kg", label);
            }
            if (GameplayRules.LegacySystems)
            {
                GUILayout.Label($"Çanta {state.Bag.Total}/{state.Bag.Capacity} {Hint("Tab", "X")}", label);
                Bar((float)state.Bag.Total / Mathf.Max(1, state.Bag.Capacity), new Color(0.6f, 0.85f, 0.6f), scale);
                if (salvageWorld == null)
                    GUILayout.Label($"Alet: Kademe {state.ToolTier}", label);
            }
            if (manta != null && (manta.IsMounted || shark == null))
                GUILayout.Label(manta.IsMounted ? "Vatoz: Binek" : "Vatoz: Bağlı", label);
            if (shark != null)
                DrawSharkStatus(shark);
            GUILayout.EndVertical();
            GUILayout.EndArea();
        }

        private bool balanceSeen;
        private long shownBalance;
        private long balanceDelta;
        private float balanceChangedAt;

        private void DrawGoal(float margin)
        {
            if (exploration != null && exploration.WhaleGuideStep >= 0 && CanShowWhaleGuide)
            {
                string tip = exploration.WhaleGuideStep switch
                {
                    0 => "Balina kazıcıların biriktirdiği kumu alıp gemiye taşır.",
                    1 => $"{Hint("G", "Y")} Canlı filosunda balinayı seç. Kum topla veya Teslim et komutunu ver.",
                    2 => "Sv 4'te Otomatik taşıma komutuyla balina kendi toplama turlarını yapar.",
                    _ => $"Sv 5'te balinaya bin. Yüzerek kazıcıya ve teslim kabuğuna yaklaş. {Hint("E", "A")} Etkileşim"
                };
                string text = $"Balina · {exploration.WhaleGuideStep + 1}/4\n{tip}\n{Hint("F1", "Sağ çubuk bas")} Atla";
                float tipWidth = Mathf.Min(620f * HudStyle.Scale, Screen.width * 0.72f);
                GUI.Box(new Rect((Screen.width - tipWidth) * 0.5f, margin, tipWidth, 82f * HudStyle.Scale), text, prompt);
                return;
            }
            if (hideGoal || exploration == null)
                return;
            // The salvage prototype guides with operation goals; the creature tutorial stays for Test_Traversal.
            if (SalvageWorld.Find(gameObject.scene) is { } world)
            {
                if (GameplayRules.LegacySystems && excavation != null && excavation.VacuumUpgrade != null)
                    DrawFirstDiveHint(world, margin);
                else
                    DrawOperationGoal(world, margin);
                return;
            }

            if (!GameplayRules.LegacySystems)
                return;

            TutorialState tutorial = exploration.Tutorial;
            string step = tutorial.CurrentStep;
            var state = (step, tutorial.Expedition, tutorial.Underway, tutorial.Skipped,
                tutorial.RecoverBag, input?.UsesGamepad == true);
            if (goalState != state)
            {
                goalState = state;
                goalText = "Prototip tamamlandı";
                if (step != null && GameContent.TutorialSteps.TryGetValue(step, out var copy))
                {
                    goalText = step == "return_second" ? copy.Goal
                        : !tutorial.Underway && (tutorial.Expedition == 2 || step == "return_first")
                            ? $"Sefer {tutorial.Expedition} · Kamptan çık → {copy.Goal}"
                            : $"Sefer {tutorial.Expedition} · {copy.Goal}";
                    if (!tutorial.Skipped)
                        goalText += "\n" + (tutorial.RecoverBag
                            ? $"Kaynakların kurtarma çantasında. {Hint("E", "A")} Geri al."
                            : copy.Hint + " " + StepControls(step));
                }
            }

            float width = Mathf.Min(620f * HudStyle.Scale, Screen.width * 0.4f);
            GUI.Box(new Rect((Screen.width - width) * 0.5f, margin, width, 82f * HudStyle.Scale), goalText, prompt);
        }

        private void DrawFirstDiveHint(SalvageWorld world, float margin)
        {
            if (excavation.HasVacuum || excavation.ShowOverflowNotice || exploration.Tutorial.Skipped || input?.HasMenu == true ||
                world.GetComponent<BoatSedimentProcessor>() is not BoatSedimentProcessor boat)
                return;
            int price = excavation.VacuumUpgrade.At(2).price;
            var stock = excavation.Stock;
            string text = world.Economy.Balance >= price ? $"{excavation.VacuumUpgrade.displayName} artık alınabilir · {price}" :
                boat.State.RawGrams > 0 || boat.State.Manual != null || boat.State.Sluice != null ||
                    inventory.State.Bank.Items.Keys.Any(id => inventory.Content.FindItem(id) is SedimentMineralDefinition)
                    ? "Teknede ele ve sat" :
                stock.Grams >= stock.CapacityGrams * 0.9 || (stock.Grams > 0 && vitals.IsRefilling)
                    ? $"Tekneye dön · Tortuyu boşalt {Hint("E", "A")}" :
                $"Kumlu alanda kaz {Hint("Sol tık", "RT")}";
            float width = Mathf.Min(620f * HudStyle.Scale, Screen.width * 0.6f);
            GUI.Box(new Rect((Screen.width - width) * 0.5f, margin, width, 36f * HudStyle.Scale), text, prompt);
        }

        // One short, action-based line; hidden once everything is done or when the player turns guidance off.
        private void DrawOperationGoal(SalvageWorld world, float margin)
        {
            string step = world.Goals.Current;
            if (step == null || exploration.Tutorial.Skipped ||
                !GameContent.OperationGoalTexts.TryGetValue(step, out var copy))
                return;
            if (GameplayRules.LegacySystems && step == "deliver")
                copy = ("Yükü tekneye teslim et", "Kampın güneyindeki teknenin altına getir.");
            string controls = step switch
            {
                "swim" => Hint("WASD", "Sol analog"),
                "collect_small" or "carry" or "deliver" or "upgrade_crab" or "buy_snail" => Hint("E", "A"),
                "dig" or "dig_snail" => Hint("Sol tık", "RT"),
                "sonar" => Hint("Sağ fare", "LT"),
                _ => ""
            };
            // Goals can be done out of order, so show how many are done rather than a step number.
            string text = $"Hedef: {copy.Goal} · {world.Goals.CompletedCount}/{world.Goals.StepCount} tamam\n{copy.Hint} {controls}";
            float width = Mathf.Min(620f * HudStyle.Scale, Screen.width * 0.4f);
            GUI.Box(new Rect((Screen.width - width) * 0.5f, margin, width, 82f * HudStyle.Scale), text, prompt);
        }

        private string StepControls(string step) => step switch
        {
            "look" => Hint("Fare", "Sağ analog"),
            "swim" => Hint("WASD", "Sol analog"),
            "ascend" => Hint("Space", "RB"),
            "descend" => Hint("Ctrl", "LB"),
            "marker" => $"{Hint("M", "View")} {Hint("F", "↑")}",
            "return_first" or "return_second" or "journal" => Hint("M", "View"),
            "command" => Hint("Q", "Y"),
            "scan" => Hint("Sağ fare", "LT"),
            "scrap" or "fiber" or "crystal" or "more_scrap" => Hint("Sol fare", "RT"),
            _ => Hint("E", "A")
        };

        private void DrawInventory(InventoryState state, SharkCreature shark, MantaCreature manta)
        {
            GUILayout.BeginArea(HudStyle.Centered(560f, 680f), HudStyle.Panel);
            GUILayout.Label("Envanter", label);
            if (input.UsesGamepad)
                GUILayout.Label("[Sağ analog] Kaydır", label);
            Vector2 previousScroll = inventoryScroll;
            inventoryScroll = GUILayout.BeginScrollView(inventoryScroll);
            GUILayout.Label($"Çanta {state.Bag.Total}/{state.Bag.Capacity}", label);
            foreach (var item in state.Bag.Items)
            {
                state.AtRisk.TryGetValue(item.Key, out int risk);
                string suffix = risk > 0 ? $" (riskli: {risk})" : "";
                GUILayout.Label($"{inventory.DisplayName(item.Key)} {item.Value}{suffix}", label);
            }
            GUILayout.Label($"Ekipman: {Names(state.Equipment)}", label);
            GUILayout.Label($"Planlar: {Names(state.Plans)}", label);
            string bank = state.Bank.Total > 0
                ? string.Join(", ", state.Bank.Items.Select(item => $"{inventory.DisplayName(item.Key)} {item.Value}"))
                : "—";
            GUILayout.Label($"Banka: {bank}", label);
            string creatures = manta != null ? (shark != null ? "Vatoz, köpek balığı" : "Vatoz")
                : shark != null ? "Köpek balığı" : "—";
            GUILayout.Label($"Canlılar: {creatures}", label);
            GUILayout.EndScrollView();
            if (inventoryScroll != previousScroll)
                input.NotePointerInput();
            bool close = GUILayout.Button($"Kapat {Hint("Esc", "B")}", HudStyle.Button);
            GUILayout.EndArea();
            if (close)
            {
                input.NotePointerInput();
                input.CloseMenu(PlayerMenu.Inventory);
            }
        }

        private void DrawPause()
        {
            ExcavationSite profileSite = input.ProfileSite;
            string saveWarning = profileSite != null ? input.ProfileSwitchSaveWarning : null;
            float height = (profileSite == null ? 370f : saveWarning == null ? 422f : 484f) + MusicRowsHeight;
            GUILayout.BeginArea(HudStyle.Centered(460f, height), HudStyle.Panel);
            GUILayout.Label("Duraklatıldı", label);
            for (int row = 0; row < PauseOptions.Length; row++)
            {
                string option = row == 2 ? (exploration?.Tutorial.Skipped == true ? "Öğreticiyi aç" : "Öğreticiyi atla")
                    : PauseOptions[row];
                if (GUILayout.Button(input.RowLabel(row, option), HudStyle.Button))
                {
                    input.NotePointerInput();
                    input.SelectPauseOption(row);
                }
            }
            DrawMusicVolume();
            if (profileSite != null)
            {
                DigProfileChoice other = DigProfileArgument.Next(profileSite.ProfileChoice);
                string profileOption = input.AwaitingProfileSwitchConfirmation
                    ? $"Kazı profili {profileSite.ProfileChoice} → {other} · İlerlemeyi bırak ve geç"
                    : $"Kazı profili {profileSite.ProfileChoice} · {profileSite.Profile.DisplayName} → {other}";
                if (GUILayout.Button(input.RowLabel(PlayerInputReader.ProfilePauseOption, profileOption), HudStyle.Button))
                {
                    input.NotePointerInput();
                    input.SelectPauseOption(PlayerInputReader.ProfilePauseOption);
                }
                if (saveWarning != null)
                    GUILayout.Label(input.AwaitingProfileSwitchConfirmation
                        ? $"{saveWarning} Kaydedilmemiş ilerlemeyi bırakmak için tekrar seç."
                        : $"{saveWarning} Profil değiştirmek için onay gerekir.", label);
            }
            if (vitals == null || !vitals.IsRefilling || vitals.Depth > vitals.Vitals.SafeDepth)
                GUILayout.Label("Manuel kayıt için güvenli ikmal noktasına dön.", label);
            if (Time.unscaledTime - inventory.LastMessageTime < 3f)
                GUILayout.Label(inventory.LastMessage ?? "", label);
            GUILayout.EndArea();
        }

#if UNITY_EDITOR || ATLANTIS_DEV
        private const float MusicRowsHeight = 92f;
#else
        private const float MusicRowsHeight = 62f;
#endif

        private void DrawMusicVolume()
        {
            float music = MusicManager.GetVolume(AudioChannel.Music);
            GUILayout.Label($"Müzik sesi: %{Mathf.RoundToInt(music * 100f)}", label);
            float changed = GUILayout.HorizontalSlider(music, 0f, 1f);
            if (!Mathf.Approximately(changed, music))
            {
                input.NotePointerInput();
                MusicManager.SetVolume(AudioChannel.Music, changed);
            }
#if UNITY_EDITOR || ATLANTIS_DEV
            MusicManager manager = MusicManager.Instance;
            if (manager != null)
                GUILayout.Label($"Müzik: {manager.Category} · " +
                    (manager.InSilence ? "sessiz aralık" : manager.CurrentClip != null ? manager.CurrentClip.name : "—"), label);
#endif
        }

        private void SelectPauseOption(int row)
        {
            switch (row)
            {
                case 1:
                    input.RequestManualSave();
                    break;
                case 2 when exploration != null:
                    exploration.Tutorial.Skipped = !exploration.Tutorial.Skipped;
                    inventory.RequestSave();
                    break;
                case 3:
                    input.RequestExit();
                    break;
            }
        }

        private void DrawResult(SharkCreature shark, MantaCreature manta)
        {
            TutorialState tutorial = exploration.Tutorial;
            GUILayout.BeginArea(HudStyle.Centered(520f, 310f), HudStyle.Panel);
            GUILayout.Label("Prototip tamamlandı", label);
            GUILayout.Label($"Süre: {System.Math.Floor(tutorial.Seconds / 60):0} dk " +
                $"{System.Math.Floor(tutorial.Seconds % 60):0} sn", label);
            GUILayout.Label($"Toplanan kaynak: {tutorial.Collected}", label);
            GUILayout.Label($"Bağlar: {(manta != null ? 1 : 0) + (shark != null ? 1 : 0)}", label);
            GUILayout.Label($"Bulgular: {exploration.CollectedTablets}", label);
            bool close = GUILayout.Button(input.RowLabel(0, "Devam et"), HudStyle.Button);
            GUILayout.EndArea();
            if (close)
            {
                input.NotePointerInput();
                input.CloseMenu(PlayerMenu.ExpeditionResult);
            }
        }

        private string Hint(string keyboard, string gamepad) => input?.Hint(keyboard, gamepad) ?? $"[{keyboard}]";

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

    internal static class HudStyle
    {
        private static GUIStyle label, panel, prompt, button;
        private static Texture2D panelTexture;

        public static float Scale => Mathf.Max(0.6f, Screen.height / 1080f);
        public static GUIStyle Label => Resize(label ??= new GUIStyle(GUI.skin.label) { wordWrap = true });
        public static GUIStyle Panel
        {
            get
            {
                if (panelTexture == null)
                {
                    panelTexture = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                    panelTexture.SetPixel(0, 0, new Color(0.04f, 0.09f, 0.13f, 0.86f));
                    panelTexture.Apply();
                    panel = new GUIStyle(GUI.skin.box)
                    {
                        border = new RectOffset(),
                        padding = new RectOffset(12, 12, 8, 8)
                    };
                    panel.normal.background = panelTexture;
                }
                return panel;
            }
        }
        public static GUIStyle Prompt => Resize(prompt ??= new GUIStyle(Panel)
        {
            alignment = TextAnchor.MiddleCenter, wordWrap = true
        });
        public static GUIStyle Button => Resize(button ??= new GUIStyle(GUI.skin.button));

        private static GUIStyle Resize(GUIStyle style)
        {
            style.fontSize = Mathf.RoundToInt(20f * Scale);
            return style;
        }

        public static Rect Centered(float maxWidth, float maxHeight)
        {
            float width = Mathf.Min(maxWidth * Scale, Screen.width - 24f);
            float height = Mathf.Min(maxHeight * Scale, Screen.height - 24f);
            return new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        }
    }
}
