using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Atlantis.Core
{
    public sealed class ResourceStore
    {
        private readonly Dictionary<string, int> items = new();
        private int capacity;

        public ResourceStore(int capacity)
        {
            Capacity = capacity;
            Items = new ReadOnlyDictionary<string, int>(items);
        }

        public int Capacity
        {
            get => capacity;
            set
            {
                if (value < 0)
                    throw new ArgumentOutOfRangeException(nameof(value));

                capacity = value;
            }
        }

        public int Total { get; private set; }
        public IReadOnlyDictionary<string, int> Items { get; }

        internal event Action<string, int> Removed;

        public int Count(string id)
        {
            ValidateId(id);
            return items.TryGetValue(id, out int count) ? count : 0;
        }

        public int TryAdd(string id, int amount)
        {
            int current = Count(id);
            int accepted = Math.Min(amount, Capacity - Total);
            if (accepted <= 0)
                return 0;

            items[id] = current + accepted;
            Total += accepted;
            return accepted;
        }

        public bool Remove(string id, int amount)
        {
            int count = Count(id);
            if (amount <= 0 || amount > count)
                return false;

            if (count == amount)
                items.Remove(id);
            else
                items[id] = count - amount;

            Total -= amount;
            Removed?.Invoke(id, amount);
            return true;
        }

        internal static void ValidateId(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("An item ID is required.", nameof(id));
        }
    }
}
