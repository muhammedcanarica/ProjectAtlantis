using System.Collections.Generic;

namespace Atlantis.Core
{
    public sealed class CreatureState
    {
        public CreatureState(string id) => Id = id;

        public string Id { get; }
        public string OwnerId { get; private set; }
        public HashSet<string> Equipped { get; } = new();
        public bool IsBonded => OwnerId != null;

        public void Bond(string ownerId)
        {
            if (!IsBonded && !string.IsNullOrWhiteSpace(ownerId))
                OwnerId = ownerId;
        }

        public bool TryEquip(string itemId, ICollection<string> ownerEquipment) =>
            IsBonded && !string.IsNullOrWhiteSpace(itemId) && ownerEquipment != null &&
            ownerEquipment.Contains(itemId) && Equipped.Add(itemId);
    }
}
