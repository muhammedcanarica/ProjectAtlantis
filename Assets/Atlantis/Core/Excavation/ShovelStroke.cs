using System;

namespace Atlantis.Core
{
    public sealed class ShovelStroke
    {
        public const float BiteProgress = 0.4f;

        private double started = double.NegativeInfinity;
        private bool bit;
        public double Started => started;

        public float Progress(double now, double interval) =>
            (float)Math.Clamp((now - started) / interval, 0d, 1d);

        // A press still starts a stroke if the button was released between frames.
        public bool Tick(double now, double interval, bool pressed, bool held, bool canStart, float biteProgress = BiteProgress)
        {
            float progress = Progress(now, interval);
            bool bite = !double.IsNegativeInfinity(started) && !bit && progress >= biteProgress;
            bit |= bite;
            if (progress >= 1f)
            {
                Cancel();
                if (canStart && (pressed || held))
                {
                    started = now;
                    bit = false;
                }
            }
            return bite;
        }

        public void Cancel() => started = double.NegativeInfinity;
    }
}
