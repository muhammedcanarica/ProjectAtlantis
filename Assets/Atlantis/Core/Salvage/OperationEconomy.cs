using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Atlantis.Core
{
    public enum EconomyResult
    {
        Success, UnknownItem, NotSellable, InvalidAmount, InsufficientFunds, AlreadyOwned, RequiresPreviousLevel,
        MissingRequirement, MaxLevel, CapacityFull
    }

    public sealed class CargoEntry
    {
        public CargoEntry(string id, string definitionId, int value, bool isStoryItem)
        {
            Id = id;
            DefinitionId = definitionId;
            Value = value;
            IsStoryItem = isStoryItem;
        }

        public string Id { get; }
        public string DefinitionId { get; }
        public int Value { get; }
        public bool IsStoryItem { get; }
        public bool IsSellable => !IsStoryItem;
    }

    // Single writer for the shared operation balance, boat cargo and team upgrade levels.
    public sealed class OperationEconomy
    {
        private readonly List<CargoEntry> cargo = new();
        private readonly Dictionary<string, int> levels = new();

        public long Balance { get; private set; }
        public IReadOnlyList<CargoEntry> Cargo => cargo;
        public IReadOnlyDictionary<string, int> Levels => levels;
        public event Action Changed;

        public int SellableCount
        {
            get
            {
                int count = 0;
                foreach (CargoEntry entry in cargo)
                    if (entry.IsSellable)
                        count++;
                return count;
            }
        }

        public long SellableValue
        {
            get
            {
                long sum = 0;
                foreach (CargoEntry entry in cargo)
                    if (entry.IsSellable)
                        sum += entry.Value;
                return sum;
            }
        }

        public int Level(string upgradeId) => upgradeId != null && levels.TryGetValue(upgradeId, out int level) ? level : 1;

        public bool CreditIncome(long amount)
        {
            if (amount <= 0 || Balance > long.MaxValue - amount)
                return false;
            Balance += amount;
            Changed?.Invoke();
            return true;
        }

        internal EconomyResult TrySpendForCreature(int price, Action apply)
        {
            if (price < 0)
                return EconomyResult.InvalidAmount;
            if (Balance < price)
                return EconomyResult.InsufficientFunds;

            apply();
            Balance -= price;
            Changed?.Invoke();
            return EconomyResult.Success;
        }

#if UNITY_EDITOR || ATLANTIS_DEV
        internal bool AdjustDeveloperBalance(int amount) => CreditIncome(amount);

        internal void ClearDeveloperBalance()
        {
            if (Balance == 0)
                return;
            Balance = 0;
            Changed?.Invoke();
        }

        internal bool SetDeveloperLevel(string id, int level, int maxLevel)
        {
            if (string.IsNullOrWhiteSpace(id) || level < 1 || level > maxLevel)
                return false;
            if (level == Level(id))
                return true;
            if (level == 1)
                levels.Remove(id);
            else
                levels[id] = level;
            Changed?.Invoke();
            return true;
        }

        internal void RemoveDeveloperCargo(string id)
        {
            if (cargo.RemoveAll(entry => entry.Id == id) > 0)
                Changed?.Invoke();
        }
#endif

        public bool TryAddCargo(CargoEntry entry)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Id) || string.IsNullOrWhiteSpace(entry.DefinitionId) ||
                entry.Value < 0 || cargo.Exists(existing => existing.Id == entry.Id))
                return false;

            cargo.Add(entry);
            Changed?.Invoke();
            return true;
        }

        public EconomyResult TrySell(string cargoId, out int earned)
        {
            earned = 0;
            if (!GameplayRules.LegacySystems)
                return EconomyResult.NotSellable;
            int index = cargo.FindIndex(entry => entry.Id == cargoId);
            if (index < 0)
                return EconomyResult.UnknownItem;
            if (!cargo[index].IsSellable)
                return EconomyResult.NotSellable;

            earned = cargo[index].Value;
            Balance = checked(Balance + earned);
            cargo.RemoveAt(index);
            Changed?.Invoke();
            return EconomyResult.Success;
        }

        public long SellAllCargo()
        {
            if (!GameplayRules.LegacySystems)
                return 0;
            long earned = 0;
            foreach (CargoEntry entry in cargo)
                if (entry.IsSellable)
                    earned = checked(earned + entry.Value);
            if (earned == 0 && SellableCount == 0)
                return 0;

            Balance = checked(Balance + earned);
            cargo.RemoveAll(entry => entry.IsSellable);
            Changed?.Invoke();
            return earned;
        }

        // Small salvage in the diver's bag (coins, scrap) is sold straight from the bag, then from the camp bank.
        public EconomyResult TrySellResource(InventoryState inventory, string itemId, int amount, int unitPrice,
            out long earned)
        {
            earned = 0;
            if (!GameplayRules.LegacySystems)
                return EconomyResult.NotSellable;
            if (inventory == null || string.IsNullOrWhiteSpace(itemId))
                return EconomyResult.UnknownItem;
            if (amount <= 0 || unitPrice < 0)
                return EconomyResult.InvalidAmount;

            int fromBag = Math.Min(inventory.Bag.Count(itemId), amount);
            if ((long)fromBag + inventory.Bank.Count(itemId) < amount)
                return EconomyResult.InvalidAmount;

            earned = checked((long)unitPrice * amount);
            Balance = checked(Balance + earned);
            inventory.Bag.Remove(itemId, fromBag);
            inventory.Bank.Remove(itemId, amount - fromBag);
            Changed?.Invoke();
            return EconomyResult.Success;
        }

        // Levels start at 1 (starting gear). Only the next level can be bought, and only once.
        public EconomyResult TryPurchase(string upgradeId, int targetLevel, int maxLevel, long price,
            string requiredUpgradeId = null, int requiredLevel = 0, int equivalentLevel = 1)
        {
            if (string.IsNullOrWhiteSpace(upgradeId))
                return EconomyResult.UnknownItem;
            if (price < 0 || maxLevel < 1)
                return EconomyResult.InvalidAmount;

            int current = Math.Max(Level(upgradeId), equivalentLevel);
            if (targetLevel <= current)
                return EconomyResult.AlreadyOwned;
            if (current >= maxLevel || targetLevel > maxLevel)
                return EconomyResult.MaxLevel;
            if (targetLevel != current + 1)
                return EconomyResult.RequiresPreviousLevel;
            if (!string.IsNullOrEmpty(requiredUpgradeId) && Level(requiredUpgradeId) < requiredLevel)
                return EconomyResult.MissingRequirement;
            if (Balance < price)
                return EconomyResult.InsufficientFunds;

            Balance -= price;
            levels[upgradeId] = targetLevel;
            Changed?.Invoke();
            return EconomyResult.Success;
        }

        public EconomySaveData ToSaveData(SpawnPointSaveData[] spawnPoints)
        {
            var savedCargo = new CargoSaveData[cargo.Count];
            for (int i = 0; i < cargo.Count; i++)
                savedCargo[i] = new CargoSaveData
                {
                    id = cargo[i].Id, definitionId = cargo[i].DefinitionId, value = cargo[i].Value,
                    storyItem = cargo[i].IsStoryItem
                };

            var savedLevels = new List<UpgradeLevelSaveData>();
            foreach (var level in levels)
                savedLevels.Add(new UpgradeLevelSaveData { upgradeId = level.Key, level = level.Value });

            return new EconomySaveData
            {
                balance = Balance,
                cargo = savedCargo,
                upgrades = savedLevels.ToArray(),
                spawnPoints = spawnPoints ?? Array.Empty<SpawnPointSaveData>()
            };
        }

        // Replaces the whole state; the save validator has already checked ranges and ids.
        public void Restore(EconomySaveData data)
        {
            cargo.Clear();
            levels.Clear();
            Balance = data == null ? 0 : Math.Max(0, data.balance);
            if (data?.cargo != null)
                foreach (CargoSaveData entry in data.cargo)
                    TryAddCargoSilently(new CargoEntry(entry.id, entry.definitionId, entry.value, entry.storyItem));
            if (data?.upgrades != null)
                foreach (UpgradeLevelSaveData level in data.upgrades)
                    if (!string.IsNullOrWhiteSpace(level.upgradeId) && level.level > 1)
                        levels[level.upgradeId] = level.level;
            Changed?.Invoke();
        }

        private void TryAddCargoSilently(CargoEntry entry)
        {
            if (!string.IsNullOrWhiteSpace(entry.Id) && entry.Value >= 0 && !cargo.Exists(existing => existing.Id == entry.Id))
                cargo.Add(entry);
        }
    }

    [Serializable, DataContract]
    public sealed class EconomySaveData
    {
        [DataMember(IsRequired = true)]
        public long balance;
        [DataMember(IsRequired = true)]
        public CargoSaveData[] cargo;
        [DataMember(IsRequired = true)]
        public UpgradeLevelSaveData[] upgrades;
        [DataMember(IsRequired = true)]
        public SpawnPointSaveData[] spawnPoints;
    }

    [Serializable, DataContract]
    public sealed class CargoSaveData
    {
        [DataMember(IsRequired = true)]
        public string id;
        [DataMember(IsRequired = true)]
        public string definitionId;
        [DataMember(IsRequired = true)]
        public int value;
        [DataMember(IsRequired = true)]
        public bool storyItem;
    }

    [Serializable, DataContract]
    public sealed class UpgradeLevelSaveData
    {
        [DataMember(IsRequired = true)]
        public string upgradeId;
        [DataMember(IsRequired = true)]
        public int level;
    }

    [Serializable, DataContract]
    public sealed class SpawnPointSaveData
    {
        [DataMember(EmitDefaultValue = false)]
        public int seed;
        [DataMember(IsRequired = true)]
        public string pointId;
        [DataMember(IsRequired = true)]
        public int generation;
        [DataMember(IsRequired = true)]
        public bool active;
        [DataMember(IsRequired = true)]
        public float remainingSeconds;
    }
}
