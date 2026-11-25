using Atlantis.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Atlantis.Presentation
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)]
    public sealed class UnderwaterAtmosphere : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int SurfaceScroll = Shader.PropertyToID("_SurfaceScroll");
        private static readonly int AtmosphereFog = Shader.PropertyToID("_AtmosphereFog");
        private static readonly int AtmosphereRange = Shader.PropertyToID("_AtmosphereRange");
        private static readonly int WaterBlend = Shader.PropertyToID("_WaterBlend");
        private static readonly int SkyAirWeight = Shader.PropertyToID("_SkyAirWeight");

        [Header("Scene references")]
        [SerializeField] private VitalsProfile vitalsProfile;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private Light sun;
        [SerializeField] private Volume volume;
        [SerializeField] private ParticleSystem marineSnow;
        [SerializeField] private Renderer waterSurface;
        [SerializeField] private Renderer[] sunRays;

        [Header("Water (curves use normalized depth)")]
        [SerializeField, Min(1f)] private float deepestTuningDepth = 150f;
        [SerializeField] private Gradient waterFog = DepthGradient(
            new Color(0.19f, 0.60f, 0.65f), new Color(0.035f, 0.17f, 0.25f), new Color(0.005f, 0.012f, 0.025f));
        [SerializeField] private AnimationCurve fogDensity = new(
            new Keyframe(0f, 0.023f), new Keyframe(0.4f, 0.043f), new Keyframe(1f, 0.08f));
        [SerializeField] private AnimationCurve farClip = AnimationCurve.Linear(0f, 140f, 1f, 50f);
        [SerializeField] private Gradient waterAmbient = DepthGradient(
            new Color(0.32f, 0.53f, 0.57f), new Color(0.10f, 0.22f, 0.28f), new Color(0.018f, 0.034f, 0.054f));
        [SerializeField] private Gradient waterSun = DepthGradient(
            new Color(0.84f, 1f, 0.91f), new Color(0.32f, 0.66f, 0.90f), new Color(0.08f, 0.17f, 0.32f));
        [SerializeField] private AnimationCurve sunIntensity = new(
            new Keyframe(0f, 1.25f), new Keyframe(0.25f, 0.46f), new Keyframe(0.6f, 0.07f), new Keyframe(1f, 0f));
        [SerializeField] private Gradient waterFilter = DepthGradient(
            new Color(0.93f, 1f, 0.98f), new Color(0.80f, 0.94f, 1f), new Color(0.72f, 0.86f, 1f));
        [SerializeField, Range(0f, 1f)] private float vignetteIntensity = 0.06f;
        [SerializeField, Min(0f)] private float bloomIntensity = 0.15f;

        [Header("Air")]
        [SerializeField] private Color airFogColor = new(0.67f, 0.82f, 0.90f);
        [SerializeField, Min(0f)] private float airFogDensity = 0.0015f;
        [SerializeField, Min(1f)] private float airFarClip = 145f;
        [SerializeField] private Color airAmbient = new(0.61f, 0.69f, 0.75f);
        [SerializeField] private Color airSun = new(1f, 0.96f, 0.87f);
        [SerializeField, Min(0f)] private float airSunIntensity = 1.5f;
        [SerializeField, Min(0.01f)] private float surfaceBlendHalfWidth = 0.5f;
        [SerializeField, Min(0.01f)] private float effectsHysteresis = 0.12f;

        [Header("Caustics and surface")]
        [SerializeField] private Texture causticCookie;
        [SerializeField, Min(0.1f)] private float cookieTileSize = 4f;
        [SerializeField] private Vector2 cookieScrollSpeed = new(0.22f, 0.14f);
        [SerializeField] private Vector2 surfaceScrollSpeed = new(0.025f, -0.018f);

        [Header("Sun rays")]
        [SerializeField, Min(1f)] private float rayFadeDepth = 28f;
        [SerializeField, Min(0f)] private float raySway = 0.55f;
        [SerializeField, Min(0f)] private float raySwaySpeed = 0.48f;
        [SerializeField, ColorUsage(true, true)] private Color rayColor = new(0.35f, 0.75f, 0.65f, 0.14f);

        private Camera activeCamera;
        private CameraClearFlags originalClearFlags;
        private Color originalBackground;
        private float originalFarClip;
        private UniversalAdditionalCameraData cameraData;
        private bool originalPostProcessing;
        private bool? underwaterEffects;
        private Material originalSky;
        private Material runtimeSky;
        private bool renderSettingsCaptured;
        private (bool Enabled, FogMode Mode, Color Color, float Density) originalFog;
        private (AmbientMode Mode, Color Flat, Color Sky, Color Equator, Color Ground) originalAmbient;
        private (Color Color, float Intensity, Texture Cookie) originalSun;
        private (Vector2 Size, Vector2 Offset) originalCookieTransform;
        private UniversalAdditionalLightData sunData;
        private VolumeProfile originalRuntimeProfile;
        private VolumeProfile runtimeProfile;
        private ColorAdjustments colorAdjustments;
        private Vignette vignette;
        private Bloom bloom;
        private float originalVolumeWeight;
        private MaterialPropertyBlock effectsProperties;
        private Vector3[] rayOrigins;

        private float SurfaceY => vitalsProfile != null ? vitalsProfile.settings?.waterSurfaceY ?? 0f : 0f;

        public (bool IsUnderwater, float Depth, Color FogColor, float FogDensity, float FarClip,
            Color AmbientColor, Color SunColor, float SunIntensity, Color Filter, float WaterWeight) Evaluate(float cameraY)
        {
            float signedDepth = SurfaceY - cameraY;
            float blendWidth = Mathf.Max(0.01f, surfaceBlendHalfWidth);
            float weight = Mathf.SmoothStep(0f, 1f, 0.5f + 0.5f * signedDepth / blendWidth);
            float depth = Mathf.Max(0f, signedDepth);
            float t = Mathf.Clamp01(depth / Mathf.Max(1f, deepestTuningDepth));
            return (signedDepth >= 0f, depth, Color.Lerp(airFogColor, waterFog.Evaluate(t), weight),
                Mathf.Lerp(airFogDensity, Mathf.Max(0f, fogDensity.Evaluate(t)), weight),
                Mathf.Lerp(airFarClip, farClip.Evaluate(t), weight), Color.Lerp(airAmbient, waterAmbient.Evaluate(t), weight),
                Color.Lerp(airSun, waterSun.Evaluate(t), weight),
                Mathf.Lerp(airSunIntensity, Mathf.Max(0f, sunIntensity.Evaluate(t)), weight), waterFilter.Evaluate(t), weight);
        }

        private void OnEnable()
        {
            effectsProperties ??= new MaterialPropertyBlock();
            if (sun != null)
            {
                originalSun = (sun.color, sun.intensity, sun.cookie);
                if (sun.TryGetComponent(out sunData))
                    originalCookieTransform = (sunData.lightCookieSize, sunData.lightCookieOffset);
            }

            if (volume != null)
            {
                originalVolumeWeight = volume.weight;
                originalRuntimeProfile = volume.HasInstantiatedProfile() ? volume.profile : null;
                // Reset the instance so the getter clones every override from the shared asset.
                volume.profile = null;
                runtimeProfile = volume.profile;
                runtimeProfile.TryGet(out colorAdjustments);
                runtimeProfile.TryGet(out vignette);
                runtimeProfile.TryGet(out bloom);
                volume.weight = 0f;
            }

            if (sunRays != null)
            {
                rayOrigins = new Vector3[sunRays.Length];
                for (int i = 0; i < sunRays.Length; i++)
                {
                    if (sunRays[i] != null)
                        rayOrigins[i] = sunRays[i].transform.localPosition;
                }
            }
        }

        private void LateUpdate()
        {
            if (gameObject.scene != SceneManager.GetActiveScene())
                return;

            Camera camera = playerCamera != null && playerCamera.isActiveAndEnabled ? playerCamera : Camera.main;
            if (camera != activeCamera)
                SetActiveCamera(camera);
            if (camera == null)
                return;

            if (!renderSettingsCaptured)
            {
                originalFog = (RenderSettings.fog, RenderSettings.fogMode, RenderSettings.fogColor, RenderSettings.fogDensity);
                originalAmbient = (RenderSettings.ambientMode, RenderSettings.ambientLight, RenderSettings.ambientSkyColor,
                    RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor);
                originalSky = RenderSettings.skybox;
                if (originalSky != null && originalSky.HasProperty(SkyAirWeight))
                {
                    runtimeSky = new Material(originalSky) { hideFlags = HideFlags.DontSave };
                    RenderSettings.skybox = runtimeSky;
                }
                renderSettingsCaptured = true;
            }

            Vector3 cameraPosition = camera.transform.position;
            var sample = Evaluate(cameraPosition.y);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = sample.FogColor;
            RenderSettings.fogDensity = sample.FogDensity;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = sample.AmbientColor;

            float airWeight = 1f - sample.WaterWeight;
            if (runtimeSky != null)
            {
                runtimeSky.SetColor(AtmosphereFog, sample.FogColor);
                runtimeSky.SetFloat(SkyAirWeight, airWeight);
            }
            camera.clearFlags = runtimeSky != null && airWeight > 0f ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            camera.backgroundColor = sample.FogColor;
            camera.farClipPlane = Mathf.Max(camera.nearClipPlane + 0.01f, sample.FarClip);

            float height = cameraPosition.y - SurfaceY;
            float hysteresis = Mathf.Max(0.01f, effectsHysteresis);
            underwaterEffects = (underwaterEffects ?? sample.IsUnderwater) ? height < hysteresis : height <= -hysteresis;
            UpdateSun(underwaterEffects.Value, sample.SunColor, sample.SunIntensity);
            UpdateVolume(sample.WaterWeight, sample.Depth, sample.Filter);
            UpdateParticles(underwaterEffects.Value, cameraPosition);
            UpdateSurface(sample.WaterWeight, sample.FogColor, sample.FogDensity, camera.farClipPlane);
            UpdateRays(sample.WaterWeight, sample.Depth, cameraPosition);
        }

        private void SetActiveCamera(Camera camera)
        {
            if (activeCamera != null)
            {
                activeCamera.clearFlags = originalClearFlags;
                activeCamera.backgroundColor = originalBackground;
                activeCamera.farClipPlane = originalFarClip;
            }
            if (cameraData != null)
                cameraData.renderPostProcessing = originalPostProcessing;

            activeCamera = camera;
            cameraData = null;
            underwaterEffects = null;
            if (camera != null)
            {
                originalClearFlags = camera.clearFlags;
                originalBackground = camera.backgroundColor;
                originalFarClip = camera.farClipPlane;
                if (volume != null)
                {
                    cameraData = camera.GetUniversalAdditionalCameraData();
                    originalPostProcessing = cameraData.renderPostProcessing;
                    cameraData.renderPostProcessing = true;
                }
            }
        }

        private void UpdateSun(bool underwater, Color color, float intensity)
        {
            if (sun == null)
                return;

            sun.color = color;
            sun.intensity = intensity;
            // The cookie's contribution falls with the sun; air uses the unobstructed sun.
            Texture cookie = underwater && intensity > 0f ? causticCookie : null;
            if (sun.cookie != cookie)
                sun.cookie = cookie;
            if (sunData != null && cookie != null)
            {
                float tile = Mathf.Max(0.1f, cookieTileSize);
                float time = Time.time;
                Vector2 offset = cookieScrollSpeed * time +
                    new Vector2(Mathf.Sin(time * 0.63f), Mathf.Sin(time * 0.47f)) * (tile * 0.07f);
                sunData.lightCookieSize = Vector2.one * tile;
                sunData.lightCookieOffset = new Vector2(Mathf.Repeat(offset.x, tile), Mathf.Repeat(offset.y, tile));
            }
        }

        private void UpdateVolume(float waterWeight, float depth, Color filter)
        {
            if (volume == null)
                return;

            volume.weight = originalVolumeWeight * waterWeight;
            float normalizedDepth = depth / Mathf.Max(1f, deepestTuningDepth);
            if (colorAdjustments != null)
                colorAdjustments.colorFilter.value = filter;
            if (vignette != null)
                vignette.intensity.value = Mathf.Lerp(vignetteIntensity, 0f, normalizedDepth);
            if (bloom != null)
                bloom.intensity.value = Mathf.Lerp(bloomIntensity, 0f, normalizedDepth);
        }

        private void UpdateParticles(bool underwater, Vector3 cameraPosition)
        {
            if (marineSnow == null)
                return;

            if (underwater)
            {
                marineSnow.transform.position = cameraPosition;
                if (!marineSnow.gameObject.activeSelf)
                    marineSnow.gameObject.SetActive(true);
                if (!marineSnow.isPlaying)
                    marineSnow.Play();
            }
            else if (marineSnow.gameObject.activeSelf)
            {
                marineSnow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                marineSnow.gameObject.SetActive(false);
            }
        }

        private void UpdateSurface(float waterWeight, Color fogColor, float density, float clip)
        {
            if (waterSurface == null)
                return;

            Vector3 position = waterSurface.transform.position;
            position.y = SurfaceY;
            waterSurface.transform.position = position;
            Vector2 offset = surfaceScrollSpeed * Time.time;
            effectsProperties.Clear();
            effectsProperties.SetColor(AtmosphereFog, fogColor);
            effectsProperties.SetVector(AtmosphereRange, new Vector4(density, clip, 0f, 0f));
            effectsProperties.SetFloat(WaterBlend, waterWeight);
            effectsProperties.SetVector(SurfaceScroll, new Vector4(Mathf.Repeat(offset.x, 1f),
                Mathf.Repeat(offset.y, 1f), 0f, 0f));
            waterSurface.SetPropertyBlock(effectsProperties);
        }

        private void UpdateRays(float waterWeight, float depth, Vector3 cameraPosition)
        {
            if (sunRays == null || sun == null)
                return;

            float fade = waterWeight * (1f - Mathf.SmoothStep(0f, 1f, depth / Mathf.Max(1f, rayFadeDepth)));
            Color color = rayColor;
            color.a *= fade;
            effectsProperties.Clear();
            effectsProperties.SetColor(BaseColor, color);

            Vector3 beam = sun.transform.forward;
            Vector3 surfaceAnchor = new(cameraPosition.x, SurfaceY, cameraPosition.z);
            for (int i = 0; i < sunRays.Length; i++)
            {
                Renderer ray = sunRays[i];
                if (ray == null)
                    continue;

                ray.enabled = fade > 0f;
                if (!ray.enabled)
                    continue;

                Transform strip = ray.transform;
                float sway = Mathf.Sin(Time.time * raySwaySpeed + i * 1.7f) * raySway;
                Vector3 center = surfaceAnchor + rayOrigins[i] + sun.transform.right * sway +
                    beam * (strip.localScale.y * 0.5f);
                Vector3 normal = Vector3.ProjectOnPlane(cameraPosition - center, beam);
                if (normal.sqrMagnitude < 0.0001f)
                    normal = sun.transform.up;

                strip.SetPositionAndRotation(center, Quaternion.LookRotation(normal, -beam));
                ray.SetPropertyBlock(effectsProperties);
            }
        }

        private void OnDisable()
        {
            SetActiveCamera(null);
            if (renderSettingsCaptured && gameObject.scene == SceneManager.GetActiveScene())
            {
                (RenderSettings.fog, RenderSettings.fogMode, RenderSettings.fogColor, RenderSettings.fogDensity) = originalFog;
                RenderSettings.ambientMode = originalAmbient.Mode;
                RenderSettings.ambientLight = originalAmbient.Flat;
                RenderSettings.ambientSkyColor = originalAmbient.Sky;
                RenderSettings.ambientEquatorColor = originalAmbient.Equator;
                RenderSettings.ambientGroundColor = originalAmbient.Ground;
                if (runtimeSky != null && RenderSettings.skybox == runtimeSky)
                    RenderSettings.skybox = originalSky;
            }
            renderSettingsCaptured = false;
            if (runtimeSky != null)
            {
                Destroy(runtimeSky);
                runtimeSky = null;
            }

            if (sun != null)
                (sun.color, sun.intensity, sun.cookie) = originalSun;
            if (sunData != null)
                (sunData.lightCookieSize, sunData.lightCookieOffset) = originalCookieTransform;
            if (volume != null)
            {
                volume.weight = originalVolumeWeight;
                volume.profile = originalRuntimeProfile;
            }
            if (runtimeProfile != null)
            {
                foreach (VolumeComponent component in runtimeProfile.components)
                    Destroy(component);
                Destroy(runtimeProfile);
                runtimeProfile = null;
            }

            UpdateParticles(false, Vector3.zero);
            if (waterSurface != null)
                waterSurface.SetPropertyBlock(null);
            if (sunRays != null)
            {
                for (int i = 0; i < sunRays.Length; i++)
                {
                    if (sunRays[i] != null)
                    {
                        sunRays[i].enabled = false;
                        sunRays[i].transform.localPosition = rayOrigins[i];
                    }
                }
            }
        }

        private static Gradient DepthGradient(Color shallow, Color middle, Color deep)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(shallow, 0f), new GradientColorKey(middle, 0.4f), new GradientColorKey(deep, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return gradient;
        }
    }
}
