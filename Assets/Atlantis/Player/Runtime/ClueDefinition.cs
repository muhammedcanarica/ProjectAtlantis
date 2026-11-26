using UnityEngine;

namespace Atlantis.Player
{
    // One Atlantis clue. Story items are never items in the bag: finding one writes it to the team's log, so it
    // cannot be sold, dropped on death, duplicated or found twice.
    [CreateAssetMenu(menuName = "Atlantis/Atlantis Clue")]
    public sealed class ClueDefinition : ScriptableObject
    {
        public string id;
        public string title;
        [TextArea(3, 8)] public string description;
        public ClueDefinition[] requiredClues;
        public PointOfInterestDefinition[] unlocks;
    }
}
