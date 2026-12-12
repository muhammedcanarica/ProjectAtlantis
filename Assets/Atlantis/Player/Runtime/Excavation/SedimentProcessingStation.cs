using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class SedimentProcessingStation : MonoBehaviour, IInteractable
    {
        [SerializeField] private BoatSedimentProcessor processor;
        [SerializeField] private SedimentStation station;
        private int interactedFrame = -1;
        private enum PromptState { Idle, Running, Saving, Ready }
        private PromptState displayedState;
        private int displayedValue;
        private string prompt;

        public BoatSedimentProcessor Processor => processor;
        public SedimentStation Kind => station;
        public string DisplayName => station == SedimentStation.Manual ? "El eleği" : "Yıkama oluğu";
        public bool IsLocked => station == SedimentStation.Sluice && !processor.HasSluice;

        public void Configure(BoatSedimentProcessor owner, SedimentStation kind)
        {
            processor = owner;
            station = kind;
        }

        public string GetPrompt(PlayerInventory inventory)
        {
            if (!GameplayRules.LegacySystems)
                return string.Empty;
            if (IsLocked)
                return "Yıkama oluğunu ekipman mağazasından al";
            var batch = processor.State.Batch(station);
            PromptState state = batch == null ? PromptState.Idle : !batch.IsComplete ? PromptState.Running :
                processor.CanReveal(station) ? PromptState.Ready : PromptState.Saving;
            int value = state switch
            {
                PromptState.Idle => processor.CapacityLitres(station),
                PromptState.Running => Mathf.Clamp((int)(batch.Progress * 100f), 0, 99),
                _ => 0
            };
            if (prompt != null && state == displayedState && value == displayedValue)
                return prompt;

            displayedState = state;
            displayedValue = value;
            return prompt = state switch
            {
                PromptState.Idle => $"{DisplayName} · yükle ve başlat ({value} L)",
                PromptState.Running => $"{DisplayName} · %{value}",
                PromptState.Ready => $"{DisplayName} · çıktıyı topla",
                _ => $"{DisplayName} · kayıt bekleniyor"
            };
        }

        public void Interact(PlayerInventory inventory)
        {
            if (!GameplayRules.LegacySystems || inventory == null || interactedFrame == Time.frameCount ||
                !inventory.TryGetComponent(out PlayerInteractor interactor) ||
                !interactor.isActiveAndEnabled || !interactor.IsInRange(GetComponent<BoxCollider>()))
                return;
            interactedFrame = Time.frameCount;
            var batch = processor.State.Batch(station);
            if (IsLocked)
                inventory.Report("Yıkama oluğunu ekipman mağazasından al");
            else if (processor.CanReveal(station))
            {
                if (processor.TryCollect(inventory, station))
                    inventory.Report(processor.DescribeOutputs(batch), changed: true);
                else
                    inventory.Report("Ortak banka dolu");
            }
            else if (batch != null)
                inventory.Report(GetPrompt(inventory));
            else if (processor.TryStart(inventory, station))
                inventory.Report($"{DisplayName} çalışıyor");
            else
                inventory.Report("Tekne deposunda işlenecek tortu yok");
        }
    }
}
