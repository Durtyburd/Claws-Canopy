// Offline guest purchase scenarios. The runner extracts the shop command, TrySpend,
// spawn gates, health reset, settlement and slot code. Mirror teardown is represented
// by discarding the old connection and player. No live host or real saves are used.
using UnityEngine;

namespace ClawCanopy.Prototype.SlotFixture
{
    public sealed partial class PrototypePlayer
    {
        internal PrototypeSessionManager Session;
        bool _waitingForDeployment;
        public bool IsSpectator => _waitingForDeployment;
        bool Seated => false;
        float _actionTime;
        void CancelDragging(string reason) {}
        void ShowSpectatorState(bool previous,bool waiting) {}
        void StandUp() => throw new System.Exception("unexpected stand");
        internal void WaitForDeployment() => _waitingForDeployment = true;
        internal void Buy()
        {
            Time.unscaledTime += .2f;
            CmdAction(7);
        }
    }

    partial class Shop
    {
        internal int PublishedCash => cash;
    }

    public sealed partial class PrototypeSessionManager
    {
        PrototypePlayer Register(Connection connection)
        {
            var player = new PrototypePlayer { Session=this, connectionToClient=connection };
            PrototypePlayer.Active.Add(player);
            connection.identity = player;
            return player;
        }

        static void Disconnect(Connection connection)
        {
            PrototypePlayer.Active.Remove(connection.identity);
            connection.identity = null;
        }

        void GuestPurchase(string scenario)
        {
            Open(1);
            var guest = new Connection();
            Join(guest);

            // The existing slot fixture starts with 25. Seed a delivery so a purchase
            // is affordable, then extract with the host unrecovered and guest alive.
            void Deploy()
            {
                foreach (var player in PrototypePlayer.Active)
                {
                    player.PrepareForNight(true);
                    player.InShip = false;
                }
                Run.IsNightActive = true;
            }
            void Extract()
            {
                _transitioning = true;
                Run.EndNightEarly();
                StartCoroutine(ResetCrewAfterSettlement(_sessionGeneration,returning:true));
                Require(!pending.MoveNext() && !_transitioning,"extraction did not complete");
            }
            Deploy();
            Require(Run.ledger.TryRecordDelivery("guest-haul",100),"delivery rejected");
            Player.LostOnExpedition();
            Extract();
            Require(Run.PublishedCash == 125 && Player.health == 1 && guest.identity.health == 100,
                    "wrong post-extraction health or wallet");
            Player.Buy();
            Require(Player.health == 26 && Run.PublishedCash == 85,"host purchase");
            var before = ReadCamp(_campPath,1);
            Require(before.hostHealth == 26 && before.economy.Cash == 85,"host checkpoint");

            if (scenario == "host-away") Player.InShip = false;
            if (scenario == "host-dead") Player.health = 0;
            if (scenario == "transition") _transitioning = true;
            guest.identity.Buy();
            var saved = ReadCamp(_campPath,1);
            if (scenario == "host-away" || scenario == "host-dead" || scenario == "transition")
            {
                Require(guest.identity.health == 100 && Run.PublishedCash == 85 && Run.ledger.Cash == 85 &&
                        saved.economy.Cash == 85 && saved.economy.PurchaseReceipts.Length == 1,
                        "purchase during unavailable shop");
                StopHost();
                Open(1);
                Require(Run.PublishedCash == 85 && Player.health == 26, "rejected purchase changed reload");
                return;
            }
            Require(guest.identity.health == 125 && Run.PublishedCash == 45 && Run.ledger.Cash == 45 &&
                    Run.ledger.QuotaCredit == 100,"guest effect or shared debit");
            Require(Player.health == 26 && saved.hostHealth == 26 && saved.economy.Cash == 45 &&
                    saved.economy.Day == 2 && saved.economy.QuotaCredit == 100 &&
                    saved.economy.PurchaseReceipts.Length == 2 && SaveError == null,"guest changed host checkpoint");
            guest.identity.LoadHostHealth(saved.hostHealth);
            Require(guest.identity.health == 125,"guest loaded host HP");

            if (scenario == "rejoin")
            {
                Disconnect(guest);
                guest = new Connection();
                Join(guest);
                Require(guest.identity.health == 100 && Player.health == 26 && Run.PublishedCash == 45,
                        "guest rejoin inherited HP, reloaded wallet or changed host");
            }
            else
            {
                Deploy();
                Require(guest.identity.health == 125 && Player.health == 26,"deployment lost purchase");
                if (scenario == "late")
                {
                    Disconnect(guest);
                    guest = new Connection();
                    Join(guest);
                    Require(guest.identity.IsSpectator && Run.IsNightActive,"late join changed night");
                    guest.identity.Buy();
                    Require(Run.PublishedCash == 45,"spectator charged");
                }
                Extract();
                Require(guest.identity.health == 100 && Player.health == 100 && Run.PublishedCash == 45,
                        "second extraction reset wallet or retained shop HP");
                if (scenario == "late") Require(guest.identity.IsSpectator,"late join deployed early");
            }
            StopHost();
            Open(1);
            var returning = new Connection();
            Join(returning);
            Require(Run.PublishedCash == 45 && Run.ledger.Day == (scenario == "rejoin" ? 2 : 3) &&
                    Player.health == (scenario == "rejoin" ? 26 : 100) && returning.identity.health == 100,
                    "restored host/guest state");
            foreach (var id in saved.economy.PurchaseReceipts)
                Require(!Run.TrySpend(id,1),"purchase replay after host reload");
        }
    }
}
