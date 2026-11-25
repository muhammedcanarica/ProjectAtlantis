using System.Collections;
using System.Reflection;
using Atlantis.Player;
using Atlantis.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Atlantis.Tests.PlayMode
{
    public class UnderwaterAtmospherePlayModeTests
    {
        private GameObject root;
        private Scene originalScene;
        private Scene testScene;
        private VitalsProfile profile;
        private Camera view;
        private Light sun;
        private ParticleSystem snow;
        private UnderwaterAtmosphere atmosphere;
        private GameObject surface;

        [SetUp]
        public void SetUp()
        {
            originalScene = SceneManager.GetActiveScene();
            testScene = SceneManager.CreateScene("Underwater Atmosphere Test");
            SceneManager.SetActiveScene(testScene);
            root = new GameObject("Atmosphere test rig");
            view = Child("View").AddComponent<Camera>();
            view.transform.position = Vector3.down * 5f;
            sun = Child("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            snow = Child("Marine snow").AddComponent<ParticleSystem>();
            snow.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            snow.gameObject.SetActive(false);

            var host = Child("Atmosphere");
            host.SetActive(false);
            atmosphere = host.AddComponent<UnderwaterAtmosphere>();
            profile = ScriptableObject.CreateInstance<VitalsProfile>();
            SetField("playerCamera", view);
            SetField("vitalsProfile", profile);
            SetField("sun", sun);
            SetField("marineSnow", snow);
            surface = Child("Water Surface");
            SetField("waterSurface", surface.AddComponent<MeshRenderer>());
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            root.SetActive(false);
            SceneManager.SetActiveScene(originalScene);
            Object.Destroy(profile);
            yield return SceneManager.UnloadSceneAsync(testScene);
        }

        [UnityTest]
        public IEnumerator CameraDepthDrivesFogAmbientSkySunAndSnow()
        {
            atmosphere.gameObject.SetActive(true);
            yield return null;

            float shallowFog = RenderSettings.fogDensity;
            Color shallowAmbient = RenderSettings.ambientLight;
            Color shallowSky = view.backgroundColor;
            float shallowSun = sun.intensity;
            float shallowClip = view.farClipPlane;
            Assert.That(RenderSettings.fog, Is.True);
            Assert.That(RenderSettings.fogMode, Is.EqualTo(FogMode.Exponential));
            Assert.That(RenderSettings.ambientMode, Is.EqualTo(AmbientMode.Flat));
            Assert.That(view.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor));
            Assert.That(snow.isPlaying, Is.True);

            view.transform.position = Vector3.down * 150f;
            yield return null;

            Assert.That(RenderSettings.fogDensity, Is.GreaterThan(shallowFog));
            Assert.That(RenderSettings.ambientLight.grayscale, Is.LessThan(shallowAmbient.grayscale));
            Assert.That(view.backgroundColor.grayscale, Is.LessThan(shallowSky.grayscale));
            Assert.That(view.backgroundColor, Is.EqualTo(RenderSettings.fogColor));
            Assert.That(sun.intensity, Is.LessThan(shallowSun));
            Assert.That(view.farClipPlane, Is.LessThan(shallowClip));
            Assert.That(snow.transform.position, Is.EqualTo(view.transform.position));
        }

        [UnityTest]
        public IEnumerator SurfaceFogBlendsWhileParticlesAndCookieWaitForHysteresis()
        {
            profile.settings.waterSurfaceY = 2f;
            SetField("waterSurface", null);
            SetField("causticCookie", Texture2D.whiteTexture);
            view.transform.position = Vector3.up * 1.99f;
            atmosphere.gameObject.SetActive(true);
            yield return null;

            float waterFog = RenderSettings.fogDensity;
            float waterSun = sun.intensity;
            Assert.That(snow.gameObject.activeSelf, Is.True);
            Assert.That(sun.cookie, Is.EqualTo(Texture2D.whiteTexture));

            view.transform.position = Vector3.up * 2.01f;
            yield return null;

            float blendedFog = RenderSettings.fogDensity;
            Assert.That(blendedFog, Is.LessThan(waterFog));
            Assert.That(waterFog - blendedFog, Is.LessThan(0.001f));
            Assert.That(sun.intensity, Is.GreaterThan(waterSun));
            Assert.That(view.backgroundColor, Is.EqualTo(RenderSettings.fogColor));
            Assert.That(snow.gameObject.activeSelf, Is.True);
            Assert.That(sun.cookie, Is.EqualTo(Texture2D.whiteTexture));

            view.transform.position = Vector3.up * 2.2f;
            yield return null;
            Assert.That(snow.gameObject.activeSelf, Is.False);
            Assert.That(sun.cookie, Is.Null);

            view.transform.position = Vector3.up * 1.99f;
            yield return null;
            Assert.That(RenderSettings.fogDensity, Is.EqualTo(waterFog));
            Assert.That(snow.gameObject.activeSelf, Is.False);
            Assert.That(sun.cookie, Is.Null);

            view.transform.position = Vector3.up * 1.8f;
            yield return null;
            Assert.That(snow.isPlaying, Is.True);
            Assert.That(sun.cookie, Is.EqualTo(Texture2D.whiteTexture));
        }

        [Test]
        public void CrestAndTroughDriveWaterBlendAndEffectsAtAStillCamera()
        {
            view.transform.position = Vector3.zero;
            SetField("causticCookie", Texture2D.whiteTexture);
            atmosphere.gameObject.SetActive(true);
            var update = typeof(UnderwaterAtmosphere).GetMethod("UpdateAtmosphere",
                BindingFlags.Instance | BindingFlags.NonPublic);
            var properties = new MaterialPropertyBlock();
            var renderer = surface.GetComponent<Renderer>();

            void AssertState(float time, bool submerged, float expectedBlend)
            {
                update.Invoke(atmosphere, new object[] { time });
                renderer.GetPropertyBlock(properties);
                Assert.That(properties.GetFloat(Shader.PropertyToID("_WaterBlend")), Is.EqualTo(expectedBlend).Within(0.0001f));
                Assert.That(snow.gameObject.activeSelf, Is.EqualTo(submerged));
                Assert.That(sun.cookie, Is.EqualTo(submerged ? Texture2D.whiteTexture : null));
                Assert.That(view.transform.position, Is.EqualTo(Vector3.zero));
            }

            float BlendAt(float time) => Mathf.SmoothStep(0f, 1f,
                0.5f + UnderwaterAtmosphere.SampleSurfaceHeight(Vector2.zero, time));
            Assert.That(UnderwaterAtmosphere.SampleSurfaceHeight(Vector2.zero, 0.8f), Is.LessThan(-0.12f));
            Assert.That(UnderwaterAtmosphere.SampleSurfaceHeight(Vector2.zero, 2.5f), Is.GreaterThan(0.12f));
            AssertState(0.8f, false, BlendAt(0.8f));
            AssertState(0f, false, 0.5f);
            AssertState(2.5f, true, BlendAt(2.5f));
            AssertState(0f, true, 0.5f);
            AssertState(0.8f, false, BlendAt(0.8f));
        }

        [UnityTest]
        public IEnumerator DisabledPlayerCameraHandsAtmosphereAndPostProcessingToMainCamera()
        {
            SetField("volume", Child("Atmosphere Volume").AddComponent<Volume>());
            Camera[] existingCameras = Camera.allCameras;
            foreach (Camera camera in existingCameras)
            {
                if (camera.CompareTag("MainCamera"))
                    camera.enabled = false;
            }

            try
            {
                var fallback = Child("Fallback View").AddComponent<Camera>();
                fallback.tag = "MainCamera";
                fallback.transform.position = Vector3.down * 100f;
                var fallbackData = fallback.GetUniversalAdditionalCameraData();
                fallbackData.renderPostProcessing = false;
                atmosphere.gameObject.SetActive(true);
                yield return null;
                float shallowFog = RenderSettings.fogDensity;
                Assert.That(fallbackData.renderPostProcessing, Is.False);

                view.enabled = false;
                yield return null;
                Assert.That(fallback.backgroundColor, Is.EqualTo(RenderSettings.fogColor));
                Assert.That(RenderSettings.fogDensity, Is.GreaterThan(shallowFog));
                Assert.That(fallbackData.renderPostProcessing, Is.True);

                view.enabled = true;
                yield return null;
                Assert.That(fallbackData.renderPostProcessing, Is.False);
            }
            finally
            {
                foreach (Camera camera in existingCameras)
                {
                    if (camera != null && camera.CompareTag("MainCamera"))
                        camera.enabled = true;
                }
            }
        }

        [UnityTest]
        public IEnumerator ReparentedMountCameraStillUsesWorldHeight()
        {
            atmosphere.gameObject.SetActive(true);
            yield return null;
            float shallowFog = RenderSettings.fogDensity;

            Transform seat = Child("Mount seat").transform;
            seat.position = Vector3.down * 100f;
            view.transform.SetParent(seat, false);
            view.transform.localPosition = Vector3.zero;
            yield return null;

            Assert.That(RenderSettings.fogDensity, Is.GreaterThan(shallowFog));
            Assert.That(snow.transform.position, Is.EqualTo(seat.position));
        }

        [UnityTest]
        public IEnumerator WaterSurfaceSnapsToTheCameraOnFootAndOnMount()
        {
            atmosphere.gameObject.SetActive(true);
            view.transform.position = new Vector3(3.3f, -5f, -5.6f);
            yield return null;
            Assert.That(surface.transform.position, Is.EqualTo(new Vector3(4f, 0f, -6f)));
            view.transform.position += new Vector3(0.3f, 0f, 0.3f);
            yield return null;
            Assert.That(surface.transform.position, Is.EqualTo(new Vector3(4f, 0f, -6f)));

            Transform seat = Child("Mount seat").transform;
            seat.position = new Vector3(-7.3f, -12f, 9.5f);
            view.transform.SetParent(seat, false);
            view.transform.localPosition = new Vector3(0.5f, 1f, 0.1f);
            yield return null;
            Assert.That(surface.transform.position, Is.EqualTo(new Vector3(-6f, 0f, 10f)));
        }

        [UnityTest]
        public IEnumerator ScenesWithoutAnActiveAtmosphereKeepTheirOwnRenderSettings()
        {
            bool fogEnabled = RenderSettings.fog;
            Color background = view.backgroundColor;
            float farClip = view.farClipPlane;
            yield return null;
            Assert.That(RenderSettings.fog, Is.EqualTo(fogEnabled));
            Assert.That(view.backgroundColor, Is.EqualTo(background));

            atmosphere.gameObject.SetActive(true);
            yield return null;
            atmosphere.gameObject.SetActive(false);
            yield return null;

            Assert.That(RenderSettings.fog, Is.EqualTo(fogEnabled));
            Assert.That(view.backgroundColor, Is.EqualTo(background));
            Assert.That(view.farClipPlane, Is.EqualTo(farClip));
            LogAssert.NoUnexpectedReceived();
        }

        private GameObject Child(string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(root.transform, false);
            return child;
        }

        private void SetField(string name, object value) =>
            typeof(UnderwaterAtmosphere).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(atmosphere, value);
    }
}
