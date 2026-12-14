// Drive the actual local Update and route observed buy commands to the slot
// fixture at explicit server times. No real user save, Mirror or GUI rendering.
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using Client = ClawCanopy.Prototype.PrototypePlayer;

namespace ClawCanopy.Prototype
{
    partial class Sign
    {
        internal static string HealthCaption => Signs["HEALTH"]._caption;
    }

    partial class PrototypePlayer
    {
        internal void ShopFocus(bool focused)
        {
            Application.isFocused=focused;
            events.Clear();
            OnApplicationFocus(focused);
            Check(focused ? events.Count==0 : events.Count==1 && events[0]=="neutral","shop focus callback");
        }
        internal void ShopFrame(Keyboard keys,SlotFixture.PrototypePlayer target,SlotFixture.Connection sender,
                                params string[] expected)
        {
            Frame(keys,null,expected);
            foreach (var command in events)
                if (command=="action7") target.DispatchBuy(sender);
        }
    }
}

namespace ClawCanopy.Prototype.SlotFixture
{
    partial class Shop
    {
        public int Cash => PublishedCash;
        internal void Fund(int balance)
        {
            // The harness starts with 25. Seed a wallet without assuming game defaults.
            if (!ledger.TryRecordDelivery("shop-fixture",balance-ledger.Cash))
                throw new Exception("fixture funding");
            Publish();
        }
    }
    public sealed partial class PrototypePlayer
    {
        internal float charge=100, stamina=100;
    }
    public sealed partial class PrototypeSessionManager
    {
        void CheckpointTimer(string action, Connection other, Client client, Keyboard buy,
                             byte[] committed, byte[] backup)
        {
            string path=_campPath;
            void Tick(float elapsed)
            {
                float previous=Time.deltaTime;
                Time.deltaTime=0;
                Time.unscaledDeltaTime=elapsed;
                Update();
                Time.deltaTime=previous;
            }
            void StillPending()
            {
                Require(Client.ShopWarning(true,this)!=null && committed.SequenceEqual(File.ReadAllBytes(path)) &&
                        backup.SequenceEqual(File.ReadAllBytes(path+".bak")),"checkpoint advanced early");
            }
            byte[] Snapshot() => System.Text.Encoding.UTF8.GetBytes(Encode(new Camp {
                version=1, slot=1, hostHealth=Player.health, economy=Run.CaptureShop()
            }));
            var expected=Snapshot();
            if (OperatingSystem.IsWindows())
                Require(expected.SequenceEqual(File.ReadAllBytes(path+".tmp")),"staged purchase bytes");
            // Force retries to reconstruct the file without relying on leftover staging data.
            File.Delete(path+".tmp");
            Tick(4.75f);
            StillPending();
            if (action=="switch")
            {
                StopHost();
                Tick(60);
                Open(2);
                var second=File.ReadAllBytes(_campPath);
                Tick(60);
                Require(second.SequenceEqual(File.ReadAllBytes(_campPath)) && !File.Exists(_campPath+".bak") &&
                        SaveError==null,"closed checkpoint leaked into slot two");
                StopHost();
                Open(1);
                Tick(60);
                Require(Run.Cash==85 && Player.health==125 && committed.SequenceEqual(File.ReadAllBytes(path)) &&
                        backup.SequenceEqual(File.ReadAllBytes(path+".bak")),"close or reopen retried stale purchase");
                return;
            }
            if (action=="hunt")
            {
                Run.IsNightActive=true;
                Player.InShip=false;
                Player.health=37;
                Require(Run.TrySpend("field-change",1),"simulated field change");
            }
            if (action=="backoff")
            {
                for (int i=0;i<2;i++)
                {
                    using (File.Open(path+".tmp",FileMode.Create,FileAccess.Write,FileShare.None))
                        Tick(.25f);
                    StillPending();
                    Tick(29.75f);
                    StillPending();
                }
            }
            if (action=="replace" || action=="supersede")
            {
                // A newer purchase by the other player can itself succeed or fail.
                Time.unscaledTime=6;
                using (action=="replace" ? File.Open(path+".tmp",FileMode.Create,FileAccess.Write,FileShare.None) : null)
                    client.ShopFrame(buy,other.identity,other,"input","action7");
                Require(Run.Cash==5 && other.identity.health==(other==NetworkServer.localConnection ? 150 : 125),
                        "new purchase missing");
                expected=Snapshot();
                if (action=="replace")
                {
                    Tick(4.75f);
                    StillPending();
                }
                else Require(SaveError==null && expected.SequenceEqual(File.ReadAllBytes(path)),"new write delayed");
            }
            Tick(.25f);
            Require(SaveError==null && Client.ShopWarning(true,this)==null &&
                    expected.SequenceEqual(File.ReadAllBytes(path)),"retry timing or snapshot mismatch");
            Tick(60);
            Require(expected.SequenceEqual(File.ReadAllBytes(path)) && committed.SequenceEqual(File.ReadAllBytes(path+".bak")),
                    "duplicate or stale checkpoint rotated backup");
            if (action=="hunt")
                Require(Player.health==37 && Run.IsNightActive && Run.Cash==44,"retry modified hunt state");
            StopHost();
            Open(1);
            Require(expected.SequenceEqual(Snapshot()),"retry did not survive slot reopen");
        }

        void ShopInput(string mode)
        {
            Open(1);
            int initial=mode=="poor" ? 39 : mode=="shared" ? 40 : 125;
            Run.Fund(initial);
            Player.health=mode=="full" ? 150 : mode=="partial" ? 126 : mode=="last-point" ? 149 : 100;
            float charge=Player.charge=mode=="depleted" ? 0 : 100;
            float stamina=Player.stamina=mode=="depleted" ? 0 : 100;
            SaveShop();
            var original=System.IO.File.ReadAllBytes(_campPath);
            var sender=NetworkServer.localConnection;
            var client=new Client();
            var guest=new Connection();
            Join(guest);
            var idle=new Keyboard();
            var buy=new Keyboard(Key.B);
            var held=new Keyboard { allKeys=new[]{ new Button(Key.B,true,false) } };
            Time.deltaTime=.06f;
            Time.unscaledTime=0;
            Keyboard.current=idle;
            Sign.Create();
            Require(Sign.HealthCaption.Contains("$40"),"world price");
            void Hint(string value)
            {
                string actual=Client.ShopHint(Player.health,Run);
                Require(actual==value,$"expected '{value}', got '{actual}'");
            }
            void State(int purchases,float hp,float guestHp=100)
            {
                var camp=ReadCamp(_campPath,1);
                int cash=initial-40*purchases;
                Require(Run.PublishedCash==cash && camp.economy.Cash==cash &&
                        camp.economy.PurchaseReceipts.Length==purchases && SaveError==null,
                        "shared charge or checkpoint count");
                Require(Player.health==hp && guest.identity.health==guestHp && camp.hostHealth==hp &&
                        Player.charge==charge && Player.stamina==stamina,"health ownership or resource change");
                if (purchases==0)
                    Require(original.AsSpan().SequenceEqual(System.IO.File.ReadAllBytes(_campPath)),
                            "rejected buy modified checkpoint");
            }
            void Press(float time)
            {
                Time.unscaledTime=time;
                client.ShopFrame(buy,Player,sender,"input","action7");
            }
            void Release(float time)
            {
                Time.unscaledTime=time;
                client.ShopFrame(idle,Player,sender,"input");
            }
            if (mode.StartsWith("fault-"))
            {
                // Commit one host purchase so all three generations are distinguishable.
                Press(0);
                State(1,125);
                Release(.2f);
                string path=_campPath;
                var committed=File.ReadAllBytes(path);
                bool remote=mode.StartsWith("fault-guest-");
                var buyer=remote ? guest : sender;
                void BuyAt(float time)
                {
                    Time.unscaledTime=time;
                    client.ShopFrame(buy,buyer.identity,buyer,"input","action7");
                }
                // Deny replacement after flush on Windows. Unix permits renaming
                // an open file, so deny the staging write there instead.
                using (OperatingSystem.IsWindows()
                       ? File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)
                       : File.Open(path+".tmp",FileMode.Create,FileAccess.Write,FileShare.None))
                    BuyAt(.4f);
                Require(!string.IsNullOrEmpty(SaveError) && Client.ShopWarning(true,this)==SaveError &&
                        Client.ShopWarning(false,this)==null,"host save warning visibility");
                Require(committed.SequenceEqual(File.ReadAllBytes(path)) &&
                        original.SequenceEqual(File.ReadAllBytes(path+".bak")),"failed write changed durable generations");
                var receipts=Run.CaptureShop().PurchaseReceipts;
                Require(Run.Cash==45 && receipts.Distinct().Count()==2 && receipts.Length==2 &&
                        Player.health==(remote ? 125 : 150) && guest.identity.health==(remote ? 125 : 100),
                        "failed checkpoint live effects");
                if (OperatingSystem.IsWindows())
                    Require(ReadCamp(path+".tmp",1).economy.Cash==45,"replacement failed before valid staging");
                Hint(remote ? "B  Buy 25 health ($40)" : "Health full");
                Time.unscaledTime=.6f;
                client.ShopFrame(held,buyer.identity,buyer,"input");
                Release(.8f);
                Require(SaveError!=null && Run.Cash==45,"held buy replay or silent retry");
                string action=mode.Split('-')[2];
                if (action is "timer" or "hunt" or "backoff" or "replace" or "supersede" or "switch")
                {
                    CheckpointTimer(action,remote ? sender : guest,client,buy,committed,original);
                    return;
                }
                bool recovered=mode.EndsWith("-retry") || mode.EndsWith("-backup");
                if (recovered)
                    SaveShop(); // Explicit checkpoint retry, not a player-facing retry button.
                else if (mode.EndsWith("-press"))
                {
                    BuyAt(1);
                    recovered=remote; // Host is full. Guest can buy a further 25 HP.
                }
                bool third=remote && mode.EndsWith("-press");
                if (recovered)
                {
                    State(third ? 3 : 2,remote ? 125 : 150,third ? 150 : remote ? 125 : 100);
                    Require(Client.ShopWarning(true,this)==null && committed.SequenceEqual(File.ReadAllBytes(path+".bak")) &&
                            !receipts.Except(ReadCamp(path,1).economy.PurchaseReceipts).Any(),"retry receipt or backup drift");
                }
                else Require(SaveError!=null && Run.Cash==45 && committed.SequenceEqual(File.ReadAllBytes(path)),
                             "unexpected save or duplicate debit");
                StopHost();
                if (mode.EndsWith("-backup"))
                {
                    File.WriteAllText(path,"invalid");
                    Require(SlotLabel(1).Contains("SAVE UNREADABLE"),"invalid primary label");
                    Refused(1);
                    Require(committed.SequenceEqual(File.ReadAllBytes(path+".bak")),"lost last good backup");
                    File.Copy(path+".bak",path,true); // Explicit sandbox recovery, no automatic fallback.
                    recovered=false;
                }
                int count=recovered ? (third ? 3 : 2) : 1;
                Require(SlotLabel(1).EndsWith("$"+(initial-40*count)),"picker balance");
                Open(1);
                Join(guest);
                State(count,recovered && !remote ? 150 : 125);
                Require(Run.CaptureShop().PurchaseReceipts.ToHashSet().SetEquals(
                        ReadCamp(path,1).economy.PurchaseReceipts),"receipt mismatch after reload");
                return;
            }
            if (mode=="full" || mode=="poor")
            {
                Hint(mode=="full" ? "Health full" : "Need $40 for health");
                Press(0);
                State(0,mode=="full" ? 150 : 100);
                return;
            }
            if (mode=="partial" || mode=="last-point")
            {
                float before=Player.health;
                int gain=mode=="partial" ? 24 : 1;
                Hint($"B  Buy {gain} health ($40)");
                Press(0);
                State(1,150);
                Require(Player.health-before==gain,"actual gain differs from prompt");
                Hint("Health full");
                return;
            }
            Hint("B  Buy 25 health ($40)");
            switch (mode)
            {
                case "repeat":
                    Press(0);
                    State(1,125);
                    Release(.05f);
                    Press(.119f);
                    State(1,125);
                    // A separately delivered request at the exact server deadline.
                    Time.unscaledTime=.12f;
                    Player.DispatchBuy(sender);
                    State(2,150);
                    Release(.2f);
                    Press(.4f);
                    State(2,150);
                    break;
                case "remap":
                    Require(FieldKeys.Assign(FieldAction.Buy,Key.Q),"buy remap");
                    Hint("Q  Buy 25 health ($40)");
                    Sign.Verify("HEALTH","Q");
                    client.ShopFrame(buy,Player,sender,"input");
                    State(0,100);
                    client.ShopFrame(new Keyboard(Key.Q),Player,sender,"input","action7");
                    State(1,125);
                    break;
                case "held":
                    Press(0);
                    for (int i=1;i<=40;i++)
                    {
                        Time.unscaledTime=i*Time.deltaTime;
                        client.ShopFrame(held,Player,sender,"input");
                    }
                    State(1,125);
                    Release(2.5f);
                    Press(2.6f);
                    State(2,150);
                    break;
                case "authority":
                    client.ShopFrame(buy,Player,guest,"input","action7");
                    State(0,100);
                    Player.DispatchBuy(sender);
                    State(1,125);
                    break;
                case "shared":
                    client.ShopFrame(buy,guest.identity,guest,"input","action7");
                    Player.DispatchBuy(sender);
                    State(1,100,125);
                    Hint("Need $40 for health");
                    break;
                case "both":
                    client.ShopFrame(buy,guest.identity,guest,"input","action7");
                    Player.DispatchBuy(sender);
                    State(2,125,125);
                    break;
                case "depleted":
                    Press(0);
                    State(1,125);
                    break;
                case "menu":
                    client.ShopFrame(new Keyboard(Key.Escape,Key.B),Player,sender,"neutral");
                    client.ShopFrame(buy,Player,sender,"neutral");
                    client.ShopFrame(new Keyboard(Key.Escape,Key.B),Player,sender);
                    State(0,100);
                    break;
                case "device":
                    client.ShopFrame(null,Player,sender,"neutral");
                    client.ShopFrame(held,Player,sender,"input");
                    State(0,100);
                    Release(.2f);
                    Press(.3f);
                    State(1,125);
                    break;
                case "blur-held":
                case "blur-edge":
                    Press(0);
                    client.ShopFocus(false);
                    Time.unscaledTime=.5f;
                    client.ShopFrame(buy,Player,sender);
                    State(1,125);
                    client.ShopFocus(true);
                    if (mode=="blur-edge")
                    {
                        Press(.6f);
                        State(2,150);
                    }
                    else
                    {
                        client.ShopFrame(held,Player,sender,"input");
                        State(1,125);
                    }
                    break;
                default: throw new Exception(mode);
            }
        }
    }
}
