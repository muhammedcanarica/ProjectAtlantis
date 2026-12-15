using System;
using System.Collections.Generic;
using Atlantis.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Atlantis.Player
{
    public enum ExcavationTarget { Outside, Diggable, Floor, Full, Locked, TooFar, HardLayer, Protected }

    [DefaultExecutionOrder(120)]
    [RequireComponent(typeof(PlayerInputReader), typeof(PlayerVitals))]
    public sealed class ExcavationTool : MonoBehaviour
    {
        public const float ShovelBiteProgress = ShovelStroke.BiteProgress;
        public static readonly Vector3 FixedProbeOffset = new(8.375f, 0f, 8.375f);
        public static readonly Vector3 SurfaceProbeOffset = new(10.25f, 0f, 4f);
        public static readonly Vector3 HardProbeOffset = new(25.125f, 0f, 4.25f);
        private const int MaxTicksPerFrame = 4;
        private const int MaxTapTicks = 4;

        public static Vector3 ProbeOffset(ExcavationToolKind kind, bool arcade = false)
        {
            if (arcade)
            {
                float x = kind switch
                {
                    ExcavationToolKind.Shovel => 7.25f,
                    ExcavationToolKind.Vacuum => 13.25f,
                    ExcavationToolKind.Jet => 19.25f,
                    _ => 27.25f
                };
                return new Vector3(x, 0f, 10.25f);
            }
            return kind switch
            {
                ExcavationToolKind.Jet => SurfaceProbeOffset,
                ExcavationToolKind.Drill => HardProbeOffset,
                _ => FixedProbeOffset
            };
        }

        [SerializeField] private ExcavationSite site;
        [SerializeField] private Transform view;
        [SerializeField] private ExcavationToolDefinition shovel;
        [SerializeField] private ExcavationToolDefinition vacuum;
        [SerializeField] private ExcavationToolDefinition jet;
        [SerializeField] private ExcavationToolDefinition drill;
        [SerializeField] private EquipmentUpgradeDefinition vacuumUpgrade;

        private PlayerInputReader input;
        private PlayerVitals vitals;
        private PlayerInventory inventory;
        private readonly ShovelStroke shovelStroke = new();
        private readonly Dictionary<(string SpeciesId, int Level), ExcavationToolDefinition> growthTools = new();
        private ExcavationToolDefinition[] tools;
        private int diverToolCount;
        private OperationEconomy economy;
        private bool fullToolSet, vacuumAvailable;
        private string vacuumLockReason;
        private int selectedTool;
        private string savedLegacySelection;
        private bool pressed, acceptedHold;
        private double nextUse = double.NegativeInfinity;
        private Gamepad rumblingPad;
        private ExcavationProbe probe;
        private double overflowNoticeUntil;
        private ExcavationSite targetSite;
        private WorldBoundary boundary;
        private SedimentStock sharedStock;
        private DiverEquipment equipment;
        private bool probeUse;
        private CreatureCompanionCommands companionCommands;

        public CreatureCompanionCommands Companions => companionCommands != null ? companionCommands :
            companionCommands = gameObject.AddComponent<CreatureCompanionCommands>();
        public CreatureCompanionCommands ExistingCompanions => companionCommands;
        internal OperationEconomy Economy => economy;
        internal ExcavationToolDefinition CompanionTool(CreatureGrowthDefinition growth, CreatureGrowthLevel level) =>
            (growth.kind == ExcavationToolKind.Shovel ? shovel : vacuum)?.CopyForGrowth(level, growth);

        public ExcavationSite HomeSite => site;
        public ExcavationSite Site => targetSite != null ? targetSite : site;
        public ExcavationSite DisplaySite => RegionProbeSite ?? targetSite ?? boundary?.ExcavationAt(transform.position) ?? site;
        public SedimentStock Stock => sharedStock;
        internal SedimentStock GetSharedStock(long capacityGrams) =>
            sharedStock ??= new SedimentStock(site != null ? site.ConfiguredCapacityGrams : capacityGrams);
        public void RestrictDiggingToSavedSites(IEnumerable<ExcavationState> registeredSites) =>
            GetSharedStock(0).RestrictDiggingTo(registeredSites);
        public ExcavationToolDefinition Shovel => tools == null ? shovel :
            Array.Find(tools, tool => tool.kind == ExcavationToolKind.Shovel);
        public ExcavationToolDefinition Vacuum => tools == null ? vacuum :
            Array.Find(tools, tool => tool.kind == ExcavationToolKind.Vacuum);
        public EquipmentUpgradeDefinition VacuumUpgrade => vacuumUpgrade;
        public bool HasVacuum => vacuumAvailable;
        private ExcavationToolDefinition activeTool;
        public bool IsMounted => companionCommands?.IsMounted == true;
        public ExcavationToolDefinition ActiveTool
        {
            get => IsMounted ? null : activeTool;
            private set => activeTool = value;
        }
        public float ActiveCreatureSize => ActiveTool?.Growth?.size ?? 1f;
        public int EquipmentSlotCount => tools.Length + diverToolCount;
        public int EquipmentSlot => equipment != null && equipment.Selected != DiverTool.Excavation
            ? tools.Length + (int)equipment.Selected - 1 : selectedTool;
        public string SelectedToolId => equipment != null && equipment.Selected != DiverTool.Excavation
            ? equipment.Selected.ToString() : activeTool == null ? null : SlotId(selectedTool);
        public CreatureGrowthDefinition ActiveSpecies => ActiveTool?.Species;
        public CreatureGrowthDefinition EquipmentSlotSpecies(int slot) =>
            slot >= 0 && slot < tools.Length ? SlotGrowth(tools[slot]) : null;

        public int EquipmentSlotForSpecies(string id) =>
            Array.FindIndex(tools, tool => SlotGrowth(tool)?.id == id);

        private CreatureGrowthDefinition SlotGrowth(ExcavationToolDefinition definition) =>
            definition.Species != null ? definition.Species : inventory?.Content?.FindGrowth(definition.kind);

        private string SlotId(int slot) => SlotGrowth(tools[slot])?.SelectionId ?? tools[slot].kind.ToString();
        public string SelectedToolForSave => savedLegacySelection ?? SelectedToolId;
        public bool CanSelectEquipment => CanSelectEquipmentSlot(ignoreMenu: false);
        public ExcavationTarget Target { get; private set; }
        public Vector3 AimPoint { get; private set; }
        public Vector3 AimNormal { get; private set; } = Vector3.up;
#if UNITY_EDITOR
        public Vector3? DebugAimRayHit { get; private set; }
#endif
        public bool HasDigProbe => probe?.DrivesTool == true;
        public bool HasPendingDigProbe => probe?.IsPending == true;
        public bool ShowOverflowNotice => DisplaySite is { DiscardsOverflow: true } region && region.Stock?.Free == 0 &&
            (RegionProbeSite != null || equipment == null || equipment.Selected == DiverTool.Excavation) &&
            (Target == ExcavationTarget.Diggable || Time.unscaledTimeAsDouble < overflowNoticeUntil);
        public ExcavationSite RegionProbeSite => probe?.RegionProbe == true ? probe.Site : null;
        public int ProbeCaptureSeconds => probe?.CaptureSeconds ?? -1;
        public Vector3 ProbePoint => probe?.Point ?? default;
        public void SetProbeInitialCapturePending(bool pending) => probe?.SetInitialCapturePending(pending);
        public float ShovelProgress => ActiveTool?.mode == ExcavationToolMode.Press && Site != null
            ? shovelStroke.Progress(Time.timeAsDouble, Site.IntervalSeconds(ActiveTool)) : 1f;
        public double ShovelStarted => shovelStroke.Started;
        public bool IsContinuousRunning { get; private set; }
        // The mouth reaches the sand before the first tick. A tap already accepted on sand can finish that tick.
        private const double VacuumReachSeconds = 0.10d;
        private double vacuumReachStarted = double.NegativeInfinity;
        private bool vacuumFirstTick, animateVacuumReach;
        public float VacuumReachProgress => IsVacuumRunning
            ? Mathf.Clamp01((float)((Time.timeAsDouble - vacuumReachStarted) / VacuumReachSeconds)) : 0f;
        public bool IsVacuumRunning => ActiveTool?.kind == ExcavationToolKind.Vacuum && IsContinuousRunning;
        public bool IsSuctionActive => ActiveTool?.kind == ExcavationToolKind.Vacuum && IsWorking;
        public bool IsWorking { get; private set; }
        public event Action<ExcavationToolDefinition, DigOutcome, Vector3> Dug;
        public event Action<CreatureCompanion, DigOutcome, Vector3, Vector3> RideDug;
        public event Action<DigOutcome, Vector3, bool> CreatureContactDug;
        public event Action<bool> WorkingChanged;
        public event Action<CreatureGrowthDefinition, int, int> CreatureGrowthPurchased;

        internal void NotifyCreatureGrowth(CreatureGrowthDefinition growth, int previous, int level) =>
            CreatureGrowthPurchased?.Invoke(growth, previous, level);

        internal void NotifyRideDig(CreatureCompanion actor, DigOutcome result, Vector3 point, Vector3 normal) =>
            RideDug?.Invoke(actor, result, point, normal);

        internal void NotifyCreatureContact(DigOutcome result, Vector3 point, bool first) =>
            CreatureContactDug?.Invoke(result, point, first);

        internal void ResetAfterMountChange()
        {
            Stop();
            if (IsMounted)
                equipment?.StopForMount();
        }

        public void Configure(ExcavationSite region, Transform camera, ExcavationToolDefinition shovelTool,
            ExcavationToolDefinition vacuumTool, ExcavationToolDefinition jetTool = null, ExcavationToolDefinition drillTool = null)
        {
            site = region;
            view = camera;
            shovel = shovelTool;
            vacuum = vacuumTool;
            jet = jetTool;
            drill = drillTool;
        }

        public void ConfigureVacuumUpgrade(EquipmentUpgradeDefinition upgrade) => vacuumUpgrade = upgrade;

        private void Awake()
        {
            TryGetComponent(out boundary);
            input = GetComponent<PlayerInputReader>();
            vitals = GetComponent<PlayerVitals>();
            inventory = GetComponent<PlayerInventory>();
            equipment = GetComponent<DiverEquipment>();
            economy = SalvageWorld.Find(gameObject.scene)?.Economy;
            vacuumLockReason = $"Terminal: {vacuumUpgrade?.At(2)?.price ?? 0}";
            ConfigureAvailableTools(EquipmentPlayground.IsPlayground(gameObject.scene));
        }

        private void ConfigureAvailableTools(bool allTools)
        {
            allTools &= GameplayRules.LegacySystems;
            fullToolSet = allTools;
            vacuumAvailable = allTools || vacuumUpgrade == null || economy?.Level(vacuumUpgrade.id) >= 2;
            tools = Array.FindAll(allTools ? new[] { shovel, vacuum, jet, drill } :
                new[] { shovel, vacuum },
                definition => definition != null);
            if (!GameplayRules.LegacySystems && shovel != null && inventory?.Content?.creatureGrowth is { } growthTracks)
            {
                var slots = new List<ExcavationToolDefinition>(tools);
                foreach (var growth in growthTracks)
                    if (growth is { UsesContactRig: true } && growth.At(1) is { } level)
                        slots.Add(GrowthTool(growth, 1, level));
                tools = slots.ToArray();
            }
            diverToolCount = equipment == null || !GameplayRules.LegacySystems ? 0 : allTools ? (int)DiverTool.Winch : (int)DiverTool.Detector;
            selectedTool = 0;
            ActiveTool = tools.Length == 0 ? null : tools[0];
        }

        internal bool Allows(DiverTool tool) => (int)tool >= 0 && (int)tool <= diverToolCount;

        private void RefreshVacuum()
        {
            if (fullToolSet || vacuumUpgrade == null)
                return;
            vacuumAvailable = economy.Level(vacuumUpgrade.id) >= 2;
            if (!vacuumAvailable && ActiveTool?.kind == ExcavationToolKind.Vacuum)
                SetExcavationTool(0);
        }

        private void RefreshCreatureTools()
        {
            if (economy != null)
                RefreshVacuum();
            GameContent content = inventory != null ? inventory.Content : null;
            if (content == null)
                return;

            for (int i = 0; i < tools.Length; i++)
            {
                CreatureGrowthDefinition growth = SlotGrowth(tools[i]);
                if (growth == null)
                    continue;
                // A mid-size creature still uses the level-three hand model and tool while held.
                int level = Mathf.Min(CreatureLevel(growth), CreatureGrowthDefinition.LastHandLevel);
                if (growth.At(level) is not CreatureGrowthLevel stats)
                    continue;
                tools[i] = GrowthTool(growth, level, stats);
            }

            // Finish a started crab stroke with its current timing. Snail stats can change between fixed ticks.
            if (tools.Length > 0 && double.IsNegativeInfinity(shovelStroke.Started))
                ActiveTool = OutOfHand(tools[selectedTool]) ? null : tools[selectedTool];
            // A creature that grew to mid size leaves the hand; pick the next usable tool.
            if (tools.Length > 0 && SlotGrowth(tools[selectedTool]) is { } selected &&
                (IsFieldOnly(selected) || OwnershipLocked(tools[selectedTool])))
                CompanionAvailabilityChanged(selected, false);
        }

        private ExcavationToolDefinition GrowthTool(CreatureGrowthDefinition growth, int level, CreatureGrowthLevel stats)
        {
            var key = (growth.id, level);
            if (!growthTools.TryGetValue(key, out var copy))
            {
                copy = CompanionTool(growth, stats);
                if (growth.UsesContactRig)
                    copy.displayName = growth.displayName;
                growthTools.Add(key, copy);
            }
            return copy;
        }

        private void OnEnable()
        {
            input.UseToolPressed += OnToolPressed;
            vitals.Died += Stop;
            vitals.Respawned += Stop;
            if (economy != null)
                economy.Changed += RefreshCreatureTools;
            RefreshCreatureTools();
        }

        private void OnDisable()
        {
            input.UseToolPressed -= OnToolPressed;
            vitals.Died -= Stop;
            vitals.Respawned -= Stop;
            if (economy != null)
                economy.Changed -= RefreshCreatureTools;
            Stop();
            probe?.Report();
        }

        private void OnDestroy()
        {
            foreach (ExcavationToolDefinition copy in growthTools.Values)
                Destroy(copy);
        }

        private void Start()
        {
            StartDigProbe(Environment.GetCommandLineArgs());
        }

        public void RefreshComparisonProbeAfterLoad(string[] args)
        {
            int index = Array.IndexOf(args, "-atlantisDigProbe");
            if (index >= 0 && index + 1 < args.Length && args[index + 1] is "compare" or "progress")
                StartDigProbe(args);
        }

        private void StartDigProbe(string[] args)
        {
            var available = Array.FindAll(tools, tool => !tool.UsesContactRig &&
                (vacuumAvailable || tool.kind != ExcavationToolKind.Vacuum));
            if (probe?.RefreshComparisonTools(available) == true)
                return;

            probe = ExcavationProbe.FromCommandLine(site, available, args);
            if (probe?.Tool != null)
                SelectExcavationTool(Array.IndexOf(tools, probe.Tool));
        }

        public static bool RequestsRegionDigProbe(string[] args)
        {
            int index = Array.IndexOf(args, "-atlantisDigProbe");
            return index >= 0 && index + 1 < args.Length && (args[index + 1] == "wide" ||
                (args[index + 1] == "sweep" && index + 2 < args.Length && !args[index + 2].StartsWith("-", StringComparison.Ordinal)));
        }

        public bool StartRegionDigProbe(string[] args, ExcavationSite[] sites, Action<ExcavationSite> completed)
        {
            if (!RequestsRegionDigProbe(args))
                return false;
            int index = Array.IndexOf(args, "-atlantisDigProbe");
            string id = index + 2 < args.Length && !args[index + 2].StartsWith("-", StringComparison.Ordinal)
                ? args[index + 2] : ExcavationSite.LargeDigRegionId;
            ExcavationSite target = Array.Find(sites, candidate => candidate.RegionId == id);
            if (target == null || target.IsLocked || vacuum == null)
            {
                Debug.LogError($"[ExcavationProbe] Region '{id}' is missing, locked or has no vacuum definition.");
                return false;
            }
            probe = ExcavationProbe.ForRegion(target, Vacuum, args, args[index + 1], completed);
            return true;
        }

        private void OnApplicationQuit() => probe?.Report();

        public bool SwitchTool()
        {
            int current = EquipmentSlot;
            for (int offset = 1; offset < EquipmentSlotCount; offset++)
            {
                int candidate = (current + offset) % EquipmentSlotCount;
                if (!IsLockedSlot(candidate))
                    return SelectEquipmentSlot(candidate);
            }
            return false;
        }

        public string EquipmentSlotName(int slot)
        {
            if (slot >= tools.Length)
                return DiverEquipment.ToolName((DiverTool)(slot - tools.Length + 1));
            ExcavationToolDefinition tool = tools[slot];
            CreatureGrowthDefinition growth = SlotGrowth(tool);
            if (growth == null)
                return tool.displayName;
            string deployed = IsEquipmentSlotDeployed(slot) ? " · Sahada" : "";
            return $"{tool.displayName} · Sv {CreatureLevel(growth)}{deployed}";
        }

        public int CreatureLevel(CreatureGrowthDefinition growth) => economy?.Level(growth.id) ?? 1;

        public int HeldCreatureLevel(CreatureGrowthDefinition growth) => CreatureLevel(growth, ActiveTool);

        public int CreatureLevel(CreatureGrowthDefinition growth, ExcavationToolDefinition tool)
        {
            // A held tool or a queued bite can still use the definition from before a purchase.
            if (tool != null && SlotGrowth(tool) == growth && tool.Growth is CreatureGrowthLevel stats)
                return Array.IndexOf(growth.levels, stats) + 1;
            return Mathf.Min(CreatureLevel(growth), CreatureGrowthDefinition.LastHandLevel);
        }

        public Texture2D EquipmentSlotIcon(int slot)
        {
            GameContent content = inventory != null ? inventory.Content : null;
            if (content == null)
                return null;
            CreatureGrowthDefinition growth = EquipmentSlotSpecies(slot);
            Texture2D icon = null;
            if (growth != null)
            {
                int level = CreatureLevel(growth);
                icon = growth.At(level)?.icon;
                if (icon == null)
                    icon = growth.At(Mathf.Min(level, CreatureGrowthDefinition.LastHandLevel))?.icon;
            }
            return icon != null ? icon : content.EquipmentIcon(EquipmentSlotKind(slot));
        }

        public float CreatureBaseWidth(CreatureGrowthDefinition growth) => CreatureBaseWidth(growth.kind);

        internal float CreatureBaseWidth(ExcavationToolKind kind)
        {
            var source = kind == ExcavationToolKind.Shovel ? shovel : vacuum;
            if (source == null)
                return 0f;
            DigBrush brush = site != null && site.State != null ? site.Brush(source, 0f, 0f) : source.Brush(0f, 0f);
            return 2f * brush.OuterHalfWidth;
        }

        public EquipmentKind EquipmentSlotKind(int slot)
        {
            if (slot < tools.Length)
                return tools[slot].kind switch
                {
                    ExcavationToolKind.Vacuum => EquipmentKind.Vacuum,
                    ExcavationToolKind.Jet => EquipmentKind.Jet,
                    ExcavationToolKind.Drill => EquipmentKind.Drill,
                    _ => EquipmentKind.Shovel
                };
            return (DiverTool)(slot - tools.Length + 1) switch
            {
                DiverTool.Detector => EquipmentKind.Detector,
                DiverTool.Scanner => EquipmentKind.Scanner,
                DiverTool.Magnet => EquipmentKind.Magnet,
                DiverTool.Cutter => EquipmentKind.Cutter,
                _ => EquipmentKind.Winch
            };
        }

        public bool IsEquipmentSlotDeployed(int slot) =>
            slot >= 0 && slot < tools.Length && IsDeployed(tools[slot]);

        public const string FieldOnlyReason = "Orta boy · G ile sahaya koy";

        public string EquipmentSlotLockReason(int slot)
        {
            if (!IsLockedSlot(slot))
                return null;
            if (IsEquipmentSlotDeployed(slot))
                return "Sahada";
            CreatureGrowthDefinition growth = EquipmentSlotSpecies(slot);
            if (IsFieldOnly(growth))
                return FieldOnlyReason;
            return growth is { UsesContactRig: true }
                ? $"Terminal: {growth.ownership?.At(CreatureGrowthDefinition.OwnershipLevel)?.price ?? 0}"
                : vacuumLockReason;
        }

        private bool IsDeployed(ExcavationToolDefinition tool) =>
            companionCommands != null && companionCommands.Get(SlotGrowth(tool)?.id) is { IsHeld: false };

        public bool IsFieldOnly(ExcavationToolKind kind) => IsFieldOnly(inventory?.Content?.FindGrowth(kind));

        private bool IsFieldOnly(CreatureGrowthDefinition growth) =>
            growth != null && CreatureLevel(growth) >= CreatureGrowthDefinition.CommandLevel;

        private bool OwnershipLocked(ExcavationToolDefinition tool) =>
            tool.Species is { UsesContactRig: true } growth && !growth.IsOwned(economy);

        private bool OutOfHand(ExcavationToolDefinition tool) =>
            IsDeployed(tool) || IsFieldOnly(SlotGrowth(tool)) || OwnershipLocked(tool);

        private bool IsLockedSlot(int slot, bool ignoreVacuumLock = false) => slot >= 0 && slot < tools.Length &&
            (OutOfHand(tools[slot]) || (!ignoreVacuumLock && !vacuumAvailable && tools[slot].kind == ExcavationToolKind.Vacuum));

        internal void CompanionAvailabilityChanged(CreatureGrowthDefinition growth, bool held)
        {
            int slot = EquipmentSlotForSpecies(growth.id);
            if (slot < 0 || equipment != null && equipment.Selected != DiverTool.Excavation || slot != selectedTool)
                return;
            if (!held)
            {
                // Deploy can be issued from a menu, where the normal wheel is suspended.
                int replacement = Array.FindIndex(tools, candidate => SlotGrowth(candidate) != growth &&
                    !OutOfHand(candidate) && (candidate.kind != ExcavationToolKind.Vacuum || vacuumAvailable));
                if (replacement >= 0)
                {
                    SelectExcavationTool(replacement);
                    return;
                }
                if (equipment != null && diverToolCount > 0)
                    equipment.Select(DiverTool.Detector);
            }
            Stop();
        }

        public bool SelectEquipmentSlot(int slot) => CanSelectEquipment && ApplyEquipmentSlot(slot);

#if UNITY_EDITOR || ATLANTIS_DEV
        // The developer panel selects tools while its own menu is open; release builds never compile this bypass.
        internal bool SelectEquipmentSlotForDeveloper(int slot) =>
            CanSelectEquipmentSlot(ignoreMenu: true) && ApplyEquipmentSlot(slot);
#endif

        private bool CanSelectEquipmentSlot(bool ignoreMenu) => isActiveAndEnabled && (ignoreMenu || !input.HasMenu) &&
            vitals.Vitals?.IsDead == false && probe == null && tools.Length > 0;

        private bool ApplyEquipmentSlot(int slot)
        {
            if (slot < 0 || slot >= EquipmentSlotCount)
            {
                if (GameplayRules.LegacySystems)
                    SelectExcavationTool(0);
                return false;
            }
            if (IsLockedSlot(slot))
            {
                string reason = EquipmentSlotLockReason(slot);
                inventory?.Report($"{tools[slot].displayName} · {reason}");
                return false;
            }
            savedLegacySelection = null;
            if (slot == EquipmentSlot && (slot >= tools.Length || ActiveTool != null))
                return true;
            if (slot < tools.Length)
                SelectExcavationTool(slot);
            else
            {
                Stop();
                equipment.Select((DiverTool)(slot - tools.Length + 1));
            }
            return true;
        }

        public void RestoreSelectedTool(string id)
        {
            if (string.IsNullOrEmpty(id) || probe != null)
                return;
            if (!GameplayRules.LegacySystems)
            {
                int creature = Array.FindIndex(tools, candidate =>
                    string.Equals(SlotGrowth(candidate)?.SelectionId ?? candidate.kind.ToString(), id,
                        StringComparison.OrdinalIgnoreCase));
                savedLegacySelection = creature < 0 ? id : null;
                SelectExcavationTool(creature);
                return;
            }
            if (Enum.TryParse(id, ignoreCase: true, out DiverTool tool) && tool != DiverTool.Excavation &&
                string.Equals(tool.ToString(), id, StringComparison.OrdinalIgnoreCase) && equipment != null)
                equipment.Select(tool);
            else
                SelectExcavationTool(Array.FindIndex(tools, candidate =>
                    string.Equals(candidate.kind.ToString(), id, StringComparison.OrdinalIgnoreCase)));
        }

        public bool SelectForEquipmentProbe(ExcavationToolKind kind, bool previewLockedVacuum = false)
        {
            if (tools.Length == 0 || probe != null)
                return false;
            int slot = Array.FindIndex(tools, tool => tool.kind == kind);
            if (slot < 0 && (!GameplayRules.LegacySystems || previewLockedVacuum && kind == ExcavationToolKind.Vacuum))
                return false;
            SelectExcavationTool(slot, previewLockedVacuum && kind == ExcavationToolKind.Vacuum);
            return true;
        }

        private void SelectExcavationTool(int index, bool ignoreVacuumLock = false)
        {
            index = Mathf.Max(0, index);
            if (IsLockedSlot(index, ignoreVacuumLock))
            {
                index = 0;
                while (index < tools.Length && IsLockedSlot(index))
                    index++;
                if (index == tools.Length)
                {
                    if (equipment != null && diverToolCount > 0)
                    {
                        equipment.Select(DiverTool.Detector);
                        Stop();
                        return;
                    }
                    index = 0;
                }
            }
            equipment?.Select(DiverTool.Excavation);
            SetExcavationTool(index);
        }

        internal void SetExcavationTool(int index)
        {
            Stop();
            selectedTool = Mathf.Max(0, index);
            ActiveTool = tools.Length == 0 || OutOfHand(tools[selectedTool]) ? null : tools[selectedTool];
        }

        public void SetVacuumReachAnimation(bool enabled)
        {
            if (animateVacuumReach == enabled)
                return;
            animateVacuumReach = enabled;
            ResetVacuumReach();
            if (ActiveTool?.kind == ExcavationToolKind.Vacuum)
                nextUse = double.NegativeInfinity;
        }

        public void SetEquipmentProbeUse(bool held)
        {
            if (held && !probeUse)
                OnToolPressed();
            probeUse = held;
        }

        private void OnToolPressed() => pressed = equipment == null || equipment.Selected == DiverTool.Excavation;
        internal void ResetPracticeAim(ExcavationSite patch)
        {
            if (targetSite == patch)
                Stop();
        }

        private void Stop()
        {
            pressed = acceptedHold = IsContinuousRunning = false;
            ResetVacuumReach();
            shovelStroke.Cancel();
            nextUse = double.NegativeInfinity;
            Target = ExcavationTarget.Outside;
            if (Site != null && Site.UsesArcadeMasks)
                Site.ResetDrill();
            targetSite = null;
            SetWorking(false);
            if (tools is { Length: > 0 })
                ActiveTool = OutOfHand(tools[selectedTool]) ? null : tools[selectedTool];
        }

        private void Update()
        {
            if (IsMounted)
                return;
            if (probe != null)
            {
                probe.Tick(Time.unscaledDeltaTime);
                if (probe.RegionProbe)
                {
                    AimPoint = probe.Point;
                    Target = probe.Running ? ExcavationTarget.Diggable : ExcavationTarget.Outside;
                    ShowDiscardedSediment(probe.LastDig);
                    return;
                }
                if (probe.Tool != null && site.State != null && view != null)
                {
                    Target = FindTarget(out _, out _, out _);
                    if (site.UsesArcadeMasks || probe.Tool.kind is ExcavationToolKind.Jet or ExcavationToolKind.Drill)
                    {
                        AimPoint = probe.Point;
                        IsContinuousRunning = probe.Running && ActiveTool.mode == ExcavationToolMode.Hold;
                        if (probe.Running)
                            Target = Describe(site.Preview(AimPoint, ActiveTool, Vector3.forward));
                        SetWorking(IsContinuousRunning && (Target == ExcavationTarget.Diggable ||
                            (probe.Tool.kind == ExcavationToolKind.Jet &&
                             Target is ExcavationTarget.Floor or ExcavationTarget.HardLayer)));
                        if (probe.LastDig.Result == DigResult.Dug)
                            Dug?.Invoke(ActiveTool, probe.LastDig, AimPoint);
                    }
                }
                return;
            }

            if ((!input.isActiveAndEnabled && !probeUse) || input.HasMenu || input.WheelCapturesInput || vitals.Vitals?.IsDead != false ||
                (equipment != null && equipment.Selected != DiverTool.Excavation) ||
                ActiveTool == null || view == null)
            {
                if (pressed || acceptedHold || IsContinuousRunning || IsWorking || targetSite != null)
                    Stop();
                return;
            }

            bool press = pressed;
            pressed = false;
            Target = FindTarget(out Vector3 point, out ExcavationRock rock, out ExcavationSite owner);
            if (owner != targetSite)
            {
                if (targetSite != null)
                    targetSite.ResetDrill();
                shovelStroke.Cancel();
                ResetVacuumReach();
                nextUse = double.NegativeInfinity;
                targetSite = owner;
                ActiveTool = tools[selectedTool];
            }
            // Both edges can arrive in one Input System update while the action ends the frame held.
            if (Site != null && Site.UsesArcadeMasks && ActiveTool.kind == ExcavationToolKind.Drill && input.ReleasedUseToolThisFrame)
            {
                acceptedHold = false;
                nextUse = double.NegativeInfinity;
                Site.ResetDrill();
            }
            acceptedHold = (probeUse || input.IsUseToolHeld) && (acceptedHold || press);
            AimPoint = point;
            if (press && Target != ExcavationTarget.Diggable)
                inventory?.Report(TargetHint(Target));
            if (Site == null)
                return;
            if (ActiveTool.mode == ExcavationToolMode.Press)
            {
                bool finishing = ActiveTool != tools[selectedTool];
                bool contacts = ActiveTool.UsesContactRig;
                float bite = contacts
                    ? CreatureDigStroke.Bite(ActiveSpecies.id, ActiveTool.Growth.DigPoints, field: false)
                    : ShovelStroke.BiteProgress;
                if (shovelStroke.Tick(Time.timeAsDouble, Site.IntervalSeconds(ActiveTool), press, acceptedHold,
                    !finishing && Target == ExcavationTarget.Diggable, bite) && Target == ExcavationTarget.Diggable)
                {
                    if (contacts)
                        DigCreatureContacts(Site, point);
                    else
                        ApplyDig(point, null);
                }
                if (finishing && double.IsNegativeInfinity(shovelStroke.Started))
                    ActiveTool = tools[selectedTool];
            }
            else
                UpdateContinuous(point, rock, press);
        }

        private void UpdateContinuous(Vector3 point, ExcavationRock rock, bool press)
        {
            ExcavationSite site = Site;
            double now = Time.timeAsDouble;
            bool windup = animateVacuumReach && ActiveTool.kind == ExcavationToolKind.Vacuum;
            if (windup && Target == ExcavationTarget.Diggable && (press || acceptedHold) &&
                double.IsNegativeInfinity(vacuumReachStarted))
            {
                vacuumReachStarted = now;
                vacuumFirstTick = true;
            }

            IsContinuousRunning = acceptedHold || (windup && vacuumFirstTick && Target == ExcavationTarget.Diggable);
            bool stagedDrill = site.UsesArcadeMasks && ActiveTool.kind == ExcavationToolKind.Drill;
            if (!IsContinuousRunning || Target != ExcavationTarget.Diggable)
            {
                ResetVacuumReach();
                if (stagedDrill)
                    site.ResetDrill();
                nextUse = double.NegativeInfinity;
                SetWorking(acceptedHold && ActiveTool.kind == ExcavationToolKind.Jet &&
                    Target is ExcavationTarget.Floor or ExcavationTarget.HardLayer);
                return;
            }

            if (stagedDrill && site.TrackDrillTarget(point, ActiveTool, rock))
                nextUse = double.NegativeInfinity;
            double interval = Math.Max(0.01, site.IntervalSeconds(ActiveTool));
            if (double.IsNegativeInfinity(nextUse))
                nextUse = windup ? vacuumReachStarted + VacuumReachSeconds : now;
            if (vacuumFirstTick && now < nextUse)
            {
                SetWorking(false);
                return;
            }
            nextUse = ClampVacuumTickTime(nextUse, now, interval);
            int tapTicks = 0;
            while (nextUse <= now && Target == ExcavationTarget.Diggable)
            {
                nextUse += interval;
                vacuumFirstTick = false;
                bool cut = ApplyDig(point, rock);
                if (rock != null && !rock.gameObject.activeSelf)
                    break; // A removed rock needs a fresh raycast.
                if (acceptedHold)
                    continue;
                // A released tap owes one visible contact. Arcade vacuum ticks cut a fraction of a millimetre, so
                // keep cutting until a sample drops (bounded); each tap still pays the funnel wind-up.
                if (cut || rock != null || ++tapTicks >= MaxTapTicks)
                    break;
                nextUse = now;
            }
            SetWorking(Target == ExcavationTarget.Diggable ||
                (ActiveTool.kind == ExcavationToolKind.Jet && Target is ExcavationTarget.Floor or ExcavationTarget.HardLayer));
        }

        private void ResetVacuumReach()
        {
            vacuumReachStarted = double.NegativeInfinity;
            vacuumFirstTick = false;
        }

        internal static double ClampVacuumTickTime(double nextTick, double now, double interval) =>
            Math.Max(nextTick, now - (MaxTicksPerFrame - 1) * interval);

        private bool ApplyDig(Vector3 point, ExcavationRock rock)
        {
            ExcavationSite site = Site;
            DigOutcome outcome = rock != null ? site.DrillRock(rock) : site.Dig(point, ActiveTool, view.forward);
            ShowDiscardedSediment(outcome);
            Target = outcome.Result == DigResult.Dug
                ? Describe(site.Preview(point, ActiveTool, view.forward)) : Describe(outcome.Result);
            bool changed = outcome.Result == DigResult.RockHit || (outcome.Result == DigResult.Dug && outcome.ChangedSamples > 0);
            if (changed)
                Dug?.Invoke(ActiveTool, outcome, point);
            return changed;
        }

        private void DigCreatureContacts(ExcavationSite owner, Vector3 point)
        {
            Span<CreatureDigStroke.Contact> contacts = stackalloc CreatureDigStroke.Contact[CreatureGrowthLevel.MaxDigPoints];
            contacts = contacts[..CreatureDigStroke.Layout(point, view.forward, ActiveTool.Growth, contacts)];
            Target = Describe(CreatureDigStroke.Evaluate(owner, ActiveTool, view.forward, owner.Stock,
                contacts, commit: true, handOrigin: view.position));
            bool first = true;
            foreach (var contact in contacts)
            {
                DigOutcome result = contact.Outcome;
                if (result.Result != DigResult.Dug || result.ChangedSamples == 0)
                    continue;
                ShowDiscardedSediment(result);
                NotifyCreatureContact(result, contact.Point, first);
                Dug?.Invoke(ActiveTool, result, contact.Point);
                first = false;
            }
        }

        private void ShowDiscardedSediment(DigOutcome outcome)
        {
            if (outcome.DiscardedGrams > 0)
                overflowNoticeUntil = Time.unscaledTimeAsDouble + 2.5d;
        }

        private ExcavationTarget FindTarget(out Vector3 point, out ExcavationRock rock, out ExcavationSite owner)
        {
            point = default;
            AimNormal = Vector3.up;
            rock = null;
            owner = null;
#if UNITY_EDITOR
            DebugAimRayHit = null;
#endif
            // Check the first solid surface before distinguishing distant ground from non-diggable space.
            if (!Physics.Raycast(view.position, view.forward, out RaycastHit hit, Mathf.Infinity,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return ExcavationTarget.Outside;

#if UNITY_EDITOR
            DebugAimRayHit = hit.point;
#endif
            ExcavationTarget result = DescribeAim(hit, ActiveTool, out rock, out owner, out point);
            if (owner != null)
            {
                AimNormal = hit.normal;
                if (ActiveTool.UsesContactRig && result is not (ExcavationTarget.TooFar or ExcavationTarget.Locked))
                {
                    Span<CreatureDigStroke.Contact> contacts = stackalloc CreatureDigStroke.Contact[CreatureGrowthLevel.MaxDigPoints];
                    contacts = contacts[..CreatureDigStroke.Layout(point, view.forward, ActiveTool.Growth, contacts)];
                    result = Describe(CreatureDigStroke.Evaluate(owner, ActiveTool, view.forward, owner.Stock,
                        contacts, commit: false, handOrigin: view.position));
                }
            }
            else
                point = default;
            return result;
        }

        internal ExcavationTarget InspectAim(RaycastHit hit, EquipmentKind kind)
        {
            ExcavationToolDefinition definition = kind switch
            {
                EquipmentKind.Shovel => Shovel,
                EquipmentKind.Vacuum when vacuumAvailable => Vacuum,
                EquipmentKind.Jet when fullToolSet => jet,
                EquipmentKind.Drill when fullToolSet => drill,
                _ => null
            };
            return definition != null && view != null ? DescribeAim(hit, definition, out _, out _, out _) : ExcavationTarget.Outside;
        }

        internal ExcavationTarget DescribeCompanionAim(ExcavationToolDefinition definition, SedimentStock destination,
            out ExcavationSite owner, out Vector3 point, bool areaPlacement = false)
        {
            owner = null;
            point = default;
            if (view == null || !Physics.Raycast(view.position, view.forward, out RaycastHit hit, Mathf.Infinity,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return ExcavationTarget.Outside;
            // Companions walk to the target, so their orders use a command range instead of the hand tool's reach.
            ExcavationTarget target = DescribeAim(hit, definition, out _, out owner, out point, destination,
                groundProbe: true, areaPlacement: areaPlacement);
            return target != ExcavationTarget.Outside && hit.distance > CompanionCommandRange ? ExcavationTarget.TooFar : target;
        }

        public const float CompanionCommandRange = 20f;

        internal ExcavationTarget DescribeCompanionGround(RaycastHit hit, ExcavationToolDefinition definition,
            SedimentStock destination, out ExcavationSite owner, out Vector3 point, Vector3? heading = null) =>
            DescribeAim(hit, definition, out _, out owner, out point, destination, groundProbe: true, heading: heading);

        private ExcavationTarget DescribeAim(RaycastHit hit, ExcavationToolDefinition definition,
            out ExcavationRock rock, out ExcavationSite owner, out Vector3 point, SedimentStock destination = null,
            bool groundProbe = false, Vector3? heading = null, bool areaPlacement = false)
        {
            owner = null;
            point = hit.point;
            Collider collider = hit.collider;
            rock = collider.GetComponentInParent<ExcavationRock>();
            ExcavationSite hitSite = ExcavationSite.OwnerOf(collider);
            if (hitSite == null && definition.kind == ExcavationToolKind.Jet && fullToolSet &&
                collider.GetComponentInParent<EquipmentPracticeStatue>() is EquipmentPracticeStatue statue)
                hitSite = statue.Patch;
            if (hitSite == null && collider.GetComponentInParent<BuriedExcavationObject>() is BuriedExcavationObject buried &&
                (!buried.IsExposed || buried.Definition?.liftSockets is not { Length: > 0 }))
                hitSite = buried.Site;
            var entrance = hitSite == null ? collider.GetComponentInParent<ExcavatedEntrance>() : null;
            if (entrance is { Opened: false })
                hitSite = entrance.Site;
            if (hitSite == null && rock != null)
                hitSite = rock.GetComponentInParent<ExcavationSite>();
            if (hitSite == null || hitSite.State == null || !hitSite.isActiveAndEnabled ||
                hitSite.gameObject.scene != gameObject.scene || !hitSite.Contains(hit.point))
                return ExcavationTarget.Outside;

            owner = hitSite;
            if (areaPlacement)
                return ExcavationTarget.Diggable;
            float reach = definition.Reach(owner.UsesArcadeMasks);
            if (!groundProbe && hit.distance > reach)
                return ExcavationTarget.TooFar;
            if (rock != null)
                return owner.IsLocked ? ExcavationTarget.Locked :
                    definition.kind == ExcavationToolKind.Drill ? ExcavationTarget.Diggable : ExcavationTarget.HardLayer;
            if (entrance is { Opened: false } && definition.kind == ExcavationToolKind.Shovel)
            {
                if (!entrance.TryResolveShovelPoint(hit.point, out point))
                    return ExcavationTarget.Floor;
                if (!groundProbe && (point - view.position).sqrMagnitude > reach * reach)
                    return ExcavationTarget.TooFar;
            }
            return Describe(owner.Preview(point, definition, heading ?? (groundProbe ? transform.forward : view.forward), destination));
        }

        internal static ExcavationTarget Describe(DigResult result) => result switch
        {
            DigResult.Dug or DigResult.RockHit or DigResult.Drilling => ExcavationTarget.Diggable,
            DigResult.Full => ExcavationTarget.Full,
            DigResult.Locked => ExcavationTarget.Locked,
            DigResult.HardLayer => ExcavationTarget.HardLayer,
            DigResult.Protected => ExcavationTarget.Protected,
            _ => ExcavationTarget.Floor
        };

        public string TargetHint(ExcavationTarget target) => target switch
        {
            ExcavationTarget.Diggable => "Kazılabilir zemin",
            ExcavationTarget.Floor => "Taban · kenarlardan genişlet",
            ExcavationTarget.Full => "Dolu",
            ExcavationTarget.HardLayer => Array.Exists(tools, tool => tool.kind == ExcavationToolKind.Drill)
                ? "Sert zemin — matkap gerekir" : "Sert zemin — yakındaki kumu kaz",
            ExcavationTarget.Protected => "Eserin çevresinde kazı durdu",
            ExcavationTarget.Locked => "Eski kayıt · kazı kilitli",
            ExcavationTarget.TooFar => "Menzil dışı",
            _ => "Kazı alanı dışında"
        };

        private void SetWorking(bool active)
        {
            bool rumble = ActiveTool?.kind is ExcavationToolKind.Vacuum or ExcavationToolKind.Drill;
            Gamepad pad = active && rumble ? input.ToolGamepad : null;
            if (rumblingPad != pad)
            {
                rumblingPad?.SetMotorSpeeds(0f, 0f);
                rumblingPad = pad;
                if (ActiveTool?.kind == ExcavationToolKind.Drill)
                    rumblingPad?.SetMotorSpeeds(0.42f, 0.26f);
                else
                    rumblingPad?.SetMotorSpeeds(0.1f, 0.06f);
            }
            if (IsWorking == active)
                return;
            IsWorking = active;
            WorkingChanged?.Invoke(active);
        }
    }
}
