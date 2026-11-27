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

        // V02 exploration views: eye = (x, height above the seabed, z) so they survive terrain/layout changes.
        public static readonly (string Name, Vector3 Eye, float Yaw, float Pitch)[] ExplorationPoses =
        {
            ("v2_01_start_zone", new Vector3(-30f, 2.2f, -48f), 200f, 10f),
            ("v2_02_ruin_far", new Vector3(-80f, 5f, 18f), 0f, 4f),
            ("v2_03_ruin_approach", new Vector3(-80f, 5.5f, 33f), 0f, 14f),
            ("v2_04_ruin_centre", new Vector3(-83f, 4.5f, 54f), 30f, 32f),
            ("v2_04b_ruin_colossus", new Vector3(-62f, 2f, 30f), -60f, -12f),
            ("v2_04c_ruin_side_chamber", new Vector3(-91f, 1.8f, 60f), -90f, 8f),
            ("v2_05_merchant_far", new Vector3(18f, 4f, -96f), 45f, 4f),
            ("v2_06_merchant_breach", new Vector3(52f, 2.2f, -75f), -55f, 6f),
            ("v2_07_merchant_deck", new Vector3(44f, 7f, -72f), 35f, 40f),
            ("v2_08_research_interior", new Vector3(82f, 3.5f, -36f), 123f, 20f),
            ("v2_09_cache_zone", new Vector3(-85f, 2.2f, -55f), 0f, 22f),
            ("v2_20_kelp_corridor", new Vector3(-81f, 2.5f, -22f), 0f, 6f),
            ("v2_21_fish_start", new Vector3(-53f, 2.5f, -62f), 75f, 6f),
            ("v2_22_fish_wreck", new Vector3(6f, 3f, -60f), 72f, 4f),
        };

        // Views inside a wreck, in its hull frame: (site anchor name, view name, eye, yaw relative to the hull, pitch).
        public static readonly (string Site, string Name, Vector3 Eye, float Yaw, float Pitch)[] HullPoses =
        {
            ("Eski ticaret gemisi", "v2_10_merchant_breach_in", new Vector3(6.8f, 2.6f, 2.0f), -90f, 6f),
            ("Eski ticaret gemisi", "v2_11_merchant_hold", new Vector3(0.6f, 2.7f, 3.2f), 200f, 18f),
            ("Eski ticaret gemisi", "v2_12_merchant_lower", new Vector3(0f, 3.0f, 3.6f), 0f, 8f),
            ("Eski ticaret gemisi", "v2_13_merchant_hidden", new Vector3(-1.39f, 3.3f, 7.4f), 15f, 10f),
            ("Eski ticaret gemisi", "v2_14_merchant_cabin", new Vector3(0f, 5.0f, -5.0f), 180f, 14f),
            ("Eski ticaret gemisi", "v2_15_merchant_deck", new Vector3(1.5f, 9.5f, 4f), 200f, 42f),
            ("Eski ticaret gemisi", "v2_16_merchant_hatch_up", new Vector3(-0.38f, 2.5f, -1.35f), 0f, -70f),
            ("Kayıp araştırma gemisi", "v2_17_research_lab", new Vector3(1.2f, 7.0f, -0.9f), -90f, 18f),
            ("Kayıp araştırma gemisi", "v2_18_research_breach", new Vector3(6.5f, 3.0f, -5.9f), -90f, 8f),
            ("Kayıp araştırma gemisi", "v2_19_research_outside", new Vector3(14f, 9f, 6f), -120f, 22f),
        };

        // Shark and manta seen from the side at their current positions.
        public static string RenderCreatures(string folder, int width = 1600, int height = 900)
        {
            Directory.CreateDirectory(folder);
            int count = 0;
            foreach ((string name, float distance) in new[] { ("Shark", 4.5f), ("Manta", 8f) })
            {
                GameObject creature = GameObject.Find(name);
                if (creature == null)
                    continue;
                Transform t = creature.transform;
                Vector3 eye = t.position + t.right * distance + Vector3.up * 1.2f;
                Vector3 to = t.position - eye;
                Render(folder, "v2_23_" + name.ToLowerInvariant(), eye, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg,
                    -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, width, height);
                count++;
            }
            return $"{count} creature views";
        }

        public static string RenderHullViews(string folder, int width = 1600, int height = 900)
        {
            Directory.CreateDirectory(folder);
            int count = 0;
            foreach (var pose in HullPoses)
            {
                GameObject site = GameObject.Find(pose.Site);
                Transform hull = site != null ? site.transform.Find("Hull") : null;
                if (hull == null)
                    continue;
                Render(folder, pose.Name, hull.TransformPoint(pose.Eye), hull.eulerAngles.y + pose.Yaw, pose.Pitch, width, height);
                count++;
            }
            return $"{count} hull views in {folder}";
        }

        public static string RenderExploration(string folder, int width = 1600, int height = 900)
        {
            Directory.CreateDirectory(folder);
            Terrain terrain = Terrain.activeTerrain;
            foreach (var pose in ExplorationPoses)
            {
                Vector3 eye = pose.Eye;
                eye.y += terrain.SampleHeight(eye) + terrain.transform.position.y;
                Render(folder, pose.Name, eye, pose.Yaw, pose.Pitch, width, height);
            }
            return $"{ExplorationPoses.Length} views in {folder}";
        }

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
