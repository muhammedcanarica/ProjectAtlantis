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
            ? Mathf.Clamp01((float)((Time.timeAsDouble - shovelStarted) / ActiveTool.intervalSeconds)) : 1f;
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

        private void Start() => probe = ExcavationProbe.FromCommandLine(site, shovel, vacuum);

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
            double interval = Math.Max(0.01, ActiveTool.intervalSeconds);
            if (double.IsNegativeInfinity(nextVacuum))
                nextVacuum = now;
            nextVacuum = Math.Max(nextVacuum, now - (MaxVacuumTicksPerFrame - 1) * interval);
            while (nextVacuum <= now && Target == ExcavationTarget.Diggable)
            {
                nextVacuum += interval;
                SetSuction(ApplyDig(point) && Target == ExcavationTarget.Diggable);
            }
        }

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
            return site.State.CanDig(ActiveTool.Brush(local.x, local.z), site.Stock)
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

    internal sealed class ExcavationProbe
    {
        private const float WarmUpSeconds = 3f;
        private readonly ExcavationSite site;
        private readonly ExcavationToolDefinition definition;
        private readonly string mode;
        private readonly double duration;
        private double elapsed, nextUse;
        private int digs, attempts;
        private long grams, minGrams = long.MaxValue, maxGrams;
        private bool started, reported;

        private ExcavationProbe(ExcavationSite site, ExcavationToolDefinition definition, string mode, double duration)
        {
            this.site = site;
            this.definition = definition;
            this.mode = mode;
            this.duration = duration;
        }

        public static ExcavationProbe FromCommandLine(ExcavationSite site, ExcavationToolDefinition shovel,
            ExcavationToolDefinition vacuum)
        {
            string[] args = Environment.GetCommandLineArgs();
            int fps = Array.IndexOf(args, "-atlantisFpsProbe");
            int dig = Array.IndexOf(args, "-atlantisDigProbe");
            if (site == null || fps < 0 || fps + 1 >= args.Length || dig < 0 || dig + 1 >= args.Length ||
                !float.TryParse(args[fps + 1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float seconds) ||
                !(seconds > 0f && seconds <= 600f))
                return null;

            string mode = args[dig + 1];
            if ((mode == "single" || mode == "shovel") && shovel != null)
                return new ExcavationProbe(site, shovel, mode, seconds);
            if ((mode == "sweep" || mode == "vacuum") && vacuum != null)
                return new ExcavationProbe(site, vacuum, mode, seconds);
            Debug.LogError("-atlantisDigProbe requires single, sweep, shovel or vacuum and a configured tool.");
            return null;
        }

        public void Tick()
        {
            float delta = Time.unscaledDeltaTime;
            if (reported || site == null || site.Stock == null || (elapsed < WarmUpSeconds && delta > 0.25f))
                return;

            elapsed += delta;
            double running = elapsed - WarmUpSeconds;
            if (running < 0)
                return;
            if (!started)
            {
                site.ResetRebuildTimings();
                started = true;
            }
            double interval = Math.Max(0.01, definition.intervalSeconds);
            while (nextUse <= running && nextUse < duration)
            {
                Sample((float)nextUse);
                nextUse += interval;
            }
        }

        private void Sample(float seconds)
        {
            // Fresh ground for each balance stroke at a mix of sub-grid offsets. Single keeps the
            // fixed point for rebuild profiling; the vacuum crosses the central chunk seam.
            Vector3 offset = mode switch
            {
                "shovel" => new Vector3(1f + attempts % 42 * 0.73f, 0f, 1f + attempts / 42 % 20 * 0.71f),
                "single" => new Vector3(8.375f, 0f, 8.375f),
                _ => new Vector3(12f + Mathf.PingPong(seconds, 8f), 0f, 8.16f)
            };
            Vector3 point = site.transform.position + offset;
            if (site.TryGroundHeight(point, out float height))
                point.y = height;
            attempts++;
            DigOutcome result = site.Dig(point, definition);
            if (result.Result == DigResult.Full)
            {
                site.Stock.DepositAll();
                result = site.Dig(point, definition);
            }

            if (result.Result == DigResult.Dug)
            {
                digs++;
                grams += result.Grams;
            }
            minGrams = Math.Min(minGrams, result.Grams);
            maxGrams = Math.Max(maxGrams, result.Grams);
        }

        public void Report()
        {
            if (reported || site == null)
                return;
            reported = true;
            int rebuilds = site.RebuildCount;
            double average = rebuilds > 0 ? site.TotalRebuildMs / rebuilds : 0.0;
            double actedSeconds = Math.Clamp(elapsed - WarmUpSeconds, 0.0, duration);
            double mean = attempts > 0 ? (double)grams / attempts : 0.0;
            long min = attempts > 0 ? minGrams : 0;
            string balance = definition.mode == ExcavationToolMode.Press
                ? FormattableString.Invariant($"meanGramsPerStroke={mean:F1} minGramsPerStroke={min} maxGramsPerStroke={maxGrams}")
                : FormattableString.Invariant($"gramsPerSecond={(actedSeconds > 0 ? grams / actedSeconds : 0):F1}");
            Debug.Log(FormattableString.Invariant($"[ExcavationProbe] mode={mode} seconds={actedSeconds:F3} attempts={attempts} digs={digs} grams={grams} {balance} rebuilds={rebuilds} avgRebuildMs={average:F3} maxRebuildMs={site.MaxRebuildMs:F3}"));
        }
    }
}
