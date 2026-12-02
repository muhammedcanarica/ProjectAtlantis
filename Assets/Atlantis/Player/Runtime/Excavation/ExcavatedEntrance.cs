using System;
using UnityEngine;

namespace Atlantis.Player
{
    // The sand plug stays solid until the published cut clears the whole doorway.
    [DefaultExecutionOrder(-25)]
    public sealed class ExcavatedEntrance : MonoBehaviour, IInteractable
    {
        [SerializeField] private ExcavationSite site;
        [SerializeField] private string entranceId;
        [SerializeField] private GameObject sandPlug;
        [SerializeField] private Bounds footprint;
        private int displayedPercent = -1;
        private string prompt;

        public ExcavationSite Site => site;
        public string Id => entranceId;
        public bool Opened { get; private set; }
        public Bounds Footprint => footprint;
        public event Action<Vector3> Revealed;

        public void Configure(ExcavationSite region, string id, GameObject plug, Bounds entranceFootprint)
        {
            site = region;
            entranceId = id;
            sandPlug = plug;
            footprint = entranceFootprint;
        }

        public string GetPrompt(PlayerInventory inventory) => Opened ? string.Empty : prompt;

        public void Interact(PlayerInventory inventory)
        {
            if (!Opened)
                inventory?.Report(prompt);
        }

        private void OnEnable()
        {
            site.ChunksRebuilt += Evaluate;
            Evaluate();
        }

        private void OnDisable() => site.ChunksRebuilt -= Evaluate;

        private void Evaluate()
        {
            if (Opened || !site.IsPublished(footprint))
                return;

            bool restored = site.IsExposed(entranceId);
            float fraction = site.ExposedFraction(footprint, footprint.max.y);
            if (!restored && fraction < 1f)
            {
                int percent = Mathf.FloorToInt(fraction * 100f);
                if (percent != displayedPercent)
                {
                    displayedPercent = percent;
                    prompt = $"Girişi kazarak aç: %{percent:00} açık";
                }
                return;
            }

            Opened = true;
            sandPlug.SetActive(false);
            if (restored)
                return;

            site.MarkExposed(entranceId);
            Revealed?.Invoke(footprint.center);
            var world = SalvageWorld.Find(gameObject.scene);
            if (world != null)
                foreach (SalvageCarrier carrier in world.Carriers)
                    if (carrier.TryGetComponent(out PlayerInventory inventory))
                    {
                        inventory.Report("Gömülü odanın girişi açıldı.");
                        inventory.RequestSave();
                    }
        }
    }
}
