using System.Collections.Generic;
using Atlantis.Core;
using Atlantis.Player;
using NUnit.Framework;
using UnityEngine;

namespace Atlantis.Tests
{
    public sealed class EquipmentTests
    {
        [Test]
        public void ScanContactReportsApproximatePositionSizeAndDepthWithoutIdentity()
        {
            Assert.That(EquipmentRules.CanScan(SalvageWeightClass.Small, exposed: false), Is.False);
            Assert.That(EquipmentRules.CanScan(SalvageWeightClass.Medium, exposed: true), Is.False);
            Assert.That(EquipmentRules.CanScan(SalvageWeightClass.Medium, exposed: false), Is.True);
            Assert.That(EquipmentRules.Depth(0.199f), Is.EqualTo(ScanDepth.Shallow));
            Assert.That(EquipmentRules.Depth(0.2f), Is.EqualTo(ScanDepth.Medium));
            Assert.That(EquipmentRules.Depth(0.6f), Is.EqualTo(ScanDepth.Deep));
            var contact = new GroundContact(new Vector3(10.31f, -13f, -37.2f),
                EquipmentRules.Size(SalvageWeightClass.Heavy), EquipmentRules.Depth(0.56f));
            Assert.That(contact.Position, Is.EqualTo(new Vector3(10f, -13f, -37f)));
            Assert.That(contact.Size, Is.EqualTo(ScanSize.VeryLarge));
            Assert.That(contact.Depth, Is.EqualTo(ScanDepth.Medium));
            Assert.That(typeof(GroundContact).GetProperties().Length, Is.EqualTo(3));
        }

        [Test]
        public void MagnetRequiresExposedSmallMetalInWorldWithInventoryTransport()
        {
            bool Allowed(SalvageWeightClass weight = SalvageWeightClass.Small,
                SalvageTransport method = SalvageTransport.Inventory, bool metal = true,
                bool exposed = true, SalvageStatus status = SalvageStatus.InWorld) =>
                EquipmentRules.CanMagnetCollect(weight, method, metal, exposed, status);

            Assert.That(Allowed(), Is.True);
            Assert.That(Allowed(exposed: false), Is.False);
            Assert.That(Allowed(metal: false), Is.False);
            Assert.That(Allowed(weight: SalvageWeightClass.Medium), Is.False);
            Assert.That(Allowed(weight: SalvageWeightClass.Heavy), Is.False);
            Assert.That(Allowed(method: SalvageTransport.Carry), Is.False);
            Assert.That(Allowed(status: SalvageStatus.Collected), Is.False);
            Assert.That(Allowed(status: SalvageStatus.Carried), Is.False);
        }

        [Test]
        public void CutProgressClampsAtOpeningAndRejectsInvalidSaveRecords()
        {
            const string id = "barrier.grate";
            const float duration = 2.4f;
            var durations = new Dictionary<string, float> { [id] = duration };
            var partial = new CutBarrierSaveData { id = id, seconds = EquipmentRules.AdvanceCut(0.4f, 0.8f, duration) };
            var open = new CutBarrierSaveData { id = id, seconds = EquipmentRules.AdvanceCut(2f, 1f, duration), opened = true };
            Assert.That(partial.seconds, Is.EqualTo(1.2f).Within(0.0001f));
            Assert.That(open.seconds, Is.EqualTo(duration));
            Assert.That(EquipmentRules.ValidBarriers(null, durations), Is.True);
            Assert.That(EquipmentRules.ValidBarriers(new[] { partial }, durations), Is.True);
            Assert.That(EquipmentRules.ValidBarriers(new[] { open }, durations), Is.True);
            Assert.That(EquipmentRules.ValidBarriers(new[] { partial, open }, durations), Is.False);
            partial.opened = true;
            Assert.That(EquipmentRules.ValidBarriers(new[] { partial }, durations), Is.False);
            open.seconds = float.NaN;
            Assert.That(EquipmentRules.ValidBarriers(new[] { open }, durations), Is.False);
            open.seconds = duration;
            open.id = "barrier.unknown";
            Assert.That(EquipmentRules.ValidBarriers(new[] { open }, durations), Is.False);
        }

        [Test]
        public void TowLengthAndCollisionsBreakTheLineAndTowReservesAgainstCarryAndBalloon()
        {
            Assert.That(EquipmentRules.BreakTow(EquipmentRules.TowMaxLength, blocked: false), Is.False);
            Assert.That(EquipmentRules.BreakTow(EquipmentRules.TowMaxLength + 0.01f, blocked: false), Is.True);
            Assert.That(EquipmentRules.BreakTow(3f, blocked: true), Is.True);
            var authority = new SalvageAuthority();
            const string id = "anchor";
            authority.Register(id, 80f, SalvageTransport.Carry | SalvageTransport.Balloon);
            Assert.That(authority.TryBeginTow("p1", id), Is.True);
            Assert.That(authority.TryBeginTow("p2", id), Is.False);
            Assert.That(authority.TryGrab("p2", id, 100f), Is.EqualTo(SalvageResult.Unavailable));
            Assert.That(authority.TryAttachBalloon("p2", id, 100f), Is.EqualTo(SalvageResult.Unavailable));
            authority.EndTow("p1", id);
            Assert.That(authority.TryGrab("p2", id, 100f), Is.EqualTo(SalvageResult.Success));
            Assert.That(authority.TryBeginTow("p1", id), Is.False);
            authority.Release("p2");
            Assert.That(authority.TryAttachBalloon("p2", id, 100f), Is.EqualTo(SalvageResult.Success));
            Assert.That(authority.TryBeginTow("p1", id), Is.False);
        }
    }
}
