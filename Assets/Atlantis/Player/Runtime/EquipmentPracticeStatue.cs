using UnityEngine;

namespace Atlantis.Player
{
    public sealed class EquipmentPracticeStatue : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly Color Coated = new(0.48f, 0.32f, 0.16f);
        private static readonly Color Clean = new(0.12f, 0.72f, 0.64f);

        [SerializeField] private ExcavationSite patch;
        [SerializeField] private Renderer[] sections;
        private MaterialPropertyBlock color;

        public ExcavationSite Patch => patch;
        public int CleanSections { get; private set; }
        public int SectionCount => sections.Length;
        public event System.Action Cleaned;

        public void Configure(ExcavationSite site, Renderer[] parts)
        {
            patch = site;
            sections = parts;
        }

        private void OnEnable()
        {
            color ??= new MaterialPropertyBlock();
            patch.ChunksRebuilt += Refresh;
            Refresh();
        }

        private void OnDisable() => patch.ChunksRebuilt -= Refresh;

        private void Refresh()
        {
            bool wasClean = CleanSections == SectionCount;
            CleanSections = 0;
            foreach (Renderer section in sections)
            {
                if (!patch.TryGroundHeight(section.transform.position, out float ground))
                    continue;
                float cleared = Mathf.Clamp01((patch.transform.position.y - ground) / 0.03f);
                if (cleared >= 0.95f)
                    CleanSections++;
                color.SetColor(BaseColor, Color.Lerp(Coated, Clean, cleared));
                section.SetPropertyBlock(color);
            }
            if (!wasClean && CleanSections == SectionCount)
                Cleaned?.Invoke();
        }
    }
}
