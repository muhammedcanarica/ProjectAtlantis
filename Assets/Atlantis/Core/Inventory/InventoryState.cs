using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Atlantis.Core
{
    public enum HarvestResult { Success, Partial, BagFull, NodeEmpty, ToolTooLow }

    public readonly struct HarvestOutcome
    {
        public HarvestOutcome(HarvestResult result, int accepted = 0)
        {
            Result = result;
            Accepted = accepted;
        }

        public HarvestResult Result { get; }
        public int Accepted { get; }
    }

    public enum CraftResult { Success, AlreadyOwned, MissingPlan, InsufficientResources }

    public sealed class InventoryState
    {
        private readonly Dictionary<string, int> atRisk = new();

        public InventoryState(int bagCapacity, int toolTier = 1)
        {
            Bag = new ResourceStore(bagCapacity);
            Bag.Removed += ReduceRisk;
            AtRisk = new ReadOnlyDictionary<string, int>(atRisk);
            ToolTier = toolTier;
        }

        public ResourceStore Bag { get; }
        public ResourceStore Bank { get; } = new(int.MaxValue);
        public IReadOnlyDictionary<string, int> AtRisk { get; }
        public HashSet<string> Equipment { get; } = new();
        public HashSet<string> Plans { get; } = new();
        public int ToolTier { get; set; }

        public HarvestOutcome Harvest(string itemId, ref int nodeStock, int requiredToolTier)
        {
            ResourceStore.ValidateId(itemId);
            if (ToolTier < requiredToolTier)
                return new HarvestOutcome(HarvestResult.ToolTooLow);
            if (nodeStock <= 0)
                return new HarvestOutcome(HarvestResult.NodeEmpty);

            int accepted = Bag.TryAdd(itemId, nodeStock);
            if (accepted == 0)
                return new HarvestOutcome(HarvestResult.BagFull);

            nodeStock -= accepted;
            AddRisk(itemId, accepted);
            return new HarvestOutcome(nodeStock == 0 ? HarvestResult.Success : HarvestResult.Partial, accepted);
        }

        public CraftResult TryCraft(string outputId, IReadOnlyList<ItemAmount> costs, string requiredPlanId)
        {
            ResourceStore.ValidateId(outputId);
            if (Equipment.Contains(outputId))
                return CraftResult.AlreadyOwned;
            if (!string.IsNullOrEmpty(requiredPlanId) && !Plans.Contains(requiredPlanId))
                return CraftResult.MissingPlan;

            var totals = new Dictionary<string, long>();
            foreach (ItemAmount cost in costs)
            {
                ResourceStore.ValidateId(cost.itemId);
                if (cost.amount <= 0)
                    throw new ArgumentException("Crafting costs must be positive.", nameof(costs));

                totals.TryGetValue(cost.itemId, out long previous);
                long required = previous + cost.amount;
                if (required > (long)Bag.Count(cost.itemId) + Bank.Count(cost.itemId))
                    return CraftResult.InsufficientResources;

                totals[cost.itemId] = required;
            }

            foreach (var cost in totals)
            {
                int fromBag = (int)Math.Min(Bag.Count(cost.Key), cost.Value);
                // Bag removals consume at-risk units first.
                Bag.Remove(cost.Key, fromBag);
                Bank.Remove(cost.Key, (int)(cost.Value - fromBag));
            }

            Equipment.Add(outputId);
            return CraftResult.Success;
        }

        public int DepositAllToBank() =>
            Bag.Total <= Bank.Capacity - Bank.Total ? Transfer(Bag, Bank) : 0;

        public void ClearAtRisk() => atRisk.Clear();

        public static InventoryState FromSaveData(PlayerSaveData player, ItemAmount[] campBank)
        {
            var state = new InventoryState(player.bagCapacity, player.toolTier);
            foreach (ItemAmount item in player.bag)
                state.Bag.TryAdd(item.itemId, item.amount);
            foreach (ItemAmount item in player.atRisk)
                state.AddRisk(item.itemId, item.amount);
            foreach (ItemAmount item in campBank)
                state.Bank.TryAdd(item.itemId, item.amount);
            state.Equipment.UnionWith(player.equipment);
            state.Plans.UnionWith(player.plans);
            return state;
        }

        public IReadOnlyDictionary<string, int> TakeAtRisk()
        {
            var dropped = new Dictionary<string, int>(atRisk);
            foreach (var item in dropped)
                Bag.Remove(item.Key, item.Value);

            return dropped;
        }

        public int TakeFrom(ResourceStore source) => Transfer(source, Bag);

        public bool AddPlan(string planId)
        {
            ResourceStore.ValidateId(planId);
            return Plans.Add(planId);
        }

        private int Transfer(ResourceStore source, ResourceStore destination)
        {
            if (ReferenceEquals(source, destination) || destination.Total >= destination.Capacity)
                return 0;

            int transferred = 0;
            foreach (var item in new List<KeyValuePair<string, int>>(source.Items))
            {
                int accepted = destination.TryAdd(item.Key, item.Value);
                source.Remove(item.Key, accepted);
                transferred += accepted;
                if (destination == Bag)
                    AddRisk(item.Key, accepted);
                if (destination.Total == destination.Capacity)
                    break;
            }

            return transferred;
        }

        private void AddRisk(string id, int amount)
        {
            atRisk.TryGetValue(id, out int count);
            atRisk[id] = count + amount;
        }

        private void ReduceRisk(string id, int amount)
        {
            if (!atRisk.TryGetValue(id, out int count))
                return;

            if (amount >= count)
                atRisk.Remove(id);
            else
                atRisk[id] = count - amount;
        }
    }
}
