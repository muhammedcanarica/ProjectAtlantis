using System.Collections.Generic;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    // Scene owner of the salvage authority. A future host would own this object and route client commands to it.
    [DefaultExecutionOrder(-100)]
    public sealed class SalvageWorld : MonoBehaviour
    {
        private static SalvageWorld instance;
        private readonly Dictionary<string, SalvageObject> objects = new();

        public SalvageAuthority Authority { get; } = new();
        public int DeliveredValue { get; private set; }
        public int DeliveredCount { get; private set; }
        public IEnumerable<SalvageObject> Objects => objects.Values;

        public static SalvageWorld Find()
        {
            if (instance == null)
                instance = FindFirstObjectByType<SalvageWorld>();
            return instance;
        }

        private void Awake() => instance = this;

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }

        internal void Register(SalvageObject item)
        {
            if (Authority.Get(item.SalvageId) != null)
                return;

            Authority.Register(item.SalvageId, item.Definition.requiredLiftKg, item.Definition.methods);
            objects[item.SalvageId] = item;
        }

        public SalvageObject FindObject(string id) => id != null && objects.TryGetValue(id, out SalvageObject item) ? item : null;

        internal void RecordDelivery(SalvageDefinition definition)
        {
            DeliveredCount++;
            if (!definition.isStoryItem)
                DeliveredValue += definition.baseValue;
        }

        // Objects that left the world for good; used by saves.
        public string[] RecoveredIds()
        {
            var ids = new List<string>();
            foreach (SalvageRecord record in Authority.Records)
                if (record.IsGone)
                    ids.Add(record.Id);
            return ids.ToArray();
        }

        public void RestoreRecovered(IEnumerable<string> ids)
        {
            if (ids == null)
                return;

            foreach (string id in ids)
            {
                SalvageObject item = FindObject(id);
                if (item == null || Authority.Get(id).IsGone)
                    continue;

                bool collected = (item.Definition.methods & SalvageTransport.Inventory) != 0;
                Authority.MarkGone(id, collected ? SalvageStatus.Collected : SalvageStatus.Delivered);
                if (!collected)
                    RecordDelivery(item.Definition);
            }
        }
    }
}
