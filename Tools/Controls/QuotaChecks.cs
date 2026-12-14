// Pure C# against the complete production QuotaLedger. System.Text.Json exercises
// the public fields independently of the host's save wrapper and Unity serializer.
using System;
using System.Linq;
using System.Text.Json;

namespace ClawCanopy.Prototype
{
    internal static class QuotaChecks
    {
        static readonly JsonSerializerOptions Fields = new() { IncludeFields = true };
        static void Require(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        static QuotaLedger RoundTrip(QuotaLedger source)
        {
            var json = JsonSerializer.Serialize(source.Capture(),Fields);
            var restored = QuotaLedger.Restore(JsonSerializer.Deserialize<QuotaSnapshot>(json,Fields));
            Require(JsonSerializer.Serialize(restored.Capture(),Fields) == json,"checkpoint fields changed");
            return restored;
        }

        static void Reject(QuotaSnapshot snapshot)
        {
            try { QuotaLedger.Restore(snapshot); }
            catch (ArgumentException) { return; }
            throw new Exception("accepted invalid checkpoint " + JsonSerializer.Serialize(snapshot,Fields));
        }

        internal static void Run(string mode)
        {
            var ledger = new QuotaLedger(100,2,25,50);
            switch (mode)
            {
                case "roundtrip":
                    ledger = RoundTrip(ledger);
                    Require(ledger.TryRecordDelivery("a",90) && ledger.TryRecordDelivery("A",30) &&
                            ledger.TryPurchase("a",60),"independent ordinal receipt sets");
                    Require(ledger.AdvanceDay() == QuotaSettlement.DayAdvanced,"early settlement");
                    var snapshot = ledger.Capture();
                    Require(snapshot.InitialQuota == 100 && snapshot.StarterCash == 25 &&
                            snapshot.DaysPerQuota == 2 && snapshot.QuotaIncrease == 50 &&
                            snapshot.DeliveryReceipts.SequenceEqual(new[]{"A","a"}),"configuration or receipt order");
                    var copy = QuotaLedger.Restore(snapshot);
                    snapshot.DeliveryReceipts[0] = snapshot.PurchaseReceipts[0] = "edited";
                    foreach (var run in new[]{ledger,copy})
                    {
                        Require(!run.TryRecordDelivery("A",1) && !run.TryPurchase("a",1),"receipt alias");
                        Require(run.Cash == 85 && run.QuotaCredit == 120 && run.Day == 2,"balances");
                        Require(run.AdvanceDay() == QuotaSettlement.QuotaCompleted,"settlement");
                    }
                    copy = RoundTrip(copy);
                    Require(copy.Cycle == 2 && copy.Day == 1 && copy.QuotaTarget == 150 &&
                            copy.QuotaCredit == 0 && copy.Cash == 85,"cycle rollover");
                    Require(!copy.TryRecordDelivery("a",1) && !copy.TryPurchase("a",1),"cross-cycle replay");
                    Require(copy.TryPurchase("edited",1) && ledger.Cash == 85,"shared restored state");
                    break;
                case "failed":
                    ledger.TryRecordDelivery("partial",99);
                    ledger.AdvanceDay();
                    Require(RoundTrip(ledger).AdvanceDay() == QuotaSettlement.RunFailed,"last day was terminal early");
                    ledger.AdvanceDay();
                    ledger = RoundTrip(ledger);
                    Require(ledger.RunFailed && ledger.AdvanceDay() == QuotaSettlement.AlreadyFailed &&
                            !ledger.TryPurchase("late",1) && !ledger.TryRecordDelivery("late",1),"failure lost");
                    break;
                case "saturation":
                    ledger = new QuotaLedger(1,1,0,int.MaxValue);
                    for (int i=0; i<4; i++)
                    {
                        Require(ledger.TryRecordDelivery("d"+i,int.MaxValue),"full credit");
                        Require(!ledger.TryRecordDelivery("overflow",1),"overflow accepted");
                        Require(ledger.TryPurchase("p"+i,int.MaxValue),"full spend");
                        ledger.AdvanceDay();
                        ledger = RoundTrip(ledger);
                        Require(ledger.QuotaTarget == int.MaxValue && ledger.Cash == 0,"saturated target");
                    }
                    Require(ledger.TryRecordDelivery("overflow",1),"overflow consumed receipt");
                    break;
                case "invalid":
                    Reject(null);
                    foreach (Action<QuotaSnapshot> corrupt in new Action<QuotaSnapshot>[] {
                        s=>s.InitialQuota=0, s=>s.DaysPerQuota=0, s=>s.StarterCash=-1, s=>s.QuotaIncrease=-1,
                        s=>s.Day=0, s=>s.Day=3, s=>s.Cycle=0, s=>s.Cycle=int.MaxValue,
                        s=>s.Cash=-1, s=>s.QuotaCredit=-1, s=>s.QuotaTarget++, s=>s.RunFailed=true,
                        s=>s.DeliveryReceipts=null, s=>s.PurchaseReceipts=null,
                        s=>s.Cash++, s=>s.Cash--, s=>s.QuotaCredit++,
                        s=>s.PurchaseReceipts=new[]{"unused"}, s=>s.DeliveryReceipts=new[]{"unused"}
                    })
                    {
                        var bad = ledger.Capture();
                        corrupt(bad);
                        Reject(bad);
                    }
                    ledger.TryRecordDelivery("first",100);
                    ledger.TryPurchase("first",30);
                    ledger.AdvanceDay();
                    var failed = ledger.Capture();
                    failed.RunFailed = true;
                    Reject(failed);
                    foreach (string badId in new[]{null,"","  ","first"})
                    {
                        var bad = ledger.Capture();
                        bad.PurchaseReceipts = new[]{"first",badId};
                        Reject(bad);
                        bad = ledger.Capture();
                        bad.DeliveryReceipts = new[]{"first",badId};
                        Reject(bad);
                    }
                    ledger.AdvanceDay();
                    var shortfall = ledger.Capture();
                    shortfall.Cash = 0;
                    shortfall.PurchaseReceipts = Array.Empty<string>();
                    Reject(shortfall);
                    var missing = ledger.Capture();
                    missing.DeliveryReceipts = Array.Empty<string>();
                    Reject(missing);
                    break;
                case "history":
                    // Check valid purchase/delivery interleavings, over-quota cycles and flat targets.
                    var random = new Random(716);
                    foreach (int increase in new[]{0,7})
                    {
                        ledger = new QuotaLedger(20,3,100,increase);
                        for (int day=0; day<60; day++)
                        {
                            ledger.TryPurchase("before"+day,random.Next(1,120));
                            ledger.TryRecordDelivery("haul"+day,ledger.QuotaTarget + random.Next(1,100));
                            ledger.TryPurchase("after"+day,random.Next(1,100));
                            ledger = RoundTrip(ledger);
                            ledger.AdvanceDay();
                            ledger = RoundTrip(ledger);
                        }
                        Require(ledger.Cycle == 21 && !ledger.RunFailed,"multi-cycle history");
                    }
                    break;
                default: throw new ArgumentException(mode);
            }
        }
    }
}
