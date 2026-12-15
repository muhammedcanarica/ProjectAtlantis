using System;
using System.Collections.Generic;
using Atlantis.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Atlantis.Player
{
    [RequireComponent(typeof(ExcavationTool))]
    public sealed partial class CreatureCompanionCommands : MonoBehaviour
    {
        private static readonly string[] Labels = { "Takip et", "Burayı kaz", "Bekle", "Geri çağır", "Topla", "Tortuyu al" };
        private enum FleetAction { Place, Cycle, AssignAll, RecallAll, Assign, Cancel, Upgrade }
        private readonly Dictionary<string, CreatureCompanion> companions = new(StringComparer.Ordinal);
        private readonly Dictionary<string, SedimentStock> storedSediment = new(StringComparer.Ordinal);
        private readonly CreatureFleet fleet = new();
        private readonly List<(FleetCreature Creature, CreatureGrowthDefinition Growth)> menuCreatures = new();
        private readonly List<CreatureDigArea> areas = new();
        private BoatSedimentProcessor[] boatProcessors;
        private double nextBoatDiscovery;
        private LineRenderer areaPreview;
        private Material areaMaterial;
        private int selectedArea, lastAreaNumber;
        private float placementSize;
        private double nextAreaProjection;
        private PlayerInventory inventory;
        private PlayerInteractor interactor;
        private PlayerInputReader input;
        private PlayerVitals vitals;
        private WorldBoundary boundary;
        private bool isEquipmentPlayground;
        private int selectedCreature;
        private int firstVisible, pastVisible;
        private Vector2 fleetScroll;
        private Action menuClick;
        private string feedback;
        private int previousSpeciesDirection;
        private OperationEconomy economy;

        public ExcavationTool Tool { get; private set; }
        public CreatureCompanion Mounted { get; internal set; }
        public bool IsPlacingArea { get; private set; }
        public CreatureCompanion SelectedDigger => selectedCreature >= 0 && selectedCreature < menuCreatures.Count
            ? Get(menuCreatures[selectedCreature].Creature.Id) : null;
        internal WorldBoundary Boundary => boundary;
        private CreatureDigArea SelectedArea => areas.Count > 0 ? areas[selectedArea] : null;
        private BoatSedimentDefinition AreaSettings
        {
            get
            {
                foreach (var processor in BoatProcessors())
                    if (processor != null && processor.gameObject.scene == gameObject.scene)
                        return processor.Definition;
                return null;
            }
        }
        internal Material BurrowMoundMaterial => AreaSettings?.deliveryShellMaterial;
        public float MaxDigAreaSize => AreaSettings?.maxDigAreaSize ?? DigArea.DefaultMaxSize;
        private float MinDigAreaSize => AreaSettings?.minDigAreaSize ?? DigArea.DefaultMinSize;
        private float AreaSpacing(ExcavationSite site)
        {
            float spacing = Mathf.Max(0.05f, AreaSettings?.digAreaCellSpacing ?? DigArea.DefaultSpacing);
            if (site == null)
                return spacing;

            foreach (var growth in inventory.Content.creatureGrowth ?? Array.Empty<CreatureGrowthDefinition>())
            {
                if (growth == null || growth.role != CreatureRole.Digger)
                    continue;
                for (int level = CreatureGrowthDefinition.CommandLevel; level <= growth.MaxLevel; level++)
                {
                    if (growth.At(level) is not { commandable: true } stats)
                        continue;
                    var tool = Tool.CompanionTool(growth, stats);
                    if (tool == null)
                        continue;
                    float width = DigArea.CoveringSpacing(site.Brush(tool, 0f, 0f));
                    Destroy(tool);
                    if (width > 0f)
                        spacing = Mathf.Min(spacing, width);
                }
            }
            return spacing;
        }
        public int ActiveCount
        {
            get
            {
                int count = 0;
                foreach (var companion in companions.Values)
                    if (companion != null && !companion.IsHeld)
                        count++;
                return count + whales.Count;
            }
        }

        private void Awake()
        {
            Tool = GetComponent<ExcavationTool>();
            inventory = GetComponent<PlayerInventory>();
            interactor = GetComponent<PlayerInteractor>();
            input = GetComponent<PlayerInputReader>();
            vitals = GetComponent<PlayerVitals>();
            boundary = GetComponent<WorldBoundary>();
            isEquipmentPlayground = EquipmentPlayground.IsPlayground(gameObject.scene);
        }

        public bool CanCommand(CreatureGrowthDefinition growth) =>
            growth != null && CanCommand(growth, Tool.CreatureLevel(growth));

        private bool CanCommand(CreatureGrowthDefinition growth, int level) =>
            growth.role == CreatureRole.Digger && growth.IsOwned(Tool.Economy) &&
            level >= CreatureGrowthDefinition.CommandLevel &&
            growth.At(level) is { commandable: true, walkSpeed: > 0f, digInterval: > 0f,
                companionCapacityLitres: > 0 };

        private void OnEnable()
        {
            foreach (var whale in whales.Values)
                if (whale != null)
                    whale.enabled = true;
            economy = Tool.Economy;
            if (economy != null)
                economy.Changed += RefreshLevels;
        }

        private void RefreshLevels()
        {
            foreach (var whale in whales.Values)
                if (whale != null)
                    whale.RefreshLevel();
            foreach (var companion in companions.Values)
                if (companion != null)
                    companion.RefreshLevel();
        }

        public CreatureCompanion Get(ExcavationToolKind kind) => Get(inventory?.Content?.FindGrowth(kind)?.id);
        public CreatureCompanion Get(string id) =>
            id != null && companions.TryGetValue(id, out var actor) && actor != null ? actor : null;

        internal void Unregister(CreatureCompanion actor)
        {
            CancelHaulFor(actor);
            if (companions.TryGetValue(actor.CreatureId, out var registered) && ReferenceEquals(registered, actor))
            {
                companions.Remove(actor.CreatureId);
                // The owned creature can deploy again. Its stock still belongs in the world mass ledger.
                if (actor.Stock.Grams > 0)
                    storedSediment[actor.CreatureId] = actor.Stock;
            }
        }
        internal bool IsDeployed(ExcavationToolKind kind) => Get(kind) is { IsHeld: false };

        private BoatSedimentProcessor[] BoatProcessors() =>
            boatProcessors ??= DiscoverBoats();

        private BoatSedimentProcessor[] DiscoverBoats()
        {
            nextBoatDiscovery = Time.timeAsDouble + 1d;
            return FindObjectsByType<BoatSedimentProcessor>(FindObjectsSortMode.None);
        }

        internal bool TrySelectDeliveryTarget(Vector3 origin, out BoatSedimentProcessor boat, out Vector3 point,
            Predicate<BoatSedimentProcessor> canVisit = null)
        {
            if (FindDeliveryTarget(origin, out boat, out point, canVisit))
                return true;
            if (Time.timeAsDouble < nextBoatDiscovery)
                return false;

            // All retrying creatures share this discovery window.
            boatProcessors = DiscoverBoats();
            return FindDeliveryTarget(origin, out boat, out point, canVisit);
        }

        private bool FindDeliveryTarget(Vector3 origin, out BoatSedimentProcessor boat, out Vector3 point,
            Predicate<BoatSedimentProcessor> canVisit)
        {
            boat = null;
            point = default;
            float best = float.PositiveInfinity;
            foreach (var candidate in BoatProcessors())
            {
                if (candidate == null || candidate.gameObject.scene != gameObject.scene ||
                    canVisit?.Invoke(candidate) == false || !candidate.TryGetDeliveryPoint(out Vector3 destination))
                    continue;
                float distance = (origin - destination).sqrMagnitude;
                if (distance >= best)
                    continue;
                boat = candidate;
                point = destination;
                best = distance;
            }
            return boat != null;
        }

        public bool TryCreateArea(ExcavationSite site, Vector3 centre, Vector2 size, out string areaId)
        {
            areaId = null;
            if (GameplayRules.LegacySystems || site == null || site.gameObject.scene != gameObject.scene ||
                !float.IsFinite(centre.x) || !float.IsFinite(centre.z) || !float.IsFinite(size.x) || !float.IsFinite(size.y) ||
                lastAreaNumber == int.MaxValue)
                return false;
            float sizeX = DigArea.ClampSize(size.x, MinDigAreaSize, MaxDigAreaSize);
            float sizeZ = DigArea.ClampSize(size.y, MinDigAreaSize, MaxDigAreaSize);
            if (!site.ContainsRectangle(centre.x, centre.z, sizeX, sizeZ) ||
                OverlapsArea(site.RegionId, centre.x, centre.z, sizeX, sizeZ))
                return false;
            int number = ++lastAreaNumber;
            areaId = DigArea.MakeId(number);
            AddArea(site, new DigAreaSaveData
            {
                id = areaId, number = number, regionId = site.RegionId,
                x = centre.x, z = centre.z, sizeX = sizeX, sizeZ = sizeZ
            });
            selectedArea = areas.Count - 1;
            inventory.RequestSave();
            return true;
        }

        private bool OverlapsArea(string region, float x, float z, float sizeX, float sizeZ) =>
            areas.Exists(area => !area.OverlapBlocked && area.Grid.RegionId == region && area.Grid.Overlaps(x, z, sizeX, sizeZ));

        private void AddArea(ExcavationSite site, DigAreaSaveData data)
        {
            var outline = MakeAreaOutline(data.id);
            areas.Add(new CreatureDigArea(new DigArea(data, AreaSpacing(site)), site, outline, data.completionNotified)
            {
                OverlapBlocked = OverlapsArea(data.regionId, data.x, data.z, data.sizeX, data.sizeZ)
            });
            lastAreaNumber = Mathf.Max(lastAreaNumber, data.number);
        }

        private LineRenderer MakeAreaOutline(string label)
        {
            if (areaMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
                if (shader != null)
                    areaMaterial = new Material(shader);
            }
            return CreatureDigArea.MakeOutline(transform, areaMaterial, label, new Color(0.25f, 1f, 0.62f));
        }

        internal void AreaCompleted(CreatureDigArea area)
        {
            if (area.CompletionNotified)
                return;
            area.CompletionNotified = true;
            Report($"{area.Name} · Alan tamamlandı");
            inventory.RequestSave();
        }

        public bool TryAssignArea(string creatureId, string areaId, out string message) =>
            TryAssignArea(creatureId, areas.Find(area => area.Grid.Id == areaId), out message);

        private bool TryAssignArea(string id, CreatureDigArea area, out string message, bool atArea = false)
        {
            message = "Önce bir kazı alanı seç";
            if (GameplayRules.LegacySystems || area == null || !area.IsAvailable)
                return false;
            var creature = FindCreature(id);
            var growth = inventory?.Content?.FindGrowth(creature?.SpeciesId);
            if (creature == null || growth == null || !CanCommand(growth, creature.ResolveLevel(Tool.Economy)) ||
                vitals?.Vitals?.IsDead == true)
            {
                message = "Canlı şu anda görev alamıyor";
                return false;
            }
            var companion = GetOrCreate(growth, creature);
            if (!companion.AssignArea(area, atArea))
            {
                message = "Canlı şu anda görev alamıyor";
                return false;
            }
            message = $"{companion.DisplayName} · {area.Name}";
            inventory.RequestSave();
            return true;
        }

        public bool TryCancelArea(string id)
        {
            if (Get(id) is not CreatureCompanion companion || companion.AreaId == null)
                return false;
            companion.CancelArea();
            inventory.RequestSave();
            return true;
        }

        private FleetCreature FindCreature(string id)
        {
            if (fleet.Get(id) is FleetCreature extra)
                return extra;
            var growth = inventory?.Content?.FindGrowth(id);
            return growth is { role: CreatureRole.Digger } && growth.IsOwned(Tool.Economy) ? FleetCreature.Primary(id) : null;
        }

        private CreatureCompanion GetOrCreate(CreatureGrowthDefinition growth, FleetCreature creature)
        {
            var companion = Get(creature.Id);
            if (companion != null)
                return companion;
            var root = new GameObject(creature.DisplayName(growth.displayName) + " · Sahada");
            SceneManager.MoveGameObjectToScene(root, gameObject.scene);
            companion = root.AddComponent<CreatureCompanion>();
            companion.Initialize(this, growth, creature);
            if (storedSediment.Remove(creature.Id, out var stock))
                companion.Stock.Restore(stock.Grams, 0, carriedRegions: stock.CaptureRegions());
            companions[creature.Id] = companion;
            return companion;
        }

        public int NextFleetNumber(CreatureGrowthDefinition growth) => fleet.NextNumber(growth.id);

        public EconomyResult TryBuyExtra(CreatureGrowthDefinition growth, int number) =>
            TryBuyExtra(growth, number, growth != null ? growth.fleetPrice : 0);

        private EconomyResult TryBuyExtra(CreatureGrowthDefinition growth, int number, int price)
        {
            if (growth == null || !growth.HasFleetOffer || inventory?.Content?.FindGrowth(growth.id) != growth)
                return EconomyResult.UnknownItem;
            if (!growth.IsOwned(Tool.Economy))
                return EconomyResult.MissingRequirement;
            var result = fleet.TryBuy(Tool.Economy, growth.id, number, price);
            if (result == EconomyResult.Success && growth.role == CreatureRole.Hauler)
            {
                CreateWhale(growth, fleet.Get(FleetCreature.MakeId(growth.id, number)));
                if (price > 0 && !GameplayRules.LegacySystems)
                    GetComponent<PlayerExploration>()?.StartWhaleGuide();
            }
            return result;
        }

        public EconomyResult TryUpgrade(string id, int targetLevel)
        {
            var creature = FindCreature(id);
            var growth = inventory?.Content?.FindGrowth(creature?.SpeciesId);
            var operation = Tool.Economy;
            if (creature == null || growth == null || operation == null)
                return EconomyResult.UnknownItem;
            if (!growth.IsOwned(operation))
                return EconomyResult.MissingRequirement;

            int previous = creature.ResolveLevel(operation);
            var stats = growth.At(targetLevel);
            var result = creature.IsPrimary ? growth.TryPurchase(operation, targetLevel) :
                stats == null ? EconomyResult.MaxLevel : fleet.TryUpgrade(operation, id, targetLevel, growth.MaxLevel, stats.price);
            if (result != EconomyResult.Success)
                return result;

            if (creature.IsPrimary)
            {
                var world = SalvageWorld.Find(gameObject.scene);
                if (!GameplayRules.LegacySystems && growth.id == "creature.crab")
                    world?.Goals.Mark("upgrade_crab");
                BoatTerminal.MarkUpgradeGoal(world, result);
                Tool.NotifyCreatureGrowth(growth, previous, targetLevel);
            }
            inventory.RequestSave();
            return result;
        }

        public bool TryDeploy(CreatureGrowthDefinition growth, out string message) =>
            TryDeploy(growth != null ? growth.id : null, out message);

        public bool TryDeploy(string id, out string message) =>
            TryOrder(id, CompanionOrder.Follow, out message, deployOnly: true);

        public bool TryOrder(CreatureGrowthDefinition growth, CompanionOrder order, out string message) =>
            TryOrder(growth != null ? growth.id : null, order, out message);

        public bool TryOrder(string id, CompanionOrder order, out string message) =>
            order == CompanionOrder.Assign ? TryAssignArea(id, SelectedArea, out message) :
                TryOrder(id, order, out message, deployOnly: false);

#if UNITY_EDITOR || ATLANTIS_DEV
        internal bool TryDigAhead(CreatureGrowthDefinition growth, out string message)
        {
            Vector3 ahead = transform.position + transform.forward * 3f + Vector3.up * 2f;
            if (Physics.Raycast(ahead, Vector3.down, out var hit, 120f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return TryOrder(growth.id, CompanionOrder.Dig, out message, deployOnly: false, groundProbe: hit);

            message = "3 m ileride kazılabilir zemin bulunamadı";
            return false;
        }
#endif

        private bool TryOrder(string id, CompanionOrder order, out string message,
            bool deployOnly, RaycastHit? groundProbe = null)
        {
            var creature = FindCreature(id);
            var growth = inventory?.Content?.FindGrowth(creature?.SpeciesId);
            if (creature == null || growth == null || !CanCommand(growth, creature.ResolveLevel(Tool.Economy)))
            {
                message = "Canlı komutları Sv 4'te açılır";
                return false;
            }
            if (vitals != null && vitals.Vitals?.IsDead == true)
            {
                message = "Şu anda komut verilemiyor";
                return false;
            }

            var companion = GetOrCreate(growth, creature);
            companion.RefreshLevel();
            if (companion.Tool == null)
            {
                message = "Canlının kazı aracı hazır değil";
                return false;
            }
            bool held = companion.IsHeld;
            bool ridden = companion == Mounted;
            bool inRange = !held && (ridden || InPickupRange(companion));
            if (!CompanionOrders.TryResolve(ridden ? CompanionState.Waiting : companion.State, order, inRange, out _))
            {
                message = "Canlı elinde";
                return false;
            }
            if (deployOnly && !held)
            {
                message = "Canlı zaten sahada";
                return false;
            }
            // Validate a dig target before dismounting so a refused order leaves the rider seated.
            ExcavationSite site = null;
            Vector3 point = default;
            if (order == CompanionOrder.Dig)
            {
                ExcavationTarget target = groundProbe.HasValue
                    ? Tool.DescribeCompanionGround(groundProbe.Value, companion.Tool, companion.Stock, out site, out point)
                    : Tool.DescribeCompanionAim(companion.Tool, companion.Stock, out site, out point);
                if (target != ExcavationTarget.Diggable)
                {
                    message = groundProbe.HasValue ? $"3 m ileride · {Tool.TargetHint(target)}" : Tool.TargetHint(target);
                    return false;
                }
            }

            if (ridden && !companion.TryDismount(force: order is CompanionOrder.PickUp or CompanionOrder.Recall))
            {
                message = "Burada inilemez";
                return false;
            }

            if (held && !companion.HasWorldVisual)
            {
                message = $"Sv {companion.Level} saha modeli hazır değil";
                return false;
            }
            if (held && !companion.TryPlace())
            {
                message = "Canlıyı bırakmak için uygun zemin yok";
                return false;
            }

            companion.Issue(order, site, point, inRange);
            message = order == CompanionOrder.PickUp && !inRange
                ? "Canlı geri çağrıldı · Toplamak için yaklaş" : companion.Summary;
            return true;
        }

        internal bool InPickupRange(CreatureCompanion companion) =>
            interactor != null && (Mounted != null
                ? interactor.IsInRange(companion.Interaction, transform.position)
                : interactor.IsInRange(companion.Interaction));

        internal bool CanTransfer(CreatureCompanion companion, PlayerInventory actor, bool fromMenu) =>
            actor != null && actor == inventory && input != null &&
            (!input.HasMenu || fromMenu && input.Menu == PlayerMenu.CreatureCommands) &&
            !input.WheelCapturesInput && vitals?.Vitals?.IsDead != true &&
            (companion == Mounted || InPickupRange(companion)) && Tool.Stock != null;

        public bool TryTakeSediment(CreatureGrowthDefinition growth, out string message)
            => TryTakeSediment(growth != null ? growth.id : null, out message);

        public bool TryTakeSediment(string id, out string message)
        {
            var companion = Get(id);
            if (companion == null || companion.IsHeld || !CanTransfer(companion, inventory, fromMenu: true))
            {
                message = "Tortuyu almak için canlıya yaklaş";
                return false;
            }
            message = companion.TransferSediment(inventory);
            return true;
        }

        internal bool IsGround(Collider collider) => collider.gameObject.scene == gameObject.scene &&
            (isEquipmentPlayground && EquipmentPlayground.IsPlaygroundFloor(collider) ||
                (boundary != null ? boundary.IsSeabed(collider) :
                    collider is TerrainCollider || ExcavationSite.OwnerOf(collider) != null));

        internal long ResetPracticeSediment(ExcavationSite patch)
        {
            long removed = 0;
            foreach (var whale in whales.Values)
                if (whale != null)
                    removed += whale.Stock.RemoveCarriedRegion(patch.State.RegionId);
            foreach (var companion in companions.Values)
            {
                companion.CancelPracticeDig(patch);
                removed += companion.Stock.RemoveCarriedRegion(patch.State.RegionId);
            }
            return removed;
        }

        internal void Report(string message) => inventory?.Report(message);

        public ShipGrowthDefinition Ship => inventory?.Content?.ship;
        public int ShipLevel => Ship != null ? Ship.Level(Tool.Economy) : 1;
        public int FleetCapacity => Ship != null ? Ship.Capacity(Tool.Economy) : int.MaxValue;
        public bool FleetFull => FleetCount >= FleetCapacity;

        // Every owned creature counts: the starter crab, an owned snail, purchased diggers and whales.
        public int FleetCount
        {
            get
            {
                int count = 0;
                foreach (var _ in OwnedCreatures())
                    count++;
                return count;
            }
        }

        public string ShipSummary => Ship == null ? "" :
            $"{Ship.At(ShipLevel)?.name} · Sv {ShipLevel} · Canlı {FleetCount}/{FleetCapacity}";

        private IEnumerable<(FleetCreature Creature, CreatureGrowthDefinition Growth)> OwnedCreatures()
        {
            var content = inventory?.Content;
            foreach (var growth in content?.creatureGrowth ?? Array.Empty<CreatureGrowthDefinition>())
                if (growth is { role: CreatureRole.Digger } && growth.IsOwned(Tool.Economy) &&
                    (!GameplayRules.LegacySystems || !growth.UsesContactRig))
                    yield return (FleetCreature.Primary(growth.id), growth);
            foreach (var creature in fleet.Extras)
                if (content?.FindGrowth(creature.SpeciesId) is CreatureGrowthDefinition growth)
                    yield return (creature, growth);
        }

        public bool OpenMenu()
        {
            if (input == null || input.HasMenu || vitals?.Vitals?.IsDead == true)
                return false;
            menuCreatures.Clear();
            menuCreatures.AddRange(OwnedCreatures());
            if (menuCreatures.Count == 0)
                return false;

            string preferred = MountedWhale?.CreatureId ?? Mounted?.CreatureId ??
                Tool.ActiveSpecies?.id;
            selectedCreature = menuCreatures.FindIndex(row =>
                row.Creature.Id == preferred && (row.Growth.role == CreatureRole.Hauler ||
                    CanCommand(row.Growth, row.Creature.ResolveLevel(Tool.Economy))));
            if (selectedCreature < 0)
                selectedCreature = menuCreatures.FindIndex(row =>
                    CanCommand(row.Growth, row.Creature.ResolveLevel(Tool.Economy)));
            selectedCreature = Mathf.Max(0, selectedCreature);
            feedback = null;
            fleetScroll = Vector2.zero;
            previousSpeciesDirection = input.CreatureMenuSpeciesDirection;
            bool opened = input.TryOpenMenu(PlayerMenu.CreatureCommands, SelectedOrderCount(), SelectOrder);
            if (opened)
                ScrollToCreature();
            return opened;
        }

        private int ManualOrderCount()
        {
            var (creature, growth) = menuCreatures[selectedCreature];
            int level = creature.ResolveLevel(Tool.Economy);
            if (growth.role == CreatureRole.Hauler)
                return growth.At(level)?.autoHaul == true ? WhaleLabels.Length : WhaleLabels.Length - 1;
            return CanCommand(growth, level) ? Labels.Length : 1;
        }

        private int SelectedOrderCount()
        {
            int manual = ManualOrderCount();
            if (GameplayRules.LegacySystems)
                return manual;
            return WhaleLabelsRow(manual) + (whales.Count > 0 ? 1 : 0);
        }

        private static int WhaleLabelsRow(int manual) =>
            manual + (int)(manual == 1 ? FleetAction.RecallAll : FleetAction.Upgrade) + 1;

        private static void ToggleWhaleLabels() => WhaleCompanion.ShowStatusLabels = !WhaleCompanion.ShowStatusLabels;

        private string FleetLabel(FleetAction action, string label) => GameplayRules.LegacySystems ? label :
            input.RowLabel(ManualOrderCount() + (int)action, label);

        private void SelectOrder(int row)
        {
            var (creature, growth) = menuCreatures[selectedCreature];
            int level = creature.ResolveLevel(Tool.Economy);
            int manual = ManualOrderCount();
            if (!GameplayRules.LegacySystems && whales.Count > 0 && row == WhaleLabelsRow(manual))
            {
                ToggleWhaleLabels();
                return;
            }
            if (row >= manual)
            {
                var actor = Get(creature.Id);
                switch ((FleetAction)(row - manual))
                {
                    case FleetAction.Place:
                        BeginAreaPlacement();
                        break;
                    case FleetAction.Cycle:
                        CycleArea();
                        break;
                    case FleetAction.AssignAll when SelectedArea?.IsAvailable == true:
                        AssignIdleCreatures();
                        break;
                    case FleetAction.RecallAll:
                        RecallAll();
                        break;
                    case FleetAction.Assign when growth.role == CreatureRole.Digger && SelectedArea?.IsAvailable == true && actor?.IsRidden != true:
                        OrderFromList(creature.Id, CompanionOrder.Assign);
                        break;
                    case FleetAction.Cancel:
                        TryCancelArea(creature.Id);
                        break;
                    case FleetAction.Upgrade when growth.At(level + 1) is CreatureGrowthLevel nextLevel &&
                        Tool.Economy?.Balance >= nextLevel.price:
                        UpgradeFromMenu(creature.Id, level + 1);
                        break;
                }
                return;
            }
            if (growth.role == CreatureRole.Hauler)
            {
                OrderWhaleFromMenu(creature.Id, (WhaleOrder)row);
                return;
            }
            if (!CanCommand(growth, level))
            {
                if (growth.At(level + 1) is CreatureGrowthLevel next && Tool.Economy?.Balance >= next.price)
                    UpgradeFromMenu(creature.Id, level + 1);
                return;
            }

            bool accepted = row == Labels.Length - 1
                ? TryTakeSediment(creature.Id, out string message)
                : TryOrder(creature.Id, (CompanionOrder)row, out message);
            Report(message);
            if (accepted)
            {
                inventory.RequestSave();
                input.CloseMenu(PlayerMenu.CreatureCommands);
            }
            else
                feedback = message;
        }

        private void UpgradeFromMenu(string id, int level)
        {
            var result = TryUpgrade(id, level);
            feedback = result switch
            {
                EconomyResult.Success => $"Geliştirildi · Sv {level}",
                EconomyResult.InsufficientFunds => "Yetersiz para",
                _ => "Geliştirme reddedildi"
            };
            input.SetMenuRows(SelectedOrderCount());
        }

        private void OrderFromList(string id, CompanionOrder order)
        {
            bool accepted = TryOrder(id, order, out feedback);
            Report(feedback);
            if (accepted)
                inventory.RequestSave();
        }

        private void BeginAreaPlacement()
        {
            if (IsMounted || GameplayRules.LegacySystems)
                return;
            areaPreview ??= MakeAreaOutline("Kazı alanı önizleme");
            placementSize = DigArea.ClampSize(AreaSettings?.defaultDigAreaSize ?? DigArea.DefaultSize,
                MinDigAreaSize, MaxDigAreaSize);
            IsPlacingArea = true;
            input.CloseMenu(PlayerMenu.CreatureCommands);
        }

        internal void UpdateAreaPlacement(bool confirm, bool cancel, float resize)
        {
            if (cancel || vitals?.Vitals?.IsDead == true)
            {
                EndAreaPlacement();
                return;
            }

            if (resize != 0)
                placementSize = DigArea.ClampSize(placementSize + Mathf.Sign(resize), MinDigAreaSize, MaxDigAreaSize);
            var tool = Tool.Shovel;
            bool fits = false;
            ExcavationSite site = null;
            Vector3 point = default;
            if (tool != null && Tool.DescribeCompanionAim(tool, null, out site, out point, areaPlacement: true) ==
                ExcavationTarget.Diggable)
            {
                fits = site.ContainsRectangle(point.x, point.z, placementSize, placementSize) &&
                    !OverlapsArea(site.RegionId, point.x, point.z, placementSize, placementSize);
                if (fits)
                    CreatureDigArea.Project(areaPreview, site, point, placementSize, placementSize);
            }
            areaPreview.enabled = fits;
            if (!confirm)
                return;
            if (fits && TryCreateArea(site, point, Vector2.one * placementSize, out _))
            {
                Report($"{SelectedArea.Name} oluşturuldu");
                EndAreaPlacement();
            }
            else
                Report("Alan kazı bölgesinin içinde ve diğer alanlardan ayrı olmalı");
        }

        private void EndAreaPlacement()
        {
            IsPlacingArea = false;
            if (areaPreview != null)
                areaPreview.enabled = false;
        }

        private void AssignIdleCreatures()
        {
            int assigned = 0;
            foreach (var row in menuCreatures)
            {
                var actor = Get(row.Creature.Id);
                if ((actor == null || actor.IsIdleForArea) &&
                    TryAssignArea(row.Creature.Id, SelectedArea, out _))
                    assigned++;
            }
            feedback = $"{assigned} canlı görevlendirildi";
        }

        private void RecallAll()
        {
            int recalled = 0;
            foreach (var row in menuCreatures)
            {
                if (row.Growth.role == CreatureRole.Hauler)
                {
                    if (GetWhale(row.Creature.Id)?.Issue(WhaleOrder.Recall, null, out _) == true)
                        recalled++;
                    continue;
                }
                var actor = Get(row.Creature.Id);
                if (actor != null && ((!actor.IsHeld && TryOrder(row.Creature.Id, CompanionOrder.Recall, out _)) ||
                    TryCancelArea(row.Creature.Id)))
                    recalled++;
            }
            feedback = recalled > 0 ? $"Geri çağrıldı · {recalled} canlı" : "Geri çağrılacak canlı yok";
            if (recalled > 0)
                inventory.RequestSave();
        }

        private void Update()
        {
            if (input?.Menu == PlayerMenu.CreatureCommands)
            {
                int direction = input.CreatureMenuSpeciesDirection;
                if (direction != 0 && direction != previousSpeciesDirection)
                {
                    SelectCreature((selectedCreature + direction + menuCreatures.Count) % menuCreatures.Count);
                    ScrollToCreature();
                }
                previousSpeciesDirection = direction;
            }

            foreach (var companion in companions.Values)
                if (companion != null && !companion.IsHeld &&
                    (!CanCommand(companion.Growth, companion.Level) || vitals?.Vitals?.IsDead == true))
                    companion.Hold();

            bool showAll = input?.Menu == PlayerMenu.CreatureCommands;
            bool refresh = Time.timeAsDouble >= nextAreaProjection;
            if (refresh)
                nextAreaProjection = Time.timeAsDouble + 0.25d;
            foreach (var area in areas)
            {
                bool visible = !GameplayRules.LegacySystems && area.IsAvailable &&
                    (showAll || area.Workers > 0 && !area.Grid.IsComplete);
                if (visible && (refresh || !area.Outline.enabled))
                    CreatureDigArea.Project(area.Outline, area.Site, area.Centre, area.Grid.SizeX, area.Grid.SizeZ);
                area.Outline.enabled = visible;
            }
        }

        private const float RowHeight = 64f;
        private static float ListHeight => Mathf.Max(60f, Mathf.Min(360f, Screen.height - 280f));

        private void ScrollToCreature()
        {
            float top = selectedCreature * RowHeight;
            fleetScroll.y = Mathf.Clamp(fleetScroll.y, Mathf.Max(0f, top + RowHeight - ListHeight), top);
        }

        private void OnGUI()
        {
            if (input == null)
                return;
            if (IsPlacingArea)
            {
                float hintWidth = Mathf.Min(560f, Screen.width - 24f);
                GUILayout.BeginArea(new Rect((Screen.width - hintWidth) * 0.5f, 14f, hintWidth, 54f), GUI.skin.box);
                GUILayout.Label($"Kazı alanı · {placementSize:0.#} m · Tekerlek / yön tuşu: boyut");
                GUILayout.Label("Sol tık / A: onayla · Esc / B: iptal");
                GUILayout.EndArea();
                return;
            }
            if (IsMounted && !input.HasMenu)
            {
                // Bottom right: the centre keeps the interaction prompt and messages; the creature panel shows the state.
                float hintWidth = Mathf.Min(470f, Screen.width - 16f);
                GUILayout.BeginArea(new Rect(Screen.width - hintWidth - 12f, Screen.height - 44f, hintWidth, 34f), GUI.skin.box);
                GUILayout.Label(MountedWhale != null ? "WASD yüz · Yüzme tuşları yüksel/alçal · E etkileşim · G komut" :
                    $"WASD sür · Sol tık {Mounted.WorkVerb} · Space kenara sıçra · E in · G komut");
                GUILayout.EndArea();
            }
            if (input.Menu != PlayerMenu.CreatureCommands)
                return;

            float width = Mathf.Min(690f, Screen.width - 24f);
            float height = ListHeight + 240f;
            GUILayout.BeginArea(new Rect((Screen.width - width) * 0.5f, Mathf.Max(8f, (Screen.height - height) * 0.5f),
                width, height), GUI.skin.box);
            GUILayout.BeginHorizontal();
            bool showShip = !GameplayRules.LegacySystems && Ship != null;
            if (showShip && Ship.At(ShipLevel)?.icon is Texture2D shipIcon)
                GUILayout.Label(shipIcon, GUILayout.Width(30f), GUILayout.Height(30f));
            GUILayout.Label(showShip ? $"Canlı filosu · {ShipSummary}" : "Canlı filosu");
            if (!GameplayRules.LegacySystems && whales.Count > 0)
            {
                string label = WhaleCompanion.ShowStatusLabels ? "Balina etiketleri: Açık" : "Balina etiketleri: Kapalı";
                if (GUILayout.Button(input.RowLabel(WhaleLabelsRow(ManualOrderCount()), label), GUILayout.ExpandWidth(false)))
                    menuClick = ToggleWhaleLabels;
            }
            GUI.enabled = ActiveCount > 0 || menuCreatures.Exists(row => Get(row.Creature.Id)?.AreaId != null);
            if (GUILayout.Button(FleetLabel(FleetAction.RecallAll, "Tümünü geri çağır"), GUILayout.ExpandWidth(false)))
                menuClick = RecallAll;
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (!GameplayRules.LegacySystems)
                DrawAreaActions();

            DrawFleetList();

            DrawOrders();
            if (!string.IsNullOrEmpty(feedback))
                GUILayout.Label(feedback);
            GUILayout.EndArea();
            if (menuClick != null)
            {
                var action = menuClick;
                menuClick = null;
                input.NotePointerInput();
                action();
            }
        }

        private void DrawAreaActions()
        {
            GUILayout.BeginHorizontal();
            GUI.enabled = !IsMounted;
            if (GUILayout.Button(FleetLabel(FleetAction.Place, "Alan belirle")))
                menuClick = BeginAreaPlacement;
            GUI.enabled = SelectedArea != null;
            string areaLabel = SelectedArea == null ? "Alan yok" :
                SelectedArea.IsAvailable ? $"{SelectedArea.Name} ▸" : $"{SelectedArea.Name} · Askıda ▸";
            if (GUILayout.Button(FleetLabel(FleetAction.Cycle, areaLabel)))
                menuClick = CycleArea;
            GUI.enabled = SelectedArea?.IsAvailable == true;
            if (GUILayout.Button(FleetLabel(FleetAction.AssignAll, "Tümünü görevlendir")))
                menuClick = AssignIdleCreatures;
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private void CycleArea()
        {
            if (areas.Count > 0)
                selectedArea = (selectedArea + 1) % areas.Count;
        }

        private void DrawFleetList()
        {
            float height = ListHeight;
            if (Event.current.type == EventType.Layout)
            {
                firstVisible = Mathf.Clamp(Mathf.FloorToInt(fleetScroll.y / RowHeight) - 1, 0, menuCreatures.Count);
                pastVisible = Mathf.Min(menuCreatures.Count, firstVisible + Mathf.CeilToInt(height / RowHeight) + 3);
            }
            fleetScroll = GUILayout.BeginScrollView(fleetScroll, GUILayout.Height(height));
            GUILayout.Space(firstVisible * RowHeight);
            for (int i = firstVisible; i < pastVisible; i++)
            {
                GUILayout.BeginVertical(GUIStyle.none, GUILayout.Height(RowHeight));
                DrawCreatureRow(i);
                GUILayout.EndVertical();
            }
            GUILayout.Space((menuCreatures.Count - pastVisible) * RowHeight);
            GUILayout.EndScrollView();
        }

        private void DrawCreatureRow(int row)
        {
            var (creature, growth) = menuCreatures[row];
            var companion = Get(creature.Id);
            int level = creature.ResolveLevel(Tool.Economy);
            bool canCommand = CanCommand(growth, level);
            var next = growth.At(level + 1);

            GUILayout.BeginVertical(GUI.skin.box, GUILayout.Height(RowHeight - 4f));
            GUILayout.BeginHorizontal();
            string name = creature.DisplayName(growth.displayName);
            if (!creature.IsPrimary)
                name += $" · {growth.displayName}";
            if (GUILayout.Button((row == selectedCreature ? "› " : "") + name))
                menuClick = () => SelectCreature(row);
            GUILayout.Label($"Sv {level}", GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            var whale = GetWhale(creature.Id);
            string status = whale?.Status ?? (canCommand ? companion?.Status ?? "Yanında" : "Elde");
            string task = companion?.State switch
            {
                CompanionState.Following => "Takip",
                CompanionState.MovingToTarget or CompanionState.Digging => "Kazı",
                CompanionState.Returning => "Geri çağırma",
                CompanionState.Waiting => "Bekleme",
                CompanionState.Ridden => "Sürüş",
                _ => "Boşta"
            };
            string fill = companion?.FillText ?? $"0/{(canCommand ? growth.At(level).companionCapacityLitres : 0)} L";
            if (companion?.AreaId != null)
                task = companion.AreaName;
            if (growth.role == CreatureRole.Hauler)
            {
                GUILayout.Label($"{status} · {whale?.TargetName ?? "—"} · {whale?.FillText ?? "—"}");
                GUI.enabled = whale?.CanAutoHaul == true;
                if (GUILayout.Button(WhaleAutoLabel(whale), GUILayout.ExpandWidth(false)))
                    menuClick = () => OrderWhaleFromMenu(creature.Id, WhaleOrder.ToggleAutoHaul);
                GUI.enabled = whale != null;
                if (GUILayout.Button("Geri çağır", GUILayout.ExpandWidth(false)))
                    menuClick = () => OrderWhaleFromMenu(creature.Id, WhaleOrder.Recall);
            }
            else
                GUILayout.Label($"{task} · {status} · {fill}");
            if (canCommand)
            {
                if (companion?.AreaId != null && GUILayout.Button(row == selectedCreature ?
                    FleetLabel(FleetAction.Cancel, "Görev iptal") : "Görev iptal", GUILayout.ExpandWidth(false)))
                    menuClick = () => TryCancelArea(creature.Id);
                GUI.enabled = GameplayRules.LegacySystems || SelectedArea?.IsAvailable == true && companion?.IsRidden != true;
                if (GUILayout.Button(row == selectedCreature ? FleetLabel(FleetAction.Assign, "Görev ver") : "Görev ver",
                    GUILayout.ExpandWidth(false)))
                    menuClick = () => OrderFromList(creature.Id,
                        GameplayRules.LegacySystems ? CompanionOrder.Dig : CompanionOrder.Assign);
                GUI.enabled = companion is { IsHeld: false };
                if (GUILayout.Button("Geri çağır", GUILayout.ExpandWidth(false)))
                    menuClick = () => OrderFromList(creature.Id, CompanionOrder.Recall);
            }

            GUI.enabled = next != null && Tool.Economy?.Balance >= next.price;
            string upgrade = next != null ? $"Geliştir · {next.price}" : "Geliştir · Maks.";
            if (row == selectedCreature)
                upgrade = canCommand || growth.role == CreatureRole.Hauler ? FleetLabel(FleetAction.Upgrade, upgrade) : input.RowLabel(0, upgrade);
            if (GUILayout.Button(upgrade, GUILayout.ExpandWidth(false)))
                menuClick = () => UpgradeFromMenu(creature.Id, level + 1);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        private void DrawOrders()
        {
            var (creature, growth) = menuCreatures[selectedCreature];
            var companion = Get(creature.Id);
            GUILayout.Label(creature.DisplayName(growth.displayName));
            if (growth.role == CreatureRole.Hauler)
            {
                for (int i = 0; i < ManualOrderCount(); i++)
                {
                    int order = i;
                    string label = i == (int)WhaleOrder.ToggleAutoHaul ? WhaleAutoLabel(GetWhale(creature.Id)) : WhaleLabels[i];
                    if (GUILayout.Button(input.RowLabel(i, label)))
                        menuClick = () => SelectOrder(order);
                }
                return;
            }
            if (!CanCommand(growth, creature.ResolveLevel(Tool.Economy)))
                return;

            bool held = companion == null || companion.IsHeld;
            for (int i = 0; i < Labels.Length; i++)
            {
                GUI.enabled = !held || i < 2;
                string label = held ? i == 0 ? "Bırak ve takip et" : i == 1 ? "Bırak ve kaz" : Labels[i] : Labels[i];
                if (GUILayout.Button(input.RowLabel(i, label)))
                {
                    int order = i;
                    menuClick = () => SelectOrder(order);
                }
            }
            GUI.enabled = true;
        }

        private static string WhaleAutoLabel(WhaleCompanion whale) =>
            $"Otomatik taşıma · {(whale?.AutoHaul == true ? "Açık" : "Kapalı")}";

        private void OrderWhaleFromMenu(string id, WhaleOrder order)
        {
            bool accepted = TryWhaleOrder(id, order, out feedback);
            Report(feedback);
            if (accepted && order is WhaleOrder.Collect or WhaleOrder.Deliver or WhaleOrder.Follow)
                input.CloseMenu(PlayerMenu.CreatureCommands);
        }

        private void SelectCreature(int row)
        {
            selectedCreature = row;
            feedback = null;
            input.SetMenuRows(SelectedOrderCount());
        }

        public FleetSaveData CaptureFleet()
        {
            var result = new List<FleetCreatureSaveData>();
            foreach (var (creature, growth) in OwnedCreatures())
            {
                if (growth.role == CreatureRole.Hauler)
                {
                    var whale = GetWhale(creature.Id);
                    result.Add(whale != null ? whale.Capture() : new FleetCreatureSaveData
                    {
                        id = creature.Id, speciesId = growth.id, number = creature.Number, level = creature.ExtraLevel,
                        position = new SavePosition { x = transform.position.x, y = transform.position.y, z = transform.position.z }
                    });
                    continue;
                }
                var companion = Get(creature.Id);
                var (phase, position, yaw) = companion != null ? companion.SavePose : default;
                bool field = phase != CompanionState.Held;
                var saved = new FleetCreatureSaveData
                {
                    id = creature.Id,
                    speciesId = creature.SpeciesId,
                    number = creature.Number,
                    level = creature.ExtraLevel,
                    position = field ? new SavePosition { x = position.x, y = position.y, z = position.z } : null,
                    yaw = field ? yaw : 0f,
                    state = (int)phase,
                    areaId = companion?.AreaId
                };
                if (companion != null && companion.TryGetManualDig(out var site, out var target))
                {
                    saved.digRegionId = site.RegionId;
                    saved.digTarget = new SavePosition { x = target.x, y = target.y, z = target.z };
                }
                result.Add(saved);
            }
            return result.Count == 0 && areas.Count == 0 ? null : new FleetSaveData
            {
                creatures = result.ToArray(),
                areas = areas.Count > 0 ? areas.ConvertAll(area => area.Capture()).ToArray() : null
            };
        }

        public CompanionSedimentSaveData[] CaptureSediment()
        {
            var result = new List<CompanionSedimentSaveData>();
            foreach (var entry in storedSediment)
                AddStock(entry.Key, entry.Value);
            foreach (var companion in companions.Values)
                if (companion != null)
                    AddStock(companion.CreatureId, companion.Stock);
            foreach (var whale in whales.Values)
                if (whale != null)
                    AddStock(whale.CreatureId, whale.Stock);
            result.Sort((left, right) => StringComparer.Ordinal.Compare(left.creatureId, right.creatureId));
            return result.Count > 0 ? result.ToArray() : null;

            void AddStock(string id, SedimentStock stock)
            {
                if (stock.Grams > 0)
                    result.Add(new CompanionSedimentSaveData { creatureId = id, grams = stock.Grams, regions = stock.CaptureRegions() });
            }
        }

        public void RestoreFleet(FleetSaveData saved, CompanionSedimentSaveData[] sediment, ExcavationSite[] sites)
        {
            input?.CloseMenu(PlayerMenu.CreatureCommands);
            EndAreaPlacement();
            ClearWhales();
            foreach (var companion in companions.Values)
            {
                if (companion == null)
                    continue;
                companion.Hold();
                Destroy(companion.gameObject);
            }
            companions.Clear();
            storedSediment.Clear();
            fleet.Restore(saved?.creatures);
            foreach (var area in areas)
                Destroy(area.Outline.gameObject);
            areas.Clear();
            selectedArea = lastAreaNumber = 0;
            foreach (var data in saved?.areas ?? Array.Empty<DigAreaSaveData>())
            {
                var site = Array.Find(sites, candidate => candidate.RegionId == data.regionId);
                AddArea(site, data);
            }

            var entries = saved?.creatures ?? Array.Empty<FleetCreatureSaveData>();
            foreach (var entry in entries)
                if (entry.speciesId == FleetCreature.WhaleSpeciesId &&
                    inventory.Content.FindGrowth(entry.speciesId) is CreatureGrowthDefinition growth &&
                    fleet.Get(entry.id) is FleetCreature creature)
                    CreateWhale(growth, creature);
            foreach (var entry in sediment ?? Array.Empty<CompanionSedimentSaveData>())
            {
                var stock = GetWhale(entry.creatureId)?.Stock ?? RestoreActor(entry.creatureId)?.Stock;
                stock?.Restore(entry.grams, 0, carriedRegions: entry.regions);
            }

            if (saved?.creatures == null)
                return;
            Physics.SyncTransforms();
            foreach (var entry in saved.creatures)
            {
                if (entry.speciesId == FleetCreature.WhaleSpeciesId ||
                    entry.state == (int)CompanionState.Held && string.IsNullOrEmpty(entry.areaId))
                    continue;
                var companion = RestoreActor(entry.id);
                if (companion == null)
                    continue;
                if (entry.state == (int)CompanionState.Held || entry.position is not SavePosition position)
                    continue;
                Vector3 point = new(position.x, position.y, position.z);
                var area = areas.Find(candidate => candidate.Grid.Id == entry.areaId);
                if (area != null)
                    companion.RestoreArea(area, point, entry.yaw, (CompanionState)entry.state);
                else
                {
                    companion.RestoreField(point, entry.yaw, (CompanionState)entry.state);
                    if (!string.IsNullOrEmpty(entry.digRegionId) && entry.digTarget is { IsFinite: true } target)
                    {
                        var site = Array.Find(sites, candidate => candidate != null && candidate.RegionId == entry.digRegionId);
                        companion.RestoreManualDig(site, new Vector3(target.x, target.y, target.z), (CompanionState)entry.state);
                    }
                }
            }
            RestoreWhales(entries);
        }

        private CreatureCompanion RestoreActor(string id)
        {
            var creature = FindCreature(id);
            var growth = inventory?.Content?.FindGrowth(creature?.SpeciesId);
            return growth is { role: CreatureRole.Digger } ? GetOrCreate(growth, creature) : null;
        }

#if UNITY_EDITOR || ATLANTIS_DEV
        internal CreatureCompanion DeveloperCompanion(CreatureGrowthDefinition growth) =>
            CanCommand(growth) ? GetOrCreate(growth, FleetCreature.Primary(growth.id)) : null;

        internal EconomyResult DeveloperAddCreature(CreatureGrowthDefinition growth) =>
            TryBuyExtra(growth, NextFleetNumber(growth), 0);

        internal int DeveloperAssignFleet(ExcavationSite site, int count)
        {
            var crab = inventory.Content.FindGrowth("creature.crab");
            var snail = inventory.Content.FindGrowth("creature.snail");
            bool includeSnail = snail != null && snail.IsOwned(Tool.Economy);
            if (crab == null || !DeveloperSelectFleetArea(site))
                return 0;

            int assigned = 0;
            for (int i = 0; i < count; i++)
            {
                var growth = includeSnail && i % 2 == 1 ? snail : crab;
                int number = NextFleetNumber(growth);
                if (TryBuyExtra(growth, number, 0) != EconomyResult.Success)
                    break;
                string id = FleetCreature.MakeId(growth.id, number);
                if (!TryAssignArea(id, SelectedArea, out _, atArea: true))
                    break;
                assigned++;
            }
            return assigned;
        }

        public bool DeveloperAssignMixedFleet(ExcavationSite site, int total, out string message)
        {
            message = "Filo testi için Sv 5 gemi ve uygun kazı alanı gerekli";
            if (GameplayRules.LegacySystems || Ship == null || ShipLevel < Ship.MaxLevel ||
                total < 5 || total > FleetCapacity || Tool.Economy == null || site?.State?.Grid == null)
                return false;

            GameContent content = inventory.Content;
            var diggers = new[]
            {
                content.FindGrowth("creature.crab"), content.FindGrowth("creature.snail"),
                content.FindGrowth(CreatureGrowthDefinition.OctopusId), content.FindGrowth(CreatureGrowthDefinition.LobsterId)
            };
            if (Array.Exists(diggers, growth => growth == null || !growth.HasFleetOffer ||
                growth.At(CreatureGrowthDefinition.CommandLevel)?.prefab == null))
            {
                message = "Dört kazıcı türünün Sv 4 kurulumu gerekli";
                return false;
            }

            int whaleCount = Mathf.Clamp(total / 8, 1, 8);
            int autoWhales = 0;
            foreach (var row in OwnedCreatures())
            {
                if (row.Growth.role != CreatureRole.Hauler)
                    continue;
                if (GetWhale(row.Creature.Id) is not { AutoHaul: true, isActiveAndEnabled: true, Ridden: false })
                {
                    message = "Karışık filo testindeki mevcut balinalar otomatik taşıma yapmalı";
                    return false;
                }
                autoWhales++;
            }
            int whalesToAdd = Mathf.Max(0, whaleCount - autoWhales);
            int missing = Array.FindAll(diggers, growth => !growth.IsOwned(Tool.Economy)).Length;
            if (FleetCount + missing + whalesToAdd > total)
            {
                message = "Mevcut filo seçilen toplam için çok büyük";
                return false;
            }
            if (!DeveloperSelectFleetArea(site))
                return false;
            foreach (var growth in diggers)
            {
                if (!growth.IsOwned(Tool.Economy) &&
                    Tool.Economy.TryPurchase(growth.ownership.id, CreatureGrowthDefinition.OwnershipLevel,
                        growth.ownership.MaxLevel, 0) != EconomyResult.Success)
                {
                    message = $"{growth.displayName} açılamadı";
                    return false;
                }
                for (int level = Tool.Economy.Level(growth.id) + 1; level <= CreatureGrowthDefinition.CommandLevel; level++)
                    if (Tool.Economy.TryPurchase(growth.id, level, growth.MaxLevel, 0) != EconomyResult.Success)
                    {
                        message = $"{growth.displayName} geliştirilemedi";
                        return false;
                    }
            }
            if (whalesToAdd > 0 && DeveloperAddAutoWhales(whalesToAdd) != whalesToAdd)
            {
                message = "Otomatik balinalar oluşturulamadı";
                return false;
            }

            int remaining = total - FleetCount;
            for (int i = 0; i < remaining; i++)
            {
                var growth = diggers[i % diggers.Length];
                if (DeveloperAddCreature(growth) != EconomyResult.Success)
                {
                    message = "Kazıcı filo kopyası oluşturulamadı";
                    return false;
                }
            }

            int assigned = 0;
            foreach (var row in OwnedCreatures())
            {
                if (row.Growth.role == CreatureRole.Hauler)
                    continue;
                if (!TryAssignArea(row.Creature.Id, SelectedArea, out message, atArea: true))
                    return false;
                assigned++;
            }
            message = $"{assigned} kazıcı ve {autoWhales + whalesToAdd} otomatik balina görevlendirildi";
            return true;
        }

        private bool DeveloperSelectFleetArea(ExcavationSite site)
        {
            if (site?.State?.Grid is not ExcavationGrid grid)
                return false;
            Vector3 centre = site.transform.position +
                new Vector3(grid.CellsX * 0.5f, 0f, grid.CellsZ * 0.5f) * grid.Spacing;
            float size = MaxDigAreaSize;
            int existing = areas.FindIndex(area => area.IsAvailable && area.Site == site &&
                area.Grid.X == centre.x && area.Grid.Z == centre.z && area.Grid.SizeX == size && area.Grid.SizeZ == size);
            if (existing < 0)
                return TryCreateArea(site, centre, Vector2.one * size, out _);
            selectedArea = existing;
            return true;
        }
#endif

        private void OnDisable()
        {
            foreach (var whale in whales.Values)
                if (whale != null)
                    whale.enabled = false;
            if (economy != null)
                economy.Changed -= RefreshLevels;
            input?.CloseMenu(PlayerMenu.CreatureCommands);
            EndAreaPlacement();
            foreach (var area in areas)
                area.Outline.enabled = false;
            foreach (var companion in companions.Values)
                if (companion != null)
                    companion.Hold();
        }

        private void OnDestroy()
        {
            ClearWhales();
            if (areaMaterial != null)
                Destroy(areaMaterial);
            foreach (var companion in companions.Values)
                if (companion != null)
                    Destroy(companion.gameObject);
        }
    }
}
