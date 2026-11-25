using System;
using Atlantis.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Atlantis.Player.Editor
{
    internal static class UnderwaterAtmosphereSetup
    {
        private const string ContentFolder = "Assets/Atlantis/Content";
        internal const string WorldFolder = ContentFolder + "/World";

        internal static void EnsureWorldFolder()
        {
            if (!AssetDatabase.IsValidFolder(WorldFolder))
                AssetDatabase.CreateFolder(ContentFolder, "World");
        }

        internal static void Build(Camera camera, VitalsProfile vitals)
        {
            EnsureWorldFolder();
            Texture2D caustic = GetTexture("CoralGardens_Caustics", 128, 128, TextureWrapMode.Repeat, CausticPixel);
            Texture2D waves = GetTexture("CoralGardens_Waves", 128, 128, TextureWrapMode.Repeat, WavePixel);
            Texture2D rays = GetTexture("CoralGardens_RayGradient", 32, 64, TextureWrapMode.Clamp, (u, v) =>
            {
                float across = 1f - Mathf.Abs(u * 2f - 1f);
                float along = Mathf.SmoothStep(0f, 1f, v) * Mathf.SmoothStep(0f, 1f, (1f - v) * 9f);
                return new Color(1f, 1f, 1f, across * across * along);
            });
            Texture2D snow = GetTexture("CoralGardens_SnowGradient", 32, 32, TextureWrapMode.Clamp, (u, v) =>
            {
                float fade = 1f - Mathf.Clamp01(new Vector2(u * 2f - 1f, v * 2f - 1f).magnitude);
                return new Color(1f, 1f, 1f, fade * fade);
            });

            Material surfaceMaterial = GetSurfaceMaterial(waves);
            Material rayMaterial = GetTransparentMaterial("CoralGardens_SunRay", rays, Color.white, additive: true);
            Material snowMaterial = GetTransparentMaterial("CoralGardens_MarineSnow", snow, Color.white, particle: true);

            var root = new GameObject("Underwater Atmosphere");
            var atmosphere = root.AddComponent<UnderwaterAtmosphere>();
            float waterY = vitals.settings.waterSurfaceY;
            Light sun = CreateChild(root.transform, "Sun").AddComponent<Light>();
            sun.transform.rotation = Quaternion.Euler(66f, -28f, 0f);
            sun.type = LightType.Directional;
            sun.cookie = caustic;
            sun.shadows = LightShadows.None;
            RenderSettings.sun = sun;
            RenderSettings.skybox = GetSkyMaterial();

            Volume volume = CreateChild(root.transform, "Underwater Post Processing").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.sharedProfile = GetVolumeProfile();

            UniversalAdditionalCameraData cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            camera.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.EveryFrame);
            PrefabUtility.RecordPrefabInstancePropertyModifications(cameraData);

            Renderer surface = CreateQuad(root.transform, "Water Surface", surfaceMaterial);
            surface.transform.SetPositionAndRotation(Vector3.up * waterY, Quaternion.Euler(90f, 0f, 0f));
            surface.transform.localScale = new Vector3(340f, 340f, 1f);

            var rayOffsets = new[] { new Vector3(-7f, 0f, 4f), new Vector3(5f, 0f, 6f),
                new Vector3(-4f, 0f, -7f), new Vector3(7f, 0f, -5f) };
            var rayRenderers = new Renderer[rayOffsets.Length];
            for (int i = 0; i < rayRenderers.Length; i++)
            {
                Renderer ray = CreateQuad(root.transform, $"Sun Ray {i + 1}", rayMaterial);
                ray.transform.localPosition = rayOffsets[i];
                ray.transform.localScale = new Vector3(2.8f + i * 0.4f, 28f + i * 2f, 1f);
                ray.enabled = false;
                rayRenderers[i] = ray;
            }

            using var serialized = new SerializedObject(atmosphere);
            serialized.FindProperty("vitalsProfile").objectReferenceValue = vitals;
            serialized.FindProperty("playerCamera").objectReferenceValue = camera;
            serialized.FindProperty("sun").objectReferenceValue = sun;
            serialized.FindProperty("volume").objectReferenceValue = volume;
            serialized.FindProperty("marineSnow").objectReferenceValue = CreateMarineSnow(root.transform, snowMaterial);
            serialized.FindProperty("waterSurface").objectReferenceValue = surface;
            serialized.FindProperty("airFogDensity").floatValue = 0.0065f;
            serialized.FindProperty("causticCookie").objectReferenceValue = caustic;
            sun.GetUniversalAdditionalLightData().lightCookieSize =
                Vector2.one * serialized.FindProperty("cookieTileSize").floatValue;
            SerializedProperty rayProperty = serialized.FindProperty("sunRays");
            rayProperty.arraySize = rayRenderers.Length;
            for (int i = 0; i < rayRenderers.Length; i++)
                rayProperty.GetArrayElementAtIndex(i).objectReferenceValue = rayRenderers[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();

            var initial = atmosphere.Evaluate(camera.transform.position.y);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = initial.FogColor;
            RenderSettings.fogDensity = initial.FogDensity;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = initial.AmbientColor;
            sun.color = initial.SunColor;
            sun.intensity = initial.SunIntensity;
        }

        private static Material GetSurfaceMaterial(Texture2D waves)
        {
            const string path = WorldFolder + "/CoralGardens_Water.mat";
            Shader shader = LoadWorldShader("CoralGardensWater");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { mainTexture = waves, mainTextureScale = Vector2.one * 30f };
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                Color previousTint = material.color;
                material.shader = shader;
                material.SetColor("_AirTint", previousTint);
                material.mainTexture = waves;
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
            }

            return material;
        }

        private static Material GetSkyMaterial()
        {
            const string path = WorldFolder + "/CoralGardens_Sky.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
                return material;

            material = new Material(LoadWorldShader("CoralGardensSky"));
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static Shader LoadWorldShader(string name)
        {
            string path = $"{WorldFolder}/{name}.shader";
            return AssetDatabase.LoadAssetAtPath<Shader>(path) ??
                throw new InvalidOperationException($"Missing shader at {path}.");
        }

        private static VolumeProfile GetVolumeProfile()
        {
            string path = $"{WorldFolder}/CoralGardens_Underwater.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile != null)
                return profile;

            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            profile.Add<ColorAdjustments>().colorFilter.Override(Color.white);
            Vignette vignette = profile.Add<Vignette>();
            vignette.intensity.Override(0f);
            vignette.smoothness.Override(0.48f);
            Bloom bloom = profile.Add<Bloom>();
            bloom.intensity.Override(0f);
            bloom.threshold.Override(1f);
            foreach (VolumeComponent effect in profile.components)
                AssetDatabase.AddObjectToAsset(effect, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
            return profile;
        }

        private static GameObject CreateChild(Transform parent, string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            return child;
        }

        private static Renderer CreateQuad(Transform parent, string name, Material material)
        {
            var child = GameObject.CreatePrimitive(PrimitiveType.Quad);
            child.name = name;
            child.transform.SetParent(parent, false);
            UnityEngine.Object.DestroyImmediate(child.GetComponent<Collider>());
            var renderer = child.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private static ParticleSystem CreateMarineSnow(Transform parent, Material material)
        {
            GameObject child = CreateChild(parent, "Marine Snow");
            child.SetActive(false);
            var particles = child.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = particles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.prewarm = true;
            main.maxParticles = 80;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.04f, 0.18f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.016f, 0.052f);
            main.startColor = new Color(0.66f, 0.85f, 0.80f, 0.55f);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 10f;
            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 5f;
            shape.radiusThickness = 0.8f;

            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return particles;
        }

        private static Material GetTransparentMaterial(string name, Texture2D texture, Color color,
            bool additive = false, bool particle = false)
        {
            string path = $"{WorldFolder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
                return existing;

            string shaderName = particle ? "Universal Render Pipeline/Particles/Unlit" : "Universal Render Pipeline/Unlit";
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
                throw new InvalidOperationException($"Missing shader {shaderName}.");

            var material = new Material(shader) { color = color, mainTexture = texture };
            BlendMode destination = additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha;
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", additive ? 2f : 0f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)destination);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)destination);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetShaderPassEnabled("DepthOnly", false);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static Texture2D GetTexture(string name, int width, int height, TextureWrapMode wrap,
            Func<float, float, Color> pixel)
        {
            string path = $"{WorldFolder}/{name}.asset";
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            bool created = texture == null;
            if (created)
                texture = new Texture2D(width, height, TextureFormat.RGBA32, true, true) { name = name };
            else if (texture.width != width || texture.height != height ||
                     texture.format != TextureFormat.RGBA32 || texture.mipmapCount <= 1)
            {
                if (!texture.Reinitialize(width, height, TextureFormat.RGBA32, true))
                    throw new InvalidOperationException($"Could not regenerate texture at {path}.");
            }

            texture.wrapMode = wrap;
            texture.filterMode = FilterMode.Trilinear;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels[y * width + x] = pixel((x + 0.5f) / width, (y + 0.5f) / height);
            texture.SetPixels32(pixels);
            texture.Apply();
            if (created)
                AssetDatabase.CreateAsset(texture, path);
            else
            {
                EditorUtility.SetDirty(texture);
                AssetDatabase.SaveAssetIfDirty(texture);
            }
            return texture;
        }

        private static Color WavePixel(float u, float v)
        {
            float x = u * 2f * Mathf.PI;
            float y = v * 2f * Mathf.PI;
            float broadWave = Mathf.Sin(x + y + 0.65f * Mathf.Sin(y));
            float crossingWave = Mathf.Sin(2f * x - y + 0.4f * Mathf.Sin(x + y));
            float value = 0.95f + 0.035f * broadWave + 0.015f * crossingWave;
            return new Color(value, value, value, 1f);
        }

        private static Color CausticPixel(float u, float v)
        {
            // Periodic warped cell edges keep the pattern continuous across tile boundaries.
            const int cells = 5;
            float angleU = u * 2f * Mathf.PI;
            float angleV = v * 2f * Mathf.PI;
            var point = new Vector2(u * cells + 0.33f * Mathf.Sin(2f * angleV + angleU),
                v * cells + 0.31f * Mathf.Sin(2f * angleU - angleV));
            int cellX = Mathf.FloorToInt(point.x);
            int cellY = Mathf.FloorToInt(point.y);
            float nearest = float.PositiveInfinity;
            float next = float.PositiveInfinity;
            for (int y = cellY - 1; y <= cellY + 1; y++)
            for (int x = cellX - 1; x <= cellX + 1; x++)
            {
                int key = (x + cells) % cells + cells * ((y + cells) % cells);
                float offsetX = 0.5f + 0.32f * Mathf.Sin(12.99f * key);
                float offsetY = 0.5f + 0.32f * Mathf.Cos(78.23f * key);
                float distance = (point - new Vector2(x + offsetX, y + offsetY)).sqrMagnitude;
                if (distance < nearest)
                {
                    next = nearest;
                    nearest = distance;
                }
                else if (distance < next)
                    next = distance;
            }

            float ridge = 1f - Mathf.SmoothStep(0f, 1f, (next - nearest) / 0.32f);
            float value = Mathf.Lerp(0.78f, 1f, ridge);
            return new Color(value, value, value, 1f);
        }
    }
}
