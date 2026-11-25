using Atlantis.Core;
using NUnit.Framework;

namespace Atlantis.Tests.EditMode
{
    public class ExplorationTests
    {
        private const string Region = "region.coral_gardens";

        [Test]
        public void DiscoveriesAreIdempotentAndJournalPreservesInsertionOrder()
        {
            var state = new DiscoveryState();
            Assert.That(state.MarkSignal("signal.tablet"), Is.True);
            Assert.That(state.MarkSignal("signal.tablet"), Is.False);
            Assert.That(state.Locations, Is.Empty);
            Assert.That(state.Findings, Is.Empty);
            Assert.That(state.DiscoverLocation("location.tablet"), Is.True);
            Assert.That(state.DiscoverLocation("location.tablet"), Is.False);
            Assert.That(state.CollectFinding("finding.tablet"), Is.True);
            Assert.That(state.CollectFinding("finding.tablet"), Is.False);
            Assert.That(state.AddJournalEntry("journal.route"), Is.True);
            Assert.That(state.AddJournalEntry("journal.tablet"), Is.True);
            Assert.That(state.AddJournalEntry("journal.route"), Is.False);
            Assert.That(state.JournalEntries, Is.EqualTo(new[] { "journal.route", "journal.tablet" }));
            Assert.That(state.Revision, Is.EqualTo(5));
        }

        [Test]
        public void MapUsesFloorForNegativeCoordinatesAndVisitsEachRegionAndLayerOnce()
        {
            var map = new MapState(10f);
            Assert.That(map.Visit(Region, -0.1f, -9.9f, -25f), Is.True);
            Assert.That(map.Visit(Region, -24.9f, -0.1f, -24.9f), Is.False);
            Assert.That(map.Visit(Region, -25.1f, -9.9f, -25.1f), Is.True);
            Assert.That(map.Visit(Region, -0.1f, -10f, -25f), Is.True);
            Assert.That(map.Visit("region.other", -0.1f, -10f, -25f), Is.True);
            Assert.That(map.Visit(Region, 0f, 1f, 25f), Is.True);
            Assert.That(map.VisitedCells, Is.EquivalentTo(new[]
            {
                Cell(Region, 0, -1, -1), Cell(Region, 0, -2, -2), Cell(Region, 1, -1, -1),
                Cell("region.other", 1, -1, -1), Cell(Region, 0, 0, 1)
            }));
            Assert.That(map.Revision, Is.EqualTo(5));
        }

        [Test]
        public void SixthMarkerIsRejectedAndExistingMarkersAreKept()
        {
            var map = new MapState();
            for (int i = 0; i < MapState.MarkerLimit; i++)
                Assert.That(map.TryAddMarker(Region, i, -14f, 8f, out _), Is.True);

            Assert.That(map.TryAddMarker(Region, 99f, -14f, 8f, out string reason), Is.False);
            Assert.That(reason, Is.Not.Empty);
            Assert.That(map.Markers, Has.Count.EqualTo(5));
            Assert.That(map.Markers[0].x, Is.Zero);
            Assert.That(map.Markers[4].x, Is.EqualTo(4f));
            Assert.That(map.VisitedCells, Is.Empty);
        }

        [Test]
        public void ExplorationSaveRoundTripFiltersInvalidIdsAndDuplicateCells()
        {
            var discovery = new DiscoveryState();
            discovery.MarkSignal("signal.tablet");
            discovery.DiscoverLocation("location.crystal");
            discovery.CollectFinding("finding.tablet");
            discovery.AddJournalEntry("journal.crystal");
            discovery.AddJournalEntry("journal.tablet");

            var map = new MapState();
            map.Visit(Region, -4f, -13f, 2f);
            map.TryAddMarker(Region, -4f, -13f, 2f, out _);
            ExplorationSaveData data = map.ToSaveData(discovery.ToSaveData());

            VisitedCell first = data.cells[0];
            data.signals = new[] { data.signals[0], null, "", " ", " signal.tablet", "signal.tablet" };
            data.locations = new[] { data.locations[0], data.locations[0], "" };
            data.findings = new[] { data.findings[0], data.findings[0], null };
            data.journalEntries = new[] { data.journalEntries[0], "", data.journalEntries[1], data.journalEntries[0] };
            data.cells = new[] { first, first, default, Cell(Region, -1, 0, 0) };
            data.markers = new[] { default, data.markers[0], new MapMarker { regionId = Region, x = float.NaN } };

            DiscoveryState loaded = DiscoveryState.FromSaveData(data);
            MapState loadedMap = MapState.FromSaveData(data);
            Assert.That(loaded.Signals, Is.EqualTo(discovery.Signals));
            Assert.That(loaded.Locations, Is.EqualTo(discovery.Locations));
            Assert.That(loaded.Findings, Is.EqualTo(discovery.Findings));
            Assert.That(loaded.JournalEntries, Is.EqualTo(discovery.JournalEntries));
            Assert.That(loadedMap.VisitedCells, Is.EqualTo(map.VisitedCells));
            Assert.That(loadedMap.Markers, Is.EqualTo(map.Markers));
            Assert.That(DiscoveryState.FromSaveData(null).JournalEntries, Is.Empty);
            Assert.That(MapState.FromSaveData(null).VisitedCells, Is.Empty);
        }

        private static VisitedCell Cell(string region, int layer, int x, int z) =>
            new() { regionId = region, depthLayer = layer, x = x, z = z };
    }
}
