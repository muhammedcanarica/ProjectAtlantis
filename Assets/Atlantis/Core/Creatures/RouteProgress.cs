using System;

namespace Atlantis.Core
{
    public enum RouteStatus { Progressing, Reorient, Abort }

    public sealed class RouteProgress
    {
        private readonly double stallSeconds;
        private readonly int maxAttempts;
        private readonly float minProgress;
        private float bestDistance = float.PositiveInfinity;
        private double lastProgressAt;

        public RouteProgress(double stallSeconds = 2, int maxAttempts = 3, float minProgress = 0.05f)
        {
            this.stallSeconds = Math.Max(0, stallSeconds);
            this.maxAttempts = Math.Max(1, maxAttempts);
            this.minProgress = Math.Max(0, minProgress);
        }

        public int Attempts { get; private set; }

        public RouteStatus Update(float distanceToTarget, double now)
        {
            if (Attempts >= maxAttempts)
                return RouteStatus.Abort;

            if (distanceToTarget < bestDistance && bestDistance - distanceToTarget >= minProgress)
            {
                // Progress restarts the stall timer; failed attempts still count for the whole task.
                lastProgressAt = now;
                bestDistance = distanceToTarget;
                return RouteStatus.Progressing;
            }

            if (now - lastProgressAt < stallSeconds)
                return RouteStatus.Progressing;

            lastProgressAt = now;
            return ++Attempts >= maxAttempts ? RouteStatus.Abort : RouteStatus.Reorient;
        }

        public void Reset(double now)
        {
            lastProgressAt = now;
            bestDistance = float.PositiveInfinity;
            Attempts = 0;
        }
    }
}
