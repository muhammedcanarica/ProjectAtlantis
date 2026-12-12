using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [DefaultExecutionOrder(110)]
    [RequireComponent(typeof(PlayerVitals))]
    public sealed class PlayerInventory : MonoBehaviour
    {
        [SerializeField] private GameContent content;
        [SerializeField, Min(0)] private int startingBagCapacity = 12;
        [SerializeField, Min(0)] private int startingToolTier = 1;

        private PlayerVitals vitals;

        public GameContent Content => content;
        public InventoryState State { get; private set; }
        public event Action Changed;
        public event Action SaveRequested;
        public string LastMessage { get; private set; }
        public float LastMessageTime { get; private set; }

        private void Awake()
        {
            vitals = GetComponent<PlayerVitals>();
            State = new InventoryState(startingBagCapacity, startingToolTier);
        }

        private void OnEnable() => vitals.Died += HandleDeath;

        private void OnDisable() => vitals.Died -= HandleDeath;

        private void Update()
        {
            if (ClearRiskAtRefill())
                Changed?.Invoke();
        }

        public void RequestSave() => SaveRequested?.Invoke();

        public void CompleteTutorial(string step)
        {
            if (TryGetComponent(out PlayerExploration exploration))
                exploration.CompleteTutorial(step);
        }

        public void RestoreInventory(InventoryState state)
        {
            State = state;
            Changed?.Invoke();
        }

        public string DisplayName(string id) => content != null ? content.DisplayName(id) : id;

        public void Report(string message, bool changed = false)
        {
            LastMessage = message;
            LastMessageTime = Time.unscaledTime;
            if (changed)
            {
                ClearRiskAtRefill();
                Changed?.Invoke();
            }
        }

        internal string GetUpgradeError(RecipeDefinition recipe)
        {
            if (recipe.effect == RecipeEffect.BagCapacity && recipe.bagCapacity <= State.Bag.Capacity)
                return "Çanta kapasitesi mevcut kapasiteden büyük olmalı";

            if (recipe.effect == RecipeEffect.DepthTier)
            {
                DiverVitals current = vitals.Vitals;
                if (current == null ||
                    !float.IsFinite(recipe.oxygenCapacity) || !float.IsFinite(recipe.safeDepth) ||
                    recipe.oxygenCapacity <= 0f || recipe.safeDepth <= 0f ||
                    (recipe.oxygenCapacity <= current.OxygenCapacity && recipe.safeDepth <= current.SafeDepth))
                    return "Modül oksijen kapasitesini veya güvenli derinliği artırmalı";
            }

            return null;
        }

        internal CraftResult? TryCraft(RecipeDefinition recipe)
        {
            if (!GameplayRules.LegacySystems)
                return null;
            string upgradeError = GetUpgradeError(recipe);
            if (upgradeError != null)
            {
                Report(upgradeError);
                return null;
            }

            CraftResult result = State.TryCraft(recipe.output.id, recipe.costs, recipe.requiredPlanId);
            if (result != CraftResult.Success)
            {
                Report("Üretim koşulları karşılanmadı");
                return result;
            }

            ApplyRecipeEffect(recipe);

            Report($"{recipe.displayName} üretildi", changed: true);
            if (recipe.output.id == "item.saddle")
                CompleteTutorial("saddle");
            if (recipe.output.id == "item.shark_sonar")
                CompleteTutorial("sonar");
            RequestSave();
            return result;
        }

        private void ApplyRecipeEffect(RecipeDefinition recipe)
        {
            switch (recipe.effect)
            {
                case RecipeEffect.BagCapacity:
                    State.Bag.Capacity = recipe.bagCapacity;
                    break;
                case RecipeEffect.DepthTier:
                    DiverVitals current = vitals.Vitals;
                    current.ApplyDepthTier(Mathf.Max(current.OxygenCapacity, recipe.oxygenCapacity),
                        Mathf.Max(current.SafeDepth, recipe.safeDepth));
                    break;
            }
        }

#if UNITY_EDITOR || ATLANTIS_DEV
        internal void GrantDeveloperRecipe(RecipeDefinition recipe)
        {
            if (!string.IsNullOrEmpty(recipe.requiredPlanId))
                State.Plans.Add(recipe.requiredPlanId);
            if (!State.Equipment.Add(recipe.output.id))
                return;
            if (GetUpgradeError(recipe) == null)
                ApplyRecipeEffect(recipe);
        }
#endif

        private bool ClearRiskAtRefill()
        {
            if (!GameplayRules.LegacySystems || !vitals.IsRefilling || State.AtRisk.Count == 0)
                return false;

            State.ClearAtRisk();
            return true;
        }

        private void HandleDeath()
        {
            if (ClearRiskAtRefill())
            {
                Changed?.Invoke();
                return;
            }

            if (State.AtRisk.Count == 0)
                return;

            RecoveryBag.Spawn(vitals, transform.position, State.TakeAtRisk());
            if (TryGetComponent(out PlayerExploration exploration))
                exploration.Tutorial.RecoverBag = true;
            Report("Riskli kaynaklar kurtarma çantasına düştü", changed: true);
        }
    }
}
