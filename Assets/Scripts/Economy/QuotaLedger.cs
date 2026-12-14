// Claw & Canopy: Pure run ledger for delivery credit, spending and quota settlement.
// Setup: Owned by PrototypeRun; deliberately independent of Unity scenes and networking.
// Notes: Receipt IDs survive quota cycles and clear only when a new run is constructed.

using System;
using System.Collections.Generic;

namespace ClawCanopy.Prototype
{
    public enum QuotaSettlement { DayAdvanced, QuotaCompleted, RunFailed, AlreadyFailed }

    /// <summary>Detached checkpoint fields for the host's versioned save file. Amounts are whole units.</summary>
    [Serializable]
    public sealed class QuotaSnapshot
    {
        public int InitialQuota, DaysPerQuota, StarterCash, QuotaIncrease;
        public int Cash, QuotaCredit, QuotaTarget, Day, Cycle;
        public bool RunFailed;
        public string[] DeliveryReceipts, PurchaseReceipts;
    }

    /// <summary>Authoritative economic state. All values are whole currency units.</summary>
    public sealed class QuotaLedger
    {
        private readonly HashSet<string> _deliveryReceipts = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _purchaseReceipts = new HashSet<string>(StringComparer.Ordinal);
        private readonly int _initialQuota;
        private readonly int _starterCash;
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
            _initialQuota = initialQuota;
            _starterCash = starterCash;
            QuotaTarget = initialQuota;
            _daysPerQuota = daysPerQuota;
            Cash = starterCash;
            _quotaIncrease = quotaIncrease;
        }

        /// <summary>Copy the complete run, with deterministic receipt order independent of hash iteration.</summary>
        public QuotaSnapshot Capture()
        {
            return new QuotaSnapshot
            {
                InitialQuota = _initialQuota, DaysPerQuota = _daysPerQuota,
                StarterCash = _starterCash, QuotaIncrease = _quotaIncrease,
                Cash = Cash, QuotaCredit = QuotaCredit, QuotaTarget = QuotaTarget,
                Day = Day, Cycle = Cycle, RunFailed = RunFailed,
                DeliveryReceipts = CopyReceipts(_deliveryReceipts),
                PurchaseReceipts = CopyReceipts(_purchaseReceipts)
            };
        }

        private static string[] CopyReceipts(HashSet<string> receipts)
        {
            var ids = new string[receipts.Count];
            receipts.CopyTo(ids);
            Array.Sort(ids, StringComparer.Ordinal);
            return ids;
        }

        /// <summary>Validate a checkpoint before publishing a new, independent ledger.</summary>
        /// <exception cref="ArgumentException">Configuration, balances, progress or receipts are inconsistent.</exception>
        public static QuotaLedger Restore(QuotaSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var ledger = new QuotaLedger(snapshot.InitialQuota, snapshot.DaysPerQuota,
                                         snapshot.StarterCash, snapshot.QuotaIncrease);
            if (snapshot.Day < 1 || snapshot.Day > snapshot.DaysPerQuota || snapshot.Cycle < 1 ||
                snapshot.Cash < 0 || snapshot.QuotaCredit < 0)
                throw new ArgumentException("Invalid quota progress or balance.", nameof(snapshot));

            long completed = snapshot.Cycle - 1L;
            long target = Math.Min(int.MaxValue, snapshot.InitialQuota + completed * snapshot.QuotaIncrease);
            if (snapshot.QuotaTarget != target ||
                (snapshot.RunFailed && (snapshot.Day != snapshot.DaysPerQuota || snapshot.QuotaCredit >= target)))
                throw new ArgumentException("Invalid quota target or failure state.", nameof(snapshot));

            RestoreReceipts(snapshot.DeliveryReceipts, ledger._deliveryReceipts, nameof(snapshot.DeliveryReceipts));
            RestoreReceipts(snapshot.PurchaseReceipts, ledger._purchaseReceipts, nameof(snapshot.PurchaseReceipts));
            ledger.ValidateBalances(snapshot, completed);
            ledger.Cash = snapshot.Cash;
            ledger.QuotaCredit = snapshot.QuotaCredit;
            ledger.QuotaTarget = snapshot.QuotaTarget;
            ledger.Day = snapshot.Day;
            ledger.Cycle = snapshot.Cycle;
            ledger.RunFailed = snapshot.RunFailed;
            return ledger;
        }

        private static void RestoreReceipts(string[] ids, HashSet<string> receipts, string field)
        {
            if (ids == null) throw new ArgumentException("Missing receipt history.", field);
            foreach (string id in ids)
                if (string.IsNullOrWhiteSpace(id) || !receipts.Add(id))
                    throw new ArgumentException("Blank or duplicate receipt.", field);
        }

        private void ValidateBalances(QuotaSnapshot snapshot, long completed)
        {
            // Each successful cycle and each positive current credit require a delivery.
            // Unspent earnings can exceed the target, and purchases never reduce credit.
            long deliveries = _deliveryReceipts.Count;
            if (deliveries < completed + (snapshot.QuotaCredit > 0 ? 1 : 0))
                throw new ArgumentException("Missing delivery receipts for credited cycles.", nameof(snapshot));

            // Sum previous targets up to saturation without iterating over untrusted cycle counts.
            long rising = _quotaIncrease == 0 ? completed :
                Math.Min(completed, (int.MaxValue - _initialQuota) / _quotaIncrease + 1L);
            long required = rising * _initialQuota + rising * (rising - 1) / 2 * _quotaIncrease +
                            (completed - rising) * int.MaxValue;
            long minIncome = Math.Max(deliveries, required + snapshot.QuotaCredit);
            long maxIncome = completed * int.MaxValue + snapshot.QuotaCredit;

            // IDs omit transaction amounts. Require the possible income interval to
            // overlap the cash change plus spending (one to int.MaxValue per purchase).
            long change = (long)snapshot.Cash - _starterCash;
            long purchases = _purchaseReceipts.Count;
            if (Math.Max(minIncome, change + purchases) > Math.Min(maxIncome, change + purchases * int.MaxValue))
                throw new ArgumentException("Balances disagree with receipt history.", nameof(snapshot));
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
