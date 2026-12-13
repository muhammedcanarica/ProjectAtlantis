using System;
using System.Collections.Generic;
using System.Linq;

namespace Atlantis.Core
{
    public sealed class SaveValidator
    {
        public string WorldId { get; set; }
        public int ContentVersion { get; set; }
        public string PlayerId { get; set; }
        public string RegionId { get; set; }
        public ISet<string> Resources { get; set; }
        public ISet<string> Equipment { get; set; }
        public ISet<string> Plans { get; set; }
        public ISet<string> Signals { get; set; }
        public IReadOnlyDictionary<string, string> LocationJournals { get; set; }
        public IReadOnlyDictionary<string, string> FindingJournals { get; set; }
        public ISet<string> JournalEntries { get; set; }
        public IReadOnlyDictionary<string, int> NodeStocks { get; set; }
        public IReadOnlyDictionary<string, string> CreatureSlots { get; set; }
        public Func<SavePosition, bool> IsCheckpoint { get; set; }
        public Func<SaveData, PlayerSaveData, bool> IsPlayerProgressionValid { get; set; }
        public ISet<string> SalvageDefinitions { get; set; }
        public ISet<string> InventoryOnlySalvageIds { get; set; }
        public IReadOnlyDictionary<string, int> UpgradeMaxLevels { get; set; }
        public IReadOnlyDictionary<string, (string Id, int Level)> GrowthOwnershipRequirements { get; set; }
        public ISet<string> SpawnPoints { get; set; }
        public ISet<string> PointsOfInterest { get; set; }
        public ISet<string> Clues { get; set; }
        public ISet<string> Digs { get; set; }
        public IReadOnlyDictionary<string, float> CutBarrierDurations { get; set; }
        public IReadOnlyDictionary<string, string> SalvageBarriers { get; set; }
        public IReadOnlyDictionary<string, float> BalloonLiftRequirements { get; set; }
        public IReadOnlyDictionary<string, IReadOnlyCollection<string>> SalvageSockets { get; set; }
        public IReadOnlyDictionary<string, string> SocketExcavationRegions { get; set; }
        // Null when the scene has no excavation region; the block is then carried over unchanged.
        public Func<ExcavationSaveData, bool> IsExcavationValid { get; set; }
        public ISet<string> SedimentOutputs { get; set; }
        public string SluiceUpgradeId { get; set; }
        public Func<SedimentProcessingSaveData, bool, bool> IsSedimentProcessingValid { get; set; }
        public bool AllowDeveloperSedimentSupply { get; set; }
        public IReadOnlyDictionary<(string id, int level), long> CompanionCapacities { get; set; }
        public IReadOnlyDictionary<string, int> FleetSpeciesMaxLevels { get; set; }
        public Func<DigAreaSaveData, bool> IsDigAreaValid { get; set; }

        public IReadOnlyList<string> Validate(SaveData save)
        {
            var errors = new List<string>();
            if (save == null)
            {
                errors.Add("Missing save");
                return errors;
            }

            if (save.schemaVersion != SaveData.CurrentSchema || save.contentVersion != ContentVersion ||
                save.worldId != WorldId || save.saveSequence <= 0 || save.saveSequence == long.MaxValue ||
                !double.IsFinite(save.worldClock) || save.worldClock < 0)
                errors.Add("Invalid save header");

            if (!ValidAmounts(save.campBank, int.MaxValue))
                errors.Add("Invalid camp bank");

            if (save.nodeStates == null || save.nodeStates.Length != NodeStocks.Count ||
                !Unique(save.nodeStates.Select(node => node?.nodeId)) ||
                save.nodeStates.Any(node => !NodeStocks.TryGetValue(node.nodeId, out int max) ||
                    node.stock < 0 || node.stock > max))
                errors.Add("Invalid resource nodes");

            PlayerSaveData player = save.playerStates?.Length == 1 ? save.playerStates[0] : null;
            bool playerValid = player != null && player.stablePlayerId == PlayerId &&
                player.checkpoint?.IsFinite == true && IsCheckpoint(player.checkpoint) &&
                player.toolTier >= 0 && player.bagCapacity >= 0 &&
                float.IsFinite(player.oxygenCapacity) && player.oxygenCapacity > 0 &&
                float.IsFinite(player.safeDepth) && player.safeDepth >= 0 &&
                ValidAmounts(player.bag, player.bagCapacity) && ValidAmounts(player.atRisk, player.bagCapacity) &&
                ValidIds(player.equipment, Equipment) && ValidIds(player.plans, Plans) &&
                IsPlayerProgressionValid(save, player) &&
                player.atRisk.All(risk => player.bag.Any(item =>
                    item.itemId == risk.itemId && item.amount >= risk.amount));
            if (!playerValid)
                errors.Add("Invalid player inventory, checkpoint or progression");

            var placedEquipment = new HashSet<string>();
            if (save.creatureStates == null || save.creatureStates.Length != CreatureSlots.Count ||
                !Unique(save.creatureStates.Select(creature => creature?.creatureId)) ||
                save.creatureStates.Any(creature =>
                    !CreatureSlots.TryGetValue(creature.creatureId, out string slot) ||
                    (creature.ownerId != string.Empty && creature.ownerId != PlayerId) ||
                    creature.equipped == null || creature.equipped.Length > 1 ||
                    creature.equipped.Any(item => !playerValid || creature.ownerId != PlayerId ||
                        item != slot || !player.equipment.Contains(item) || !placedEquipment.Add(item))))
                errors.Add("Invalid creature ownership or equipment");

            if (save.recoveryBags == null || !Unique(save.recoveryBags.Select(bag => bag?.id)) ||
                save.recoveryBags.Any(bag => !Guid.TryParseExact(bag.id, "N", out Guid id) || id.ToString("N") != bag.id ||
                    bag.position == null || !double.IsFinite(bag.createdAt) ||
                    bag.createdAt < 0 || bag.createdAt > save.worldClock ||
                    !ValidAmounts(bag.resources, int.MaxValue) || bag.resources.Length == 0))
                errors.Add("Invalid recovery bags");

            if (!ValidEconomy(save.economy))
                errors.Add("Invalid economy");

            bool fleetValid = ValidFleet(save.fleet, save.economy);
            if (!fleetValid)
                errors.Add("Invalid creature fleet");

            if (!ExcavationState.IsEmpty(save.excavation) ||
                !SedimentSaveData.Balances(save.excavationRegions, player?.sediment, save.sedimentProcessing,
                    AllowDeveloperSedimentSupply, player?.companionSediment) ||
                (fleetValid && !ValidCompanions(player?.companionSediment, save.economy, save.fleet)) ||
                !ValidProcessing(save) ||
                (IsExcavationValid != null && save.excavationRegions != null &&
                    save.excavationRegions.Any(region => !IsExcavationValid(region))))
                errors.Add("Invalid excavation");

            if (!EquipmentRules.ValidBarriers(save.cutBarriers, CutBarrierDurations) || !ValidBarrierLoot(save))
                errors.Add("Invalid cut barriers");

            if (!ValidExpedition(save.expedition) || !ValidPositions(save) ||
                (save.goals != null && !ValidIds(save.goals,
                    new HashSet<string>(OperationGoals.Steps.Concat(OperationGoals.LegacySteps)))))
                errors.Add("Invalid expedition");

            if (!ValidExploration(save.exploration))
                errors.Add("Invalid discoveries or map");

            if (!TutorialState.IsValid(save.tutorial) || !ValidTutorialLinks(save, player))
                errors.Add("Invalid tutorial progression");

            return errors;
        }

        private bool ValidBarrierLoot(SaveData save)
        {
            if (SalvageBarriers == null || SalvageBarriers.Count == 0)
                return true;

            var opened = new HashSet<string>((save.cutBarriers ?? Array.Empty<CutBarrierSaveData>())
                .Where(barrier => barrier.opened).Select(barrier => barrier.id), StringComparer.Ordinal);
            return (save.recoveredSalvage == null || save.recoveredSalvage.All(CanRecover)) &&
                (save.economy?.cargo == null || save.economy.cargo.All(entry => CanRecover(entry?.id)));

            bool CanRecover(string id) => id == null || !SalvageBarriers.TryGetValue(id, out string barrierId) ||
                opened.Contains(barrierId);
        }

        private bool ValidProcessing(SaveData save)
        {
            var processing = save.sedimentProcessing;
            if (SedimentProcessingSaveData.IsEmpty(processing))
                return true;
            return IsSedimentProcessingValid?.Invoke(processing, save.MigratedFromBeforeSchemaSix) == true &&
                ValidOutputs(processing.manual) && ValidOutputs(processing.sluice) &&
                ((processing.sluiceCollectedThrough == 0 && SedimentBatchSaveData.IsEmpty(processing.sluice)) ||
                    (SluiceUpgradeId != null &&
                    save.economy?.upgrades?.Any(level => level != null && level.upgradeId == SluiceUpgradeId &&
                        level.level >= 2) == true));
        }

        private bool ValidOutputs(SedimentBatchSaveData batch) =>
            SedimentBatchSaveData.IsEmpty(batch) || (ValidAmounts(batch.outputs, int.MaxValue) &&
                batch.outputs.All(item => SedimentOutputs?.Contains(item.itemId) == true));

        private bool ValidTutorialLinks(SaveData save, PlayerSaveData player)
        {
            bool OwnsCreature(string slot, bool equipped) => save.creatureStates?.Any(creature =>
                creature != null && creature.ownerId == PlayerId && !string.IsNullOrEmpty(creature.creatureId) &&
                CreatureSlots.TryGetValue(creature.creatureId, out string actualSlot) && actualSlot == slot &&
                (!equipped || creature.equipped?.Contains(slot) == true)) == true;

            return save.tutorial.completed.All(step => step switch
            {
                "tablet" or "journal" => save.exploration?.findings?.Contains("finding.first_tablet") == true,
                "crystal_cave" => save.exploration?.locations?.Contains("location.crystal_cave") == true,
                "tablet_cave" => save.exploration?.locations?.Contains("location.tablet_cave") == true,
                "scan" => save.exploration?.signals?.Contains("signal.tablet_cave") == true,
                "saddle" => player?.equipment?.Contains("item.saddle") == true,
                "sonar" => player?.equipment?.Contains("item.shark_sonar") == true,
                "manta" => OwnsCreature("item.saddle", equipped: false),
                "shark" or "command" => OwnsCreature("item.shark_sonar", equipped: false),
                "equip_saddle" or "mount" or "dismount" => OwnsCreature("item.saddle", equipped: true),
                "equip_sonar" => OwnsCreature("item.shark_sonar", equipped: true),
                _ => true
            });
        }

        private static int SavedLevel(EconomySaveData economy, string id) =>
            economy?.upgrades?.FirstOrDefault(level => level?.upgradeId == id)?.level ?? 1;

        private bool OwnsSpecies(EconomySaveData economy, string speciesId) =>
            GrowthOwnershipRequirements == null || !GrowthOwnershipRequirements.TryGetValue(speciesId, out var requirement) ||
            SavedLevel(economy, requirement.Id) >= requirement.Level;

        private bool ValidFleet(FleetSaveData fleet, EconomySaveData economy)
        {
            if (fleet == null)
                return true;
            var areas = fleet.areas ?? Array.Empty<DigAreaSaveData>();
            if (!Unique(areas.Select(area => area?.id)) || areas.Any(area => area.number < 1 ||
                area.id != DigArea.MakeId(area.number) || string.IsNullOrWhiteSpace(area.regionId) ||
                !float.IsFinite(area.x) || !float.IsFinite(area.z) ||
                !float.IsFinite(area.sizeX) || !float.IsFinite(area.sizeZ) || area.sizeX <= 0f || area.sizeZ <= 0f ||
                IsDigAreaValid?.Invoke(area) == false))
                return false;
            var areaIds = new HashSet<string>(areas.Select(area => area.id), StringComparer.Ordinal);
            if (fleet.creatures == null || !Unique(fleet.creatures.Select(creature => creature?.id)))
                return false;
            var diggerIds = new HashSet<string>(fleet.creatures
                .Where(creature => creature.speciesId != FleetCreature.WhaleSpeciesId)
                .Select(creature => creature.id), StringComparer.Ordinal);
            var pickupTargets = new HashSet<string>(StringComparer.Ordinal);
            return fleet.creatures.All(creature =>
                {
                    if (string.IsNullOrWhiteSpace(creature.speciesId) || FleetSpeciesMaxLevels == null ||
                        !FleetSpeciesMaxLevels.TryGetValue(creature.speciesId, out int max) ||
                        !OwnsSpecies(economy, creature.speciesId) ||
                        creature.number < 1 || creature.id != FleetCreature.MakeId(creature.speciesId, creature.number) ||
                        creature.number > 1 && FleetSpeciesMaxLevels.ContainsKey(creature.id) ||
                        creature.state < (int)CompanionState.Held || creature.state > (int)CompanionState.ReturningToArea ||
                        !float.IsFinite(creature.yaw) || creature.position?.IsFinite == false)
                        return false;

                    if (creature.speciesId == FleetCreature.WhaleSpeciesId)
                    {
                        bool pickup = creature.whalePhase is WhalePhase.GoingToDigger or WhalePhase.Collecting;
                        return creature.level >= 1 && creature.level <= max && creature.position != null &&
                            creature.whalePhase >= WhalePhase.Waiting && creature.whalePhase <= WhalePhase.Ridden &&
                            (!creature.autoHaul || creature.level >= 4) && (!creature.autoHaulRound || creature.autoHaul) &&
                            (pickup ? diggerIds.Contains(creature.targetDiggerId) && pickupTargets.Add(creature.targetDiggerId) :
                                string.IsNullOrEmpty(creature.targetDiggerId)) &&
                            string.IsNullOrEmpty(creature.areaId) && string.IsNullOrEmpty(creature.digRegionId);
                    }

                    bool field = creature.state != (int)CompanionState.Held;
                    var phase = (CompanionState)creature.state;
                    bool areaPhase = CompanionOrders.IsAreaPhase(phase);
                    bool hasArea = !string.IsNullOrEmpty(creature.areaId) && areaIds.Contains(creature.areaId);
                    if ((areaPhase && !hasArea) || (hasArea && !areaPhase &&
                        phase is not (CompanionState.MovingToTarget or CompanionState.Digging or CompanionState.Waiting)) ||
                        (areas.Length > 0 && !string.IsNullOrEmpty(creature.areaId) && !hasArea))
                        return false;
                    if (!string.IsNullOrEmpty(creature.digRegionId) &&
                        (string.IsNullOrWhiteSpace(creature.digRegionId) || !string.IsNullOrEmpty(creature.areaId) ||
                            phase is not (CompanionState.MovingToTarget or CompanionState.Digging) ||
                            creature.digTarget?.IsFinite != true))
                        return false;
                    int level = creature.number == 1 ? SavedLevel(economy, creature.speciesId) : creature.level;
                    return level >= 1 && level <= max &&
                        (creature.number == 1 ? creature.level == 0 : level >= CompanionOrders.MinimumLevel) &&
                        (!field || level >= CompanionOrders.MinimumLevel && creature.position != null);
                });
        }

        private bool ValidCompanions(CompanionSedimentSaveData[] companions, EconomySaveData economy, FleetSaveData fleet)
        {
            // JsonUtility reads a missing block as an empty array: nothing to check.
            if (companions == null || companions.Length == 0)
                return true;
            if (!Unique(companions.Select(companion => companion?.creatureId)) || CompanionCapacities == null)
                return false;

            var extras = fleet?.creatures.Where(creature => creature.number >= FleetCreature.FirstFleetNumber(creature.speciesId))
                .ToDictionary(creature => creature.id);
            return companions.All(companion =>
            {
                FleetCreatureSaveData extra = null;
                extras?.TryGetValue(companion.creatureId, out extra);
                string speciesId = extra?.speciesId ?? companion.creatureId;
                int level = extra?.level ?? SavedLevel(economy, speciesId);
                return companion.grams > 0 && (extra != null || speciesId != FleetCreature.WhaleSpeciesId) &&
                    OwnsSpecies(economy, speciesId) &&
                    CompanionCapacities.TryGetValue((speciesId, level), out long capacity) && companion.grams <= capacity;
            });
        }

        private bool ValidEconomy(EconomySaveData economy)
        {
            if (economy == null)
                return true;

            return economy.balance >= 0 && economy.cargo != null && economy.upgrades != null &&
                economy.spawnPoints != null &&
                Unique(economy.cargo.Select(entry => entry?.id)) &&
                economy.cargo.All(entry => entry.value >= 0 && SalvageDefinitions?.Contains(entry.definitionId) == true &&
                    InventoryOnlySalvageIds?.Contains(entry.id) != true) &&
                Unique(economy.upgrades.Select(level => level?.upgradeId)) &&
                economy.upgrades.All(level => UpgradeMaxLevels != null &&
                    UpgradeMaxLevels.TryGetValue(level.upgradeId, out int max) && level.level >= 1 && level.level <= max &&
                    (level.level == 1 || GrowthOwnershipRequirements == null ||
                        !GrowthOwnershipRequirements.TryGetValue(level.upgradeId, out var ownership) ||
                        economy.upgrades.Any(other => other.upgradeId == ownership.Id && other.level >= ownership.Level))) &&
                Unique(economy.spawnPoints.Select(point => point?.pointId)) &&
                economy.spawnPoints.All(point => SpawnPoints?.Contains(point.pointId) == true && point.generation >= 0 &&
                    float.IsFinite(point.remainingSeconds) && point.remainingSeconds >= 0f);
        }

        private bool ValidExpedition(ExpeditionSaveData expedition)
        {
            if (expedition == null)
                return true;
            return expedition.pois != null && expedition.clues != null && expedition.digs != null &&
                Unique(expedition.pois.Select(point => point?.poiId)) &&
                expedition.pois.All(point => PointsOfInterest?.Contains(point.poiId) == true &&
                    point.status >= (int)PoiStatus.Located && point.status <= (int)PoiStatus.Completed) &&
                ValidIds(expedition.clues, Clues ?? new HashSet<string>()) &&
                Unique(expedition.digs.Select(dig => dig?.buriedId)) &&
                expedition.digs.All(dig => Digs?.Contains(dig.buriedId) == true && dig.progress > 0);
        }

        // Positions are only applied to known fixed salvage; here they must be finite and inside the world.
        private bool ValidPositions(SaveData save) =>
            save.salvagePositions == null || (Unique(save.salvagePositions.Select(point => point?.id)) &&
                save.salvagePositions.All(point => Math.Abs(point.x) < 5000f && Math.Abs(point.y) < 5000f &&
                    Math.Abs(point.z) < 5000f && ValidBalloon(point, save.excavationRegions)));

        private bool ValidBalloon(SalvagePositionSaveData point, ExcavationSaveData[] regions)
        {
            if (point.floating < 0 || point.floating > 2 || !float.IsFinite(point.balloonKg) || point.balloonKg < 0f)
                return false;
            // JsonUtility may write a missing optional array as an empty array.
            if (point.attachments == null || point.attachments.Length == 0)
                return point.floating == 0 || (point.balloonKg > 0f && BalloonLiftRequirements != null &&
                    BalloonLiftRequirements.TryGetValue(point.id, out float lift) && point.balloonKg >= lift);

            return point.balloonKg == 0f && SalvageSockets != null && SalvageSockets.TryGetValue(point.id, out var sockets) &&
                BalloonLiftRequirements != null && BalloonLiftRequirements.TryGetValue(point.id, out float required) &&
                SalvageAuthority.ValidAttachments(sockets, required, point.attachments, point.floating, out _) &&
                (SocketExcavationRegions == null || !SocketExcavationRegions.TryGetValue(point.id, out string regionId) ||
                    regions?.Any(region => region?.regionId == regionId && region.exposed?.Contains(point.id) == true) == true);
        }

        private bool ValidAmounts(ItemAmount[] items, int capacity) =>
            items != null && Unique(items.Select(item => item.itemId)) &&
            items.All(item => Resources.Contains(item.itemId) && item.amount > 0) &&
            items.Sum(item => (long)item.amount) <= capacity;

        private bool ValidExploration(ExplorationSaveData exploration)
        {
            if (exploration == null || !ValidIds(exploration.signals, Signals) ||
                !ValidIds(exploration.journalEntries, JournalEntries) ||
                !HasLinkedJournals(exploration.locations, LocationJournals, exploration.journalEntries) ||
                !HasLinkedJournals(exploration.findings, FindingJournals, exploration.journalEntries) ||
                exploration.cells == null ||
                exploration.cells.Any(cell => cell.regionId != RegionId || cell.depthLayer < 0) ||
                exploration.cells.Distinct().Count() != exploration.cells.Length || exploration.markers == null ||
                exploration.markers.Length > MapState.MarkerLimit)
                return false;

            var map = new MapState();
            return exploration.markers.All(marker => marker.regionId == RegionId &&
                map.TryAddMarker(marker.regionId, marker.x, marker.y, marker.z, out _));
        }

        private static bool ValidIds(string[] ids, ISet<string> known) =>
            ids != null && Unique(ids) && ids.All(known.Contains);

        private static bool HasLinkedJournals(string[] ids, IReadOnlyDictionary<string, string> links,
            string[] journal) =>
            ids != null && Unique(ids) &&
            ids.All(id => links.TryGetValue(id, out string entry) && journal.Contains(entry));

        private static bool Unique(IEnumerable<string> ids)
        {
            var seen = new HashSet<string>();
            return ids.All(id => !string.IsNullOrWhiteSpace(id) && id.Trim() == id && seen.Add(id));
        }
    }
}
