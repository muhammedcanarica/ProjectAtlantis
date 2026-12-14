using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public sealed partial class WhaleCompanion
    {
        private const float CollectClipSeconds = 36f / 30f;
        private const float CollectOpen = 11f / 30f;
        private const float CollectLastOpen = 28f / 30f;
        private const float CollectCloseSeconds = CollectClipSeconds - CollectLastOpen;
        private const float CollectTransferSeconds = 1.2f;
        private const float DeliverSeconds = 45f / 30f;
        private const float DeliverRelease = 23f / 30f;
        private const float PaymentSeconds = 1.45f;
        private const float SwimBlendSeconds = 0.14f;
        private const int MaxSandParticlesPerTransfer = 128;
        private const string LabelsPreference = "Atlantis.WhaleStatusLabels";
        private static readonly Color LabelColor = new(0.91f, 0.98f, 1f);
        private static readonly Color PaymentColor = new(1f, 0.84f, 0.38f);
        private static bool? showLabels;
        private Transform mouth, head;
        private Vector3 mouthOffset;
        private double pickupClosingAt;
        private bool collectJawMayBeOpen;
        private double interruptedJawClosedAt;
        private Camera viewCamera;
        private TextMesh statusLabel, diggerLabel, paymentLabel;
        private Vector3 paymentPosition;
        private double paymentAt;
        private BoatSedimentProcessor paymentBoat;
        private int paymentSlot;
        private long displayedGrams = -1, displayedCapacity;
        private long displayedDiggerGrams = -1, displayedDiggerCapacity;
        private string displayedPhase;

        public Vector3 MouthPosition => mouth != null ? mouth.position : transform.TransformPoint(mouthOffset);
#if UNITY_EDITOR || ATLANTIS_DEV
        internal long EmittedSandGrams { get; private set; }
        internal long LastPayment { get; private set; }
        internal bool ShowLabelsForCapture { get; set; }
        internal double LastSandEmissionAt { get; private set; }
#endif
        public string StatusLabel => Phase switch
        {
            WhalePhase.GoingToDigger => "Kum toplamaya gidiyor",
            WhalePhase.Collecting => "Kum topluyor",
            WhalePhase.GoingToShip => "Teslimata gidiyor",
            WhalePhase.Delivering => "Kum teslim ediyor",
            _ => "Bekliyor"
        };

        internal static bool ShowStatusLabels
        {
            get => showLabels ??= PlayerPrefs.GetInt(LabelsPreference, 1) != 0;
            set
            {
                showLabels = value;
                PlayerPrefs.SetInt(LabelsPreference, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        private void ConfigurePresentation()
        {
            mouthOffset = mouth != null ? transform.InverseTransformPoint(mouth.position) :
                new Vector3(0f, stats.size * 0.09f, stats.size * 0.5f);
            if (sand == null)
                return;
            // Older generated prefabs also use the stock-driven emission path.
            sand.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sand.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 4096;
            var emission = sand.emission;
            emission.enabled = false;
            var shape = sand.shape;
            shape.enabled = false;
            var flow = sand.velocityOverLifetime;
            flow.enabled = false;
        }

        private void PoseServiceAnimation(int clip, float seconds, float length)
        {
            if (animator == null)
                return;
            animator.speed = 0f;
            animator.Play(clip, 0, Mathf.Clamp01(seconds / length));
            animator.Update(0f);
            animationState = clip;
            collectJawMayBeOpen = clip == CollectClip && seconds > 0f && seconds < length;
            if (clip == CollectClip && head != null && mouth != null && target != null)
            {
                Vector3 forward = Vector3.ProjectOnPlane(mouth.position - head.position, Vector3.up);
                Vector3 aim = Vector3.ProjectOnPlane(ServicePort(target.transform.position, false) - mouth.position, Vector3.up);
                if (aim.sqrMagnitude > 0.001f && forward.sqrMagnitude > 0.001f)
                {
                    Quaternion tilt = Quaternion.FromToRotation(forward, aim);
                    head.rotation = Quaternion.RotateTowards(Quaternion.identity, tilt, 8f) * head.rotation;
                }
            }
        }

        private void Present(float dt, Vector3 travel)
        {
            if (model == null)
                return;
            if (Phase == WhalePhase.Collecting)
            {
                float seconds = pickupClosingAt < 0d ? Mathf.Min(CollectOpen, (float)(Now - phaseAt)) :
                    CollectLastOpen + (float)(Now - pickupClosingAt);
                PoseServiceAnimation(CollectClip, seconds, CollectClipSeconds);
            }
            else if (Phase == WhalePhase.Delivering)
                PoseServiceAnimation(DeliverClip, (float)(Now - phaseAt), DeliverSeconds);
            else if (animator != null)
            {
                float speed = dt > 0f ? travel.magnitude / dt : 0f;
                int clip = Mathf.Abs(turnRate) > TurnSpeed * 0.55f ? TurnClip : speed > 0.25f ? SwimClip : IdleClip;
                animator.speed = 1f;
                if (clip != animationState)
                {
                    if (collectJawMayBeOpen)
                    {
                        interruptedJawClosedAt = Now + SwimBlendSeconds;
                        collectJawMayBeOpen = false;
                    }
                    animator.CrossFadeInFixedTime(clip, SwimBlendSeconds);
                    animationState = clip;
                }
            }
            if (bellyIndex >= 0 && skin != null)
                skin.SetBlendShapeWeight(bellyIndex, FillRatio * 100f);
        }

        private void EmitSand(Vector3 from, Vector3 to, long grams)
        {
            if (grams <= 0 || sand == null)
                return;
            float lifetime = Mathf.Clamp(Vector3.Distance(from, to) * 0.16f, 0.32f, 0.82f);
            float scale = Mathf.Clamp(stats.size * 0.016f, 0.075f, 0.30f);
            // Keep the particle count proportional to the transfer at this level and bound large bursts.
            long gramsPerParticle = Math.Max(90L, Stock.CapacityGrams / 2100L);
            int count = Mathf.Min(MaxSandParticlesPerTransfer, Mathf.CeilToInt((float)grams / gramsPerParticle));
            if (!sand.isPlaying)
                sand.Play();
            for (int i = 0; i < count; i++)
            {
                Vector3 start = from + UnityEngine.Random.insideUnitSphere * (scale * 1.65f);
                Vector3 end = to + UnityEngine.Random.insideUnitSphere * (scale * 1.25f);
                float flightTime = lifetime * UnityEngine.Random.Range(0.8f, 1.2f);
                var particle = new ParticleSystem.EmitParams
                {
                    position = start,
                    velocity = (end - start) / flightTime,
                    startLifetime = flightTime,
                    startSize = scale * UnityEngine.Random.Range(0.65f, 1.45f)
                };
                sand.Emit(particle, 1);
            }
#if UNITY_EDITOR || ATLANTIS_DEV
            EmittedSandGrams += grams;
            LastSandEmissionAt = Now;
#endif
        }

        private float FillRatio => Mathf.Clamp01((float)Stock.Grams / Math.Max(1L, Stock.CapacityGrams));

        private void ShowPayment(Vector3 shell, long amount)
        {
#if UNITY_EDITOR || ATLANTIS_DEV
            LastPayment = amount;
#endif
            paymentBoat = boat;
            paymentSlot = owner.NextWhalePaymentSlot(this, paymentBoat);
            paymentLabel ??= MakeLabel("Whale delivery payment", 0.055f);
            paymentLabel.text = $"+{amount:N0}";
            paymentPosition = shell + Vector3.up * 1.65f;
            paymentAt = Now;
            paymentLabel.transform.position = paymentPosition;
            paymentLabel.gameObject.SetActive(true);
        }

        internal bool UsesWhalePaymentSlot(BoatSedimentProcessor processor, int slot) =>
            isActiveAndEnabled && paymentLabel != null && paymentBoat == processor &&
            paymentSlot == slot && Now - paymentAt < PaymentSeconds;

        private void PresentLabels()
        {
            if (owner == null || Stock == null)
                return;
            if (viewCamera == null)
                viewCamera = Camera.main;
            if (viewCamera == null)
                return;

            Vector3 anchor = transform.position + Vector3.up * (stats.size * 0.23f + 0.55f);
            float distance = Vector3.Distance(anchor, viewCamera.transform.position);
            bool labelsEnabled = ShowStatusLabels;
#if UNITY_EDITOR || ATLANTIS_DEV
            labelsEnabled |= ShowLabelsForCapture;
#endif
            bool show = placementValid && labelsEnabled && !Ridden && distance < 26f;
            if (show)
            {
                statusLabel ??= MakeLabel("Whale status", 0.03f);
                string phase = StatusLabel;
                if (displayedPhase != phase || displayedGrams != Stock.Grams || displayedCapacity != Stock.CapacityGrams)
                {
                    statusLabel.text = $"{phase}\n{FillBar(FillRatio)}  {FillText}";
                    displayedPhase = phase;
                    displayedGrams = Stock.Grams;
                    displayedCapacity = Stock.CapacityGrams;
                }
                statusLabel.transform.position = anchor;
                FaceView(statusLabel, LabelColor, Mathf.InverseLerp(26f, 11f, distance));
            }
            if (statusLabel != null && statusLabel.gameObject.activeSelf != show)
                statusLabel.gameObject.SetActive(show);

            bool showDigger = Phase == WhalePhase.Collecting && target != null &&
                Vector3.Distance(target.transform.position, viewCamera.transform.position) < 23f;
            if (showDigger)
            {
                diggerLabel ??= MakeLabel("Pickup stock", 0.027f);
                long grams = target.Stock.Grams;
                long capacity = target.Stock.CapacityGrams;
                if (displayedDiggerGrams != grams || displayedDiggerCapacity != capacity)
                {
                    float fraction = (float)grams / Math.Max(1L, capacity);
                    diggerLabel.text = $"{FillBar(fraction)}  {target.FillText}";
                    displayedDiggerGrams = grams;
                    displayedDiggerCapacity = capacity;
                }
                diggerLabel.transform.position = target.transform.position + Vector3.up * 1.9f;
                FaceView(diggerLabel, LabelColor, Mathf.InverseLerp(23f, 9f,
                    Vector3.Distance(diggerLabel.transform.position, viewCamera.transform.position)));
            }
            if (diggerLabel != null && diggerLabel.gameObject.activeSelf != showDigger)
                diggerLabel.gameObject.SetActive(showDigger);

            if (paymentLabel == null || !paymentLabel.gameObject.activeSelf)
                return;
            float progress = (float)(Now - paymentAt) / PaymentSeconds;
            if (progress >= 1f)
            {
                paymentLabel.gameObject.SetActive(false);
                return;
            }
            int column = paymentSlot % 3;
            float side = column == 1 ? 2f : column == 2 ? -2f : 0f;
            paymentLabel.transform.position = paymentPosition + viewCamera.transform.right * side +
                Vector3.up * (progress + paymentSlot / 3 * 1.3f);
            float fade = Mathf.InverseLerp(32f, 18f, Vector3.Distance(paymentPosition, viewCamera.transform.position));
            FaceView(paymentLabel, PaymentColor, fade * Mathf.InverseLerp(1f, 0.55f, progress));
        }

        private static string FillBar(float fraction)
        {
            int bars = Mathf.RoundToInt(Mathf.Clamp01(fraction) * 8f);
            return new string('■', bars) + new string('□', 8 - bars);
        }

        private TextMesh MakeLabel(string labelName, float characterSize)
        {
            var text = new GameObject(labelName).AddComponent<TextMesh>();
            text.transform.SetParent(transform, false);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 40;
            text.characterSize = characterSize;
            owner.ApplyWhaleLabelMaterial(text);
            return text;
        }

        private void FaceView(TextMesh text, Color color, float alpha)
        {
            text.transform.rotation = viewCamera.transform.rotation;
            color.a = alpha;
            text.color = color;
        }
    }
}
