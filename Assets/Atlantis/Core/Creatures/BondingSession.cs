using System;
using System.Collections.Generic;

namespace Atlantis.Core
{
    public enum BondingState { Idle, Active, Succeeded, Failed, Cancelled }

    public sealed class BondingSession
    {
        private readonly int requiredSteps;
        private readonly double timeoutSeconds;
        private readonly double retryCooldownSeconds;
        private readonly HashSet<int> submittedTargets = new();
        private double deadline;
        private double retryAt;

        public BondingSession(int requiredSteps = 3, double timeoutSeconds = 60, double retryCooldownSeconds = 10)
        {
            this.requiredSteps = Math.Max(1, requiredSteps);
            this.timeoutSeconds = Math.Max(0, timeoutSeconds);
            this.retryCooldownSeconds = Math.Max(0, retryCooldownSeconds);
        }

        public BondingState State { get; private set; }
        public int Progress { get; private set; }
        public bool IsBonded => State == BondingState.Succeeded;

        public bool TryStart(double now)
        {
            Update(now);
            if (State == BondingState.Active || IsBonded || CooldownRemaining(now) > 0)
                return false;

            Progress = 0;
            submittedTargets.Clear();
            deadline = now + timeoutSeconds;
            State = BondingState.Active;
            return true;
        }

        public bool Submit(int targetId, bool valid, double now)
        {
            if (State != BondingState.Active || submittedTargets.Contains(targetId))
                return false;

            Update(now);
            if (State != BondingState.Active)
                return false;

            submittedTargets.Add(targetId);
            if (!valid)
            {
                Fail(now);
                return true;
            }

            if (++Progress == requiredSteps)
                State = BondingState.Succeeded;
            return true;
        }

        public void Update(double now)
        {
            if (State == BondingState.Active && now >= deadline)
                Fail(now);
        }

        public void Cancel()
        {
            if (State == BondingState.Active)
                State = BondingState.Cancelled;
        }

        public double CooldownRemaining(double now) =>
            State == BondingState.Failed ? Math.Max(0, retryAt - now) : 0;

        public double TimeRemaining(double now) =>
            State == BondingState.Active ? Math.Max(0, deadline - now) : 0;

        private void Fail(double now)
        {
            retryAt = now + retryCooldownSeconds;
            State = BondingState.Failed;
        }
    }
}
