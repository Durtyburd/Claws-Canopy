// Claw & Canopy: Pure run ledger for delivery credit, spending and quota settlement.
// Setup: Owned by PrototypeRun; deliberately independent of Unity scenes and networking.
// Notes: Receipt IDs survive quota cycles and clear only when a new run is constructed.

using System;
using System.Collections.Generic;

namespace ClawCanopy.Prototype
{
    public enum QuotaSettlement { DayAdvanced, QuotaCompleted, RunFailed, AlreadyFailed }

    /// <summary>Authoritative economic state. All values are whole currency units.</summary>
    public sealed class QuotaLedger
    {
        private readonly HashSet<string> _deliveryReceipts = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _purchaseReceipts = new HashSet<string>(StringComparer.Ordinal);
        private readonly int _daysPerQuota;
        private readonly int _quotaIncrease;

        public int Cash { get; private set; }
        public int QuotaCredit { get; private set; }
        public int QuotaTarget { get; private set; }
        public int Day { get; private set; } = 1;
        public int Cycle { get; private set; } = 1;
        public bool RunFailed { get; private set; }

        public QuotaLedger(int initialQuota, int daysPerQuota, int starterCash, int quotaIncrease)
        {
            if (initialQuota <= 0) throw new ArgumentOutOfRangeException(nameof(initialQuota));
            if (daysPerQuota <= 0) throw new ArgumentOutOfRangeException(nameof(daysPerQuota));
            if (starterCash < 0) throw new ArgumentOutOfRangeException(nameof(starterCash));
            if (quotaIncrease < 0) throw new ArgumentOutOfRangeException(nameof(quotaIncrease));
            QuotaTarget = initialQuota;
            _daysPerQuota = daysPerQuota;
            Cash = starterCash;
            _quotaIncrease = quotaIncrease;
        }

        /// <summary>Credits a physical delivery once. Rejects invalid values and integer overflow atomically.</summary>
        public bool TryRecordDelivery(string carcassId, int value)
        {
            if (RunFailed || string.IsNullOrWhiteSpace(carcassId) || value <= 0 ||
                _deliveryReceipts.Contains(carcassId)) return false;
            if ((long)Cash + value > int.MaxValue || (long)QuotaCredit + value > int.MaxValue) return false;

            _deliveryReceipts.Add(carcassId);
            Cash += value;
            QuotaCredit += value;
            return true;
        }

        /// <summary>Charges a unique purchase once without changing quota progress. Failed attempts are retryable.</summary>
        public bool TryPurchase(string transactionId, int amount)
        {
            if (RunFailed || string.IsNullOrWhiteSpace(transactionId) || amount <= 0 || amount > Cash ||
                _purchaseReceipts.Contains(transactionId)) return false;
            _purchaseReceipts.Add(transactionId);
            Cash -= amount;
            return true;
        }

        /// <summary>
        /// Consumes one completed/wiped expedition. Quota is checked only after the final day.
        /// Successful cycles preserve cash and receipt history while resetting cycle credit.
        /// </summary>
        public QuotaSettlement AdvanceDay()
        {
            if (RunFailed) return QuotaSettlement.AlreadyFailed;
            if (Day < _daysPerQuota)
            {
                Day++;
                return QuotaSettlement.DayAdvanced;
            }
            if (QuotaCredit < QuotaTarget)
            {
                RunFailed = true;
                return QuotaSettlement.RunFailed;
            }

            Day = 1;
            Cycle++;
            QuotaCredit = 0;
            QuotaTarget = (int)Math.Min(int.MaxValue, (long)QuotaTarget + _quotaIncrease);
            return QuotaSettlement.QuotaCompleted;
        }
    }
}
