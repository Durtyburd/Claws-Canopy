// Server transitions and the on-foot movement calculation extracted in
// test_disconnect_grip.py. Identity rotation, no collision or Mirror scheduling.
using System.Collections.Generic;

class NetworkTransformBase
{
    public readonly List<int> clientSnapshots=new(), serverSnapshots=new();
}

partial class PrototypePlayer
{
    bool hidden,_jumpRequested,_jumping,_runningSteps,_sprintExhausted;
    float charge,stamina,_vertical;
    Vector3 _impact;
    object _rearSource => null;
    void ClearRear(object target) {}
    bool IsDraggingLarge => false;
    readonly NetworkTransformBase stream=new();
    bool TryGetComponent<T>(out T result) where T:class
    {
        result=stream as T;
        return result!=null;
    }

    static void CheckDeployment(string mode)
    {
        var host=new PrototypePlayer(1);
        var spawn=ShopSpawn(Players.Count);
        var p=new PrototypePlayer(2);
        p.transform.position=spawn;
        var hatch=PrototypeDeliveryBay.Pod+new Vector3(-.75f,.06f,2.05f);
        var shop=PrototypeDeliveryBay.Ship+new Vector3(-.75f,.25f,0);
        bool occupied=mode=="phase-occupied";
        void At(Vector3 target) => Expect(Vector3.Distance(p.transform.position,target)<.001f,"wrong spawn");
        void Send(uint generation,bool held=true) =>
            p.CmdFieldInput(held ? new(0,1) : default,0,0,held,false,held,held,false,held,generation);
        At(shop);
        p.WaitForDeployment();
        p.PrepareForNight(false,true);
        Send(0);
        Expect(p.IsSpectator && !p.IsAlive && p.hidden && !p._controller.enabled &&
               !p._holdingScreen && !p._reel && p._lastInput==0 && p._move==default,
               "waiting crew acquired input or returned early");
        At(shop);
        if (occupied) host.transform.position=hatch;
        p.stream.clientSnapshots.Add(1);
        p.stream.serverSnapshots.Add(2);
        p._jumping=p._jumpRequested=true;
        p._vertical=5;
        p._impact=Vector3.up;
        p.PrepareForNight(true);
        At(occupied ? hatch+new Vector3(1.5f,0,0) : hatch);
        Expect(p.IsAlive && !p.IsSpectator && !p.hidden && p._controller.enabled &&
               p.health==100 && p._revivalGeneration==0 && p.charge==100 && p.stamina==100 &&
               p.stream.clientSnapshots.Count==0 && p.stream.serverSnapshots.Count==0 &&
               p.WalkingVelocity()==default && !p._jumping && !p._jumpRequested &&
               p._vertical==0 && p._impact==default,"deployment state");
        Send(0);
        Expect(p.WalkingVelocity().z==6 && p._holdingScreen && p._reel && !p._dragHeld,
               "first living packet after waiting");
        Send(0,false);
        Expect(p.WalkingVelocity()==default && !p._holdingScreen && !p._reel,"neutral after waiting");
        Send(0);
        Expect(p._dragHeld,"fresh drag after release");
        Send(0,false);
        if (mode=="phase-wait") return;
        if (occupied) host.transform.position=shop;
        p.health=0;
        p.ReviveAtPod();
        Send(0);
        Expect(p._revivalGeneration==1 && p.WalkingVelocity()==default,"pre-rescue packet accepted");
        Send(1);
        Expect(p.WalkingVelocity().z==6,"current rescue movement rejected");
        if (mode!="phase-return" && mode!="phase-expired") Send(1,false);
        Time.time+=mode=="phase-expired" ? .31f : .02f;
        p.PrepareForNight(false,true);
        At(occupied ? shop+new Vector3(1.5f,0,0) : shop);
        Expect(p._controller.enabled && p.IsAlive && p.health==100 && p._revivalGeneration==1 &&
               !p._holdingScreen && p._winch==null,"post-rescue shop state");
        // Characterize same-generation movement before the first new packet.
        // PrepareForNight clears console holds but retains the last movement.
        Expect(p.WalkingVelocity().z==(mode=="phase-return" ? 6 : 0),"return movement window");
        Send(1,false);
        Send(0);
        Expect(p.WalkingVelocity()==default,"old generation moved in shop");
        Send(1);
        Expect(p.WalkingVelocity().z==6,"current shop input rejected");
        if (mode!="phase-deploy") Send(1,false);
        Time.time+=.02f;
        p.PrepareForNight(true);
        At(hatch);
        if (mode=="phase-delayed") Send(1); // In-flight shop sample, same generation.
        Expect(p.WalkingVelocity().z==(mode is "phase-deploy" or "phase-delayed" ? 6 : 0),
               "deployment movement window");
        Send(1,false);
        Send(0);
        Expect(p.WalkingVelocity()==default && !p._reel,"stale revival after deploy");
        Send(1);
        Expect(p.WalkingVelocity().z==6 && p._reel,"fresh movement after redeploy");
    }

    // Offline alternatives after the real PrepareForNight. Apply only to
    // completed transitions. A waiting player stays ineligible at settlement.
    static void ModelReset(string mode)
    {
        var p=new PrototypePlayer(2);
        bool advance=mode.EndsWith("-advance");
        void Prepare(bool deploy)
        {
            p.PrepareForNight(deploy,!deploy);
            if (p.IsSpectator) return;
            p._move=default;
            p._sprint=p._runningSteps=p._brake=p._reel=false;
            p._lastInput=float.NegativeInfinity;
            if (advance) p._revivalGeneration++;
        }
        void Walk(uint generation) =>
            p.CmdFieldInput(new(0,1),0,0,true,false,true,false,false,true,generation);
        void CheckHeld()
        {
            Expect(p.WalkingVelocity().z==6 && p._runningSteps && p._reel && p._holdingScreen,
                   "current held sample lost");
        }
        p.WaitForDeployment();
        Prepare(false);
        Expect(p.IsSpectator && p._revivalGeneration==0,"waiting settlement consumed generation");
        Prepare(true);
        Walk(p._revivalGeneration);
        CheckHeld();
        p.health=0;
        p.ReviveAtPod();
        Walk(p._revivalGeneration);
        CheckHeld();
        foreach (bool deploy in new[]{false,true})
        {
            uint prior=p._revivalGeneration;
            Time.time+=.02f;
            Prepare(deploy);
            Expect(p.WalkingVelocity()==default && !p._runningSteps && !p._reel &&
                   !p._holdingScreen && !p._sprint,"cached movement survived reset");
            Walk(prior);
            if (advance)
                Expect(p.WalkingVelocity()==default && !p._holdingScreen && !p._reel,
                       "old sample accepted across generation");
            else CheckHeld(); // Cache clearing alone cannot reject delayed input.
            Walk(p._revivalGeneration);
            CheckHeld();
        }
    }
}
