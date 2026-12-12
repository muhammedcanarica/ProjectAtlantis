using System.Collections.Generic;
using Atlantis.Core;
using Atlantis.Creatures;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    [RequireComponent(typeof(PlayerExploration), typeof(PlayerInputReader))]
    public sealed class MapHud : MonoBehaviour
    {
        private const int Columns = 9;
        private const int Rows = 7;
        private const int PixelsPerCell = 8;
        private const string LegendLabel = "↑ Kuzey   + İkmal   ● Mağara   ◆ Keşif noktası   ◇ Sonar   1–5 İşaret";

        private readonly Dictionary<RefillZone, string> refillLabels = new();
        private readonly Dictionary<ExplorationSite, string> caveLabels = new();
        private readonly Dictionary<ExplorationSite, string> siteSignalLabels = new();
        private readonly Dictionary<SonarSignal, string> sonarLabels = new();
        private readonly string[] markerLabels = new string[MapState.MarkerLimit];

        private PlayerExploration exploration;
        private PlayerInputReader input;
        private PlayerInventory inventory;
        private ExplorationSite[] sites;
        private RefillZone[] stations;
        private MantaCreature[] mantas;
        private string ownerId;
        private Texture2D grid;
        private MapState drawnMap;
        private VisitedCell drawnOrigin;
        private int drawnRevision;
        private int? selectedLayer;
        private int labeledLayer = -1;
        private int labeledPlayerLayer = -1;
        private string depthLabel;
        private TabletPickup[] tablets;
        private int labeledCaves = -1;
        private int labeledTablets = -1;
        private string progressLabel;
        private Vector2 journalScroll;
        private GUIStyle wrapped;
        private readonly List<Rect> usedLabels = new();
        private Vector2 mapSize;

        public bool IsOpen => input != null && input.IsMapOpen;
        public int DisplayedDepthLayer => selectedLayer ?? exploration.CurrentCell?.depthLayer ?? 0;

        public string SiteLabel(ExplorationSite site, SharkCreature shark, double now)
        {
            if (exploration.Discovery.HasLocation(site.LocationId))
                return site.DisplayName;
            if (!IsSignalVisible(site.SignalId, shark, now))
                return null;

            if (!siteSignalLabels.TryGetValue(site, out string label))
                siteSignalLabels.Add(site, label = $"Sinyal: {site.DisplayName}");
            return label;
        }

        public bool IsSignalVisible(string signalId, SharkCreature shark, double now) =>
            shark != null && shark.HasSonar && exploration.Discovery.HasSignal(signalId) && shark.Sonar.IsVisible(signalId, now);

        public bool IsRefillPinRevealed(RefillZone zone) =>
            TryGetRefillPin(zone, out _, out _);

        private bool TryGetRefillPin(RefillZone zone, out Vector3 world, out VisitedCell cell)
        {
            world = zone.RespawnPoint.position;
            return exploration.Map.TryGetCell(exploration.RegionId, world.x, world.y - exploration.SurfaceY, world.z, out cell) &&
                (zone.IsCamp || exploration.Map.HasVisited(cell));
        }

        private void Awake()
        {
            exploration = GetComponent<PlayerExploration>();
            input = GetComponent<PlayerInputReader>();
            inventory = GetComponent<PlayerInventory>();
            ownerId = inventory.GetEntityId().ToString();
            for (int i = 0; i < markerLabels.Length; i++)
                markerLabels[i] = (i + 1).ToString();
        }

        private void OnEnable()
        {
            input.MapAvailable = true;
            input.MapLayerStepPressed += ChangeDepthLayer;
            input.MenuScrolled += ScrollJournal;
        }

        private void OnDisable()
        {
            input.MapAvailable = false;
            input.MapLayerStepPressed -= ChangeDepthLayer;
            input.MenuScrolled -= ScrollJournal;
            input.CloseMenu(PlayerMenu.Map);
            journalScroll = Vector2.zero;
            selectedLayer = null;
        }

        private void ScrollJournal(float offset)
        {
            if (IsOpen)
                journalScroll.y = Mathf.Max(0f, journalScroll.y + offset);
        }

        private void ChangeDepthLayer(int step)
        {
            int layer = DisplayedDepthLayer;
            if ((step < 0 && layer > 0) || (step > 0 && layer < int.MaxValue))
                selectedLayer = layer + step;
        }

        private void LateUpdate()
        {
            if (!IsOpen)
            {
                selectedLayer = null;
                journalScroll = Vector2.zero;
            }
        }

        private void OnDestroy()
        {
            if (grid != null)
                Destroy(grid);
        }

        private void OnGUI()
        {
            if (!IsOpen || exploration.CurrentCell is not VisitedCell playerCell)
                return;

            sites ??= FindObjectsByType<ExplorationSite>(FindObjectsSortMode.None);
            stations ??= FindObjectsByType<RefillZone>(FindObjectsSortMode.None);
            mantas ??= FindObjectsByType<MantaCreature>(FindObjectsSortMode.None);
            tablets ??= FindObjectsByType<TabletPickup>(FindObjectsSortMode.None);
            wrapped ??= new GUIStyle(GUI.skin.label) { wordWrap = true };
            float width = Mathf.Min(Screen.width - 24f, 1140f);
            float topInset = 112f * HudStyle.Scale;
            float height = Mathf.Min(Screen.height - topInset - 12f, 680f);
            Rect panel = new((Screen.width - width) * 0.5f, (Screen.height + topInset - height) * 0.5f, width, height);
            float journalWidth = GameplayRules.LegacySystems ? width * 0.34f : 0f;
            int previousDepth = GUI.depth;
            GUI.depth = -10;
            GUI.Box(panel, GUIContent.none, HudStyle.Panel);

            string controls = $"Harita  {input.Hint("F", "↑")} Kişisel işaret    {input.Hint("Page Up/Down", "← →")} Derinlik";
            GUI.Label(new Rect(panel.x + 12f, panel.y + 8f, width - 160f, 24f), controls);
            if (GUI.Button(new Rect(panel.xMax - 132f, panel.y + 8f, 120f, 24f),
                $"Kapat {input.Hint("M", "View")}"))
            {
                input.NotePointerInput();
                input.CloseMenu(PlayerMenu.Map);
            }
            Rect footer = new(panel.x + 12f, panel.yMax - 32f, width - 24f, 24f);
            string message = Time.unscaledTime - inventory.LastMessageTime < 3f ? inventory.LastMessage : "";
            GUI.Label(footer, message ?? "");

            SharkCreature shark = SharkCreature.FindOwnedBy(inventory);
            double now = Time.timeAsDouble;
            Rect mapArea = new(panel.x + 12f, panel.y + 38f, width - journalWidth - 24f, height - 76f);
            DrawMap(mapArea, playerCell, shark, now);
            if (GameplayRules.LegacySystems)
                DrawJournal(new Rect(mapArea.xMax + 8f, mapArea.y, journalWidth - 8f, mapArea.height), shark, now);
            GUI.depth = previousDepth;
        }

        private void DrawMap(Rect area, VisitedCell playerCell, SharkCreature shark, double now)
        {
            if (GUI.Button(new Rect(area.x, area.y, 26f, 22f), "−"))
            {
                input.NotePointerInput();
                ChangeDepthLayer(-1);
            }
            if (GUI.Button(new Rect(area.x + 30f, area.y, 26f, 22f), "+"))
            {
                input.NotePointerInput();
                ChangeDepthLayer(1);
            }
            if (GUI.Button(new Rect(area.x + 60f, area.y, 68f, 22f), "Oyuncu"))
            {
                input.NotePointerInput();
                selectedLayer = null;
            }

            int layer = DisplayedDepthLayer;
            if (labeledLayer != layer || labeledPlayerLayer != playerCell.depthLayer)
            {
                labeledLayer = layer;
                labeledPlayerLayer = playerCell.depthLayer;
                depthLabel = $"Derinlik {LayerRange(layer)} · Oyuncu {LayerRange(playerCell.depthLayer)}";
            }
            GUI.Label(new Rect(area.x + 134f, area.y, area.width - 134f, 22f), depthLabel);

            if (Event.current.type != EventType.Repaint)
                return;

            float tile = Mathf.Min(area.width / Columns, (area.height - 52f) / Rows);
            if (tile <= 0f)
                return;

            VisitedCell origin = playerCell;
            origin.x -= Columns / 2;
            origin.z -= Rows / 2;
            origin.depthLayer = layer;
            RebuildGrid(origin);

            Rect mapRect = new(area.x, area.y + 28f, tile * Columns, tile * Rows);
            GUI.BeginGroup(mapRect);
            mapSize = mapRect.size;
            usedLabels.Clear();
            GUI.DrawTexture(new Rect(0f, 0f, mapRect.width, mapRect.height), grid);
            DrawPoints(origin, tile, shark, now);

            float heading = transform.eulerAngles.y;
            Vector2 player = Project(transform.position.x, transform.position.z, origin, tile);
            Matrix4x4 previousMatrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(heading, player);
            DrawPin(player, "▲", layer == playerCell.depthLayer ? Color.cyan : Color.gray);
            GUI.matrix = previousMatrix;
            GUI.EndGroup();
            GUI.Label(new Rect(area.x, mapRect.yMax + 2f, area.width, 24f), LegendLabel);
        }

        private string LayerRange(int layer)
        {
            double depth = layer * (double)exploration.Map.DepthLayerSize;
            return $"{depth:0}–{depth + exploration.Map.DepthLayerSize:0} m";
        }

        private void RebuildGrid(VisitedCell origin)
        {
            MapState map = exploration.Map;
            if (grid != null && drawnMap == map && drawnOrigin.Equals(origin) && drawnRevision == map.Revision)
                return;

            grid ??= new Texture2D(Columns * PixelsPerCell, Rows * PixelsPerCell, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            Color32 fog = new(14, 29, 39, 255);
            Color32 revealed = new(32, 94, 101, 255);
            Color32 border = new(57, 77, 84, 255);
            VisitedCell cell = origin;
            for (int row = 0; row < Rows; row++)
            for (int column = 0; column < Columns; column++)
            {
                cell.x = origin.x + column;
                cell.z = origin.z + row;
                Color32 fill = map.HasVisited(cell) ? revealed : fog;
                for (int y = 0; y < PixelsPerCell; y++)
                for (int x = 0; x < PixelsPerCell; x++)
                    grid.SetPixel(column * PixelsPerCell + x, row * PixelsPerCell + y, x == 0 || y == 0 ? border : fill);
            }

            grid.Apply();
            drawnMap = map;
            drawnOrigin = origin;
            drawnRevision = map.Revision;
        }

        private void DrawPoints(VisitedCell origin, float tile, SharkCreature shark, double now)
        {
            foreach (RefillZone station in stations)
            {
                if (station == null || !TryGetRefillPin(station, out Vector3 world, out VisitedCell cell) ||
                    cell.depthLayer != origin.depthLayer)
                    continue;
                if (!refillLabels.TryGetValue(station, out string label))
                    refillLabels.Add(station, label = "+ " + station.name);
                DrawPin(Project(world.x, world.z, origin, tile), label, Color.green);
            }

            foreach (ExplorationSite site in sites)
            {
                if (site == null || !site.isActiveAndEnabled || !exploration.Discovery.HasLocation(site.LocationId))
                    continue;
                if (!caveLabels.TryGetValue(site, out string label))
                    caveLabels.Add(site, label = "● " + site.DisplayName);
                DrawWorldPin(site.transform.parent.position, label, Color.white, origin, tile);
            }

            if (shark != null)
            {
                foreach (SonarSignal signal in shark.RevealedSignals)
                {
                    if (signal == null || !signal.isActiveAndEnabled || !IsSignalVisible(signal.signalId, shark, now) ||
                        IsDiscoveredSiteSignal(signal.signalId))
                        continue;
                    if (!sonarLabels.TryGetValue(signal, out string label))
                        sonarLabels.Add(signal, label = "◇ Sinyal: " + signal.displayName);
                    DrawWorldPin(signal.transform.position, label, Color.yellow, origin, tile);
                }
            }

            // Points of interest appear only once located by sonar or a clue.
            if (GameplayRules.LegacySystems && SalvageWorld.Find(gameObject.scene) is { } salvageWorld)
                foreach (PointOfInterest point in salvageWorld.PointsOfInterest)
                {
                    PoiStatus status = point != null ? salvageWorld.Expedition.Status(point.Id) : PoiStatus.Unknown;
                    if (status == PoiStatus.Unknown)
                        continue;
                    Color color = status == PoiStatus.Completed ? Color.gray : new Color(1f, 0.85f, 0.35f);
                    DrawFlatPin(point.transform.position, "◆ " + PoiName(salvageWorld, point), color, origin, tile);
                }

            for (int i = 0; i < exploration.Map.Markers.Count; i++)
            {
                MapMarker marker = exploration.Map.Markers[i];
                if (marker.regionId == origin.regionId)
                {
                    Vector3 position = new(marker.x, marker.y + exploration.SurfaceY, marker.z);
                    DrawWorldPin(position, markerLabels[i], new Color(1f, 0.7f, 0.3f), origin, tile);
                }
            }
        }

        private bool IsDiscoveredSiteSignal(string signalId)
        {
            foreach (ExplorationSite site in sites)
                if (site != null && site.SignalId == signalId && exploration.Discovery.HasLocation(site.LocationId))
                    return true;
            return false;
        }

        private void DrawWorldPin(Vector3 world, string label, Color color, VisitedCell origin, float tile)
        {
            if (exploration.Map.TryGetCell(origin.regionId, world.x, world.y - exploration.SurfaceY, world.z, out var cell) &&
                cell.depthLayer == origin.depthLayer)
                DrawPin(Project(world.x, world.z, origin, tile), label, color);
        }

        // Expedition pins ignore the depth layer: a located wreck is shown whatever layer the map displays.
        private void DrawFlatPin(Vector3 world, string label, Color color, VisitedCell origin, float tile) =>
            DrawPin(Project(world.x, world.z, origin, tile), label, color);

        private static string PoiName(SalvageWorld world, PointOfInterest point) =>
            world.Expedition.Status(point.Id) >= PoiStatus.Discovered || point.Definition.requiredClue != null
                ? point.Definition.displayName : "Bilinmeyen sinyal";

        private static string PoiStatusLabel(PoiStatus status) => status switch
        {
            PoiStatus.Located => "Konum tespit edildi",
            PoiStatus.Discovered => "Keşfedildi",
            PoiStatus.Completed => "Tamamlandı",
            _ => "Bilinmiyor"
        };

        // Wrecks, ruins, buried finds, Atlantis clues and the active goal. Unknown places stay hidden.
        private void DrawExpedition()
        {
            if (SalvageWorld.Find(gameObject.scene) is not { } world || world.PointsOfInterest.Count == 0)
                return;

            DrawKind(world, "BATIKLAR", PoiKind.Shipwreck);
            DrawKind(world, "ANTİK KALINTILAR", PoiKind.AncientRuin);
            DrawKind(world, "GÖMÜLÜ HAZİNE VE GANİMET ALANLARI", PoiKind.BuriedTreasure, PoiKind.LootField);

            GUILayout.Label("ATLANTİS İPUÇLARI", wrapped);
            string goal = null;
            foreach (PointOfInterest point in world.PointsOfInterest)
            {
                if (point == null || point.Clue == null)
                    continue;
                bool found = world.Expedition.HasClue(point.Clue.id);
                GUILayout.Label($"- {point.Clue.title}: {(found ? "Bulundu" : "Bulunmadı")}", wrapped);
                if (found)
                    GUILayout.Label(point.Clue.description, wrapped);
                else if (goal == null && world.Expedition.IsUnlocked(point.Id))
                    goal = world.Expedition.Status(point.Id) == PoiStatus.Unknown
                        ? "Sonarla yeni sinyal ara"
                        : $"{point.Definition.displayName} — {point.Clue.title} ara";
            }
            GUILayout.Label($"Aktif hedef: {goal ?? "Bilinen tüm ipuçları bulundu"}", wrapped);
            GUILayout.Space(10f);
        }

        private void DrawKind(SalvageWorld world, string title, params PoiKind[] kinds)
        {
            bool header = false;
            foreach (PointOfInterest point in world.PointsOfInterest)
            {
                PoiStatus status = point != null ? world.Expedition.Status(point.Id) : PoiStatus.Unknown;
                if (status == PoiStatus.Unknown || System.Array.IndexOf(kinds, point.Definition.kind) < 0)
                    continue;
                if (!header)
                {
                    GUILayout.Label(title, wrapped);
                    header = true;
                }
                (int recovered, int total) = point.Progress(world);
                string items = status >= PoiStatus.Discovered && total > 0 ? $" · ganimet {recovered}/{total}" : "";
                GUILayout.Label($"- {PoiName(world, point)}: {PoiStatusLabel(status)}{items}", wrapped);
            }
            if (header)
                GUILayout.Space(6f);
        }

        private static Vector2 Project(float x, float z, VisitedCell origin, float tile) =>
            new((x / MapState.CellSize - origin.x) * tile, (Rows - (z / MapState.CellSize - origin.z)) * tile);

        // Off-map pins sit on the map edge; labels stay inside the map and step down instead of overlapping.
        private void DrawPin(Vector2 point, string label, Color color)
        {
            float width = Mathf.Min(220f, GUI.skin.label.CalcSize(new GUIContent(label)).x + 4f, mapSize.x);
            point.x = Mathf.Clamp(point.x, 5f, Mathf.Max(5f, mapSize.x - 5f));
            point.y = Mathf.Clamp(point.y, 10f, Mathf.Max(10f, mapSize.y - 10f));
            var rect = new Rect(Mathf.Clamp(point.x - 5f, 0f, Mathf.Max(0f, mapSize.x - width)), point.y - 10f, width, 20f);
            for (int step = 0; step < 4 && usedLabels.Exists(used => used.Overlaps(rect)); step++)
                rect.y += 17f;
            rect.y = Mathf.Clamp(rect.y, 0f, Mathf.Max(0f, mapSize.y - 20f));
            usedLabels.Add(rect);

            Color previousColor = GUI.contentColor;
            GUI.contentColor = color;
            GUI.Label(rect, label);
            GUI.contentColor = previousColor;
        }

        private void DrawJournal(Rect area, SharkCreature shark, double now)
        {
            int caves = exploration.DiscoveredCaves;
            int collected = exploration.CollectedTablets;
            if (labeledCaves != caves || labeledTablets != collected)
            {
                labeledCaves = caves;
                labeledTablets = collected;
                progressLabel = $"Yan keşifler (köpek balığı sonarı): mağaralar {caves}/{sites.Length} · tabletler {collected}/{tablets.Length}";
            }

            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label("Keşif günlüğü");
            GUILayout.Label(progressLabel, wrapped);
            if (input.UsesGamepad)
                GUILayout.Label("[Sağ analog] Kaydır", wrapped);
            Vector2 previousScroll = journalScroll;
            journalScroll = GUILayout.BeginScrollView(journalScroll);
            DrawExpedition();
            foreach (ExplorationSite site in sites)
            {
                if (site != null && !exploration.Discovery.HasLocation(site.LocationId) && SiteLabel(site, shark, now) is string label)
                    GUILayout.Label(label, wrapped);
            }

            foreach (string id in exploration.Discovery.JournalEntries)
                DrawEntry(id);

            foreach (MantaCreature manta in mantas)
            {
                if (manta == null || manta.State?.OwnerId != ownerId)
                    continue;
                DrawEntry("journal.manta");
                break;
            }
            if (shark != null)
                DrawEntry("journal.shark");

            GUILayout.EndScrollView();
            if (journalScroll != previousScroll)
                input.NotePointerInput();
            GUILayout.EndArea();
        }

        private void DrawEntry(string id)
        {
            JournalEntry entry = inventory.Content?.FindJournalEntry(id);
            if (entry == null)
                return;

            GUILayout.Label(entry.title, wrapped);
            GUILayout.Label(entry.text, wrapped);
            GUILayout.Space(8f);
        }
    }
}
