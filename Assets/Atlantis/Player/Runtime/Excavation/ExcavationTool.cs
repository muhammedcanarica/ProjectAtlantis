using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public enum ExcavationTarget { Outside, Diggable, Floor, Full, Locked, TooFar }

    [DefaultExecutionOrder(120)]
    [RequireComponent(typeof(PlayerInputReader), typeof(PlayerVitals))]
    public sealed class ExcavationTool : MonoBehaviour
    {
        [SerializeField] private ExcavationSite site;
        [SerializeField] private Transform view;
        [SerializeField] private ExcavationToolDefinition shovel;
        [SerializeField] private ExcavationToolDefinition vacuum;

        private PlayerInputReader input;
        private PlayerVitals vitals;
        private bool pressed;
        private bool holdStarted;
        private float nextShovel, nextVacuum;
        private long fullStock = -1;
        private ExcavationProbe probe;

        public ExcavationSite Site => site;
        public ExcavationToolDefinition Shovel => shovel;
        public ExcavationToolDefinition Vacuum => vacuum;
        public ExcavationToolDefinition ActiveTool { get; private set; }
        public ExcavationTarget Target { get; private set; }
        public bool IsSuctionActive { get; private set; }
        public event Action<ExcavationToolDefinition> Dug;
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
            bool holding = ActiveTool.mode == ExcavationToolMode.Hold && input.IsUseToolHeld;
            holdStarted = holding && (holdStarted || press);

            Target = FindTarget(out Vector3 point);
            if (Target != ExcavationTarget.Diggable || (!holdStarted && ActiveTool.mode == ExcavationToolMode.Hold))
                SetSuction(false);

            bool use = ActiveTool.mode == ExcavationToolMode.Press ? press : holdStarted;
            ref float nextUse = ref (ActiveTool == shovel ? ref nextShovel : ref nextVacuum);
            if (Target != ExcavationTarget.Diggable || !use || Time.time < nextUse)
                return;

            nextUse = Time.time + ActiveTool.intervalSeconds;
            DigOutcome outcome = site.Dig(point, ActiveTool.radius, ActiveTool.depth);
            if (outcome.Result == DigResult.Dug)
            {
                Dug?.Invoke(ActiveTool);
                Target = DescribeTarget(point);
                SetSuction(holdStarted && Target == ExcavationTarget.Diggable);
            }
            else if (outcome.Result == DigResult.Full)
            {
                fullStock = site.Stock.Grams;
                Target = ExcavationTarget.Full;
                SetSuction(false);
            }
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
            if (site.Stock.Free <= 0 || site.Stock.Grams == fullStock)
                return ExcavationTarget.Full;

            // Check the same samples as the brush, including the grid's millimetre resolution.
            ExcavationGrid grid = site.State.Grid;
            Vector3 local = site.ToLocal(point);
            float spacing = grid.Spacing, radius = ActiveTool.radius, radiusSquared = radius * radius;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((local.x - radius) / spacing));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((local.z - radius) / spacing));
            int x1 = Mathf.Min(grid.CellsX, Mathf.CeilToInt((local.x + radius) / spacing));
            int z1 = Mathf.Min(grid.CellsZ, Mathf.CeilToInt((local.z + radius) / spacing));
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float dx = x * spacing - local.x, dz = z * spacing - local.z;
                float t = (dx * dx + dz * dz) / radiusSquared;
                if (t < 1f && ActiveTool.depth * (1f - t) * 1000f > 0.5f &&
                    grid.HeightMm(x, z) > grid.FloorMm(x, z))
                    return ExcavationTarget.Diggable;
            }
            return ExcavationTarget.Floor;
        }

        private void SetSuction(bool active)
        {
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
        private readonly bool sweep;
        private float elapsed, nextUse;
        private int digs, attempts;
        private long grams;
        private bool reported;

        private ExcavationProbe(ExcavationSite site, ExcavationToolDefinition definition, bool sweep)
        {
            this.site = site;
            this.definition = definition;
            this.sweep = sweep;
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
            if (mode == "single" && shovel != null)
                return new ExcavationProbe(site, shovel, false);
            if (mode == "sweep" && vacuum != null)
                return new ExcavationProbe(site, vacuum, true);
            Debug.LogError("-atlantisDigProbe requires single or sweep and a configured tool.");
            return null;
        }

        public void Tick()
        {
            float delta = Time.unscaledDeltaTime;
            if (reported || site == null || site.Stock == null || (elapsed < WarmUpSeconds && delta > 0.25f))
                return;

            elapsed += delta;
            float running = elapsed - WarmUpSeconds;
            if (running < nextUse)
                return;
            nextUse = running + definition.intervalSeconds;

            float x = sweep ? 12f + Mathf.PingPong(running, 8f) : 8f;
            Vector3 point = site.transform.position + new Vector3(x, 0f, 8f);
            if (site.TryGroundHeight(point, out float height))
                point.y = height;
            attempts++;
            DigOutcome result = site.Dig(point, definition.radius, definition.depth);
            if (result.Result == DigResult.Full)
            {
                site.Stock.DepositAll();
                result = site.Dig(point, definition.radius, definition.depth);
            }

            if (result.Result == DigResult.Dug)
            {
                digs++;
                grams += result.Grams;
            }
        }

        public void Report()
        {
            if (reported || site == null)
                return;
            reported = true;
            int rebuilds = site.RebuildCount;
            double average = rebuilds > 0 ? site.TotalRebuildMs / rebuilds : 0.0;
            Debug.Log(FormattableString.Invariant($"[ExcavationProbe] digs={digs} grams={grams} rebuilds={rebuilds} avgRebuildMs={average:F3} maxRebuildMs={site.MaxRebuildMs:F3} attempts={attempts}"));
        }
    }
}
