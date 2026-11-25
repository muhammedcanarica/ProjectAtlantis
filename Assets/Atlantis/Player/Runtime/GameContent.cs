using UnityEngine;

namespace Atlantis.Player
{
    [System.Serializable]
    public sealed class JournalEntry
    {
        public string id;
        public string title;
        [TextArea] public string text;
    }

    public sealed class GameContent : ScriptableObject
    {
        public ItemDefinition[] items;
        public RecipeDefinition[] recipes;
        public JournalEntry[] journalEntries;

        public JournalEntry FindJournalEntry(string id)
        {
            if (journalEntries != null)
                foreach (JournalEntry entry in journalEntries)
                    if (entry != null && entry.id == id)
                        return entry;

            return null;
        }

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
