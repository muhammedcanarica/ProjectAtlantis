using Atlantis.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace Atlantis.Tests.EditMode
{
    public class UnderwaterAtmosphereTests
    {
        private GameObject root;
        private UnderwaterAtmosphere atmosphere;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Atmosphere evaluation");
            atmosphere = root.AddComponent<UnderwaterAtmosphere>();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(root);

        [Test]
        public void DeepWaterIsDarkerWithDenserFogAndShorterViewDistance()
        {
            var shallow = atmosphere.Evaluate(-5f);
            var deep = atmosphere.Evaluate(-150f);

            Assert.That(deep.FogColor.grayscale, Is.LessThan(shallow.FogColor.grayscale));
            Assert.That(deep.FogDensity, Is.GreaterThan(shallow.FogDensity));
            Assert.That(deep.FarClip, Is.LessThan(shallow.FarClip));
            Assert.That(deep.AmbientColor.grayscale, Is.LessThan(shallow.AmbientColor.grayscale));
            Assert.That(deep.SunIntensity, Is.LessThan(shallow.SunIntensity));
        }

        [Test]
        public void SurfaceBlendsBetweenAirAndWater()
        {
            var air = atmosphere.Evaluate(0.5f);
            var surface = atmosphere.Evaluate(0f);
            var water = atmosphere.Evaluate(-0.5f);

            Assert.That(air.IsUnderwater, Is.False);
            Assert.That(water.IsUnderwater, Is.True);
            Assert.That(air.WaterWeight, Is.Zero);
            Assert.That(water.WaterWeight, Is.EqualTo(1f));
            Assert.That(surface.WaterWeight, Is.EqualTo(0.5f));
            Assert.That(surface.FogDensity, Is.InRange(air.FogDensity, water.FogDensity));
            Assert.That(surface.FogColor.grayscale, Is.InRange(water.FogColor.grayscale, air.FogColor.grayscale));
            Assert.That(Mathf.Abs(atmosphere.Evaluate(-0.01f).FogDensity - atmosphere.Evaluate(0.01f).FogDensity),
                Is.LessThan(0.001f));
        }

        [Test]
        public void ShallowFogHidesAbyssFloorAt150Meters()
        {
            var shallowWater = atmosphere.Evaluate(-0.5f);

            Assert.That(Mathf.Exp(-shallowWater.FogDensity * 150f), Is.LessThan(0.05f));
            Assert.That(atmosphere.Evaluate(0f).FarClip, Is.LessThan(150f));
        }
    }
}
