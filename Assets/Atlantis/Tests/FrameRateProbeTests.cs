using Atlantis.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace Atlantis.Tests.EditMode
{
    public sealed class FrameRateProbeTests
    {
        [Test]
        public void ParsesPositionAndViewAnglesUsingInvariantCulture()
        {
            var previous = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
                Assert.That(FrameRateProbe.TryParsePose(new[] { "game", "-atlantisFpsAt", "12.5,-8.25,60,180,-20.5" },
                    out var position, out var angles), Is.True);
                Assert.That(position, Is.EqualTo(new UnityEngine.Vector3(12.5f, -8.25f, 60f)));
                Assert.That(angles, Is.EqualTo(new UnityEngine.Vector2(180f, -20.5f)));
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = previous;
            }
        }

        [TestCase("")]
        [TestCase("1,2,3,4")]
        [TestCase("1,2,3,4,5,6")]
        [TestCase("1,NaN,3,4,5")]
        [TestCase("1,2,Infinity,4,5")]
        public void RejectsMalformedOrNonFinitePose(string pose)
        {
            Assert.That(FrameRateProbe.TryParsePose(new[] { "-atlantisFpsAt", pose }, out _, out _), Is.False);
            Assert.That(FrameRateProbe.TryParsePose(new[] { "-atlantisFpsAt" }, out _, out _), Is.False);
            Assert.That(FrameRateProbe.TryParsePose(System.Array.Empty<string>(), out _, out _), Is.False);
        }

        [Test]
        public void StartPoseArgumentIsParsedSeparatelyFromTheProbePose()
        {
            string[] args = { "game", StartPose.Argument, "-84,-16,-50,0,30" };
            Assert.That(FrameRateProbe.TryParsePose(args, StartPose.Argument, out var position, out var angles), Is.True);
            Assert.That(position, Is.EqualTo(new Vector3(-84f, -16f, -50f)));
            Assert.That(angles, Is.EqualTo(new Vector2(0f, 30f)));
            Assert.That(FrameRateProbe.TryParsePose(args, out _, out _), Is.False, "The start pose must not trigger the FPS probe pose.");
        }

        [Test]
        public void RejectsDuplicatePoseArguments()
        {
            Assert.That(FrameRateProbe.TryParsePose(new[] { "-atlantisFpsAt", "0,0,0,0,0",
                "-atlantisFpsAt", "1,1,1,1,1" }, out _, out _), Is.False);
        }

        [Test]
        public void MovingOrRotatingTheCameraInvalidatesAStationaryProbe()
        {
            Vector3 start = new(48f, -4.3f, 110f);
            Quaternion facing = Quaternion.Euler(6f, 67f, 0f);
            Assert.That(FrameRateProbe.IsStationary(start, facing, start, facing), Is.True);
            Assert.That(FrameRateProbe.IsStationary(start, facing, start + Vector3.right * 0.005f, facing), Is.True);
            Assert.That(FrameRateProbe.IsStationary(start, facing, start + Vector3.right * 0.02f, facing), Is.False);
            Assert.That(FrameRateProbe.IsStationary(start, facing, start, Quaternion.Euler(6f, 68f, 0f)), Is.False);
        }

        [Test]
        public void ParsesOnlyAPositiveBoundedDuration()
        {
            Assert.That(FrameRateProbe.ParseSeconds(new[] { "game.exe", "-atlantisFpsProbe", "20" }), Is.EqualTo(20f));
            Assert.That(FrameRateProbe.ParseSeconds(new[] { "game.exe" }), Is.Zero);
            Assert.That(FrameRateProbe.ParseSeconds(new[] { "-atlantisFpsProbe", "-5" }), Is.Zero);
            Assert.That(FrameRateProbe.ParseSeconds(new[] { "-atlantisFpsProbe", "x" }), Is.Zero);
            Assert.That(FrameRateProbe.ParseSeconds(new[] { "-atlantisFpsProbe" }), Is.Zero);
        }

        [TestCase("5")]
        [TestCase("30")]
        public void CaptureMarksRequireASeparateRunFromTheFpsProbe(string seconds)
        {
            Assert.That(FrameRateProbe.ParseSeconds(new[] { "-atlantisFpsProbe", seconds,
                "-atlantisCapture", "vacuum", "marks" }), Is.Zero);
            Assert.That(FrameRateProbe.ParseSeconds(new[] { "-atlantisFpsProbe", seconds,
                "-atlantisCapture", "vacuum", "1", "5" }), Is.GreaterThan(0f));
        }

        [Test]
        public void OnePercentLowAveragesTheSlowestFrames()
        {
            var times = new float[200];
            for (int i = 0; i < times.Length; i++)
                times[i] = 0.01f;
            times[0] = 0.05f;
            times[1] = 0.03f;

            var (average, low) = FrameRateProbe.Summarize(times, times.Length);

            Assert.That(average, Is.EqualTo(200f / 2.06f).Within(0.01f));
            Assert.That(low, Is.EqualTo(25f).Within(0.01f)); // slowest 2 frames average 0.04 s
        }

        [Test]
        public void P99FrameMillisecondsUsesNearestRankAndOnlyRecordedSamples()
        {
            var times = new float[110];
            for (int i = 0; i < 100; i++)
                times[i] = 0.01f;
            times[0] = 0.05f;
            times[1] = 0.016f;

            FrameRateProbe.Summarize(times, 100, out float p99);
            Assert.That(p99, Is.EqualTo(16f).Within(0.001f));
            FrameRateProbe.Summarize(times, 1, out p99);
            Assert.That(p99, Is.EqualTo(50f).Within(0.001f));
        }
    }
}
