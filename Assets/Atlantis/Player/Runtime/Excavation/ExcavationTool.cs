using System;
using Atlantis.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Atlantis.Player
{
    public enum ExcavationTarget { Outside, Diggable, Floor, Full, Locked, TooFar }

    [DefaultExecutionOrder(120)]
    [RequireComponent(typeof(PlayerInputReader), typeof(PlayerVitals))]
    public sealed class ExcavationTool : MonoBehaviour
    {
        public const float ShovelBiteProgress = 0.4f;
        public static readonly Vector3 FixedProbeOffset = new(8.375f, 0f, 8.375f);
        private const int MaxVacuumTicksPerFrame = 4;

        [SerializeField] private ExcavationSite site;
        [SerializeField] private Transform view;
        [SerializeField] private ExcavationToolDefinition shovel;
        [SerializeField] private ExcavationToolDefinition vacuum;

        private PlayerInputReader input;
        private PlayerVitals vitals;
        private bool pressed;
        private bool holdStarted;
        private bool shovelBit;
        private double shovelStarted = double.NegativeInfinity;
        private double nextVacuum = double.NegativeInfinity;
        private Gamepad rumblingPad;
        private ExcavationProbe probe;

        public ExcavationSite Site => site;
        public ExcavationToolDefinition Shovel => shovel;
        public ExcavationToolDefinition Vacuum => vacuum;
        public ExcavationToolDefinition ActiveTool { get; private set; }
        public ExcavationTarget Target { get; private set; }
        public float ShovelProgress => ActiveTool?.mode == ExcavationToolMode.Press &&
            !double.IsNegativeInfinity(shovelStarted)
            ? Mathf.Clamp01((float)((Time.timeAsDouble - shovelStarted) / site.IntervalSeconds(ActiveTool))) : 1f;
        public bool IsVacuumRunning => holdStarted;
        public bool IsSuctionActive { get; private set; }
        public event Action<ExcavationToolDefinition, DigOutcome, Vector3> Dug;
        public event Action<bool> SuctionChanged;

        public void Configure(ExcavationSite region, Transform camera, ExcavationToolDefinition shovelTool,
            ExcavationToolDefinition vacuumTool)
        {
            site = region;
            view = camera;
            shovel = shovelTool;
            vacuum = vacuumTool;
        }

        private void Awake()
        {
            input = GetComponent<PlayerInputReader>();
            vitals = GetComponent<PlayerVitals>();
            ActiveTool = shovel;
        }

        private void OnEnable()
        {
            input.UseToolPressed += OnToolPressed;
            vitals.Died += Stop;
            vitals.Respawned += Stop;
        }

        private void OnDisable()
        {
            input.UseToolPressed -= OnToolPressed;
            vitals.Died -= Stop;
            vitals.Respawned -= Stop;
            Stop();
            probe?.Report();
        }

        private void Start()
        {
            probe = ExcavationProbe.FromCommandLine(site, shovel, vacuum);
            if (probe?.Tool != null)
                ActiveTool = probe.Tool;
        }

        private void OnApplicationQuit() => probe?.Report();

        public bool SwitchTool()
        {
            if (!isActiveAndEnabled || shovel == null || vacuum == null)
                return false;

            Stop();
            ActiveTool = ActiveTool == shovel ? vacuum : shovel;
            return true;
        }

        private void OnToolPressed() => pressed = true;

        private void Stop()
        {
            pressed = false;
            holdStarted = false;
            shovelStarted = nextVacuum = double.NegativeInfinity;
            Target = ExcavationTarget.Outside;
            SetSuction(false);
        }

        private void Update()
        {
            if (probe != null)
            {
                probe.Tick();
                if (ActiveTool != null && site != null && site.State != null && view != null)
                    Target = FindTarget(out _);
                return;
            }

            if (!input.isActiveAndEnabled || input.HasMenu || vitals.Vitals?.IsDead != false ||
                ActiveTool == null || site == null || site.State == null || !site.isActiveAndEnabled || view == null)
            {
                Stop();
                return;
            }

            bool press = pressed;
            pressed = false;
            Target = FindTarget(out Vector3 point);
            if (ActiveTool.mode == ExcavationToolMode.Press)
                UpdateShovel(press, point);
            else
                UpdateVacuum(press, point);
        }

        private void UpdateShovel(bool press, Vector3 point)
        {
            if (!double.IsNegativeInfinity(shovelStarted))
            {
                float progress = ShovelProgress;
                if (!shovelBit && progress >= ShovelBiteProgress)
                {
                    shovelBit = true;
                    if (Target == ExcavationTarget.Diggable)
                        ApplyDig(point);
                }
                if (progress < 1f)
                    return;
                shovelStarted = double.NegativeInfinity;
            }
            if (press && Target == ExcavationTarget.Diggable)
            {
                shovelStarted = Time.timeAsDouble;
                shovelBit = false;
            }
        }

        private void UpdateVacuum(bool press, Vector3 point)
        {
            holdStarted = input.IsUseToolHeld && (holdStarted || press);
            if (!holdStarted || Target != ExcavationTarget.Diggable)
            {
                nextVacuum = double.NegativeInfinity;
                SetSuction(false);
                return;
            }

            double now = Time.timeAsDouble;
            double interval = Math.Max(0.01, site.IntervalSeconds(ActiveTool));
            if (double.IsNegativeInfinity(nextVacuum))
                nextVacuum = now;
            nextVacuum = ClampVacuumTickTime(nextVacuum, now, interval);
            while (nextVacuum <= now && Target == ExcavationTarget.Diggable)
            {
                nextVacuum += interval;
                SetSuction(ApplyDig(point) && Target == ExcavationTarget.Diggable);
            }
        }

        internal static double ClampVacuumTickTime(double nextTick, double now, double interval) =>
            Math.Max(nextTick, now - (MaxVacuumTicksPerFrame - 1) * interval);

        private bool ApplyDig(Vector3 point)
        {
            DigOutcome outcome = site.Dig(point, ActiveTool);
            Target = outcome.Result switch
            {
                DigResult.Full => ExcavationTarget.Full,
                DigResult.NothingToDig => ExcavationTarget.Floor,
                _ => DescribeTarget(point)
            };
            if (outcome.Result != DigResult.Dug)
                return false;
            Dug?.Invoke(ActiveTool, outcome, point);
            return true;
        }

        private ExcavationTarget FindTarget(out Vector3 point)
        {
            point = default;
            // Check the first solid surface before distinguishing distant ground from non-diggable space.
            if (!Physics.Raycast(view.position, view.forward, out RaycastHit hit, Mathf.Infinity,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || !site.Contains(hit.point))
                return ExcavationTarget.Outside;

            Collider collider = hit.collider;
            if (!(collider is MeshCollider && collider.transform.parent == site.transform) &&
                !(collider.GetComponentInParent<BuriedExcavationObject>() is BuriedExcavationObject buried &&
                    buried.Site == site))
                return ExcavationTarget.Outside;

            point = hit.point;
            return hit.distance <= ActiveTool.reach ? DescribeTarget(point) : ExcavationTarget.TooFar;
        }

        private ExcavationTarget DescribeTarget(Vector3 point)
        {
            if (site.State.Locked)
                return ExcavationTarget.Locked;
            if (!site.State.HasDigCapacity(site.Stock))
                return ExcavationTarget.Full;

            Vector3 local = site.ToLocal(point);
            return site.State.CanDig(site.Brush(ActiveTool, local.x, local.z), site.Stock)
                ? ExcavationTarget.Diggable : ExcavationTarget.Floor;
        }

        private void SetSuction(bool active)
        {
            Gamepad pad = active && input.UsesGamepad ? Gamepad.current : null;
            if (rumblingPad != pad)
            {
                rumblingPad?.SetMotorSpeeds(0f, 0f);
                rumblingPad = pad;
                rumblingPad?.SetMotorSpeeds(0.1f, 0.06f);
            }
            if (IsSuctionActive == active)
                return;
            IsSuctionActive = active;
            SuctionChanged?.Invoke(active);
        }
    }
}
