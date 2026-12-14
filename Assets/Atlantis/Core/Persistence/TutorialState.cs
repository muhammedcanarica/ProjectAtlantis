using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Atlantis.Core
{
    [Serializable, DataContract]
    public sealed class TutorialSaveData
    {
        [DataMember(IsRequired = true)] public string[] completed = Array.Empty<string>();
        [DataMember(IsRequired = true)] public bool skipped;
        [DataMember(IsRequired = true)] public bool underway;
        [DataMember(IsRequired = true)] public double seconds;
        [DataMember(IsRequired = true)] public int collected;
        [DataMember(IsRequired = true)] public int scrap;
        [DataMember(IsRequired = true)] public int fiber;
        [DataMember(IsRequired = true)] public int crystal;
        [DataMember(IsRequired = true)] public bool recoverBag;
        [DataMember] public bool resultPending;
        [DataMember(EmitDefaultValue = false)] public bool whaleGuideSeen;
        [DataMember(EmitDefaultValue = false)] public bool whaleGuidePending;
    }

    public sealed class TutorialState
    {
        public static IReadOnlyList<string> Steps { get; } = Array.AsReadOnly(new[]
        {
            "look", "swim", "ascend", "descend", "refill", "marker", "scrap", "fiber", "saddle",
            "manta", "equip_saddle", "mount", "dismount", "return_first",
            "crystal_cave", "crystal", "more_scrap", "shark", "sonar", "equip_sonar", "command",
            "scan", "tablet_cave", "tablet", "journal", "return_second"
        });

        private const string FirstReturn = "return_first";
        private const string LastReturn = "return_second";
        private readonly HashSet<string> completed = new();

        public bool Skipped { get; set; }
        public bool WhaleGuideSeen { get; set; }
        public bool WhaleGuidePending { get; set; }
        public bool Underway { get; private set; }
        public bool PrototypeGoalCompleted => HasCompleted("tablet");
        public bool Finished => HasCompleted(LastReturn);
        public bool ResultPending { get; private set; }
        public int Expedition => HasCompleted(FirstReturn) ? 2 : 1;
        public string CurrentStep
        {
            get
            {
                if (Finished)
                    return null;
                if (PrototypeGoalCompleted)
                    return LastReturn;
                if (Expedition == 1)
                    return ReadyForFirstReturn(completed) ? FirstReturn : FirstIncomplete(FirstExpeditionSteps);
                return FirstIncomplete(SecondExpeditionSteps);
            }
        }
        private static readonly string[] FirstExpeditionSteps = Steps.TakeWhile(step => step != FirstReturn).ToArray();
        private static readonly string[] SecondExpeditionSteps = Steps.Skip(FirstExpeditionSteps.Length + 1)
            .TakeWhile(step => step != LastReturn).ToArray();
        public double Seconds { get; private set; }
        public int Collected { get; private set; }
        private int scrap;
        private int fiber;
        private int crystal;
        public bool RecoverBag { get; set; }

        public bool HasCompleted(string step) => completed.Contains(step);

        private string FirstIncomplete(string[] steps)
        {
            foreach (string step in steps)
                if (!HasCompleted(step))
                    return step;
            return null;
        }

        // Irreversible actions can happen before their prompt, for example gathering on a shortcut.
        public bool Complete(string step) => step != FirstReturn && step != LastReturn &&
            Steps.Contains(step) && completed.Add(step);

        public bool LeaveCamp()
        {
            if (Underway || Finished)
                return false;
            Underway = true;
            return true;
        }

        public bool ReturnToCamp()
        {
            if (Finished)
                return false;
            if (PrototypeGoalCompleted)
            {
                Underway = false;
                ResultPending = true;
                return completed.Add(LastReturn);
            }
            if (!Underway || Expedition != 1 || !ReadyForFirstReturn(completed))
                return false;
            Underway = false;
            return completed.Add(FirstReturn);
        }

        public bool MarkResultShown()
        {
            if (!ResultPending)
                return false;
            ResultPending = false;
            return true;
        }

        public void Tick(double delta)
        {
            if (!Finished)
                Seconds += delta;
        }

        public bool RecordHarvest(string itemId, int amount)
        {
            if (Finished || amount <= 0)
                return false;
            Collected = AddAmount(Collected, amount);
            switch (itemId)
            {
                case "item.scrap":
                    scrap = AddAmount(scrap, amount);
                    bool first = scrap >= 3 && Complete("scrap");
                    bool second = scrap >= 5 && Complete("more_scrap");
                    return first || second;
                case "item.fiber":
                    fiber = AddAmount(fiber, amount);
                    return fiber >= 2 && Complete("fiber");
                case "item.crystal":
                    crystal = AddAmount(crystal, amount);
                    return crystal >= 2 && Complete("crystal");
                default:
                    return false;
            }
        }

        private static int AddAmount(int current, int amount) => (int)Math.Min(int.MaxValue, (long)current + amount);

        public TutorialSaveData ToSaveData() => new()
        {
            completed = Steps.Where(HasCompleted).ToArray(), skipped = Skipped, underway = Underway,
            seconds = Seconds, collected = Collected, scrap = scrap, fiber = fiber, crystal = crystal,
            recoverBag = RecoverBag, resultPending = ResultPending, whaleGuideSeen = WhaleGuideSeen,
            whaleGuidePending = WhaleGuidePending
        };

        public static TutorialState FromSaveData(TutorialSaveData data)
        {
            var state = new TutorialState
            {
                Skipped = data.skipped, Underway = data.underway, Seconds = data.seconds,
                Collected = data.collected, scrap = data.scrap, fiber = data.fiber, crystal = data.crystal,
                RecoverBag = data.recoverBag, ResultPending = data.resultPending, WhaleGuideSeen = data.whaleGuideSeen,
                WhaleGuidePending = data.whaleGuidePending && !data.whaleGuideSeen
            };
            state.completed.UnionWith(data.completed);
            return state;
        }

        public static bool IsValid(TutorialSaveData data)
        {
            if (data?.completed == null || !double.IsFinite(data.seconds) || data.seconds < 0 || data.collected < 0)
                return false;
            if (data.scrap < 0 || data.fiber < 0 || data.crystal < 0 ||
                Math.Min(int.MaxValue, (long)data.scrap + data.fiber + data.crystal) > data.collected)
                return false;
            var steps = new HashSet<string>(data.completed);
            if (steps.Count != data.completed.Length || !steps.IsSubsetOf(Steps))
                return false;
            if (steps.Contains(FirstReturn) && !ReadyForFirstReturn(steps))
                return false;
            return steps.Contains(LastReturn)
                ? steps.Contains("tablet") && !data.underway
                : !data.resultPending;
        }

        private static bool ReadyForFirstReturn(HashSet<string> steps) =>
            steps.Contains("equip_saddle") && steps.Contains("mount") && steps.Contains("dismount");
    }
}
