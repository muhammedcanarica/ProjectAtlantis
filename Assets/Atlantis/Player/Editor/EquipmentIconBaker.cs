using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Atlantis.Core;
using Atlantis.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Atlantis.Player.Editor
{
    public static class EquipmentIconBaker
    {
        private const int Size = 256;
        private const int RenderSize = Size * 2;
        private const float FrameFill = 0.8f;
        private const string ContentFolder = "Assets/Atlantis/Content";
        private const string IconFolder = ContentFolder + "/UI/Icons";
        public const string ContentPath = ContentFolder + "/Data/GameContent.asset";

        public static string IconPath(EquipmentKind kind) => $"{IconFolder}/Tool_{kind}.png";
        public static string GrowthIconPath(EquipmentKind kind, int level) => GrowthIconPath(kind.ToString(), level);

        private static string GrowthIconPath(string name, int level) =>
            level == 1 ? $"{IconFolder}/Tool_{name}.png" : $"{IconFolder}/Tool_{name}_L{level}.png";

        [MenuItem("Atlantis/Bake Equipment Icons")]
        public static void Bake() => Bake(rideOnly: false);

        [MenuItem("Atlantis/Bake Rideable Creature Icons")]
        public static void BakeRideable() => Bake(rideOnly: true);

        [MenuItem("Atlantis/Bake Whale Icons")]
        public static void BakeWhale() => Bake(rideOnly: false, whaleOnly: true);

        [MenuItem("Atlantis/Bake Ship Icons")]
        public static void BakeShips() => Bake(rideOnly: false, shipOnly: true);

        private static string WhaleIconPath(int level) => $"{IconFolder}/Whale_L{level}.png";
        private static string ShipIconPath(int level) => $"{IconFolder}/Ship_L{level}.png";

        public static void BakeContactDiggers() => Bake(rideOnly: false, contactOnly: true);

        private static void Bake(bool rideOnly, bool whaleOnly = false, bool shipOnly = false, bool contactOnly = false)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Bake Equipment Icons in Edit Mode.");

            GameContent content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            if (content == null)
                throw new InvalidOperationException($"Missing {ContentPath}.");

            int firstLevel = rideOnly ? CreatureGrowthDefinition.RideLevel : 1;
            var crab = whaleOnly || shipOnly || contactOnly ? null : RequireGrowth(ExcavationToolKind.Shovel);
            var snail = whaleOnly || shipOnly || contactOnly ? null : RequireGrowth(ExcavationToolKind.Vacuum);
            var diggers = whaleOnly || shipOnly ? Array.Empty<CreatureGrowthDefinition>() :
                content.creatureGrowth.Where(growth => growth is { UsesContactRig: true }).ToArray();
            foreach (var growth in diggers)
                for (int level = firstLevel; level <= CreatureGrowthDefinition.RideLevel; level++)
                    if (growth.At(level)?.prefab == null)
                        throw new InvalidOperationException($"Missing {growth.displayName} level {level} prefab. Run Atlantis > Setup Creature Growth.");
            var ship = shipOnly ? content.ship : null;
            if (shipOnly && (ship == null || ship.MaxLevel == 0 || ship.levels.Any(level => level?.prefab == null)))
                throw new InvalidOperationException("Run Atlantis > Setup Ships before baking the ship icons.");
            var whale = whaleOnly ? content.FindGrowth(FleetCreature.WhaleSpeciesId) : null;
            if (whaleOnly && (whale == null || Enumerable.Range(1, CreatureGrowthDefinition.RideLevel)
                .Any(level => whale.At(level)?.prefab == null)))
                throw new InvalidOperationException("Run Atlantis > Setup Whale before baking the whale icons.");
            var kinds = whaleOnly || shipOnly || contactOnly ? Array.Empty<EquipmentKind>() : rideOnly ? new[] { EquipmentKind.Shovel, EquipmentKind.Vacuum } :
                (EquipmentKind[])Enum.GetValues(typeof(EquipmentKind));
            var pngs = new Dictionary<string, byte[]>();
            var preview = new PreviewRenderUtility();
            var target = new RenderTexture(RenderSize, RenderSize, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                { hideFlags = HideFlags.HideAndDontSave };
            var readback = new Texture2D(RenderSize, RenderSize, TextureFormat.RGBA32, false, true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                if (!target.Create())
                    throw new InvalidOperationException("Could not create the equipment icon render target.");
                Camera camera = preview.camera;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.orthographic = true;
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.nearClipPlane = 0.05f;
                camera.aspect = 1f;
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                if (!RenderPipeline.SupportsRenderRequest(camera, request))
                    throw new InvalidOperationException("The icon baker needs an active URP renderer.");

                Light[] lights = preview.lights;
                SetLight(lights[0], new Vector3(42f, 205f, 0f), new Color(1f, 0.94f, 0.83f), 1.65f);
                SetLight(lights[1], new Vector3(24f, 45f, 0f), new Color(0.63f, 0.85f, 1f), 0.95f);

                if (whaleOnly)
                {
                    for (int level = 1; level <= CreatureGrowthDefinition.RideLevel; level++)
                    {
                        GameObject model = preview.InstantiatePrefabInScene(whale.At(level).prefab);
                        try
                        {
                            var rig = model.GetComponentInChildren<Animator>();
                            var idle = rig.runtimeAnimatorController.animationClips.Single(clip => clip.name == "Idle");
                            idle.SampleAnimation(rig.gameObject, 0f);
                            Frame(camera, model);
                            pngs.Add(WhaleIconPath(level),
                                Encode($"Whale L{level}", Render(Color.black), Render(Color.white)));
                        }
                        finally
                        {
                            Object.DestroyImmediate(model);
                        }
                    }
                }

                for (int level = 1; shipOnly && level <= ship.MaxLevel; level++)
                {
                    GameObject model = preview.InstantiatePrefabInScene(ship.At(level).prefab);
                    try
                    {
                        Frame(camera, model);
                        pngs.Add(ShipIconPath(level), Encode($"Ship L{level}", Render(Color.black), Render(Color.white)));
                    }
                    finally
                    {
                        Object.DestroyImmediate(model);
                    }
                }

                foreach (var growth in diggers)
                    BakeGrowth(growth.id == CreatureGrowthDefinition.OctopusId ? "Octopus" : "Lobster", growth);

                foreach (EquipmentKind kind in kinds)
                {
                    if (kind is EquipmentKind.Shovel or EquipmentKind.Vacuum)
                    {
                        BakeGrowth(kind.ToString(), kind == EquipmentKind.Shovel ? crab : snail);
                        continue;
                    }
                    GameObject model = PlaceModel(preview, ModelName(kind));
                    Mesh iconMesh = null;
                    try
                    {
                        iconMesh = RepairShaftForIcon(model, kind);
                        if (kind == EquipmentKind.Drill)
                            AddPart(preview, model.transform, "Gear_DrillBit", new Vector3(0f, 0.075f, 0.249f));
                        Frame(camera, model);
                        pngs.Add(IconPath(kind), Encode(kind.ToString(), Render(Color.black), Render(Color.white)));
                    }
                    finally
                    {
                        Object.DestroyImmediate(model);
                        if (iconMesh != null)
                            Object.DestroyImmediate(iconMesh);
                    }
                }

                void BakeGrowth(string kind, CreatureGrowthDefinition growth)
                {
                    var models = new GameObject[CreatureGrowthDefinition.RideLevel - firstLevel + 1];
                    try
                    {
                        for (int i = 0; i < models.Length; i++)
                        {
                            models[i] = preview.InstantiatePrefabInScene(growth.At(i + firstLevel).prefab);
                            SampleIdle(models[i]);
                        }
                        // One camera transform, projection and set of lights for all four life stages.
                        if (!rideOnly)
                            Frame(camera, models.Take(CreatureGrowthDefinition.CommandLevel).ToArray());
                        foreach (GameObject model in models)
                            model.SetActive(false);
                        for (int i = 0; i < models.Length; i++)
                        {
                            models[i].SetActive(true);
                            SampleIdle(models[i]);
                            int level = i + firstLevel;
                            if (level == CreatureGrowthDefinition.RideLevel)
                                Frame(camera, models[i]);
                            pngs.Add(GrowthIconPath(kind, level),
                                Encode($"{kind} L{level}", Render(Color.black), Render(Color.white)));
                            models[i].SetActive(false);
                        }
                    }
                    finally
                    {
                        foreach (GameObject model in models)
                            if (model != null)
                                Object.DestroyImmediate(model);
                    }

                    static void SampleIdle(GameObject model)
                    {
                        if (model.TryGetComponent(out LODGroup lod))
                            lod.ForceLOD(0);
                        var creature = model.GetComponent<CreatureToolVisual>();
                        creature.IdleClip.SampleAnimation(creature.Rig.gameObject, 0f);
                    }
                }

                Color32[] Render(Color background)
                {
                    camera.backgroundColor = background;
                    RenderPipeline.SubmitRenderRequest(camera, request);
                    RenderTexture.active = target;
                    readback.ReadPixels(new Rect(0, 0, RenderSize, RenderSize), 0, 0, false);
                    return readback.GetPixels32();
                }
            }
            finally
            {
                RenderTexture.active = previous;
                preview.Cleanup();
                Object.DestroyImmediate(readback);
                Object.DestroyImmediate(target);
            }

            if (!AssetDatabase.IsValidFolder(ContentFolder + "/UI"))
                AssetDatabase.CreateFolder(ContentFolder, "UI");
            if (!AssetDatabase.IsValidFolder(IconFolder))
                AssetDatabase.CreateFolder(ContentFolder + "/UI", "Icons");

            var imported = new Dictionary<string, Texture2D>();
            foreach (var png in pngs)
                imported.Add(png.Key, ImportIcon(png.Key, png.Value));
            if (whaleOnly)
            {
                for (int level = 1; level <= CreatureGrowthDefinition.RideLevel; level++)
                    whale.At(level).icon = imported[WhaleIconPath(level)];
                EditorUtility.SetDirty(whale);
                AssetDatabase.SaveAssetIfDirty(whale);
                Debug.Log($"Baked {pngs.Count} whale icons in {IconFolder}.", whale);
                return;
            }
            if (shipOnly)
            {
                for (int level = 1; level <= ship.MaxLevel; level++)
                    ship.At(level).icon = imported[ShipIconPath(level)];
                EditorUtility.SetDirty(ship);
                AssetDatabase.SaveAssetIfDirty(ship);
                Debug.Log($"Baked {pngs.Count} ship icons in {IconFolder}.", ship);
                return;
            }
            if (!rideOnly && !contactOnly)
            {
                using var serialized = new SerializedObject(content);
                SerializedProperty icons = serialized.FindProperty("equipmentIcons");
                icons.arraySize = kinds.Length;
                foreach (EquipmentKind kind in kinds)
                    icons.GetArrayElementAtIndex((int)kind).objectReferenceValue = imported[IconPath(kind)];
                serialized.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssetIfDirty(content);
            }
            if (!contactOnly)
            {
                SaveGrowthIcons(crab, EquipmentKind.Shovel.ToString());
                SaveGrowthIcons(snail, EquipmentKind.Vacuum.ToString());
            }
            foreach (var growth in diggers)
                SaveGrowthIcons(growth, growth.id == CreatureGrowthDefinition.OctopusId ? "Octopus" : "Lobster");
            Debug.Log($"Baked {pngs.Count} equipment and creature icons in {IconFolder}.", content);

            CreatureGrowthDefinition RequireGrowth(ExcavationToolKind kind)
            {
                CreatureGrowthDefinition growth = content.FindGrowth(kind);
                for (int level = firstLevel; level <= CreatureGrowthDefinition.RideLevel; level++)
                    if (growth?.At(level)?.prefab == null)
                        throw new InvalidOperationException($"Missing {kind} level {level} prefab. Run Atlantis > Setup Creature Growth.");
                return growth;
            }

            void SaveGrowthIcons(CreatureGrowthDefinition growth, string kind)
            {
                for (int level = firstLevel; level <= CreatureGrowthDefinition.RideLevel; level++)
                    growth.At(level).icon = imported[GrowthIconPath(kind, level)];
                EditorUtility.SetDirty(growth);
                AssetDatabase.SaveAssetIfDirty(growth);
            }
        }

        private static Texture2D ImportIcon(string path, byte[] png)
        {
            File.WriteAllBytes(path, png);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.sRGBTexture = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null)
                throw new InvalidOperationException($"Could not load the baked icon at {path}.");
            return texture;
        }

        private static void SetLight(Light light, Vector3 euler, Color color, float intensity)
        {
            light.transform.rotation = Quaternion.Euler(euler);
            light.color = color;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            light.enabled = true;
        }

        private static GameObject PlaceModel(PreviewRenderUtility preview, string name)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelKit.ModelFolder}/{name}.prefab");
            if (prefab == null)
                throw new InvalidOperationException($"Missing equipment model {name}.");
            return preview.InstantiatePrefabInScene(prefab);
        }

        private static void AddPart(PreviewRenderUtility preview, Transform model, string name, Vector3 position)
        {
            Transform part = PlaceModel(preview, name).transform;
            part.SetParent(model, false);
            part.localPosition = position;
        }

        private static Mesh RepairShaftForIcon(GameObject model, EquipmentKind kind)
        {
            if (kind != EquipmentKind.Detector)
                return null;
            // Use the same recipe and material slots as the prefab, with the shaft fitted for this preview instance.
            var builder = new MeshBuilder();
            VisualModels.MetalDetector(builder, forIcon: true);
            Mesh mesh = builder.ToMesh(model.name);
            model.GetComponent<MeshFilter>().sharedMesh = mesh;
            return mesh;
        }

        private static void Frame(Camera camera, params GameObject[] models)
        {
            Quaternion rotation = Quaternion.LookRotation(new Vector3(-1.05f, -0.78f, -1.12f));
            Quaternion inverse = Quaternion.Inverse(rotation);
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            foreach (GameObject model in models)
            {
                foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!renderer.enabled || !renderer.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
                        continue;
                    Include(filter.sharedMesh, filter.transform);
                }
                foreach (SkinnedMeshRenderer renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!renderer.enabled || renderer.sharedMesh == null)
                        continue;
                    renderer.updateWhenOffscreen = true;
                    var posed = new Mesh();
                    try
                    {
                        renderer.BakeMesh(posed);
                        Include(posed, renderer.transform);
                    }
                    finally
                    {
                        Object.DestroyImmediate(posed);
                    }
                }
            }
            if (float.IsPositiveInfinity(min.x))
                throw new InvalidOperationException($"No mesh in {models[0].name}.");
            Vector3 size = max - min;
            Vector3 center = rotation * ((max + min) * 0.5f);
            float distance = size.z + 2f;
            camera.transform.SetPositionAndRotation(center - rotation * Vector3.forward * distance, rotation);
            camera.farClipPlane = distance + size.z + 1f;
            camera.orthographicSize = Mathf.Max(size.x, size.y) / (2f * FrameFill);

            void Include(Mesh mesh, Transform transform)
            {
                Matrix4x4 toCameraSpace = Matrix4x4.Rotate(inverse) * transform.localToWorldMatrix;
                foreach (Vector3 vertex in mesh.vertices)
                {
                    Vector3 projected = toCameraSpace.MultiplyPoint3x4(vertex);
                    min = Vector3.Min(min, projected);
                    max = Vector3.Max(max, projected);
                }
            }
        }

        private static byte[] Encode(string kind, Color32[] dark, Color32[] light)
        {
            // Recover coverage from two backgrounds so the result also works with URP renderers that discard alpha.
            var pixels = new Color32[Size * Size];
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            int opaque = 0;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                Color sum = Color.clear;
                for (int dy = 0; dy < 2; dy++)
                for (int dx = 0; dx < 2; dx++)
                {
                    int index = (y * 2 + dy) * RenderSize + x * 2 + dx;
                    Color black = dark[index], white = light[index];
                    black.a = 1f - Mathf.Clamp01((white.r - black.r + white.g - black.g + white.b - black.b) / 3f);
                    sum += black;
                }
                if (sum.a <= 0.005f)
                    continue;
                Color color = sum / sum.a;
                if (linear)
                    color = color.gamma;
                color.a = sum.a / 4f;
                pixels[y * Size + x] = color;
                if (color.a >= 0.95f)
                    opaque++;
            }

            if (opaque < 100 || pixels[0].a != 0 || pixels[^1].a != 0 || pixels[Size - 1].a != 0 || pixels[^Size].a != 0)
                throw new InvalidOperationException($"Preview for {kind} did not produce a model on a clear background.");
            var icon = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            try
            {
                icon.SetPixels32(pixels);
                icon.Apply();
                return icon.EncodeToPNG();
            }
            finally
            {
                Object.DestroyImmediate(icon);
            }
        }

        private static string ModelName(EquipmentKind kind) => kind switch
        {
            EquipmentKind.Jet => "Gear_WaterJet",
            EquipmentKind.Scanner => "Gear_GroundScanner",
            _ => $"Gear_{kind}"
        };
    }
}
