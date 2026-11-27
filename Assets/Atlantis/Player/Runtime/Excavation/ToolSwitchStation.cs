using UnityEngine;

namespace Atlantis.Player
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class ToolSwitchStation : MonoBehaviour, IInteractable
    {
        public string GetPrompt(PlayerInventory inventory) => "Kazı aletini değiştir";

        public void Interact(PlayerInventory inventory)
        {
            if (inventory != null && inventory.TryGetComponent(out ExcavationTool tool) && tool.SwitchTool())
                inventory.Report($"Etkin alet: {tool.ActiveTool.displayName}");
        }
    }
}
