using System;
using Atlantis.Persistence;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Atlantis.Player.Editor
{
    public static class PrototypeCoralGardensBuilder
    {
        private const string ScenePath = "Assets/Atlantis/Scenes/Prototype_CoralGardens.unity";
        private const string PlayerPath = "Assets/Atlantis/Player/Player.prefab";
        private const string MarkerFolder = "Assets/Atlantis/Content/Placeholder";
        private const string WorldFolder = UnderwaterAtmosphereSetup.WorldFolder;

        [MenuItem("Atlantis/Build Prototype_CoralGardens Scene")]
        private static void BuildFromMenu() => Build(confirm: true);

        public static void Build(bool confirm)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Build Prototype_CoralGardens in Edit Mode with Prefab Mode closed.");

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene openScene = SceneManager.GetSceneAt(i);
                if (openScene.isDirty)
                    throw new InvalidOperationException($"Save the modified scene '{openScene.name}' before rebuilding.");
            }

            if (confirm && !EditorUtility.DisplayDialog("Build Prototype_CoralGardens Scene",
                    "This will replace the contents of Prototype_CoralGardens.", "Rebuild", "Cancel"))
                return;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
            if (prefab == null || !prefab.TryGetComponent(out PlayerVitals playerVitals) ||
                prefab.GetComponentInChildren<Camera>() == null)
                throw new InvalidOperationException($"Expected PlayerVitals and a camera on {PlayerPath}.");

            using var serializedVitals = new SerializedObject(playerVitals);
            var vitals = serializedVitals.FindProperty("profile").objectReferenceValue as VitalsProfile;
            if (vitals == null || vitals.settings == null)
                throw new InvalidOperationException($"Missing vitals settings on {PlayerPath}.");

            var campMarker = AssetDatabase.LoadAssetAtPath<Material>($"{MarkerFolder}/Traversal_MarkerA.mat");
            var refillMarker = AssetDatabase.LoadAssetAtPath<Material>($"{MarkerFolder}/Traversal_MarkerB.mat");
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (campMarker == null || refillMarker == null || lit == null)
                throw new InvalidOperationException("Missing URP Lit or the existing refill marker materials.");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            UnderwaterAtmosphereSetup.EnsureWorldFolder();
            float surfaceY = vitals.settings.waterSurfaceY;
            BuildSeabed(surfaceY, lit);

            Vector3 campPosition = new(0f, surfaceY - 12.5f, -10f);
            RefillZone camp = TestTraversalSceneBuilder.BuildRefillStation("Camp", campPosition, campMarker, isCamp: true);
            TestTraversalSceneBuilder.BuildRefillStation("Refill Station", new Vector3(7f, surfaceY - 17f, 22f), refillMarker);
            GameObject player = TestTraversalSceneBuilder.SpawnPlayer(prefab, scene, camp.RespawnPoint, campPosition);
            UnderwaterAtmosphereSetup.Build(player.GetComponentInChildren<Camera>(), vitals);

            // The traversal fixture already uses the default world ID and different checkpoints.
            var saveManager = new GameObject("Save Manager").AddComponent<SaveManager>();
            using var serializedSave = new SerializedObject(saveManager);
            serializedSave.FindProperty("worldId").stringValue = "world.prototype_coral_gardens_atmosphere";
            serializedSave.ApplyModifiedPropertiesWithoutUndo();

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException($"Could not save {ScenePath}.");

            Debug.Log($"Built {ScenePath} using {PlayerPath}.");
        }

        private static void BuildSeabed(float surfaceY, Shader lit)
        {
            const string meshPath = WorldFolder + "/CoralGardens_Seabed.asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            bool created = mesh == null;
            if (created)
                mesh = new Mesh { name = "Coral Gardens Seabed" };
            RegenerateSeabed(mesh);
            if (created)
                AssetDatabase.CreateAsset(mesh, meshPath);
            else
            {
                EditorUtility.SetDirty(mesh);
                AssetDatabase.SaveAssetIfDirty(mesh);
            }

            const string materialPath = WorldFolder + "/CoralGardens_Seabed.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(lit) { color = new Color(0.43f, 0.53f, 0.44f) };
                material.SetFloat("_Smoothness", 0.12f);
                AssetDatabase.CreateAsset(material, materialPath);
            }

            var seabed = new GameObject("Temporary Sloping Seabed");
            seabed.transform.position = Vector3.up * surfaceY;
            seabed.AddComponent<MeshFilter>().sharedMesh = mesh;
            seabed.AddComponent<MeshRenderer>().sharedMaterial = material;
            seabed.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        private static void RegenerateSeabed(Mesh mesh)
        {
            float[] zPositions = { -45f, -24f, -10f, 12f, 28f, 72f, 117f, 160f };
            float[] depths = { 2f, 10f, 15f, 19f, 22f, 72f, 150f, 150f };
            const int columns = 9;
            var vertices = new Vector3[zPositions.Length * columns];
            var triangles = new int[(zPositions.Length - 1) * (columns - 1) * 6];
            int triangle = 0;
            for (int row = 0; row < zPositions.Length; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    int index = row * columns + column;
                    float x = (column - 4) * 16f;
                    float variation = row < 6 ? 1.7f * Mathf.Sin(column * 1.8f + row * 0.7f) : 0f;
                    float z = zPositions[row] + (row > 3 ? 4f * Mathf.Sin(column * 1.5f) : 0f);
                    vertices[index] = new Vector3(x, -depths[row] + variation, z);
                    if (row == zPositions.Length - 1 || column == columns - 1)
                        continue;

                    triangles[triangle++] = index;
                    triangles[triangle++] = index + columns;
                    triangles[triangle++] = index + 1;
                    triangles[triangle++] = index + 1;
                    triangles[triangle++] = index + columns;
                    triangles[triangle++] = index + columns + 1;
                }
            }

            mesh.Clear(keepVertexLayout: false);
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }
    }
}
