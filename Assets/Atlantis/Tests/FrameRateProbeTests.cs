using Atlantis.Presentation;
using NUnit.Framework;

namespace Atlantis.Tests.EditMode
{
    public sealed class FrameRateProbeTests
    {
        [Test]
        public void ParsesOnlyAPositiveBoundedDuration()
        {
            Assert.That(FrameRateProbe.ParseSeconds(new[] { "game.exe", "-atlantisFpsProbe", "20" }), Is.EqualTo(20f));
            Assert.That(FrameRateProbe.ParseSeconds(new[] { "game.exe" }), Is.Zero);
            Assert.That(FrameRateProbe.ParseSeconds(new[] { "-atlantisFpsProbe", "-5" }), Is.Zero);
            Assert.That(FrameRateProbe.ParseSeconds(new[] { "-atlantisFpsProbe", "x" }), Is.Zero);
            Assert.That(FrameRateProbe.ParseSeconds(new[] { "-atlantisFpsProbe" }), Is.Zero);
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
    }
}
