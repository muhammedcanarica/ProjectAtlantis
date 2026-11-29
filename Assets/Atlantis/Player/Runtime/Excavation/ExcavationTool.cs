using System;
using Atlantis.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Atlantis.Player
{
    public enum ExcavationTarget { Outside, Diggable, Floor, Full, Locked, TooFar, HardLayer, Protected }

    [DefaultExecutionOrder(120)]
    [RequireComponent(typeof(PlayerInputReader), typeof(PlayerVitals))]
    public sealed class ExcavationTool : MonoBehaviour
    {
        public const float ShovelBiteProgress = ShovelStroke.BiteProgress;
        public static readonly Vector3 FixedProbeOffset = new(8.375f, 0f, 8.375f);
        public static readonly Vector3 SurfaceProbeOffset = new(10.25f, 0f, 4f);
        public static readonly Vector3 HardProbeOffset = new(25.125f, 0f, 4.25f);
        private const int MaxTicksPerFrame = 4;

        public static Vector3 ProbeOffset(ExcavationToolKind kind, bool arcade = false)
        {
            if (arcade)
            {
                float x = kind switch
                {
                    ExcavationToolKind.Shovel => 7.25f,
                    ExcavationToolKind.Vacuum => 13.25f,
                    ExcavationToolKind.Jet => 19.25f,
                    _ => 27.25f
                };
                return new Vector3(x, 0f, 10.25f);
            }
            return kind switch
            {
                ExcavationToolKind.Jet => SurfaceProbeOffset,
                ExcavationToolKind.Drill => HardProbeOffset,
                _ => FixedProbeOffset
            };
        }

        [SerializeField] private ExcavationSite site;
        [SerializeField] private Transform view;
        [SerializeField] private ExcavationToolDefinition shovel;
        [SerializeField] private ExcavationToolDefinition vacuum;
        [SerializeField] private ExcavationToolDefinition jet;
        [SerializeField] private ExcavationToolDefinition drill;

        private PlayerInputReader input;
        private PlayerVitals vitals;
        private readonly ShovelStroke shovelStroke = new();
        private ExcavationToolDefinition[] tools;
        private int selectedTool;
        private bool pressed, acceptedHold;
        private double nextUse = double.NegativeInfinity;
        private Gamepad rumblingPad;
        private ExcavationProbe probe;

        public ExcavationSite Site => site;
        public ExcavationToolDefinition Shovel => shovel;
        public ExcavationToolDefinition Vacuum => vacuum;
        public ExcavationToolDefinition ActiveTool { get; private set; }
        public ExcavationTarget Target { get; private set; }
        public Vector3 AimPoint { get; private set; }
        public bool HasDigProbe => probe?.DrivesTool == true;
        public bool HasPendingDigProbe => probe?.IsPending == true;
        public int ProbeCaptureSeconds => probe?.CaptureSeconds ?? -1;
        public void SetProbeInitialCapturePending(bool pending) => probe?.SetInitialCapturePending(pending);
        public float ShovelProgress => ActiveTool?.mode == ExcavationToolMode.Press && site != null
            ? shovelStroke.Progress(Time.timeAsDouble, site.IntervalSeconds(ActiveTool)) : 1f;
        public bool IsContinuousRunning { get; private set; }
        public bool IsVacuumRunning => ActiveTool?.kind == ExcavationToolKind.Vacuum && IsContinuousRunning;
        public bool IsSuctionActive => ActiveTool?.kind == ExcavationToolKind.Vacuum && IsWorking;
        public bool IsWorking { get; private set; }
        public event Action<ExcavationToolDefinition, DigOutcome, Vector3> Dug;
        public event Action<bool> WorkingChanged;

        public void Configure(ExcavationSite region, Transform camera, ExcavationToolDefinition shovelTool,
            ExcavationToolDefinition vacuumTool, ExcavationToolDefinition jetTool = null, ExcavationToolDefinition drillTool = null)
        {
            site = region;
            view = camera;
            shovel = shovelTool;
            vacuum = vacuumTool;
            jet = jetTool;
            drill = drillTool;
        }

        private void Awake()
        {
            input = GetComponent<PlayerInputReader>();
            vitals = GetComponent<PlayerVitals>();
            tools = Array.FindAll(new[] { shovel, vacuum, jet, drill }, definition => definition != null);
            ActiveTool = tools.Length == 0 ? null : tools[0];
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
            probe = ExcavationProbe.FromCommandLine(site, tools);
            if (probe?.Tool != null)
                ActiveTool = probe.Tool;
        }

        private void OnApplicationQuit() => probe?.Report();

        public bool SwitchTool()
        {
            if (!isActiveAndEnabled || input.HasMenu || vitals.Vitals?.IsDead != false || tools.Length < 2 || probe != null)
                return false;

            Stop();
            selectedTool = (selectedTool + 1) % tools.Length;
            ActiveTool = tools[selectedTool];
            return true;
        }

        private void OnToolPressed() => pressed = true;

        private void Stop()
        {
            pressed = acceptedHold = IsContinuousRunning = false;
            shovelStroke.Cancel();
            nextUse = double.NegativeInfinity;
            Target = ExcavationTarget.Outside;
            if (site != null && site.UsesArcadeMasks)
                site.ResetDrill();
            SetWorking(false);
        }

        private void Update()
        {
            if (probe != null)
            {
                probe.Tick(Time.unscaledDeltaTime);
                if (probe.Tool != null && site.State != null && view != null)
                {
                    Target = FindTarget(out _, out _);
                    if (site.UsesArcadeMasks || probe.Tool.kind is ExcavationToolKind.Jet or ExcavationToolKind.Drill)
                    {
                        AimPoint = probe.Point;
                        IsContinuousRunning = probe.Running && ActiveTool.mode == ExcavationToolMode.Hold;
                        if (probe.Running)
                            Target = Describe(site.Preview(AimPoint, ActiveTool, Vector3.forward));
                        SetWorking(IsContinuousRunning && (Target == ExcavationTarget.Diggable ||
                            (probe.Tool.kind == ExcavationToolKind.Jet &&
                             Target is ExcavationTarget.Floor or ExcavationTarget.HardLayer)));
                        if (probe.LastDig.Result == DigResult.Dug)
                            Dug?.Invoke(ActiveTool, probe.LastDig, AimPoint);
                    }
                }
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
            // Both edges can arrive in one Input System update while the action ends the frame held.
            if (site.UsesArcadeMasks && ActiveTool.kind == ExcavationToolKind.Drill && input.ReleasedUseToolThisFrame)
            {
                acceptedHold = false;
                nextUse = double.NegativeInfinity;
                site.ResetDrill();
            }
            acceptedHold = input.IsUseToolHeld && (acceptedHold || press);
            Target = FindTarget(out Vector3 point, out ExcavationRock rock);
            AimPoint = point;
            if (ActiveTool.mode == ExcavationToolMode.Press)
            {
                if (shovelStroke.Tick(Time.timeAsDouble, site.IntervalSeconds(ActiveTool), press, acceptedHold,
                    Target == ExcavationTarget.Diggable) && Target == ExcavationTarget.Diggable)
                    ApplyDig(point, null);
            }
            else
                UpdateContinuous(point, rock);
        }

        private void UpdateContinuous(Vector3 point, ExcavationRock rock)
        {
            IsContinuousRunning = acceptedHold;
            bool stagedDrill = site.UsesArcadeMasks && ActiveTool.kind == ExcavationToolKind.Drill;
            if (!acceptedHold || Target != ExcavationTarget.Diggable)
            {
                if (stagedDrill)
                    site.ResetDrill();
                nextUse = double.NegativeInfinity;
                SetWorking(acceptedHold && ActiveTool.kind == ExcavationToolKind.Jet &&
                    Target is ExcavationTarget.Floor or ExcavationTarget.HardLayer);
                return;
            }

            if (stagedDrill && site.TrackDrillTarget(point, ActiveTool, rock))
                nextUse = double.NegativeInfinity;
            double now = Time.timeAsDouble;
            double interval = Math.Max(0.01, site.IntervalSeconds(ActiveTool));
            if (double.IsNegativeInfinity(nextUse))
                nextUse = now;
            nextUse = ClampVacuumTickTime(nextUse, now, interval);
            while (nextUse <= now && Target == ExcavationTarget.Diggable)
            {
                nextUse += interval;
                ApplyDig(point, rock);
                if (rock != null && !rock.gameObject.activeSelf)
                    break; // The next raycast will hit whatever was behind the rock.
            }
            SetWorking(Target == ExcavationTarget.Diggable ||
                (ActiveTool.kind == ExcavationToolKind.Jet && Target is ExcavationTarget.Floor or ExcavationTarget.HardLayer));
        }

        internal static double ClampVacuumTickTime(double nextTick, double now, double interval) =>
            Math.Max(nextTick, now - (MaxTicksPerFrame - 1) * interval);

        private void ApplyDig(Vector3 point, ExcavationRock rock)
        {
            DigOutcome outcome = rock != null ? site.DrillRock(rock) : site.Dig(point, ActiveTool, view.forward);
            Target = outcome.Result == DigResult.Dug
                ? Describe(site.Preview(point, ActiveTool, view.forward)) : Describe(outcome.Result);
            if (outcome.Result == DigResult.RockHit || (outcome.Result == DigResult.Dug && outcome.ChangedSamples > 0))
                Dug?.Invoke(ActiveTool, outcome, point);
        }

        private ExcavationTarget FindTarget(out Vector3 point, out ExcavationRock rock)
        {
            point = default;
            rock = null;
            // Check the first solid surface before distinguishing distant ground from non-diggable space.
            if (!Physics.Raycast(view.position, view.forward, out RaycastHit hit, Mathf.Infinity,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || !site.Contains(hit.point))
                return ExcavationTarget.Outside;

            Collider collider = hit.collider;
            rock = collider.GetComponentInParent<ExcavationRock>();
            if (!(collider is MeshCollider && collider.transform.parent == site.transform) &&
                !(collider.GetComponentInParent<BuriedExcavationObject>() is BuriedExcavationObject buried &&
                    buried.Site == site) && !(rock != null && rock.transform.IsChildOf(site.transform)))
                return ExcavationTarget.Outside;

            point = hit.point;
            if (hit.distance > ActiveTool.reach)
                return ExcavationTarget.TooFar;
            if (rock != null)
                return site.State.Locked ? ExcavationTarget.Locked :
                    ActiveTool.kind == ExcavationToolKind.Drill ? ExcavationTarget.Diggable : ExcavationTarget.HardLayer;
            return Describe(site.Preview(point, ActiveTool, view.forward));
        }

        private static ExcavationTarget Describe(DigResult result) => result switch
        {
            DigResult.Dug or DigResult.RockHit or DigResult.Drilling => ExcavationTarget.Diggable,
            DigResult.Full => ExcavationTarget.Full,
            DigResult.Locked => ExcavationTarget.Locked,
            DigResult.HardLayer => ExcavationTarget.HardLayer,
            DigResult.Protected => ExcavationTarget.Protected,
            _ => ExcavationTarget.Floor
        };

        private void SetWorking(bool active)
        {
            bool rumble = ActiveTool?.kind is ExcavationToolKind.Vacuum or ExcavationToolKind.Drill;
            Gamepad pad = active && rumble ? input.ToolGamepad : null;
            if (rumblingPad != pad)
            {
                rumblingPad?.SetMotorSpeeds(0f, 0f);
                rumblingPad = pad;
                if (ActiveTool?.kind == ExcavationToolKind.Drill)
                    rumblingPad?.SetMotorSpeeds(0.42f, 0.26f);
                else
                    rumblingPad?.SetMotorSpeeds(0.1f, 0.06f);
            }
            if (IsWorking == active)
                return;
            IsWorking = active;
            WorkingChanged?.Invoke(active);
        }
    }
}
