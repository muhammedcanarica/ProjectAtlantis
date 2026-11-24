using System;

namespace Atlantis.Core
{
    [Serializable]
    public struct ItemAmount
    {
        public string itemId;
        public int amount;

        public ItemAmount(string itemId, int amount)
        {
            this.itemId = itemId;
            this.amount = amount;
        }
    }
}
