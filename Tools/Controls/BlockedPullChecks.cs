// Server grip lifecycle with synthetic ray hits and a stationary load.
// PullTowards runs through AddForce, without integrating Unity contact forces.
using System;

partial class PrototypePlayer
{
    float _lastInput;

    void CheckBlockedPull(string scenario)
    {
        bool held=scenario.EndsWith("-v");
        string mode=scenario.Split('-')[1];
        Vector3 home=load.Body.position;
        void Sample(bool v,Vector3 displacement=default)
        {
            Time.time+=.02f;
            _lastInput=Time.time;
            ReceiveDragInput(v);
            load.Body.applied=default;
            DragStep(displacement);
        }
        void Own() => Require(Hand && _draggedCarcassNetId==load.netId &&
                              GripLatched==!held && _dragHeld==held,"grip mode or owner changed");
        void Acquire()
        {
            if (!held) Use(false);
            Sample(held);
            Own();
            Require(load.Body.applied.magnitude>0,"clear path applied no pull");
        }
        Acquire();
        Physics.pullBlocked=true;
        int before=load.pulls;
        // Include the vertical 0.5 m COM offset in the grounded distance.
        load.Body.position=new(0,.5f,MathF.Sqrt(30));
        Require(DragSeparation(load)==5.5f,"fixture missed exact boundary");
        for (int tick=0;tick<20;tick++)
        {
            Sample(held);
            Own();
            Require(_dragStatus.StartsWith("Blocked") && load.pulls==before &&
                    load.Body.applied==default,"blocked path applied force or lost status");
        }
        if (mode=="clear")
        {
            Physics.pullBlocked=false;
            Sample(held);
            Own();
            Require(load.pulls==before+1 && load.Body.applied.z<0 && load.Body.applied.y==0 &&
                    MathF.Abs(load.Body.applied.magnitude-17)<.001f,"clear path did not resume at limit");
            return;
        }
        if (mode=="timeout")
        {
            Time.time=_lastInput+.29f;
            DragStep(default);
            Own();
            Time.time=_lastInput+.31f;
            DragStep(default);
            Require(_dragStatus=="Drag input timed out","timeout masked by obstruction");
        }
        else
        {
            if (mode=="cross")
            {
                Sample(held,new(0,0,-.027f)); // One 20 ms step at 1.35 m/s.
                Own();
                Require(DragSeparation(load)>5.5f && _dragStatus.StartsWith("Blocked"),
                        "threshold checked after movement");
            }
            else load.Body.position+=new Vector3(0,0,.01f);
            Sample(held);
            Require(_dragStatus=="Cargo too far away","wrong range release reason");
        }
        Require(Free && !_dragHeld && _dragSuppressedUntilRelease && _draggedCarcassNetId==0 &&
                load.pulls==before && load.Body.applied==default,"release left force or claim");
        position=default;
        load.Body.position=home;
        Physics.pullBlocked=false;
        // Return inside reach for longer than the V retry period. A latched E
        // needs another tap. A continuously held V needs a neutral sample.
        for (int i=0;i<12;i++)
        {
            Sample(held);
            Require(Free && load.pulls==before && _dragSuppressedUntilRelease==held,
                    "automatic regrip on returning inside reach");
        }
        Sample(false);
        Require(!_dragSuppressedUntilRelease,"release did not rearm");
        if (mode=="teammate")
        {
            var other=new PrototypePlayer { netId=9 };
            other.Use(false);
            Require(other.Hand && other.GripLatched,"teammate could not claim released cargo");
            if (held) Sample(true); else Use(false);
            Require(!IsDragging && other.Hand && load.pulls==before,"former owner stole or pulled cargo");
            Sample(false);
            other.Use(false);
            Require(other.Free,"teammate could not release");
            Time.time+=.16f;
        }
        Acquire();
    }
}
