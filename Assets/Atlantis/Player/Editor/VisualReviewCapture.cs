using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Atlantis.Player.Editor
{
    // Play-mode helper for before/after visual reviews: renders the player camera from fixed poses so the same
    // views can be compared across versions. Output goes outside version control (Builds/Reports/...).
    public static class VisualReviewCapture
    {
        public static readonly (string Name, Vector3 Eye, float Yaw, float Pitch)[] Poses =
        {
            ("01_start", new Vector3(-36f, -10.4f, -62f), 180f, 8f),
            ("02_seabed_loot", new Vector3(-40f, -11.5f, -63f), 200f, 32f),
            ("05_boat_from_below", new Vector3(-30f, -9f, -66f), 180f, -38f),
            ("06_stations", new Vector3(-23.5f, -2.2f, -76f), -90f, 4f),
            ("07_merchant_exterior", new Vector3(64.7f, -12.5f, -83.7f), -55f, 10f),
            ("08_merchant_interior", new Vector3(41f, -14f, -73f), 40f, 28f),
            ("09_research_vessel", new Vector3(80f, -6.5f, -50f), 0f, 14f),
            ("10_ruins", new Vector3(-80f, -15.5f, 46f), 0f, 14f),
            ("11_buried_cache", new Vector3(-85f, -11.5f, -52f), 0f, 30f),
            ("13_surface_from_below", new Vector3(-20f, -6f, -40f), 0f, -62f),
        };

        public static string RenderAll(string folder, int width = 1600, int height = 900)
        {
            Directory.CreateDirectory(folder);
            foreach (var pose in Poses)
                Render(folder, pose.Name, pose.Eye, pose.Yaw, pose.Pitch, width, height);
            return $"{Poses.Length} views in {folder}";
        }

        // Places the player so the camera sits at `eye`, aims it, refreshes the atmosphere and renders a PNG.
        public static void Render(string folder, string name, Vector3 eye, float yaw, float pitch, int width = 1600,
            int height = 900)
        {
            PlayerVitals vitals = UnityEngine.Object.FindFirstObjectByType<PlayerVitals>();
            if (vitals == null)
                throw new InvalidOperationException("Enter Play Mode in Prototype_CoralGardens first.");
            vitals.FreezeVitals = true;
            var controller = vitals.GetComponent<CharacterController>();
            Camera camera = vitals.GetComponentInChildren<Camera>();
            Vector3 offset = camera.transform.position - vitals.transform.position;
            controller.enabled = false;
            vitals.transform.position = eye - offset;
            controller.enabled = true;
            vitals.GetComponent<FirstPersonLook>().SetView(yaw, pitch);
            RefreshAtmosphere();

            var target = new RenderTexture(width, height, 24);
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = null;
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
        }

        // Edit-mode contact sheets of model prefabs, lit neutrally, seen from the front-left.
        public static string RenderModelSheets(string folder)
        {
            Directory.CreateDirectory(folder);
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.DefaultGameObjects,
                UnityEditor.SceneManagement.NewSceneMode.Single);
            Camera camera = Camera.main;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.35f, 0.45f, 0.5f);
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 500f;
            string[] prefabs = UnityEditor.AssetDatabase.FindAssets("t:Prefab", new[] { ModelKit.ModelFolder });
            var groups = new System.Collections.Generic.SortedDictionary<string, System.Collections.Generic.List<GameObject>>();
            foreach (string guid in prefabs)
            {
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                string group = prefab.name.Split('_')[0];
                if (!groups.TryGetValue(group, out var list))
                    groups[group] = list = new System.Collections.Generic.List<GameObject>();
                list.Add(prefab);
            }

            float z = 0f;
            foreach (var group in groups)
            {
                var root = new GameObject(group.Key);
                root.transform.position = new Vector3(0f, 0f, z);
                float x = 0f;
                var bounds = new Bounds();
                bool first = true;
                foreach (GameObject prefab in group.Value)
                {
                    var instance = (GameObject)UnityEngine.Object.Instantiate(prefab, root.transform);
                    instance.transform.rotation = Quaternion.Euler(0f, 200f, 0f);
                    Bounds b = instance.GetComponent<Renderer>().bounds;
                    instance.transform.position += new Vector3(x - b.min.x, 0f, z);
                    b = instance.GetComponent<Renderer>().bounds;
                    x = b.max.x + Mathf.Max(0.3f, b.size.x * 0.25f);
                    if (first) bounds = b; else bounds.Encapsulate(b);
                    first = false;
                }
                float size = Mathf.Max(bounds.size.x * 0.5f, bounds.size.y, 0.4f);
                camera.transform.position = bounds.center + new Vector3(-size * 0.25f, size * 0.55f, size * 1.7f);
                camera.transform.LookAt(bounds.center);
                camera.fieldOfView = 40f;
                Capture(camera, Path.Combine(folder, group.Key + ".png"), 1800, 700);
                root.SetActive(false);
                z += 300f;
            }
            return $"{groups.Count} sheets in {folder}";
        }

        private static void Capture(Camera camera, string path, int width, int height)
        {
            var target = new RenderTexture(width, height, 24);
            camera.targetTexture = target;
            camera.aspect = (float)width / height;
            camera.Render();
            camera.targetTexture = null;
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
        }

        private static void RefreshAtmosphere()
        {
            foreach (MonoBehaviour behaviour in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                // Labels billboard in LateUpdate too; without this a teleport-and-render shows them mirrored.
                if (!behaviour.GetType().Name.Contains("Atmosphere") && behaviour.GetType().Name != "WorldLabel")
                    continue;
                behaviour.GetType().GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                    ?.Invoke(behaviour, null);
            }
        }
    }
}
