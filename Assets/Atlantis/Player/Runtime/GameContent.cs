using UnityEngine;

namespace Atlantis.Player
{
    public sealed class GameContent : ScriptableObject
    {
        public ItemDefinition[] items;
        public RecipeDefinition[] recipes;

        public ItemDefinition FindItem(string id)
        {
            if (items != null)
                foreach (ItemDefinition item in items)
                    if (item != null && item.id == id)
                        return item;

            return null;
        }

        public string DisplayName(string id)
        {
            ItemDefinition item = FindItem(id);
            return item != null ? item.displayName : id;
        }
    }
}
