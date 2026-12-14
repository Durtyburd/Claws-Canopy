// Server-side companion to the keyboard edge cases in RecoveryChecks.
// Dispatch times and the second truck are synthetic. No network scheduling.
using System;

partial class PrototypePlayer
{
    void ReleaseCooldown(string scenario)
    {
        PrepareForNight(true);
        var origin=transform.position;
        hook.transform.position=origin;
        body.Body.position=origin+new Vector3(0,0,2);
        PrototypeCarcass Stow(PrototypeWinch truck,uint id)
        {
            var item=new PrototypeCarcass { netId=id };
            item.Body.position=truck.transform.position+new Vector3(0,0,2);
            Expect(truck.TryAttach(item,truck.transform) && truck.TrySecure(),"seed secured bed");
            return item;
        }
        void Move(bool drag=false)
        {
            CmdInput(new(0,1),0,0,false,false,false,drag,false,false);
            RecoveryTick();
        }
        void Tap()
        {
            CmdBodyUse(body.netId,false,false,0,0);
            Expect(_gripLatched && body.IsClaimedBy(netId),"tap grip setup");
        }
        Action ObserveRelease()
        {
            RequestWinchAction(false);
            var command=delayedWinch;
            delayedWinch=null;
            Expect(command!=null,"missing Release");
            return command;
        }
        var first=Stow(hook,101);
        Move(); // Neutral V sample rearms the deployment suppression.
        if (scenario is "release-exit" or "release-blocked" or "release-before-exit")
        {
            _truck=hook._truck;
            truckId=hook.netId;
            _truck.SetDriven(true);
            _truck.exitClear=scenario!="release-blocked";
            _controller.enabled=false;
            var release=ObserveRelease();
            if (scenario=="release-before-exit")
            {
                release();
                Time.time+=.10f;
                CmdAction(0);
                Expect(blockedNotices==0,"exit during Release cooldown sent notice");
                Expect(!first.IsAttached && _truck!=null,"Release did not gate early exit");
                Time.time+=.03f;
                CmdAction(0);
                Expect(_truck==null && hook._truck.Parked && _controller.enabled,"later exit rejected");
                return;
            }
            CmdAction(0);
            release();
            bool blocked=scenario=="release-blocked";
            Expect(blockedNotices==(blocked ? 1 : 0),"exit and Release notification count");
            Expect((_truck!=null)==blocked && _controller.enabled!=blocked &&
                   hook._truck.Parked!=blocked && first.IsSecured,"exit and Release both executed");
            float ready=_actionTime;
            Expect(MathF.Abs(ready-Time.time-.12f)<.00001f,"wrong exit cooldown");
            Time.time=ready-.001f;
            DispatchWinch(false);
            Expect(first.IsSecured && _actionTime==ready,"rejected press extended cooldown or unloaded");
            Time.time=ready;
            DispatchWinch(false);
            Expect(!first.IsAttached && (_truck!=null)==blocked,"eligible Release rejected after exit");
            Expect(blockedNotices==(blocked ? 1 : 0),"Release repeated exit notice");
            return;
        }
        if (scenario=="release-repeat")
        {
            var top=Stow(hook,102);
            Move(true);
            Expect(body.IsClaimedBy(netId),"V grip setup");
            DispatchWinch(false);
            float ready=_actionTime;
            Expect(!body.IsAttached && !top.IsAttached && first.IsSecured,"first Release effects");
            Time.time=ready-.001f;
            Move(true);
            DispatchWinch(false);
            Expect(first.IsSecured && _dragSuppressedUntilRelease && !IsDragging,
                   "early repeat unloaded or reclaimed");
            Time.time=ready;
            DispatchWinch(false);
            Expect(!first.IsAttached,"repeat at boundary rejected");
            Time.time+=.2f;
            Move(true);
            Expect(!IsDragging && WalkingVelocity().z==4,"held V restarted or continued walking stopped");
            Move();
            Move(true);
            Expect(body.IsClaimedBy(netId),"fresh V failed");
            return;
        }
        Action old;
        var active=hook;
        PrototypeCarcass replacement;
        if (scenario=="release-switch")
        {
            // Both trucks remain spawned and within 5 m with identical revisions.
            active=new PrototypeWinch { netId=78 };
            active.transform.position=origin+new Vector3(4,0,0);
            NetworkServer.spawned.Add(active.netId,new(active));
            replacement=Stow(active,102);
            transform.position=origin+new Vector3(1.95f,0,0);
            body.Body.position=transform.position+new Vector3(0,0,2);
            Tap();
            old=ObserveRelease();
            Expect(active.OperationRevision==hook.OperationRevision && NearestHudWinch()==hook,
                   "nearest switch setup");
            Time.time+=.08f;
            transform.position=origin+new Vector3(2.05f,0,0);
            Expect(NearestHudWinch()==active && NearestWinch(5)==active,"nearest did not change");
        }
        else
        {
            Tap();
            old=ObserveRelease();
            if (scenario=="release-replay")
            {
                old();
                Expect(!IsDragging && !first.IsAttached,"initial unload failed");
            }
            else hook.Release(); // Teammate unloads while the observed request is delayed.
            replacement=Stow(hook,102);
            if (scenario=="release-replay")
            {
                Move();
                Tap();
                Time.time=_actionTime-.001f;
                old();
                Expect(body.IsClaimedBy(netId) && replacement.IsSecured,"cooldown missed replay");
                Time.time=_actionTime;
            }
        }
        old();
        Expect(!body.IsAttached && !_gripLatched && _dragSuppressedUntilRelease &&
               replacement.IsClaimedBy(active.netId) && replacement.IsSecured &&
               first.IsSecured==(active!=hook),"stale unload affected wrong claim");
        var retryAt=_actionTime;
        Expect(retryAt>Time.time,"stale Release did not consume cooldown");
        Time.time=retryAt-.001f;
        Move();
        DispatchWinch(false);
        Expect(replacement.IsSecured && WalkingVelocity().z==4,"early retry or movement");
        Time.time=retryAt;
        DispatchWinch(false);
        Expect(!replacement.IsAttached && first.IsSecured==(active!=hook),"fresh unload selection");
    }
}
