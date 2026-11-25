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
                    !(recipe.oxygenCapacity > Mathf.Max(0f, current.OxygenCapacity)) ||
                    !(recipe.safeDepth > Mathf.Max(0f, current.SafeDepth)))
                    return "Modül oksijen kapasitesini ve güvenli derinliği artırmalı";
            }

            return null;
        }

        internal CraftResult? TryCraft(RecipeDefinition recipe)
        {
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

            switch (recipe.effect)
            {
                case RecipeEffect.BagCapacity:
                    State.Bag.Capacity = recipe.bagCapacity;
                    break;
                case RecipeEffect.DepthTier:
                    vitals.Vitals.ApplyDepthTier(recipe.oxygenCapacity, recipe.safeDepth);
                    break;
            }

            Report($"{recipe.displayName} üretildi", changed: true);
            return result;
        }

        private bool ClearRiskAtRefill()
        {
            if (!vitals.IsRefilling || State.AtRisk.Count == 0)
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

            Vector3 deathPosition = transform.position;
            Vector3 position = vitals.Depth > vitals.Vitals.SafeDepth
                ? FindSafeRecoveryPosition(deathPosition)
                : deathPosition;
            RecoveryBag.Spawn(position, State.TakeAtRisk());
            Report("Riskli kaynaklar kurtarma çantasına düştü", changed: true);
        }

        private Vector3 FindSafeRecoveryPosition(Vector3 deathPosition)
        {
            DiverVitals current = vitals.Vitals;
            Vector3 nearestPosition = deathPosition;
            float nearestDistance = float.PositiveInfinity;

            foreach (RefillZone zone in FindObjectsByType<RefillZone>(FindObjectsSortMode.None))
            {
                if (!zone.isActiveAndEnabled || zone.gameObject.scene != gameObject.scene)
                    continue;

                Vector3 position = zone.RespawnPoint.position;
                if (Mathf.Max(0f, current.Settings.waterSurfaceY - position.y) > current.SafeDepth)
                    continue;

                float distance = (position - deathPosition).sqrMagnitude;
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearestPosition = position + Vector3.up * 1.25f;
                }
            }

            return nearestPosition;
        }
    }
}
