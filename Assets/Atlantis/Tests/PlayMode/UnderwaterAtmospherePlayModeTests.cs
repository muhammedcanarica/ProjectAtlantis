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
