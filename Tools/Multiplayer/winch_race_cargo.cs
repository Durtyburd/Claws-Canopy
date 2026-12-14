// Offline characterization only. Simulate Unity's destroyed-object null comparison
// while retaining a managed key for the winch rotation dictionary.
namespace Mirror
{
    public static partial class NetworkServer
    {
        public static void Destroy(ClawCanopy.Prototype.PrototypeCarcass body) => body.removed=true;
    }
}

namespace ClawCanopy.Prototype
{
    public partial class Operator
    {
        internal void LateDrop(uint id) => CmdBodyUse(id,false,true,0,0);
        internal uint DragId => _draggedCarcassNetId;
    }

    public partial class PrototypeCarcass
    {
        public bool removed;
        public static bool operator ==(PrototypeCarcass x, PrototypeCarcass y) =>
            ReferenceEquals(x,y) || (x is null && y.removed) || (y is null && x.removed);
        public static bool operator !=(PrototypeCarcass x, PrototypeCarcass y) => !(x==y);
        public static implicit operator bool(PrototypeCarcass body) => body!=null;
        public override bool Equals(object obj) => ReferenceEquals(this,obj);
        public override int GetHashCode() => base.GetHashCode();
        private PrototypeCarcass gameObject => this;
        public string Receipt { get => cargoId; set => cargoId=value; }
        public int Value => 80;
        public string SpeciesKey => "control";
        /*receipt*/
    }

    public sealed class PrototypeRun
    {
        private readonly QuotaLedger _ledger=new QuotaLedger(500,3,100,150);
        private bool runFailed;
        public bool _settling, isNightActive=true;
        public bool IsNightActive => isNightActive;
        public int cash, quotaCredit, quotaTarget, day, cycle, contractBonusPercent=25;
        public PrototypeRun() { Publish(); }
        private void EnsureLedger() {}
        public bool MatchesContract(string species) => false;
        public void CloseContract() => throw new InvalidOperationException("unexpected contract");
        public string[] Receipts => _ledger.Capture().DeliveryReceipts;
        /*run authority*/
        /*credit*/
        /*publish*/
    }

    public sealed partial class WinchRace
    {
        // Translate the pad to the test origin. Only the cargo loop is exercised.
        private Vector3 _center=Vector3.zero;
        private readonly PrototypeRun run=new PrototypeRun();
        /*pad*/
        private void Pad(int expected, params PrototypeCarcass[] bodies)
        {
            int count=0;
            foreach(var body in bodies)
            {
                /*eligibility*/
            }
            Check(count==expected,"pad acceptance");
        }
        private void Balance(int count)
        {
            Check(run.cash==100+80*count && run.quotaCredit==80*count &&
                run.Receipts.Length==count,"cash, quota or receipt mismatch");
        }
        private static void Place(PrototypeCarcass body,Vector3 position) =>
            body.transform.position=body.Body.worldCenterOfMass=position;

        private void GripLoss()
        {
            p.Tap(a);
            Check(a.IsClaimedBy(p.netId),"initial grip");
            Pad(0,a);
            Place(a,new Vector3(2,-40));
            p.Jumping=true;
            p.Refresh();
            Check(a.IsClaimedBy(p.netId),"jump horizontal leash changed");
            p.Jumping=false;
            p.Refresh();
            Check(!p.IsDragging && !a.IsAttached,"vertical separation after jump");
            Pad(0,a);
            Balance(0);
            Invariants();
        }

        private void RemovedHand()
        {
            p.Tap(a);
            Check(p.GripLatched && p.DragId==a.netId,"stage hand removal");
            NetworkServer.Destroy(a);
            p.Refresh();
            Check(!p.GripLatched && p.DragId==0 && !p.IsDragging,"removed hand retained");
            p.Tap(b);
            p.LateDrop(a.netId);
            Check(b.IsClaimedBy(p.netId) && p.DraggedCarcass==b,"stale drop changed new grip");
            Pad(0,b);
            Balance(0);
        }

        private void BedPosition()
        {
            Load(a);
            Place(a,new Vector3(600,-40));
            Invoke(w,"FixedUpdate");
            Check(a.IsClaimedBy(w.netId) && a.IsSecured && a.Body.isKinematic &&
                a.Body.requestedPosition is Vector3 goal && goal.y>0 && goal.magnitude<3,
                "small load lost bed move request");
            Pad(0,a);
            Balance(0);
            Invariants();
        }

        private void CableLoss(bool secure)
        {
            Load(a);
            p.Hook(b);
            Check(b.IsClaimedBy(w.netId),"hook");
            Pad(0,a,b);
            var stale=q.Queue(secure);
            Place(b,new Vector3(0,-20));
            Invoke(w,"FixedUpdate");
            Check(w.Target==b && b.IsClaimedBy(w.netId),"inside cable");
            Place(b,new Vector3(0,-40));
            Invoke(w,"FixedUpdate");
            Check(!b.IsAttached && !w.Target,"outside cable");
            p.Hook(c);
            stale();
            Check(w.Target==c && !c.IsSecured && a.IsSecured,"stale action changed replacement");
            Pad(0,a,b,c);
            Balance(0);
            Invariants();
        }

        private void TowLoss(bool remove)
        {
            a.IsLarge=true;
            Load(a);
            var unload=q.Queue(false);
            Place(a,new Vector3(600,-40));
            Invoke(w,"FixedUpdate");
            Check(a.IsClaimedBy(w.netId) && a.IsSecured && a.pulls>0 && !w.CanFit(false),
                "observed large tow retention changed");
            if(remove)
            {
                NetworkServer.Destroy(a);
                Invoke(w,"FixedUpdate");
                Check(w.SecuredCount==0 && w.CanFit(true),"removed tow retained capacity");
                Load(b);
                unload();
                Check(b.IsSecured && b.IsClaimedBy(w.netId),"old unload removed new load");
                Pad(0,b);
            }
            else
            {
                unload();
                Check(!a.IsAttached && !a.IsSecured && w.CanFit(true),"manual unload");
                Pad(0,a);
                Invariants();
            }
            Balance(0);
        }

        private void PruneAtDispatch()
        {
            Load(a);
            Load(b);
            var stale=q.Queue(false);
            NetworkServer.Destroy(b);
            stale();
            Check(w.SecuredCount==1 && a.IsClaimedBy(w.netId) && a.IsSecured,"stale pop");
            Pad(0,a);
            Balance(0);
            p.Queue(false)();
            Check(!a.IsAttached && w.SecuredCount==0,"fresh pop");
            Place(a,new Vector3(6));
            Pad(0,a);
            Place(a,new Vector3(0,-.51f));
            Pad(0,a);
            Place(a,new Vector3(0,-.5f));
            run._settling=true;
            Pad(0,a);
            run._settling=false;
            a.isServer=false;
            Pad(0,a);
            a.isServer=true;
            Balance(0);
            Pad(1,a);
            Check(a.IsDelivered && a.removed && run.Receipts[0]==a.Receipt,"accepted receipt");
            c.Receipt=a.Receipt;
            Pad(0,c);
            Check(!c.IsDelivered && !c.removed,"duplicate receipt consumed another body");
            Balance(1);
        }

        public static string CargoChecks()
        {
            new WinchRace().GripLoss();
            new WinchRace().RemovedHand();
            new WinchRace().BedPosition();
            new WinchRace().CableLoss(false);
            new WinchRace().CableLoss(true);
            new WinchRace().TowLoss(false);
            new WinchRace().TowLoss(true);
            new WinchRace().PruneAtDispatch();
            return "PASS 8 cargo authority and receipt scenarios";
        }
    }
}
