using System;
using System.Collections.Generic;
using System.Globalization;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public enum BoatTerminalKind { Sales, Shop }

    // Salvage boat station: the sales terminal sells cargo and bag salvage, the shop buys the next upgrade level.
    // Every action goes through SalvageWorld.Economy, the single writer a future host would own.
    [DefaultExecutionOrder(120)]
    [RequireComponent(typeof(Collider))]
    public sealed class BoatTerminal : MonoBehaviour, IInteractable
    {
        [SerializeField] private BoatTerminalKind kind;
        [SerializeField] private BoatSedimentProcessor sedimentProcessor;

        private readonly List<Row> rows = new();
        private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
        private bool hasCreatureRows;
        private Collider terminalCollider;
        private PlayerInventory activeInventory;
        private PlayerInteractor interactor;
        private PlayerInputReader reader;
        private OperationEconomy menuEconomy;
        private bool refreshOffers;
        private Vector2 scroll;

        private readonly struct Row
        {
            public Row(string id, string title, string detail, string button, Func<string> action,
                Texture2D currentIcon = null, Texture2D nextIcon = null)
            {
                Id = id;
                Title = title;
                Detail = detail;
                Button = button;
                Action = action;
                CurrentIcon = currentIcon;
                NextIcon = nextIcon;
            }

            public string Id { get; }
            public string Title { get; }
            public string Detail { get; }
            public string Button { get; }
            public Func<string> Action { get; }
            public Texture2D CurrentIcon { get; }
            public Texture2D NextIcon { get; }
        }

        public BoatTerminalKind Kind => kind;
        public event Action<CreatureGrowthDefinition, int, int> CreatureGrowthPurchased;

        public void Configure(BoatTerminalKind terminalKind) => kind = terminalKind;
        public void ConfigureSedimentShop(BoatSedimentProcessor processor) => sedimentProcessor = processor;

        private void Awake() => terminalCollider = GetComponent<Collider>();

        public string GetPrompt(PlayerInventory inventory) =>
            kind == BoatTerminalKind.Sales ? GameplayRules.LegacySystems ? "Satış terminalini aç" : "" :
            GameplayRules.LegacySystems ? "Ekipman mağazasını aç" : "Canlı mağazasını aç";

        public void Interact(PlayerInventory inventory)
        {
            if (activeInventory != null || !CanUse(inventory) ||
                !inventory.TryGetComponent(out PlayerInputReader targetReader) || !targetReader.isActiveAndEnabled)
                return;

            activeInventory = inventory;
            interactor = inventory.GetComponent<PlayerInteractor>();
            reader = targetReader;
            Rebuild();
            if (!reader.TryOpenMenu(PlayerMenu.Terminal, rows.Count, SelectRow, ClearMenu))
                ClearMenu();
            else if (kind == BoatTerminalKind.Shop)
            {
                menuEconomy = SalvageWorld.Find(gameObject.scene)?.Economy;
                if (menuEconomy != null)
                    menuEconomy.Changed += InvalidateOffers;
            }
            scroll = Vector2.zero;
        }

        // --- Commands. Each validates the diver and returns player-facing feedback. -------------------------

        public EconomyResult Sell(PlayerInventory actor, string cargoId)
        {
            if (!TryEconomy(actor, out OperationEconomy economy, out GameContent content))
                return EconomyResult.UnknownItem;

            CargoEntry entry = Find(economy.Cargo, cargoId);
            EconomyResult result = economy.TrySell(cargoId, out int earned);
            MarkGoal(result, "sell");
            Report(actor, result == EconomyResult.Success
                ? $"Satıldı: {Name(content, entry)} (+{earned})"
                : result == EconomyResult.NotSellable ? "Hikâye eşyaları satılamaz" : "Bu yük artık kargoda değil", result);
            return result;
        }

        public long SellAll(PlayerInventory actor)
        {
            if (!TryEconomy(actor, out OperationEconomy economy, out GameContent content))
                return 0;

            long earned = economy.SellAllCargo();
            foreach (var item in SellableBagItems(actor, content))
            {
                string itemId = item.Key;
                var (amount, _) = SaleAmounts(content, actor.State, itemId, item.Value);
                if (amount == 0)
                    continue;
                TrySaleDetails(content, itemId, out _, out int price);
                if (economy.TrySellResource(actor.State, itemId, amount, price, out long value) ==
                    EconomyResult.Success)
                    earned += value;
            }

            MarkGoal(earned > 0 ? EconomyResult.Success : EconomyResult.UnknownItem, "sell");
            Report(actor, earned > 0 ? $"Tüm ganimet satıldı (+{earned})" : "Satılacak ganimet yok",
                earned > 0 ? EconomyResult.Success : EconomyResult.UnknownItem);
            return earned;
        }

        public EconomyResult SellItem(PlayerInventory actor, string itemId)
        {
            if (!TryEconomy(actor, out OperationEconomy economy, out GameContent content))
                return EconomyResult.UnknownItem;

            if (!TrySaleDetails(content, itemId, out string name, out int price))
            {
                Report(actor, "Bu eşya satılamaz", EconomyResult.NotSellable);
                return EconomyResult.NotSellable;
            }

            long owned = (long)actor.State.Bag.Count(itemId) + actor.State.Bank.Count(itemId);
            var (amount, reserved) = SaleAmounts(content, actor.State, itemId, owned);
            EconomyResult result = amount > 0
                ? economy.TrySellResource(actor.State, itemId, amount, price, out _)
                : EconomyResult.InvalidAmount;
            MarkGoal(result, "sell");
            Report(actor, result == EconomyResult.Success
                ? $"Satıldı: {amount} × {name} (+{(long)amount * price})"
                : reserved > 0 ? "Kalan malzeme üretime ayrıldı" : "Satılacak eşya kalmadı", result);
            return result;
        }

        public EconomyResult Buy(PlayerInventory actor, EquipmentUpgradeDefinition upgrade)
        {
            if (!TryEconomy(actor, out OperationEconomy economy, out GameContent content) ||
                kind != BoatTerminalKind.Shop || !CanStock(upgrade, content) || content.upgrades == null ||
                Array.IndexOf(content.upgrades, upgrade) < 0)
                return EconomyResult.UnknownItem;

            int current = ShopLevel(actor, economy, upgrade);
            int next = current + 1;
            UpgradeLevel level = upgrade.At(next);
            // Unlocking a creature species adds it to the fleet, so the ship must have room (ATL-C04).
            bool addsCreature = next == CreatureGrowthDefinition.OwnershipLevel &&
                Array.Exists(content.creatureGrowth ?? Array.Empty<CreatureGrowthDefinition>(), growth => growth?.ownership == upgrade);
            EconomyResult result = level == null
                ? EconomyResult.MaxLevel
                : addsCreature && FleetFull(actor) ? EconomyResult.CapacityFull
                : economy.TryPurchase(upgrade.id, next, upgrade.MaxLevel, level.price, upgrade.requiredUpgradeId,
                    upgrade.requiredLevel, current);
            if (result == EconomyResult.Success && upgrade.grantsItem != null)
                actor.State.Equipment.Add(upgrade.grantsItem.id);
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            if (!GameplayRules.LegacySystems && upgrade.stat == UpgradeStat.Vacuum && result == EconomyResult.Success)
                world?.Goals.Mark("buy_snail");
            MarkUpgradeGoal(world, result);
            Report(actor, result switch
            {
                EconomyResult.Success => $"Satın alındı: {LevelName(upgrade, next)} ({upgrade.Format(level.value)})",
                EconomyResult.InsufficientFunds => $"Yetersiz para · {level.price} gerekli",
                EconomyResult.MaxLevel => $"{upgrade.displayName} en yüksek seviyede",
                EconomyResult.MissingRequirement => "Önce gereken ekipmanı al",
                EconomyResult.CapacityFull => FleetFullMessage(actor),
                _ => "Satın alma reddedildi"
            }, result);
            return result;
        }

        public EconomyResult BuyGrowth(PlayerInventory actor, CreatureGrowthDefinition growth, int targetLevel)
        {
            if (!TryEconomy(actor, out OperationEconomy economy, out GameContent content) ||
                kind != BoatTerminalKind.Shop || growth == null || content.FindGrowth(growth.id) != growth)
                return EconomyResult.UnknownItem;

            int previous = economy.Level(growth.id);
            CreatureGrowthLevel level = growth.At(targetLevel);
            EconomyResult result = growth.TryPurchase(economy, targetLevel);
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            if (!GameplayRules.LegacySystems && growth.id == "creature.crab" && result == EconomyResult.Success)
                world?.Goals.Mark("upgrade_crab");
            MarkUpgradeGoal(world, result);
            Report(actor, result switch
            {
                EconomyResult.Success => $"Geliştirildi: {growth.displayName} · Seviye {targetLevel} · {level.name}",
                EconomyResult.InsufficientFunds => $"Yetersiz para · {level.price} gerekli",
                EconomyResult.MaxLevel => $"{growth.displayName} en yüksek seviyede",
                EconomyResult.MissingRequirement => $"Önce {growth.displayName} satın al",
                EconomyResult.AlreadyOwned => "Bu seviye zaten açık",
                _ => "Önce bir önceki seviyeyi aç"
            }, result);
            if (result == EconomyResult.Success)
            {
                actor.GetComponent<ExcavationTool>()?.NotifyCreatureGrowth(growth, previous, targetLevel);
                CreatureGrowthPurchased?.Invoke(growth, previous, targetLevel);
            }
            return result;
        }

        public EconomyResult BuyFleetCreature(PlayerInventory actor, CreatureGrowthDefinition growth, int number)
        {
            if (!TryEconomy(actor, out _, out GameContent content) || kind != BoatTerminalKind.Shop ||
                growth == null || content.FindGrowth(growth.id) != growth || !actor.TryGetComponent(out ExcavationTool excavation))
                return EconomyResult.UnknownItem;

            var commands = excavation.Companions;
            var result = FleetFull(actor) ? EconomyResult.CapacityFull : commands.TryBuyExtra(growth, number);
            Report(actor, result switch
            {
                EconomyResult.Success => $"Satın alındı: {growth.displayName} {number} · Sv {growth.FleetStartLevel}",
                EconomyResult.CapacityFull => FleetFullMessage(actor),
                EconomyResult.InsufficientFunds => $"Yetersiz para · {growth.fleetPrice} gerekli",
                EconomyResult.MissingRequirement => $"Önce {growth.displayName} satın al",
                _ => "Satın alma reddedildi"
            }, result);
            return result;
        }

        private static bool FleetFull(PlayerInventory actor) => !GameplayRules.LegacySystems &&
            actor.TryGetComponent(out ExcavationTool excavation) && excavation.Companions.FleetFull;

        private static string FleetFullMessage(PlayerInventory actor)
        {
            var commands = actor.GetComponent<ExcavationTool>().Companions;
            return $"Filo kapasitesi dolu ({commands.FleetCount}/{commands.FleetCapacity}) · Gemiyi yükselt";
        }

        public EconomyResult BuyShip(PlayerInventory actor)
        {
            if (!TryEconomy(actor, out OperationEconomy economy, out GameContent content) || kind != BoatTerminalKind.Shop ||
                content.ship == null || GameplayRules.LegacySystems)
                return EconomyResult.UnknownItem;
            ShipGrowthDefinition ship = content.ship;
            ShipGrowthLevel next = ship.At(ship.Level(economy) + 1);
            var result = ship.TryUpgrade(economy);
            Report(actor, result switch
            {
                EconomyResult.Success => $"Yeni gemi: {next.name} · Filo kapasitesi {next.fleetCapacity}",
                EconomyResult.InsufficientFunds => $"Yetersiz para · {next?.price} gerekli",
                EconomyResult.MaxLevel => "Gemi en büyük seviyede",
                _ => "Gemi yükseltilemedi"
            }, result);
            if (result == EconomyResult.Success)
                sedimentProcessor?.ShipVisual?.MovePlayerOutOfHull(actor);
            return result;
        }

        private void MarkGoal(EconomyResult result, string goal)
        {
            if (result == EconomyResult.Success)
                SalvageWorld.Find(gameObject.scene)?.Goals.Mark(goal);
        }

        internal static void MarkUpgradeGoal(SalvageWorld world, EconomyResult result)
        {
            if (result == EconomyResult.Success)
                world?.Goals.Mark("upgrade");
        }

        private static (int Sellable, long Reserved) SaleAmounts(GameContent content, InventoryState state, string itemId, long owned)
        {
            long reserved = 0;
            // Keep ingredients for unowned recipes even if the diver has yet to find their plans.
            if (content.recipes != null)
                foreach (RecipeDefinition recipe in content.recipes)
                {
                    if (recipe == null || recipe.output == null || state.Equipment.Contains(recipe.output.id) || recipe.costs == null)
                        continue;
                    foreach (ItemAmount cost in recipe.costs)
                        if (cost.itemId == itemId && cost.amount > 0)
                            reserved = Math.Min(owned, reserved + cost.amount);
                }
            return ((int)Math.Min(int.MaxValue, owned - reserved), reserved);
        }

        // --- Menu ------------------------------------------------------------------------------------------

        private bool CanUse(PlayerInventory inventory) =>
            (GameplayRules.LegacySystems || kind == BoatTerminalKind.Shop) &&
            inventory != null && inventory.gameObject.scene == gameObject.scene && inventory.isActiveAndEnabled &&
            inventory.TryGetComponent(out PlayerInteractor target) && target.isActiveAndEnabled &&
            target.IsInRange(terminalCollider);

        private bool TryEconomy(PlayerInventory actor, out OperationEconomy economy, out GameContent content)
        {
            economy = SalvageWorld.Find(gameObject.scene)?.Economy;
            content = actor != null ? actor.Content : null;
            if (economy != null && content != null && CanUse(actor))
                return true;
            if (actor != null)
                actor.Report("Terminale yaklaş");
            return false;
        }

        private void Report(PlayerInventory actor, string message, EconomyResult result)
        {
            actor.Report(message, changed: result == EconomyResult.Success);
            if (result == EconomyResult.Success)
                actor.RequestSave();
            if (actor == activeInventory)
                RebuildKeepingSelection();
        }

        private void Update()
        {
            if (!ReferenceEquals(activeInventory, null) && !CanUse(activeInventory))
                Close();
            else
                RefreshOffers();
        }

        private void InvalidateOffers() => refreshOffers = true;

        private void RefreshOffers()
        {
            if (!refreshOffers)
                return;
            RebuildKeepingSelection();
        }

        private void RebuildKeepingSelection()
        {
            string selectedId = reader != null ? RowId(reader.SelectedRow) : null;
            Rebuild();
            int selected = FindRow(selectedId);
            reader?.SetMenuRows(rows.Count, selected >= 0 ? selected : rows.Count - 1);
        }

        private string RowId(int index) => index >= 0 && index < rows.Count ? rows[index].Id : null;
        private int FindRow(string id) => id == null ? -1 : rows.FindIndex(row => row.Id == id);

        private void OnDisable() => Close();

        private void Close() => reader?.CloseMenu(PlayerMenu.Terminal);

        private void ClearMenu()
        {
            if (menuEconomy != null)
                menuEconomy.Changed -= InvalidateOffers;
            menuEconomy = null;
            refreshOffers = false;
            activeInventory = null;
            interactor = null;
            reader = null;
        }

        private void SelectRow(int row)
        {
            string selectedId = RowId(row);
            RefreshOffers();
            int selected = FindRow(selectedId);
            if (activeInventory == null || selected < 0)
                return;
            string close = rows[selected].Action?.Invoke();
            if (close == "close")
                Close();
        }

        private void Rebuild()
        {
            refreshOffers = false;
            rows.Clear();
            hasCreatureRows = false;
            OperationEconomy economy = SalvageWorld.Find(gameObject.scene)?.Economy;
            GameContent content = activeInventory != null ? activeInventory.Content : null;
            if (economy != null && content != null)
            {
                if (kind == BoatTerminalKind.Sales)
                    BuildSales(economy, content);
                else
                    BuildShop(economy, content);
            }
            rows.Add(new Row("close", "", "", "Kapat", () => "close"));
        }

        private void BuildSales(OperationEconomy economy, GameContent content)
        {
            PlayerInventory actor = activeInventory;
            bool hasSellable = economy.SellableCount > 0;
            foreach (CargoEntry entry in economy.Cargo)
            {
                string id = entry.Id;
                string name = Name(content, entry);
                rows.Add(entry.IsSellable
                    ? new Row("cargo:" + id, name, $"Kargo · değer {entry.Value}", "Sat", () => { Sell(actor, id); return null; })
                    : new Row("cargo:" + id, name, "Hikâye eşyası — satılamaz, kayıtta saklanır", null, null));
            }

            foreach (var item in SellableBagItems(actor, content))
            {
                string itemId = item.Key;
                TrySaleDetails(content, itemId, out string name, out int price);
                var (amount, reserved) = SaleAmounts(content, actor.State, itemId, item.Value);
                string detail = $"Çanta + banka · {item.Value} adet";
                if (reserved > 0)
                    detail += $" · {reserved} adet üretime ayrıldı";
                if (amount > 0)
                {
                    hasSellable = true;
                    detail += $" · Satış {amount} × {price} = {(long)amount * price}";
                }
                rows.Add(new Row("item:" + itemId, name, detail, reserved > 0 ? "Fazlayı sat" : "Hepsini sat",
                    amount > 0 ? () => { SellItem(actor, itemId); return null; } : null));
            }

            if (hasSellable)
                rows.Add(new Row("sell-all", "Tümünü sat", $"Kargo {economy.SellableValue} + satılabilir çanta ve banka stoğu", "Tümünü sat",
                    () => { SellAll(actor); return null; }));
        }

        private void AddShipRow(OperationEconomy economy, PlayerInventory actor, ShipGrowthDefinition ship,
            CreatureCompanionCommands commands)
        {
            int level = ship.Level(economy);
            ShipGrowthLevel current = ship.At(level);
            ShipGrowthLevel next = ship.At(level + 1);
            string fleet = $"Canlı {commands.FleetCount}/{commands.FleetCapacity}";
            if (next == null)
            {
                rows.Add(new Row("ship", $"Gemi · {current?.name} (Sv {level})", fleet + "\nEn büyük gemi", null, null, current?.icon));
                return;
            }
            bool affordable = economy.Balance >= next.price;
            rows.Add(new Row("ship", $"Gemi · {current?.name} (Sv {level})",
                $"{fleet}\nSıradaki: {next.name} · kapasite {next.fleetCapacity} · {next.price}",
                affordable ? "Yükselt" : "Yetersiz para",
                affordable ? () => { BuyShip(actor); return null; } : null, current?.icon, next.icon));
        }

        private void BuildShop(OperationEconomy economy, GameContent content)
        {
            PlayerInventory actor = activeInventory;
            actor.TryGetComponent(out ExcavationTool excavation);
            if (!GameplayRules.LegacySystems && content.ship != null && excavation != null)
                AddShipRow(economy, actor, content.ship, excavation.Companions);
            bool fleetFull = !GameplayRules.LegacySystems && excavation != null && excavation.Companions.FleetFull;
            var creatureOwnership = new HashSet<EquipmentUpgradeDefinition>();
            foreach (var growth in content.creatureGrowth ?? Array.Empty<CreatureGrowthDefinition>())
            {
                if (growth == null || growth.At(1) == null || GameplayRules.LegacySystems && growth.UsesContactRig)
                    continue;
                if (growth.role == CreatureRole.Digger)
                    AddCreatureRow(economy, actor, excavation, growth);
                if (!GameplayRules.LegacySystems && excavation != null && growth.IsOwned(economy) && growth.HasFleetOffer)
                {
                    int number = excavation.ExistingCompanions?.NextFleetNumber(growth) ?? FleetCreature.FirstFleetNumber(growth.id);
                    bool affordable = number > 0 && economy.Balance >= growth.fleetPrice && !fleetFull;
                    rows.Add(new Row("fleet:" + growth.id, $"Yeni {growth.displayName}",
                        $"Sv {growth.FleetStartLevel} · {growth.fleetPrice}",
                        fleetFull ? "Kapasite dolu" : affordable ? "Satın al" : "Yetersiz para",
                        affordable ? () => { BuyFleetCreature(actor, growth, number); return null; } : null,
                        nextIcon: GrowthIcon(growth, growth.FleetStartLevel)));
                }
                hasCreatureRows = true;
                if (growth.ownership != null)
                    creatureOwnership.Add(growth.ownership);
            }

            if (content.upgrades == null)
                return;
            foreach (EquipmentUpgradeDefinition upgrade in content.upgrades)
            {
                if (!CanStock(upgrade, content) || creatureOwnership.Contains(upgrade))
                    continue;
                int current = ShopLevel(actor, economy, upgrade);
                UpgradeLevel next = upgrade.At(current + 1);
                bool binary = upgrade.At(1).value == 0f;
                string state = current == upgrade.MaxLevel ? "Sahip" :
                    binary ? "Kilitli" : $"Seviye {current}/{upgrade.MaxLevel}";
                string detail = $"{upgrade.description}\n{state}";
                if (!binary)
                    detail += $" · {upgrade.Format(upgrade.At(current).value)}";
                if (next == null)
                {
                    rows.Add(new Row(upgrade.id, upgrade.displayName, detail, null, null));
                    continue;
                }

                detail += $"\nSonraki: {upgrade.Format(next.value)} · {next.price}";
                bool affordable = economy.Balance >= next.price;
                EquipmentUpgradeDefinition captured = upgrade;
                rows.Add(new Row(upgrade.id, upgrade.displayName, detail, affordable ? "Satın al" : "Yetersiz para",
                    affordable ? () => { Buy(actor, captured); return null; } : null));
            }
        }

        private void AddCreatureRow(OperationEconomy economy, PlayerInventory actor, ExcavationTool excavation,
            CreatureGrowthDefinition growth)
        {
            float baseWidth = excavation != null && growth.role == CreatureRole.Digger ? excavation.CreatureBaseWidth(growth) : 0f;
            if (!growth.IsOwned(economy))
            {
                EquipmentUpgradeDefinition ownership = growth.ownership;
                UpgradeLevel unlock = ownership.At(CreatureGrowthDefinition.OwnershipLevel);
                if (unlock == null)
                    return;
                int price = unlock.price;
                bool full = FleetFull(actor);
                bool affordable = economy.Balance >= price && !full;
                string offer = $"Kilitli · Sahip değilsin\n{GrowthSummary(growth, 1, baseWidth)} · {price}";
                rows.Add(new Row(growth.id, growth.displayName, offer, full ? "Kapasite dolu" : affordable ? "Satın al" : "Yetersiz para",
                    affordable ? () => { Buy(actor, ownership); return null; } : null, nextIcon: growth.At(1).icon));
                return;
            }

            int current = economy.Level(growth.id);
            int next = current + 1;
            string detail = $"Sahip · {GrowthSummary(growth, current, baseWidth)}";
            if (growth.At(next) is not CreatureGrowthLevel level)
            {
                rows.Add(new Row(growth.id, growth.displayName, detail + "\nEn yüksek seviye", null, null, GrowthIcon(growth, current)));
                return;
            }

            detail += $"\nSonraki gelişim · {GrowthSummary(growth, next, baseWidth)} · {level.price}";
            bool canGrow = economy.Balance >= level.price;
            rows.Add(new Row(growth.id, growth.displayName, detail, canGrow ? "Geliştir" : "Yetersiz para",
                canGrow ? () => { BuyGrowth(actor, growth, next); return null; } : null, GrowthIcon(growth, current), GrowthIcon(growth, next)));
        }

        private static Texture2D GrowthIcon(CreatureGrowthDefinition growth, int level) =>
            growth.At(level)?.icon ?? growth.At(Mathf.Min(level, CreatureGrowthDefinition.LastHandLevel))?.icon;

        private static string GrowthSummary(CreatureGrowthDefinition growth, int level, float baseWidth)
        {
            CreatureGrowthLevel stats = growth.At(level);
            string width = baseWidth > 0f ? string.Format(Turkish, "{0:0.##} m", baseWidth * stats.width) :
                string.Format(Turkish, "×{0:0.##}", stats.width);
            string contacts = growth.UsesContactRig ? $" · {stats.DigPoints} kazı noktası" : "";
            if (stats.rideable)
                return $"Sv {level} · Binilebilir · {stats.name}\nSahada komut alır · Tortu {stats.companionCapacityLitres} L{contacts}";
            if (stats.commandable)
                return $"Seviye {level}/{growth.MaxLevel} · {stats.name} · Orta boy\nSahada komut alır · Tortu {stats.companionCapacityLitres} L{contacts}";
            return $"Seviye {level}/{growth.MaxLevel} · {stats.name}{contacts}\n" +
                string.Format(Turkish, "Kazı gücü ×{0:0.##} · Genişlik {1} · Hız ×{2:0.##} · Boy ×{3:0.##}",
                    stats.power, width, stats.speed, stats.size);
        }

        private bool CanStock(EquipmentUpgradeDefinition upgrade, GameContent content)
        {
            if (upgrade == null || upgrade.MaxLevel == 0)
                return false;
            bool creatureOwnership = Array.Exists(content.creatureGrowth ?? Array.Empty<CreatureGrowthDefinition>(),
                growth => growth is { role: CreatureRole.Digger } && growth.ownership == upgrade &&
                    (!GameplayRules.LegacySystems || growth.UsesContactRig));
            return GameplayRules.LegacySystems
                ? !creatureOwnership && upgrade.stat != UpgradeStat.DigPower &&
                    (upgrade.stat != UpgradeStat.SedimentProcessing || (sedimentProcessor != null && upgrade == sedimentProcessor.Equipment))
                : creatureOwnership || upgrade.stat is UpgradeStat.Vacuum or UpgradeStat.SedimentCarry;
        }

        private static int ShopLevel(PlayerInventory actor, OperationEconomy economy, EquipmentUpgradeDefinition upgrade)
        {
            int current = economy.Level(upgrade.id);
            if (upgrade.grantsItem != null && actor.State.Equipment.Contains(upgrade.grantsItem.id))
                return upgrade.MaxLevel;
            var vitals = actor.GetComponent<PlayerVitals>()?.Vitals;
            float applied = upgrade.stat switch
            {
                UpgradeStat.SafeDepth => vitals?.SafeDepth ?? 0f,
                UpgradeStat.OxygenCapacity => vitals?.OxygenCapacity ?? 0f,
                _ => 0f
            };
            while (upgrade.At(current + 1) is UpgradeLevel next && next.value > 0f && next.value <= applied)
                current++;
            return current;
        }

        private static Dictionary<string, long> SellableBagItems(PlayerInventory actor, GameContent content)
        {
            var items = new Dictionary<string, long>();
            foreach (var item in actor.State.Bag.Items)
                if (TrySaleDetails(content, item.Key, out _, out _))
                    items[item.Key] = item.Value;
            foreach (var item in actor.State.Bank.Items)
                if (TrySaleDetails(content, item.Key, out _, out _))
                    items[item.Key] = items.GetValueOrDefault(item.Key) + item.Value;
            return items;
        }

        private static bool TrySaleDetails(GameContent content, string itemId, out string name, out int price)
        {
            if (content.FindItem(itemId) is SedimentMineralDefinition mineral)
            {
                name = mineral.displayName;
                price = mineral.price;
                return true;
            }
            SalvageDefinition salvage = content.FindSalvageForItem(itemId);
            ItemDefinition item = content.FindItem(itemId);
            name = salvage?.displayName ?? item?.displayName;
            price = salvage?.baseValue ?? item?.salePrice ?? 0;
            return price > 0;
        }

        private static string Name(GameContent content, CargoEntry entry)
        {
            SalvageDefinition definition = entry != null ? content.FindSalvage(entry.DefinitionId) : null;
            return definition != null ? definition.displayName : entry?.Id ?? "?";
        }

        private static CargoEntry Find(IReadOnlyList<CargoEntry> cargo, string id)
        {
            foreach (CargoEntry entry in cargo)
                if (entry.Id == id)
                    return entry;
            return null;
        }

        private static string LevelName(EquipmentUpgradeDefinition upgrade, int level)
        {
            UpgradeLevel data = upgrade.At(level);
            return data != null && !string.IsNullOrEmpty(data.name) ? data.name : $"{upgrade.displayName} {level}";
        }

        private void OnGUI()
        {
            if (activeInventory == null || reader == null || reader.Menu != PlayerMenu.Terminal)
                return;

            OperationEconomy economy = SalvageWorld.Find(gameObject.scene)?.Economy;
            float width = Mathf.Min(600f, Screen.width * 0.55f);
            float height = Mathf.Min(560f, Screen.height - 20f);
            GUILayout.BeginArea(new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height),
                GUI.skin.box);
            // Coloured title strip matches the station on the boat: green sells, orange equips.
            Color previousBackground = GUI.backgroundColor;
            GUI.backgroundColor = kind == BoatTerminalKind.Sales ? new Color(0.3f, 0.9f, 0.45f) : new Color(1f, 0.55f, 0.15f);
            GUILayout.Box(kind == BoatTerminalKind.Sales ? "SATIŞ TERMİNALİ" :
                GameplayRules.LegacySystems ? "EKİPMAN MAĞAZASI" : "CANLI MAĞAZASI", GUILayout.ExpandWidth(true));
            GUI.backgroundColor = previousBackground;
            GUILayout.Label(economy == null ? "" : kind == BoatTerminalKind.Sales
                ? $"Bakiye: {economy.Balance} · Kargo: {economy.SellableCount} satılabilir (tahmini {economy.SellableValue})"
                : $"Bakiye: {economy.Balance}");

            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(Mathf.Max(40f, height - 130f)));
            if (hasCreatureRows)
                GUILayout.Label("Canlılar");
            if (rows.Count == 1)
                GUILayout.Label(kind == BoatTerminalKind.Sales ? "Kargo boş. Ganimeti teknenin altına getir." : "Mağaza boş.");
            int clicked = -1;
            for (int row = 0; row < rows.Count - 1; row++)
                if (DrawRow(row))
                    clicked = row;
            GUILayout.EndScrollView();

            string message = Time.unscaledTime - activeInventory.LastMessageTime < 3f ? activeInventory.LastMessage : "";
            GUILayout.Label(message ?? "");
            bool close = GUILayout.Button(reader.RowLabel(rows.Count - 1, "Kapat"));
            GUILayout.EndArea();
            // Act after layout so a sale that changes the row list cannot break this frame's GUI groups.
            if (clicked >= 0)
            {
                reader.NotePointerInput();
                SelectRow(clicked);
            }
            else if (close)
            {
                reader.NotePointerInput();
                Close();
            }
        }

        private bool DrawRow(int row)
        {
            Row data = rows[row];
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label(data.Title);
            if (data.CurrentIcon != null || data.NextIcon != null)
                DrawComparison(data.CurrentIcon, data.NextIcon);
            GUILayout.Label(data.Detail);
            bool previous = GUI.enabled;
            GUI.enabled = previous && data.Action != null;
            bool clicked = data.Button != null && GUILayout.Button(reader.RowLabel(row, data.Button));
            GUI.enabled = previous;
            GUILayout.EndVertical();
            return clicked;
        }

        private static void DrawComparison(Texture2D current, Texture2D next)
        {
            GUILayout.BeginHorizontal();
            if (current != null)
                DrawIcon(current, "Mevcut");
            if (current != null && next != null)
                GUILayout.Label("→", GUILayout.Width(24f), GUILayout.Height(96f));
            if (next != null)
                DrawIcon(next, current != null ? "Sonraki" : "Satın alınacak");
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            static void DrawIcon(Texture2D texture, string caption)
            {
                GUILayout.BeginVertical(GUILayout.Width(96f));
                Rect area = GUILayoutUtility.GetRect(96f, 96f, GUILayout.ExpandWidth(false));
                GUI.DrawTexture(area, texture, ScaleMode.ScaleToFit);
                GUILayout.Label(caption);
                GUILayout.EndVertical();
            }
        }
    }
}
