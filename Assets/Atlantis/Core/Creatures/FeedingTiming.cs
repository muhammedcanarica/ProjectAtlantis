using System;

namespace Atlantis.Core
{
    public static class FeedingTiming
    {
        public static int GetCycle(double elapsed, double period) => (int)Math.Floor(elapsed / period);

        public static bool IsInWindow(double elapsed, double period, double windowStart, double windowEnd)
        {
            if (!double.IsFinite(elapsed) || elapsed < 0 || !double.IsFinite(period) || period <= 0 ||
                windowStart < 0 || windowEnd > 1)
                return false;

            double phase = elapsed % period / period;
            return phase >= windowStart && phase <= windowEnd;
        }
    }
}
