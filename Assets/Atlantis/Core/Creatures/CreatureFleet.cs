using System;
using System.Collections.Generic;
using System.Globalization;

namespace Atlantis.Core
{
    public enum CreatureRole { Digger, Hauler }

    public sealed class FleetCreature
    {
        internal FleetCreature(string speciesId, int number, int extraLevel)
        {
            SpeciesId = speciesId;
            Number = number;
            Id = MakeId(speciesId, number);
            ExtraLevel = extraLevel;
        }

        public string Id { get; }
        public string SpeciesId { get; }
        public int Number { get; }
        public bool IsPrimary => Number == 1;
        public int ExtraLevel { get; internal set; }

        public int ResolveLevel(OperationEconomy economy) => IsPrimary ? economy?.Level(SpeciesId) ?? 1 : ExtraLevel;
        public string DisplayName(string speciesName) => IsPrimary ? speciesName : $"{speciesName} {Number}";
        public static FleetCreature Primary(string speciesId) => new(speciesId, 1, 0);
        public static string MakeId(string speciesId, int number) => number == 1 ? speciesId :
            speciesId + "." + number.ToString(CultureInfo.InvariantCulture);
    }

    // Primary creatures use the economy's progression. The fleet owns the purchased extras.
    public sealed class CreatureFleet
    {
        private readonly Dictionary<string, FleetCreature> extras = new(StringComparer.Ordinal);
        public IEnumerable<FleetCreature> Extras => extras.Values;
        public FleetCreature Get(string id) => id != null && extras.TryGetValue(id, out var creature) ? creature : null;

        public int NextNumber(string speciesId)
        {
            int last = 1;
            foreach (var creature in extras.Values)
                if (creature.SpeciesId == speciesId)
                    last = Math.Max(last, creature.Number);
            return last == int.MaxValue ? 0 : last + 1;
        }

        // The offer includes its number, so retrying that offer cannot purchase a second creature.
        public EconomyResult TryBuy(OperationEconomy economy, string speciesId, int number, int price)
        {
            if (economy == null || string.IsNullOrWhiteSpace(speciesId))
                return EconomyResult.UnknownItem;
            int next = NextNumber(speciesId);
            if (next == 0)
                return EconomyResult.MaxLevel;
            if (number < next)
                return EconomyResult.AlreadyOwned;
            if (number != next)
                return EconomyResult.InvalidAmount;

            var creature = new FleetCreature(speciesId, number, CompanionOrders.MinimumLevel);
            return economy.TrySpendForCreature(price, () => extras.Add(creature.Id, creature));
        }

        public EconomyResult TryUpgrade(OperationEconomy economy, string id, int targetLevel, int maxLevel, int price)
        {
            var creature = Get(id);
            if (economy == null || creature == null)
                return EconomyResult.UnknownItem;
            if (targetLevel <= creature.ExtraLevel)
                return EconomyResult.AlreadyOwned;
            if (targetLevel > maxLevel)
                return EconomyResult.MaxLevel;
            if (targetLevel != creature.ExtraLevel + 1)
                return EconomyResult.RequiresPreviousLevel;
            return economy.TrySpendForCreature(price, () => creature.ExtraLevel = targetLevel);
        }

        public void Restore(FleetCreatureSaveData[] saved)
        {
            extras.Clear();
            foreach (var entry in saved ?? Array.Empty<FleetCreatureSaveData>())
                if (entry.number > 1)
                {
                    var creature = new FleetCreature(entry.speciesId, entry.number, entry.level);
                    extras.Add(creature.Id, creature);
                }
        }
    }
}
