using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [CreateAssetMenu(menuName = "Atlantis/Sediment/Boat")]
    public sealed class BoatSedimentDefinition : ScriptableObject
    {
        public SedimentRegionDefinition defaultRegion;
        public SedimentRegionDefinition[] otherRegions;
        public EquipmentUpgradeDefinition equipment;
        public Material deliveryShellMaterial;
        public Material worldLabelMaterial;
        [Min(1)] public int playerLitres;
        [Min(1)] public int storeLitres;
        [Min(1)] public int pricePerLitre;
        [Min(1f)] public float minDigAreaSize = DigArea.DefaultMinSize;
        [Min(1f)] public float maxDigAreaSize = DigArea.DefaultMaxSize;
        [Min(1f)] public float defaultDigAreaSize = DigArea.DefaultSize;
        [Min(0.5f)] public float digAreaCellSpacing = DigArea.DefaultSpacing;
        [Min(0.1f)] public float sieveSeconds;
        [Min(0.1f)] public float sluiceSeconds;

        internal void ApplyWorldLabelMaterial(TextMesh label)
        {
            if (worldLabelMaterial == null)
                return;
            var renderer = label.GetComponent<Renderer>();
            renderer.sharedMaterial = worldLabelMaterial;
            Texture atlas = label.font.material.mainTexture;
            if (atlas == null)
                return;
            var properties = new MaterialPropertyBlock();
            properties.SetTexture("_MainTex", atlas);
            renderer.SetPropertyBlock(properties);
        }
    }
}
