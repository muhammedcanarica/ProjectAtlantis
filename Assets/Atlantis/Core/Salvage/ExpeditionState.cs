using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Atlantis.Core
{
    public enum PoiKind { LootField, Shipwreck, BuriedTreasure, AncientRuin }

    // Unknown: not on the map. Located: sonar or a clue gave its rough position. Discovered: a diver reached it.
    // Completed: everything it holds was recovered.
    public enum PoiStatus { Unknown, Located, Discovered, Completed }

    public enum ExpeditionResult { Success, UnknownTarget, Locked, AlreadyDone, OutOfRange, InvalidRequest, MissingPrerequisite }

    public sealed class PoiRule
    {
        public PoiRule(string id, string requiredClueId, bool startsLocated)
        {
            Id = id;
            RequiredClueId = requiredClueId;
            StartsLocated = startsLocated;
        }

        public string Id { get; }
        public string RequiredClueId { get; }
        public bool StartsLocated { get; }
    }

    public sealed class ClueRule
    {
        public ClueRule(string id, string poiId, IReadOnlyList<string> requiredClues, IReadOnlyList<string> unlocksPois)
        {
            Id = id;
            PoiId = poiId;
            RequiredClues = requiredClues ?? Array.Empty<string>();
            UnlocksPois = unlocksPois ?? Array.Empty<string>();
        }

        public string Id { get; }
        public string PoiId { get; }
        public IReadOnlyList<string> RequiredClues { get; }
        public IReadOnlyList<string> UnlocksPois { get; }
    }

    // Single writer for the team's exploration: points of interest, Atlantis clues and buried-salvage digs.
    // Progress is shared by the operation; a repeated or second diver's request for the same step is a no-op.
    public sealed class ExpeditionState
    {
        private readonly Dictionary<string, PoiRule> pois = new();
        private readonly Dictionary<string, ClueRule> clues = new();
        private readonly Dictionary<string, PoiStatus> status = new();
        private readonly List<string> foundClues = new();
        private readonly Dictionary<string, int> digProgress = new();
        private readonly Dictionary<string, int> digRequired = new();
        private readonly HashSet<string> excavated = new();

        public event Action Changed;
        public IReadOnlyList<string> FoundClues => foundClues;
        public IEnumerable<string> PoiIds => pois.Keys;
        public IEnumerable<string> ClueIds => clues.Keys;

        public void RegisterPoi(PoiRule rule)
        {
            if (rule == null || string.IsNullOrWhiteSpace(rule.Id) || pois.ContainsKey(rule.Id))
                throw new ArgumentException("Point of interest ids must be unique.", nameof(rule));
            pois.Add(rule.Id, rule);
            status[rule.Id] = rule.StartsLocated && IsUnlocked(rule.Id) ? PoiStatus.Located : PoiStatus.Unknown;
        }

        public void RegisterClue(ClueRule rule)
        {
            if (rule == null || string.IsNullOrWhiteSpace(rule.Id) || clues.ContainsKey(rule.Id))
                throw new ArgumentException("Clue ids must be unique.", nameof(rule));
            clues.Add(rule.Id, rule);
        }

        public void RegisterDig(string buriedId, int requiredWork)
        {
            if (string.IsNullOrWhiteSpace(buriedId) || digRequired.ContainsKey(buriedId) || requiredWork < 1)
                throw new ArgumentException("Buried salvage ids must be unique and need positive work.", nameof(buriedId));
            digRequired.Add(buriedId, requiredWork);
        }

        public PoiStatus Status(string poiId) => poiId != null && status.TryGetValue(poiId, out PoiStatus value) ? value : PoiStatus.Unknown;
        public bool HasClue(string clueId) => foundClues.Contains(clueId);
        public bool IsExcavated(string buriedId) => buriedId != null && excavated.Contains(buriedId);
        public int DigProgress(string buriedId) => buriedId != null && digProgress.TryGetValue(buriedId, out int value) ? value : 0;
        public int DigRequired(string buriedId) => buriedId != null && digRequired.TryGetValue(buriedId, out int value) ? value : 0;
#if UNITY_EDITOR || ATLANTIS_DEV
        internal void ResetDeveloperDig(string id)
        {
            if (string.IsNullOrEmpty(id))
                return;
            digProgress.Remove(id);
            excavated.Remove(id);
        }
#endif
        public ClueRule Clue(string clueId) => clueId != null && clues.TryGetValue(clueId, out ClueRule rule) ? rule : null;

        // A point is unlocked when it needs no clue or its clue was found.
        public bool IsUnlocked(string poiId) =>
            poiId != null && pois.TryGetValue(poiId, out PoiRule rule) &&
            (string.IsNullOrEmpty(rule.RequiredClueId) || foundClues.Contains(rule.RequiredClueId));

        // Sonar contact. The caller has already checked range against the diver's sonar.
        public ExpeditionResult TryLocate(string poiId)
        {
            if (poiId == null || !pois.ContainsKey(poiId))
                return ExpeditionResult.UnknownTarget;
            if (!IsUnlocked(poiId))
                return ExpeditionResult.Locked;
            if (Status(poiId) != PoiStatus.Unknown)
                return ExpeditionResult.AlreadyDone;
            return Set(poiId, PoiStatus.Located);
        }

        public ExpeditionResult TryDiscover(string poiId)
        {
            if (poiId == null || !pois.ContainsKey(poiId))
                return ExpeditionResult.UnknownTarget;
            if (!IsUnlocked(poiId))
                return ExpeditionResult.Locked;
            if (Status(poiId) >= PoiStatus.Discovered)
                return ExpeditionResult.AlreadyDone;
            return Set(poiId, PoiStatus.Discovered);
        }

        public ExpeditionResult TryComplete(string poiId)
        {
            if (poiId == null || !pois.ContainsKey(poiId))
                return ExpeditionResult.UnknownTarget;
            if (Status(poiId) == PoiStatus.Completed)
                return ExpeditionResult.AlreadyDone;
            if (Status(poiId) != PoiStatus.Discovered)
                return ExpeditionResult.MissingPrerequisite;
            return Set(poiId, PoiStatus.Completed);
        }

        // Finding a clue counts once for the whole team and unlocks (locates) the points it points to.
        public ExpeditionResult TryFindClue(string clueId)
        {
            ClueRule rule = Clue(clueId);
            if (rule == null)
                return ExpeditionResult.UnknownTarget;
            if (foundClues.Contains(clueId))
                return ExpeditionResult.AlreadyDone;
            foreach (string required in rule.RequiredClues)
                if (!foundClues.Contains(required))
                    return ExpeditionResult.MissingPrerequisite;
            if (!string.IsNullOrEmpty(rule.PoiId) && !IsUnlocked(rule.PoiId))
                return ExpeditionResult.Locked;

            foundClues.Add(clueId);
            foreach (string unlocked in rule.UnlocksPois)
                if (pois.ContainsKey(unlocked) && IsUnlocked(unlocked) && Status(unlocked) == PoiStatus.Unknown)
                    status[unlocked] = PoiStatus.Located;
            Changed?.Invoke();
            return ExpeditionResult.Success;
        }

        // One dig action adds the tool's work. The excavation completes exactly once.
        public ExpeditionResult TryDig(string buriedId, int work, out bool excavatedNow)
        {
            excavatedNow = false;
            if (buriedId == null || !digRequired.TryGetValue(buriedId, out int required))
                return ExpeditionResult.UnknownTarget;
            if (work < 1)
                return ExpeditionResult.InvalidRequest;
            if (excavated.Contains(buriedId))
                return ExpeditionResult.AlreadyDone;

            int progress = Math.Min(required, DigProgress(buriedId) + work);
            digProgress[buriedId] = progress;
            if (progress >= required)
            {
                excavated.Add(buriedId);
                excavatedNow = true;
            }
            Changed?.Invoke();
            return ExpeditionResult.Success;
        }

        private ExpeditionResult Set(string poiId, PoiStatus value)
        {
            status[poiId] = value;
            Changed?.Invoke();
            return ExpeditionResult.Success;
        }

        public ExpeditionSaveData ToSaveData()
        {
            var points = new List<PoiSaveData>();
            foreach (var entry in status)
                if (entry.Value != PoiStatus.Unknown)
                    points.Add(new PoiSaveData { poiId = entry.Key, status = (int)entry.Value });
            var digs = new List<DigSaveData>();
            foreach (var entry in digProgress)
                digs.Add(new DigSaveData { buriedId = entry.Key, progress = entry.Value });
            return new ExpeditionSaveData { pois = points.ToArray(), clues = foundClues.ToArray(), digs = digs.ToArray() };
        }

        // Unknown ids are skipped; clue unlocks are replayed so an edited save cannot skip the chain order.
        public void Restore(ExpeditionSaveData data)
        {
            foundClues.Clear();
            digProgress.Clear();
            excavated.Clear();
            foreach (string id in new List<string>(status.Keys))
                status[id] = pois[id].StartsLocated && string.IsNullOrEmpty(pois[id].RequiredClueId) ? PoiStatus.Located : PoiStatus.Unknown;

            if (data != null)
            {
                var pending = new List<string>(data.clues ?? Array.Empty<string>());
                bool progressed = true;
                while (progressed)
                {
                    progressed = false;
                    foreach (string clue in pending.ToArray())
                        if (TryFindClueSilently(clue))
                        {
                            pending.Remove(clue);
                            progressed = true;
                        }
                }

                foreach (PoiSaveData point in data.pois ?? Array.Empty<PoiSaveData>())
                    if (point != null && pois.ContainsKey(point.poiId) && IsUnlocked(point.poiId) &&
                        point.status >= (int)PoiStatus.Located && point.status <= (int)PoiStatus.Completed &&
                        point.status > (int)status[point.poiId])
                        status[point.poiId] = (PoiStatus)point.status;

                foreach (DigSaveData dig in data.digs ?? Array.Empty<DigSaveData>())
                    if (dig != null && digRequired.TryGetValue(dig.buriedId, out int required) && dig.progress > 0)
                    {
                        digProgress[dig.buriedId] = Math.Min(required, dig.progress);
                        if (dig.progress >= required)
                            excavated.Add(dig.buriedId);
                    }
            }
            Changed?.Invoke();
        }

        private bool TryFindClueSilently(string clueId)
        {
            Action listeners = Changed;
            Changed = null;
            try
            {
                return TryFindClue(clueId) == ExpeditionResult.Success;
            }
            finally
            {
                Changed = listeners;
            }
        }
    }

    [Serializable, DataContract]
    public sealed class ExpeditionSaveData
    {
        [DataMember(IsRequired = true)]
        public PoiSaveData[] pois;
        [DataMember(IsRequired = true)]
        public string[] clues;
        [DataMember(IsRequired = true)]
        public DigSaveData[] digs;
    }

    [Serializable, DataContract]
    public sealed class PoiSaveData
    {
        [DataMember(IsRequired = true)]
        public string poiId;
        [DataMember(IsRequired = true)]
        public int status;
    }

    [Serializable, DataContract]
    public sealed class DigSaveData
    {
        [DataMember(IsRequired = true)]
        public string buriedId;
        [DataMember(IsRequired = true)]
        public int progress;
    }

    // Position of a fixed salvage object that was moved and dropped but not recovered.
    [Serializable, DataContract]
    public sealed class SalvagePositionSaveData
    {
        [DataMember(IsRequired = true)]
        public string id;
        [DataMember(IsRequired = true)]
        public float x;
        [DataMember(IsRequired = true)]
        public float y;
        [DataMember(IsRequired = true)]
        public float z;
        // Optional (absent before P6): 0 resting/dropped, 1 rising on a balloon, 2 floating at the surface.
        [DataMember]
        public int floating;
        [DataMember]
        public float balloonKg;
        [DataMember(EmitDefaultValue = false)]
        public BalloonAttachmentSaveData[] attachments;
    }

    [Serializable, DataContract]
    public sealed class BalloonAttachmentSaveData
    {
        [DataMember(IsRequired = true)]
        public string socketId;
        [DataMember(IsRequired = true)]
        public float capacityKg;
    }
}
