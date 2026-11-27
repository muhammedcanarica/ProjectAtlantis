using System.Collections.Generic;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    // Brightens whatever the interactor currently targets. The interactor's ray already stops at the first solid
    // collider and only finds active objects, so nothing behind rock or still buried can light up. A prompt that
    // says the action is not possible yet tints the object amber instead.
    [RequireComponent(typeof(PlayerInteractor))]
    public sealed class InteractionHighlight : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly string[] BlockedWords = { "Yetersiz", "gerekli", "Önce", "başka dalgıçta", "metal dedektörüyle" };

        private readonly List<Renderer> lit = new();
        private PlayerInteractor interactor;
        private MaterialPropertyBlock block;
        private Component target;
        private bool blocked;

        private void Awake()
        {
            interactor = GetComponent<PlayerInteractor>();
            block = new MaterialPropertyBlock();
        }

        private void OnDisable() => Clear();

        private void LateUpdate()
        {
            var current = interactor.Current as Component;
            string prompt = current != null ? interactor.CurrentPrompt : null;
            bool isBlocked = prompt != null && IsBlocked(prompt);
            if (current == target && isBlocked == blocked)
                return;

            Clear();
            target = current;
            blocked = isBlocked;
            if (target == null || string.IsNullOrEmpty(prompt))
                return;

            foreach (MeshRenderer renderer in target.GetComponentsInChildren<MeshRenderer>())
            {
                if (renderer.GetComponent<TextMesh>() != null)
                    continue;
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || !materials[i].HasProperty(BaseColor))
                        continue;
                    Color color = materials[i].GetColor(BaseColor);
                    Color tinted = blocked
                        ? Color.Lerp(color, new Color(1f, 0.55f, 0.2f), 0.45f)
                        : new Color(color.r * 1.35f + 0.06f, color.g * 1.35f + 0.08f, color.b * 1.35f + 0.08f, color.a);
                    renderer.GetPropertyBlock(block, i);
                    block.SetColor(BaseColor, tinted);
                    renderer.SetPropertyBlock(block, i);
                }
                lit.Add(renderer);
            }
        }

        private static bool IsBlocked(string prompt)
        {
            foreach (string word in BlockedWords)
                if (prompt.Contains(word))
                    return true;
            return false;
        }

        private void Clear()
        {
            foreach (Renderer renderer in lit)
                if (renderer != null)
                    for (int i = 0; i < renderer.sharedMaterials.Length; i++)
                        renderer.SetPropertyBlock(null, i);
            lit.Clear();
            target = null;
        }
    }
}
