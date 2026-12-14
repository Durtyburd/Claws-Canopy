// Drive the actual local Update and route observed buy commands to the slot
// fixture at explicit server times. No real user save, Mirror or GUI rendering.
using System;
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
