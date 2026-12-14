// Production slot IO, run clock, deployment and departure in the existing
// temporary slot sandbox. Mirror connections and actor placement are simulated.
using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace ClawCanopy.Prototype.SlotFixture
{
    public sealed partial class PrototypePlayer
    {
        internal bool IsAtBase => InShip;
        internal PrototypePlayer netIdentity => this;
    }

    partial class Shop
    {
        const int contractBonusPercent=0;
        const float nightSeconds=8;
        internal void ClockTick() => Update();
    }

    public sealed partial class PrototypeSessionManager
    {
        readonly object smallTargetPrefab=new(), largeTargetPrefab=new();
        void OnStopHost() {}
        void StopClient()
        {
            if (NetworkServer.localConnection.identity!=null) Disconnect(NetworkServer.localConnection);
        }

        void CheckpointFlow(string scenario)
        {
            Open(1);
            var guest=new Connection();
            Join(guest);
            string path=_campPath;
            FileStream BlockWrite() => File.Open(path+".tmp",FileMode.Create,FileAccess.Write,FileShare.None);
            void Tick(float elapsed,bool expiryFirst=false)
            {
                Time.unscaledTime+=elapsed;
                NetworkTime.time+=elapsed;
                Time.deltaTime=Time.unscaledDeltaTime=elapsed;
                if (expiryFirst) Run.ClockTick();
                Update();
                if (!expiryFirst) Run.ClockTick();
            }
            void Deploy()
            {
                BeginOrEndNight(Player);
                Require(Run.IsNightActive && !Player.InShip && !_transitioning,"deployment failed");
            }
            void Depart(PrototypePlayer pilot)
            {
                pilot.Seated=true;
                RequestDeparture(pilot);
                Tick(.01f);
                Require(_transitioning && !Run.IsNightActive,"crew did not return");
            }
            void ResetCrew()
            {
                Require(!pending.MoveNext() && !_transitioning && Player.InShip,"reset incomplete");
            }
            void Reload(Camp expected)
            {
                ConfirmLeave();
                Open(1);
                Require(Player.health==expected.hostHealth && Run.Cash==expected.economy.Cash &&
                        JsonUtility.ToJson(Run.CaptureShop())==JsonUtility.ToJson(expected.economy),
                        "reopened HP, wallet, quota or receipt set diverged");
            }
            // Earn cash through a real first-day delivery and pod departure.
            bool failQuota=scenario=="quota-fail";
            int value=failQuota ? 60 : 100;
            Deploy();
            Require(Run.TryDeliver("first",value),"first delivery");
            guest.identity.Seated=true;
            Depart(Player);
            ResetCrew();
            Player.Buy();
            var paid=ReadCamp(path,1);
            Require(paid.hostHealth==125 && paid.economy.Cash==25+value-40 &&
                    paid.economy.PurchaseReceipts.Length==1 && paid.economy.Day==2,"host purchase baseline");
            using (BlockWrite()) guest.identity.Buy();
            var purchase=Run.CaptureShop();
            Require(SaveError!=null && purchase.PurchaseReceipts.Length==2 && purchase.Cash==value-55 &&
                    guest.identity.health==125 && Player.health==125,"guest failed-write baseline");
            if (scenario=="guest-rejoin")
            {
                Disconnect(guest);
                guest=new Connection();
                Join(guest);
                Require(guest.identity.health==100 && Player.health==125 && Run.Cash==purchase.Cash,
                        "rejoin restored stale checkpoint or guest health");
            }
            Deploy();
            Require(Player.health==125 && guest.identity.health==(scenario=="guest-rejoin" ? 100 : 125),
                    "deployment lost purchase");
            Player.health=38;
            Require(Run.TryDeliver("second",20),"second delivery");
            if (scenario=="guest-rejoin")
            {
                Tick(5);
                var saved=ReadCamp(path,1);
                Require(saved.hostHealth==125 && JsonUtility.ToJson(saved.economy)==JsonUtility.ToJson(purchase) &&
                        Run.Cash==purchase.Cash+20 && Player.health==38,"field state leaked into retry");
                Reload(saved);
                return;
            }
            if (scenario is "expiry-first" or "retry-first")
            {
                // After a frame stall both clocks cross their deadlines in one frame.
                Tick(8,scenario=="expiry-first");
                var backup=ReadCamp(path+".bak",1);
                var prior=scenario=="expiry-first" ? paid.economy : purchase;
                Require(JsonUtility.ToJson(backup.economy)==JsonUtility.ToJson(prior),"wrong backup generation");
                ResetCrew();
            }
            else if (scenario is "host-lost" or "host-returns")
            {
                if (scenario=="host-lost") Player.LostOnExpedition();
                else Player.Seated=true;
                using (BlockWrite())
                {
                    Depart(guest.identity);
                    ResetCrew();
                    Require(SaveError!=null,"failed return prematurely marked saved");
                }
                Deploy();
                Require(Run.TryDeliver("third",5),"third delivery");
                Tick(5);
            }
            else
            {
                // Keep the volume unavailable through expiry and the deferred
                // reset so a pending day-three checkpoint outlives both writes.
                using (BlockWrite())
                {
                    Tick(8,true);
                    ResetCrew();
                    Require(SaveError!=null && Player.health==100 && Run.ledger.Day==3,"expiry reset");
                }
                if (scenario=="leave-pending")
                {
                    Tick(4.75f);
                    Require(SaveError!=null && Run.Cash==purchase.Cash+20,"expected pending settlement");
                    Reload(paid);
                    return;
                }
                if (scenario.StartsWith("quota-"))
                {
                    Deploy();
                    using (BlockWrite())
                    {
                        Tick(8,true);
                        Require(Run.RunFailed==failQuota,"wrong live quota result");
                        ResetCrew();
                    }
                    Tick(5);
                    var cycle=ReadCamp(path,1);
                    var q=cycle.economy;
                    Require(SaveError==null && cycle.hostHealth==100 && q.Day==1 && !q.RunFailed &&
                            q.Cycle==(failQuota ? 1 : 2) && q.QuotaTarget==(failQuota ? 100 : 150) &&
                            q.Cash==(failQuota ? 25 : purchase.Cash+20) && q.QuotaCredit==0 &&
                            q.DeliveryReceipts.Length==(failQuota ? 0 : 2) &&
                            q.PurchaseReceipts.Length==(failQuota ? 0 : 2),"stale prior cycle");
                    Reload(cycle);
                    return;
                }
                Tick(5);
            }
            var result=ReadCamp(path,1);
            var ledger=result.economy;
            Require(SaveError==null && result.hostHealth==(scenario=="host-lost" ? 1 : 100) &&
                    ledger.Cash==purchase.Cash+20 && ledger.QuotaCredit==value+20 &&
                    ledger.Day==3 && ledger.Cycle==1 && ledger.QuotaTarget==100 &&
                    ledger.PurchaseReceipts.SequenceEqual(purchase.PurchaseReceipts) &&
                    ledger.DeliveryReceipts.ToHashSet().SetEquals(new[]{"first","second"}),
                    "older retry displaced settled checkpoint");
            Reload(result);
        }
    }
}
