// Direct controls for the extracted player command and winch. No test-side gate.
namespace ClawCanopy.Prototype
{
    using Intent = PrototypeWinch.Intent;

    public partial class Operator
    {
        internal void Send(uint id, byte mode, ulong revision) => DeliverWinchAction(id, mode, revision);
        internal void Legacy(int action) => CmdAction(action);
    }

    public sealed partial class WinchRace
    {
        private void Pruned()
        {
            Load(a);
            Load(b);
            var unload=q.Queue(false);
            b.delivered=true;
            unload();
            Check(w.SecuredCount==1 && a.IsSecured,"prune before compare");
            p.Queue(false)();
            Check(!a.IsAttached,"fresh unload after prune");
        }

        private void Lost(bool destroyed)
        {
            Load(a);
            p.Hook(b);
            var release=q.Queue(false);
            if (destroyed)
            {
                // Simulate a destroyed Unity object whose network ID remains.
                typeof(PrototypeWinch).GetField("_target",System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).SetValue(w,null);
            }
            else b.Body.worldCenterOfMass=new Vector3(35);
            Invoke(w,"FixedUpdate");
            release();
            Check(!w.Target && a.IsSecured && w.ObservedIntent(false)==Intent.Unload,"hook loss");
            p.Queue(false)();
            Check(!a.IsAttached,"bed stranded after hook loss");
        }

        private void Observer(bool resolved, bool secure)
        {
            Load(a);
            p.Hook(b);
            if (resolved) NetworkClient.spawned.Add(b.netId,new NetworkIdentity {sibling=b});
            NetworkServer.active=false;
            System.Action request;
            try { request=q.Queue(secure); }
            finally { NetworkServer.active=true; }
            request();
            Check(a.IsSecured && (resolved ? !w.Target && b.IsSecured==secure && b.IsAttached==secure :
                w.Target==b && !b.IsSecured),"observer target resolution");
            Invariants();
        }

        private void StableRevision()
        {
            p.Hook(a);
            var secure=q.Queue(true);
            ulong revision=w.OperationRevision;
            var truck=(PrototypeTruck)w.sibling;
            truck.Body.linearVelocity=new Vector3(2);
            w.Reel(true);
            Invoke(w,"FixedUpdate");
            secure();
            Check(w.Target==a && w.OperationRevision==revision,"motion changed revision or failed to block");
            truck.Body.linearVelocity=Vector3.zero;
            Invoke(w,"FixedUpdate");
            secure();
            Check(w.Target==a,"cooldown bypass");
            Time.time=.13f;
            q.transform.position=new Vector3(5);
            secure();
            Check(w.Target==a,"server range bypass");
            Time.time=.26f;
            q.transform.position=Vector3.zero;
            secure();
            Check(a.IsSecured,"stable authority");
            Invariants();
        }

        private void OwnerLost(bool secured)
        {
            if (secured) Load(a); else p.Hook(a);
            var request=q.Queue(!secured);
            a.ReleaseClaim();
            Check(a.TryClaim(p.netId),"foreign owner fixture");
            if (secured) a.SetSecured(true);
            request();
            Check(a.IsClaimedBy(p.netId) && a.IsSecured==secured &&
                (secured ? w.SecuredCount==1 : w.Target==a),"foreign claimant changed");
        }

        private void Restart()
        {
            p.Hook(a);
            var old=q.Queue(true);
            w.OnStartServer();
            old();
            Check(w.Target==a,"reused scene winch");
            p.Queue(true)();
            Check(a.IsSecured,"restart fresh request");
        }

        private void InvalidMode()
        {
            p.Hook(a);
            q.Send(w.netId,(byte)Intent.Unload,w.OperationRevision);
            p.Send(w.netId,99,w.OperationRevision);
            Check(w.Target==a && !w.TryOperate((byte)Intent.Unhook,0),"invalid mode or zero revision");
        }

        private void RevisionOnly()
        {
            p.Hook(a);
            ulong prior=w.OperationRevision;
            w.Release();
            p.Hook(a);
            ulong current=w.OperationRevision;
            Check(prior!=current && !w.TryOperate((byte)Intent.Secure,prior) && w.Target==a &&
                w.TryOperate((byte)Intent.Secure,current) && a.IsSecured,"same-ID revision control");
        }

        private void HandRelease(bool stale)
        {
            q.Tap(c);
            if (stale) p.Hook(a);
            var release=q.Queue(false);
            if (stale) w.Release();
            p.Hook(b);
            release();
            Check(!q.IsDragging && !c.IsAttached && w.Target==b,"independent hand cancellation");
            Invariants();
        }

        private void Guards()
        {
            p.Hook(a);
            q.Tap(c);
            q.Legacy(1);
            q.Legacy(2);
            Check(q._actionTime==0 && w.Target==a && q.IsDragging,"legacy command");
            var release=q.Queue(false);
            q.IsAlive=false;
            release();
            q.IsAlive=true;
            q.Seated=true;
            release();
            q.Seated=false;
            q.Legacy(7);
            release();
            Check(w.Target==a && q.IsDragging,"actor gates or shared cooldown");
            Time.time=.13f;
            release();
            Check(!w.Target && !q.IsDragging,"fresh release after cooldown");
            Invariants();
        }

        public static void RevisionChecks()
        {
            foreach (bool choice in new[]{false,true})
            {
                new WinchRace().Lost(choice);
                new WinchRace().OwnerLost(choice);
                new WinchRace().HandRelease(choice);
                new WinchRace().Observer(choice,false);
                new WinchRace().Observer(choice,true);
            }
            new WinchRace().Pruned();
            new WinchRace().StableRevision();
            new WinchRace().Restart();
            new WinchRace().InvalidMode();
            new WinchRace().RevisionOnly();
            new WinchRace().Guards();
            System.Console.WriteLine("PASS 16 production revision controls");
        }
    }
}
