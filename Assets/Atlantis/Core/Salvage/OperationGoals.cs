using System;
using System.Collections.Generic;

namespace Atlantis.Core
{
    // First-run guidance for the salvage loop. Goals are milestones, not a quest chain: any of them can be done in
    // any order, nothing is gated on them, and the HUD only points at the first one not done yet.
    public sealed class OperationGoals
    {
        public static IReadOnlyList<string> Steps { get; } = Array.AsReadOnly(new[]
        {
            "swim", "collect_small", "carry", "deliver", "sell", "upgrade", "heavy", "sonar", "wreck", "clue"
        });

        private readonly HashSet<string> done = new();

        public event Action Changed;
        public int CompletedCount => done.Count;
        public bool AllDone => done.Count == Steps.Count;

        public string Current
        {
            get
            {
                foreach (string step in Steps)
                    if (!done.Contains(step))
                        return step;
                return null;
            }
        }

        public bool IsDone(string step) => done.Contains(step);

        public bool Mark(string step)
        {
            if (step == null || !((IList<string>)Steps).Contains(step) || !done.Add(step))
                return false;
            Changed?.Invoke();
            return true;
        }

        public string[] ToSaveData()
        {
            var saved = new List<string>();
            foreach (string step in Steps)
                if (done.Contains(step))
                    saved.Add(step);
            return saved.ToArray();
        }

        // Unknown ids from edited or future saves are ignored.
        public void Restore(IEnumerable<string> saved)
        {
            done.Clear();
            if (saved != null)
                foreach (string step in saved)
                    if (step != null && ((IList<string>)Steps).Contains(step))
                        done.Add(step);
            Changed?.Invoke();
        }
    }
}
