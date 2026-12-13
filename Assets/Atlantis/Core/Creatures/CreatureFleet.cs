using System;
using System.Collections.Generic;
using System.Globalization;

namespace Atlantis.Core
{
    public enum CreatureRole { Digger, Hauler }
    public enum WhalePhase { Waiting, Following, Recalling, GoingToDigger, Collecting, GoingToShip, Delivering, Ridden }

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
        public const string WhaleSpeciesId = "creature.whale";
        public bool IsPrimary => Number == 1 && SpeciesId != WhaleSpeciesId;
        public int ExtraLevel { get; internal set; }

        public int ResolveLevel(OperationEconomy economy) => IsPrimary ? economy?.Level(SpeciesId) ?? 1 : ExtraLevel;
        public string DisplayName(string speciesName) => IsPrimary ? speciesName : $"{speciesName} {Number}";
        public static FleetCreature Primary(string speciesId) => new(speciesId, 1, 0);
        public static int FirstFleetNumber(string speciesId) => speciesId == WhaleSpeciesId ? 1 : 2;
        public static string MakeId(string speciesId, int number) => number == 1 && speciesId != WhaleSpeciesId ? speciesId :
            speciesId + "." + number.ToString(CultureInfo.InvariantCulture);
    }

    public sealed class HaulReservations<TDigger, TWhale>
    {
        private readonly Dictionary<TDigger, TWhale> reservations = new();

        public bool TryReserve(TDigger digger, TWhale whale) => reservations.TryAdd(digger, whale);
        public bool TryGet(TDigger digger, out TWhale whale) => reservations.TryGetValue(digger, out whale);
        public bool Cancel(TDigger digger, out TWhale whale) => reservations.Remove(digger, out whale);

        public void Release(TDigger digger, TWhale whale)
        {
            if (TryGet(digger, out var reserved) && EqualityComparer<TWhale>.Default.Equals(reserved, whale))
                reservations.Remove(digger);
        }

        public void Clear() => reservations.Clear();

        public static bool PreferTarget(bool prioritizeFill, float fill, float distance, float bestFill, float bestDistance) =>
            prioritizeFill && fill != bestFill ? fill > bestFill : distance < bestDistance;
    }

    // Primary creatures use the economy's progression. The fleet owns the purchased extras.
    public sealed class CreatureFleet
    {
        private readonly Dictionary<string, FleetCreature> extras = new(StringComparer.Ordinal);
        public IEnumerable<FleetCreature> Extras => extras.Values;
        public FleetCreature Get(string id) => id != null && extras.TryGetValue(id, out var creature) ? creature : null;

        public int NextNumber(string speciesId)
        {
            int last = FleetCreature.FirstFleetNumber(speciesId) - 1;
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

            int initialLevel = speciesId == FleetCreature.WhaleSpeciesId ? 1 : CompanionOrders.MinimumLevel;
            var creature = new FleetCreature(speciesId, number, initialLevel);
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
                if (entry.number >= FleetCreature.FirstFleetNumber(entry.speciesId))
                {
                    var creature = new FleetCreature(entry.speciesId, entry.number, entry.level);
                    extras.Add(creature.Id, creature);
                }
        }
    }
}
