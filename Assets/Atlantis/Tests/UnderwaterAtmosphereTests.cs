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
            for (int step = 0; step <= 300; step++)
            {
                float depth = step * 0.1f;
                float floorDistance = 150f - depth;
                var sample = atmosphere.Evaluate(-depth);
                float transmission = Mathf.Exp(-sample.FogDensity * floorDistance)
                    * UnderwaterAtmosphere.AbyssFogTransmission(depth, 150f);
                Assert.That(sample.FarClip < floorDistance || transmission <= 0.01f, $"Depth {depth} m");
            }
        }

        [Test]
        public void CameraHeightSamplesTheSameWaterTriangleAcrossASnap()
        {
            const float time = 1.3f;
            float left = UnderwaterAtmosphere.SampleSurfaceHeight(Vector2.zero, time);
            float diagonal = UnderwaterAtmosphere.SampleSurfaceHeight(new Vector2(2f, 2f), time);
            float expected = Mathf.Lerp(left, diagonal, 0.5f);
            Assert.That(UnderwaterAtmosphere.SampleSurfaceHeight(Vector2.one, time), Is.EqualTo(expected).Within(0.0001f));
            float before = UnderwaterAtmosphere.SampleSurfaceHeight(new Vector2(0.999f, 1f), time);
            float after = UnderwaterAtmosphere.SampleSurfaceHeight(new Vector2(1.001f, 1f), time);
            Assert.That(Mathf.Abs(after - before), Is.LessThan(0.001f));
        }

        [Test]
        public void SupplementaryAbyssFogLeavesTheReefAndDeepDivingAlone()
        {
            Assert.That(UnderwaterAtmosphere.AbyssFogTransmission(10f, 90f), Is.EqualTo(1f));
            Assert.That(UnderwaterAtmosphere.AbyssFogTransmission(78f, 150f), Is.EqualTo(1f));
        }

        [Test]
        public void SubmergedFarClipIsHiddenByFogAcrossDepths()
        {
            Assert.That(atmosphere.Evaluate(-0.5f).FarClip, Is.InRange(200f, 240f));
            for (float depth = 0.5f; depth <= 150f; depth += 0.5f)
            {
                var sample = atmosphere.Evaluate(-depth);
                Assert.That(Mathf.Exp(-sample.FogDensity * sample.FarClip), Is.LessThanOrEqualTo(0.01f),
                    $"Depth {depth} m");
            }
        }
    }
}
