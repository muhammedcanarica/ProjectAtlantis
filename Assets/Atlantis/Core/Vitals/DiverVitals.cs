using System;

namespace Atlantis.Core
{
    public struct VitalsInput
    {
        public float DeltaTime;
        public bool Sprinting;
        public bool Refilling;
        public float Depth;
#if UNITY_EDITOR || ATLANTIS_DEV
        public bool UnlimitedOxygen;
        public bool IgnorePressureDamage;
        public bool Immortal;
#endif
    }

    [Flags]
    public enum VitalsEvents
    {
        None = 0,
        LowOxygenEntered = 1,
        LowOxygenCleared = 2,
        PressureWarningStarted = 4,
        PressureDamageStarted = 8,
        PressureCleared = 16,
        Died = 32
    }

    public sealed class DiverVitals
    {
        public DiverVitals(VitalsSettings settings)
        {
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            OxygenCapacity = settings.oxygenCapacity;
            SafeDepth = settings.safeDepth;
            RestoreFull();
        }

        public VitalsSettings Settings { get; }
        public float OxygenCapacity { get; private set; }
        public float SafeDepth { get; private set; }
        public float Oxygen { get; private set; }
        public float Health { get; private set; }
        public float PressureSeconds { get; private set; }
        public bool IsDead { get; private set; }
        public bool IsLowOxygen { get; private set; }
        public bool IsOverSafeDepth => PressureSeconds > 0f;
#if UNITY_EDITOR || ATLANTIS_DEV
        private bool pressureDamageImmune;
        public bool IsTakingPressureDamage => !pressureDamageImmune && PressureSeconds > Settings.pressureGraceSeconds;
#else
        public bool IsTakingPressureDamage => PressureSeconds > Settings.pressureGraceSeconds;
#endif

        public VitalsEvents Tick(VitalsInput input)
        {
            float duration = input.DeltaTime;
            if (duration <= 0f || IsDead)
                return VitalsEvents.None;

            VitalsEvents events = VitalsEvents.None;
            float healthChange = 0f;

#if UNITY_EDITOR || ATLANTIS_DEV
            if (input.UnlimitedOxygen)
            {
                Oxygen = OxygenCapacity;
                if (input.Refilling)
                    healthChange = Settings.healthRefillRate * duration;
            }
            else
#endif
            if (input.Refilling)
            {
                Oxygen = Math.Clamp(Oxygen + Settings.oxygenRefillRate * duration, 0f, OxygenCapacity);
                healthChange = Settings.healthRefillRate * duration;
                if (Oxygen == 0f)
                    healthChange -= Settings.suffocationDamage * duration;
            }
            else
            {
                float oxygenUse = input.Sprinting ? Settings.sprintOxygenUse : Settings.normalOxygenUse;
                float timeWithOxygen = Oxygen == 0f ? 0f : oxygenUse > 0f ? Oxygen / oxygenUse : duration;
                Oxygen = Math.Clamp(Oxygen - oxygenUse * duration, 0f, OxygenCapacity);
                healthChange -= Settings.suffocationDamage * Math.Max(0f, duration - timeWithOxygen);
            }

            bool lowOxygen = Oxygen <= OxygenCapacity * Settings.lowOxygenFraction;
            if (lowOxygen != IsLowOxygen)
            {
                IsLowOxygen = lowOxygen;
                events |= lowOxygen ? VitalsEvents.LowOxygenEntered : VitalsEvents.LowOxygenCleared;
            }

            bool wasTakingDamage = IsTakingPressureDamage;
#if UNITY_EDITOR || ATLANTIS_DEV
            pressureDamageImmune = input.IgnorePressureDamage;
#endif
            if (input.Depth > SafeDepth)
            {
                if (!IsOverSafeDepth)
                    events |= VitalsEvents.PressureWarningStarted;

                float remainingGrace = Math.Max(0f, Settings.pressureGraceSeconds - PressureSeconds);
                PressureSeconds += duration;
                if (!wasTakingDamage && IsTakingPressureDamage)
                    events |= VitalsEvents.PressureDamageStarted;

#if UNITY_EDITOR || ATLANTIS_DEV
                if (!input.IgnorePressureDamage)
#endif
                    healthChange -= Settings.pressureDamage * Math.Max(0f, duration - remainingGrace);
            }
            else if (IsOverSafeDepth)
            {
                PressureSeconds = 0f;
                events |= VitalsEvents.PressureCleared;
            }

            float minimumHealth = 0f;
#if UNITY_EDITOR || ATLANTIS_DEV
            if (input.Immortal)
                minimumHealth = Math.Min(1f, Settings.maxHealth);
#endif
            Health = Math.Clamp(Health + healthChange, minimumHealth, Settings.maxHealth);
            if (Health == 0f)
            {
                IsDead = true;
                events |= VitalsEvents.Died;
            }

            return events;
        }

        public void ApplyDepthTier(float oxygenCapacity, float safeDepth)
        {
            OxygenCapacity = oxygenCapacity;
            SafeDepth = safeDepth;
            Oxygen = Math.Clamp(Oxygen, 0f, OxygenCapacity);
        }

        public void RestoreFull()
        {
            Oxygen = OxygenCapacity;
            Health = Settings.maxHealth;
            PressureSeconds = 0f;
            IsDead = false;
            IsLowOxygen = false;
        }
    }
}
