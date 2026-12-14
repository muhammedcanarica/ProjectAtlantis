using System;
using UnityEditor;
using UnityEngine;

namespace Atlantis.Player.Editor
{
    // ATL-C04: creates the ship growth track from the Blender ship models and links it to GameContent.
    public static class ShipSetup
    {
        public const string ShipGrowthPath = "Assets/Atlantis/Content/Data/Ships/ShipGrowth.asset";
        private const string ModelFolder = "Assets/Atlantis/Content/Ships";

        [MenuItem("Atlantis/Setup Ships")]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Set up ships in Edit Mode.");
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(EquipmentIconBaker.ContentPath) ??
                throw new InvalidOperationException($"Missing {EquipmentIconBaker.ContentPath}.");

            var ship = AssetDatabase.LoadAssetAtPath<ShipGrowthDefinition>(ShipGrowthPath);
            if (ship == null)
            {
                // Draft names, capacities and prices (GDD §05); balance them in the asset.
                ship = ScriptableObject.CreateInstance<ShipGrowthDefinition>();
                ship.levels = new[]
                {
                    Level("Küçük Tekne", 0, 3),
                    Level("Balıkçı Teknesi", 12000, 8),
                    Level("Araştırma Gemisi", 40000, 16),
                    Level("Okyanus Gemisi", 120000, 32),
                    Level("Atlantis Sefer Gemisi", 300000, 64)
                };
                if (!AssetDatabase.IsValidFolder("Assets/Atlantis/Content/Data/Ships"))
                    AssetDatabase.CreateFolder("Assets/Atlantis/Content/Data", "Ships");
                AssetDatabase.CreateAsset(ship, ShipGrowthPath);
            }
            for (int level = 1; level <= ship.MaxLevel; level++)
                ship.At(level).prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/Ship_L{level}.fbx") ??
                    throw new InvalidOperationException($"Missing {ModelFolder}/Ship_L{level}.fbx.");
            EditorUtility.SetDirty(ship);
            AssetDatabase.SaveAssetIfDirty(ship);
            if (content.ship != ship)
            {
                content.ship = ship;
                EditorUtility.SetDirty(content);
                AssetDatabase.SaveAssetIfDirty(content);
            }
            Debug.Log("Ship growth is ready for icon baking.", ship);

            static ShipGrowthLevel Level(string name, int price, int capacity) =>
                new() { name = name, price = price, fleetCapacity = capacity };
        }
    }
}
