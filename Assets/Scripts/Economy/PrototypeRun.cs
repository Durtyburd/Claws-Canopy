// Claw & Canopy: Host/offline timer and replicated view of the quota ledger.
// Setup: Add beside NetworkIdentity; authority callers validate delivery, shop and base eligibility.
// Notes: Only the hosting session can import and export settled shop state.

using System;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Owns one session's ledger and expedition clock; remote clients receive display state only.</summary>
    [RequireComponent(typeof(NetworkIdentity))]
    public sealed class PrototypeRun : NetworkBehaviour
    {
        [Header("Quota tuning")]
        [SerializeField, Min(1)] private int initialQuota = 500;
        [SerializeField, Min(1)] private int daysPerQuota = 3;
        [SerializeField, Min(0)] private int quotaIncrease = 150;
        [SerializeField, Min(0)] private int starterCash = 100;
        [SerializeField, Range(0, 100)] private int contractBonusPercent = 25;

        [Header("Expedition")]
        [Tooltip("Duration in seconds; players may return to base before this deadline.")]
        [SerializeField, Min(1f)] private float nightSeconds = 1200f;

        [SyncVar] private int cash;
        [SyncVar] private int quotaCredit;
        [SyncVar] private int quotaTarget;
        [SyncVar] private int day = 1;
        [SyncVar] private int cycle = 1;
        [SyncVar] private float secondsRemaining;
        [SyncVar] private bool isNightActive;
        [SyncVar] private bool runFailed;

        // Absolute network times keep the crane animation and boarding warning aligned on clients.
        [SyncVar] internal double LaunchTime;
        [SyncVar] internal double DepartureTime;
        public bool BoardingWarning => DepartureTime > 0;

        // Snapshots only: the board reports an area once and never tracks a live transform.
        public readonly SyncList<string> Offers = new SyncList<string>();
        [SyncVar] public int SelectedOffer = -1;
        [SyncVar] public bool OfferPaid;
        internal void RollOffers(System.Collections.Generic.List<GameObject> animals,int seed)
        {
            Offers.Clear();
            SelectedOffer=-1;
            OfferPaid=false;
            var pool=new System.Collections.Generic.List<GameObject>();
            var keys=new System.Collections.Generic.HashSet<string>();
            foreach (var animal in animals)
                if (animal && animal.TryGetComponent<PrototypeHuntTarget>(out var live) && !live.IsDead &&
                    keys.Add(animal.GetComponent<PrototypeCarcass>().SpeciesKey)) pool.Add(animal);
            var dice=new System.Random(seed);
            while (pool.Count>0 && Offers.Count<3)
            {
                int i=dice.Next(pool.Count);
                var animal=pool[i];
                pool.RemoveAt(i);
                var at=animal.transform.position;
                string bank=at.z>70 ? "North" : "South";
                string region=at.x < -30 ? "west woods" : at.x>45 ? "east woods" : "central forest";
                Offers.Add(animal.GetComponent<PrototypeCarcass>().SpeciesKey+"|"+bank+" bank, "+region);
            }
        }

        internal bool MatchesContract(string species) => SelectedOffer>=0 && !OfferPaid &&
            SelectedOffer<Offers.Count && Offers[SelectedOffer].StartsWith(species+"|",StringComparison.Ordinal);
        internal void CloseContract() => OfferPaid=true;
        public int BonusPercent => contractBonusPercent;

        private QuotaLedger _ledger;
        private bool _settling;

        public int Cash => cash;
        public int QuotaCredit => quotaCredit;
        public int QuotaTarget => quotaTarget;
        public int Day => day;
        public int NightsPerQuota => daysPerQuota;
        public int Cycle => cycle;
        public float SecondsRemaining => secondsRemaining;
        public bool IsNightActive => isNightActive;
        public bool RunFailed => runFailed;
        public bool CanMutate => NetworkServer.active || !NetworkClient.active;

        /// <summary>
        /// Fired on the host/offline authority before deadline settlement advances the day.
        /// Subscribers handle outside-base deaths and lost cargo, but must not advance the day themselves.
        /// </summary>
        public event Action NightExpired;

        /// <summary>Fires after publishing the settled ledger. True for a crew extraction.</summary>
        internal event Action<bool> NightSettled;

        private void Start()
        {
            if (CanMutate) EnsureLedger();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            EnsureLedger();
        }

        private void Update()
        {
            if (!CanMutate || !isNightActive || _settling) return;
            secondsRemaining = Mathf.Max(0f, secondsRemaining - Time.deltaTime);
            if (secondsRemaining <= 0f) SettleNight(true);
        }

        /// <summary>Configures a fresh prototype session only, before its first night or transaction.</summary>
        public void Configure(int target, int days, float duration, int startingCash, int increase, int bonusPercent)
        {
            if (!CanMutate || _ledger != null) return;
            initialQuota = Mathf.Max(1, target);
            daysPerQuota = Mathf.Max(1, days);
            nightSeconds = float.IsNaN(duration) || float.IsInfinity(duration) ? 600f : Mathf.Max(1f, duration);
            starterCash = Mathf.Max(0, startingCash);
            quotaIncrease = Mathf.Max(0, increase);
            contractBonusPercent = Mathf.Clamp(bonusPercent, 0, 100);
            EnsureLedger();
        }

        /// <summary>
        /// Authority-only receipt entry. Caller verifies a real eligible body is inside the bay and
        /// obtains value/contract eligibility from authoritative definitions, never client arguments.
        /// </summary>
        public bool TryDeliver(string carcassId, int baseValue, bool contractBonusEligible = false)
        {
            if (!CanMutate || !isNightActive || _settling || baseValue <= 0) return false;
            EnsureLedger();
            long value = baseValue;
            if (contractBonusEligible) value += (long)baseValue * contractBonusPercent / 100;
            if (value > int.MaxValue || !_ledger.TryRecordDelivery(carcassId, (int)value)) return false;
            Publish();
            return true;
        }

        /// <summary>Caller validates shop proximity, item definition and purchase effect before charging.</summary>
        public bool TrySpend(string purchaseId, int amount)
        {
            if (!CanMutate || _settling) return false;
            EnsureLedger();
            if (!_ledger.TryPurchase(purchaseId, amount)) return false;
            Publish();
            return true;
        }

        /// <summary>Starts the next prepared expedition. Does not automatically spawn or reset actors.</summary>
        public void BeginNight()
        {
            if (!CanMutate || isNightActive || _settling) return;
            EnsureLedger();
            if (_ledger.RunFailed) return;
            secondsRemaining = Mathf.Max(1f, nightSeconds);
            DepartureTime = LaunchTime = 0;
            isNightActive = true;
        }

        /// <summary>Consumes a day. Caller must first validate crew/base presence and resolve abandoned cargo.</summary>
        public void EndNightEarly()
        {
            if (CanMutate && isNightActive && !_settling) SettleNight(false, returning:true);
        }

        /// <summary>Consumes one day after the caller resolves the wiped crew and lost haul.</summary>
        public void CrewWipe()
        {
            if (CanMutate && isNightActive && !_settling) SettleNight(false);
        }

        /// <summary>Resets a failed run only. Caller resets actors, equipment and physical cargo separately.</summary>
        public void RestartRun()
        {
            if (!CanMutate || _settling) return;
            EnsureLedger();
            if (!_ledger.RunFailed) return;
            _ledger = null;
            isNightActive = false;
            secondsRemaining = 0f;
            EnsureLedger();
        }

        private void SettleNight(bool expired, bool returning = false)
        {
            // Set inactive first so event handlers cannot race delivery or settle the same day twice.
            DepartureTime = 0;
            Offers.Clear(); SelectedOffer=-1; OfferPaid=false;
            _settling = true;
            isNightActive = false;
            secondsRemaining = 0f;
            try
            {
                if (expired && NightExpired != null)
                {
                    foreach (Action handler in NightExpired.GetInvocationList())
                    {
                        try { handler(); }
                        catch (Exception exception) { Debug.LogException(exception, this); }
                    }
                }
                _ledger.AdvanceDay();
                Publish();
            }
            finally { _settling = false; }
            // Expiry handlers run before AdvanceDay. Only now can the host checkpoint
            // the new day, even when the crew's fall animation is still playing.
            NightSettled?.Invoke(returning);
        }

        /// <summary>Project the next shop without erasing the live quota-failure signal.</summary>
        internal QuotaSnapshot CaptureSettledShop()
        {
            if (!NetworkServer.active || _settling || isNightActive) throw new InvalidOperationException();
            EnsureLedger();
            return (_ledger.RunFailed ? NewLedger() : _ledger).Capture();
        }

        internal QuotaSnapshot CaptureShop()
        {
            if (!NetworkServer.active || _settling || isNightActive) throw new InvalidOperationException();
            EnsureLedger();
            return _ledger.Capture();
        }

        internal void LoadShop(QuotaSnapshot snapshot)
        {
            if (!NetworkServer.active) throw new InvalidOperationException();
            _ledger=snapshot==null ? null : QuotaLedger.Restore(snapshot);
            isNightActive=false;
            secondsRemaining=0;
            DepartureTime=LaunchTime=0;
            SelectedOffer=-1;
            OfferPaid=false;
            Offers.Clear();
            EnsureLedger();
            Publish();
        }

        private void EnsureLedger()
        {
            if (_ledger != null) return;
            _ledger = NewLedger();
            Publish();
        }

        private QuotaLedger NewLedger() =>
            new QuotaLedger(Mathf.Max(1, initialQuota), Mathf.Max(1, daysPerQuota),
                Mathf.Max(0, starterCash), Mathf.Max(0, quotaIncrease));

        private void Publish()
        {
            cash = _ledger.Cash;
            quotaCredit = _ledger.QuotaCredit;
            quotaTarget = _ledger.QuotaTarget;
            day = _ledger.Day;
            cycle = _ledger.Cycle;
            runFailed = _ledger.RunFailed;
        }
    }
}
