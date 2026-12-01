using System;
using System.Collections.Generic;

namespace Atlantis.Core
{
    [Flags]
    public enum SalvageTransport { None = 0, Inventory = 1, Carry = 2, CoopCarry = 4, Balloon = 8 }

    public enum SalvageWeightClass { Small, Medium, Heavy, Massive }

    public enum SalvageStatus { InWorld, Held, Carried, Lifting, Surfaced, Collected, Delivered }

    public enum SalvageResult
    {
        Success, UnknownObject, Unavailable, WrongMethod, InsufficientCapacity, AlreadyHolding, NotHolding, InvalidPlayer
    }

    public sealed class SalvageRecord
    {
        internal readonly Dictionary<string, float> carriers = new();

        internal SalvageRecord(string id, float requiredLiftKg, SalvageTransport methods)
        {
            Id = id;
            RequiredLiftKg = requiredLiftKg;
            Methods = methods;
        }

        public string Id { get; }
        public float RequiredLiftKg { get; }
        public SalvageTransport Methods { get; }
        public SalvageStatus Status { get; internal set; }
        public float BalloonCapacityKg { get; internal set; }
        public string TowOwner { get; internal set; }
        public IReadOnlyCollection<string> Carriers => carriers.Keys;

        public float CarryCapacityKg
        {
            get
            {
                float sum = 0f;
                foreach (float capacity in carriers.Values)
                    sum += capacity;
                return sum;
            }
        }

        // A surfaced object floats on its balloon, so anyone can tow it.
        public float EffectiveLoadKg => Status == SalvageStatus.Surfaced || BalloonCapacityKg > 0f ? 0f : RequiredLiftKg;

        public bool IsGone => Status == SalvageStatus.Collected || Status == SalvageStatus.Delivered;
    }

    // Single writer for salvage state. Local play calls it directly; a host would run the same calls for clients.
    public sealed class SalvageAuthority
    {
        private readonly Dictionary<string, SalvageRecord> records = new();
        private readonly Dictionary<string, string> heldBy = new();

        public event Action<SalvageRecord> Changed;

        public IEnumerable<SalvageRecord> Records => records.Values;

        public SalvageRecord Register(string id, float requiredLiftKg, SalvageTransport methods)
        {
            if (string.IsNullOrWhiteSpace(id) || records.ContainsKey(id))
                throw new ArgumentException($"Salvage id must be unique and non-empty: '{id}'.", nameof(id));
            if (!(requiredLiftKg >= 0f) || float.IsInfinity(requiredLiftKg))
                throw new ArgumentOutOfRangeException(nameof(requiredLiftKg));

            var record = new SalvageRecord(id, requiredLiftKg, methods);
            records.Add(id, record);
            return record;
        }

        public SalvageRecord Get(string id) => id != null && records.TryGetValue(id, out SalvageRecord record) ? record : null;

        public string HeldObject(string playerId) =>
            playerId != null && heldBy.TryGetValue(playerId, out string id) ? id : null;

        public bool TryBeginTow(string playerId, string id)
        {
            if (!TryGetAvailable(playerId, id, out SalvageRecord record, out _) ||
                record.Status != SalvageStatus.InWorld || record.BalloonCapacityKg > 0f ||
                (record.Methods & SalvageTransport.Inventory) != 0 ||
                record.TowOwner != null || HeldObject(playerId) != null)
                return false;
            record.TowOwner = playerId;
            return true;
        }

        public void EndTow(string playerId, string id)
        {
            SalvageRecord record = Get(id);
            if (record != null && record.TowOwner == playerId)
                record.TowOwner = null;
        }

        public SalvageResult TryCollect(string playerId, string id)
        {
            if (!TryGetAvailable(playerId, id, out SalvageRecord record, out SalvageResult error))
                return error;
            if ((record.Methods & SalvageTransport.Inventory) == 0)
                return SalvageResult.WrongMethod;
            if (record.Status != SalvageStatus.InWorld)
                return SalvageResult.Unavailable;

            record.Status = SalvageStatus.Collected;
            Changed?.Invoke(record);
            return SalvageResult.Success;
        }

        public SalvageResult TryGrab(string playerId, string id, float playerCapacityKg)
        {
            if (!TryGetAvailable(playerId, id, out SalvageRecord record, out SalvageResult error))
                return error;
            if (heldBy.ContainsKey(playerId))
                return SalvageResult.AlreadyHolding;
            if (!(playerCapacityKg > 0f) || float.IsInfinity(playerCapacityKg))
                return SalvageResult.InvalidPlayer;
            if (record.TowOwner != null || (record.Status != SalvageStatus.InWorld && record.Status != SalvageStatus.Held &&
                record.Status != SalvageStatus.Carried && record.Status != SalvageStatus.Surfaced))
                return SalvageResult.Unavailable;

            bool towable = record.Status == SalvageStatus.Surfaced;
            bool carry = (record.Methods & SalvageTransport.Carry) != 0;
            bool coop = (record.Methods & SalvageTransport.CoopCarry) != 0;
            if (!towable && !carry && !coop)
                return SalvageResult.WrongMethod;
            // A single carrier must lift it alone; only co-op objects accept a partial grip.
            if (!towable && !coop && record.carriers.Count > 0)
                return SalvageResult.Unavailable;
            if (!towable && !coop && playerCapacityKg < record.RequiredLiftKg)
                return SalvageResult.InsufficientCapacity;

            record.carriers[playerId] = playerCapacityKg;
            heldBy[playerId] = id;
            Recompute(record);
            return SalvageResult.Success;
        }

        public SalvageResult Release(string playerId)
        {
            string id = HeldObject(playerId);
            if (id == null)
                return SalvageResult.NotHolding;

            SalvageRecord record = records[id];
            record.carriers.Remove(playerId);
            heldBy.Remove(playerId);
            Recompute(record);
            return SalvageResult.Success;
        }

        // Death or disconnect: every grip of the player is released so nothing stays locked.
        public void PlayerLeft(string playerId)
        {
            if (HeldObject(playerId) != null)
                Release(playerId);
            foreach (SalvageRecord record in records.Values)
                if (record.TowOwner == playerId)
                    record.TowOwner = null;
        }

        public SalvageResult TryAttachBalloon(string playerId, string id, float balloonCapacityKg)
        {
            if (!TryGetAvailable(playerId, id, out SalvageRecord record, out SalvageResult error))
                return error;
            if ((record.Methods & SalvageTransport.Balloon) == 0)
                return SalvageResult.WrongMethod;
            if (record.TowOwner != null || (record.Status != SalvageStatus.InWorld && record.Status != SalvageStatus.Held))
                return SalvageResult.Unavailable;
            if (!(balloonCapacityKg >= record.RequiredLiftKg) || float.IsInfinity(balloonCapacityKg))
                return SalvageResult.InsufficientCapacity;

            foreach (string carrier in new List<string>(record.carriers.Keys))
                heldBy.Remove(carrier);
            record.carriers.Clear();
            record.BalloonCapacityKg = balloonCapacityKg;
            record.Status = SalvageStatus.Lifting;
            Changed?.Invoke(record);
            return SalvageResult.Success;
        }

        public bool MarkSurfaced(string id)
        {
            SalvageRecord record = Get(id);
            if (record == null || record.Status != SalvageStatus.Lifting)
                return false;

            record.Status = SalvageStatus.Surfaced;
            Changed?.Invoke(record);
            return true;
        }

        // Restores a floating load from a save: it keeps its balloon and either keeps rising or waits at the surface.
        public bool RestoreFloating(string id, float balloonCapacityKg, bool surfaced)
        {
            SalvageRecord record = Get(id);
            if (record == null || (record.Methods & SalvageTransport.Balloon) == 0 ||
                record.Status != SalvageStatus.InWorld || float.IsInfinity(balloonCapacityKg) ||
                !(balloonCapacityKg >= record.RequiredLiftKg) || !(balloonCapacityKg > 0f))
                return false;

            record.BalloonCapacityKg = balloonCapacityKg;
            record.Status = surfaced ? SalvageStatus.Surfaced : SalvageStatus.Lifting;
            Changed?.Invoke(record);
            return true;
        }

        // The delivery zone accepts only objects that are actually being moved up or towed there.
        public bool TryDeliver(string id)
        {
            SalvageRecord record = Get(id);
            if (record == null || (record.Status != SalvageStatus.Carried && record.Status != SalvageStatus.Surfaced &&
                    record.Status != SalvageStatus.Lifting))
                return false;

            foreach (string carrier in record.carriers.Keys)
                heldBy.Remove(carrier);
            record.carriers.Clear();
            record.Status = SalvageStatus.Delivered;
            Changed?.Invoke(record);
            return true;
        }

        // Restores a recovered object from a save without replaying gameplay.
        public void MarkGone(string id, SalvageStatus status)
        {
            SalvageRecord record = Get(id);
            if (record == null || (status != SalvageStatus.Collected && status != SalvageStatus.Delivered))
                return;

            PlayerLeftAll(record);
            record.Status = status;
            Changed?.Invoke(record);
        }

        public void ResetPracticeTarget(string id)
        {
            SalvageRecord record = Get(id);
            if (record == null)
                return;
            PlayerLeftAll(record);
            record.BalloonCapacityKg = 0f;
            record.TowOwner = null;
            record.Status = SalvageStatus.InWorld;
            Changed?.Invoke(record);
        }

        private void PlayerLeftAll(SalvageRecord record)
        {
            foreach (string carrier in record.carriers.Keys)
                heldBy.Remove(carrier);
            record.carriers.Clear();
        }

        private bool TryGetAvailable(string playerId, string id, out SalvageRecord record, out SalvageResult error)
        {
            record = Get(id);
            error = SalvageResult.Success;
            if (string.IsNullOrWhiteSpace(playerId))
                error = SalvageResult.InvalidPlayer;
            else if (record == null)
                error = SalvageResult.UnknownObject;
            else if (record.IsGone)
                error = SalvageResult.Unavailable;
            return error == SalvageResult.Success;
        }

        private void Recompute(SalvageRecord record)
        {
            if (record.IsGone || record.Status == SalvageStatus.Lifting)
                return;

            bool surfaced = record.Status == SalvageStatus.Surfaced || record.BalloonCapacityKg > 0f;
            if (record.carriers.Count == 0)
                record.Status = surfaced ? SalvageStatus.Surfaced : SalvageStatus.InWorld;
            else if (record.CarryCapacityKg >= record.EffectiveLoadKg)
                record.Status = SalvageStatus.Carried;
            else
                record.Status = SalvageStatus.Held;
            Changed?.Invoke(record);
        }
    }
}
