using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    // The panel is a child so the stable barrier stays available for saves after opening.
    public sealed class CuttableBarrier : MonoBehaviour
    {
        [SerializeField] private string barrierId;
        [SerializeField, Min(0.1f)] private float cutSeconds = 2.4f;
        [SerializeField] private GameObject panel;
        [SerializeField] private bool startsOpen;

        public string Id => barrierId;
        public float CutSeconds => cutSeconds;
        public float Seconds { get; private set; }
        public bool StartsOpen => startsOpen;
        public bool Opened => StartsOpen || Seconds >= cutSeconds;
        public float Progress => Seconds / cutSeconds;

        public void Configure(string id, GameObject closedPanel, bool startsOpen = false)
        {
            barrierId = id;
            panel = closedPanel;
            this.startsOpen = startsOpen;
            if (panel != null)
                panel.SetActive(!Opened);
        }

        internal bool Cut(float delta)
        {
            if (Opened || panel == null || !isActiveAndEnabled || delta <= 0f)
                return false;
            Seconds = EquipmentRules.AdvanceCut(Seconds, delta, cutSeconds);
            if (Opened)
                panel.SetActive(false);
            return true;
        }

        public CutBarrierSaveData Capture() => Seconds > 0f
            ? new CutBarrierSaveData { id = Id, seconds = Seconds, opened = Seconds >= cutSeconds }
            : null;

        public void Restore(CutBarrierSaveData data)
        {
            Seconds = data?.seconds ?? 0f;
            if (panel != null)
                panel.SetActive(!Opened);
        }
    }
}
