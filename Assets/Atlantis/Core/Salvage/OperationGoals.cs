using System;
using System.Collections.Generic;
using System.Linq;

namespace Atlantis.Core
{
    public static class GameplayRules
    {
        // Keep legacy gameplay available for regression tests and save compatibility.
        public static bool LegacySystems { get; set; }
    }

    // Milestones can be completed out of order. The HUD shows the first unfinished goal.
    public sealed class OperationGoals
    {
        public static IReadOnlyList<string> Steps { get; } = Array.AsReadOnly(new[]
        {
            "dig", "deliver", "upgrade_crab", "buy_snail", "dig_snail"
        });

        internal static IReadOnlyList<string> LegacySteps { get; } = Array.AsReadOnly(new[]
        {
            "swim", "collect_small", "carry", "deliver", "sell", "upgrade", "heavy", "sonar", "wreck", "clue"
        });

        private readonly HashSet<string> done = new();

        public event Action Changed;
        public int CompletedCount => done.Count;
        private IReadOnlyList<string> ActiveSteps => GameplayRules.LegacySystems ? LegacySteps : Steps;
        public int StepCount => ActiveSteps.Count;
        public bool AllDone => done.Count == StepCount;

        public string Current
        {
            get
            {
                foreach (string step in ActiveSteps)
                    if (!done.Contains(step))
                        return step;
                return null;
            }
        }

        public bool IsDone(string step) => done.Contains(step);

        public bool Mark(string step)
        {
            if (!ActiveSteps.Contains(step) || !done.Add(step))
                return false;
            Changed?.Invoke();
            return true;
        }

        public string[] ToSaveData()
        {
            var saved = new List<string>();
            foreach (string step in ActiveSteps)
                if (done.Contains(step))
                    saved.Add(step);
            return saved.ToArray();
        }

        // Unknown ids from edited or future saves are ignored.
        public void Restore(IEnumerable<string> saved)
        {
            done.Clear();
            if (saved != null)
            {
                var ids = saved.ToArray();
                // Both versions use "deliver". An old goal list must not complete the new sand milestone.
                bool legacyList = !GameplayRules.LegacySystems &&
                    ids.Any(step => step != "deliver" && LegacySteps.Contains(step)) &&
                    !ids.Any(step => step != "deliver" && Steps.Contains(step));
                foreach (string step in ids)
                    if (ActiveSteps.Contains(step) && !(legacyList && step == "deliver"))
                        done.Add(step);
            }
            Changed?.Invoke();
        }
    }
}
