using System;
using System.Collections.Generic;

namespace Atlantis.Core
{
    public sealed class SonarScanner
    {
        private readonly double cooldownSeconds;
        private readonly double signalDurationSeconds;
        private readonly Dictionary<string, double> visibleUntil = new();
        private double nextScanAt = double.NegativeInfinity;

        public SonarScanner(double cooldownSeconds, double signalDurationSeconds)
        {
            this.cooldownSeconds = Math.Max(0, cooldownSeconds);
            this.signalDurationSeconds = Math.Max(0, signalDurationSeconds);
        }

        public bool TryScan(double now)
        {
            if (!double.IsFinite(now) || CooldownRemaining(now) > 0)
                return false;

            nextScanAt = now + cooldownSeconds;
            return true;
        }

        public double CooldownRemaining(double now) => Math.Max(0, nextScanAt - now);

        public void Reveal(string signalId, double now)
        {
            if (!string.IsNullOrWhiteSpace(signalId) && double.IsFinite(now))
                visibleUntil[signalId] = now + signalDurationSeconds;
        }

        public bool IsVisible(string id, double now) => VisibleRemaining(id, now) > 0;

        public bool WasRevealed(string id) => id != null && visibleUntil.ContainsKey(id);

        public double VisibleRemaining(string id, double now) =>
            id != null && visibleUntil.TryGetValue(id, out double until) ? Math.Max(0, until - now) : 0;
    }
}
