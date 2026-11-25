using System;
using System.Collections.Generic;

namespace Atlantis.Core
{
    public sealed class DiscoveryState
    {
        private readonly List<string> signals = new();
        private readonly List<string> locations = new();
        private readonly List<string> findings = new();
        private readonly List<string> journalEntries = new();

        public IReadOnlyList<string> Signals { get; }
        public IReadOnlyList<string> Locations { get; }
        public IReadOnlyList<string> Findings { get; }
        public IReadOnlyList<string> JournalEntries { get; }
        public int Revision { get; private set; }

        public DiscoveryState()
        {
            Signals = signals.AsReadOnly();
            Locations = locations.AsReadOnly();
            Findings = findings.AsReadOnly();
            JournalEntries = journalEntries.AsReadOnly();
        }

        public bool HasSignal(string id) => signals.Contains(id);
        public bool HasLocation(string id) => locations.Contains(id);
        public bool HasFinding(string id) => findings.Contains(id);

        public bool MarkSignal(string id) => Add(signals, id);
        public bool DiscoverLocation(string id) => Add(locations, id);
        public bool CollectFinding(string id) => Add(findings, id);
        public bool AddJournalEntry(string id) => Add(journalEntries, id);

        private bool Add(List<string> values, string id)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Trim() != id || values.Contains(id))
                return false;

            values.Add(id);
            Revision++;
            return true;
        }

        public ExplorationSaveData ToSaveData() => new()
        {
            signals = signals.ToArray(),
            locations = locations.ToArray(),
            findings = findings.ToArray(),
            journalEntries = journalEntries.ToArray()
        };

        public static DiscoveryState FromSaveData(ExplorationSaveData data)
        {
            var state = new DiscoveryState();
            foreach (string id in data?.signals ?? Array.Empty<string>())
                state.MarkSignal(id);
            foreach (string id in data?.locations ?? Array.Empty<string>())
                state.DiscoverLocation(id);
            foreach (string id in data?.findings ?? Array.Empty<string>())
                state.CollectFinding(id);
            foreach (string id in data?.journalEntries ?? Array.Empty<string>())
                state.AddJournalEntry(id);
            return state;
        }
    }
}
