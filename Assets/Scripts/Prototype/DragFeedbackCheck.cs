#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ClawCanopy.Prototype
{
    // Focused graphical player, -csdev -cs-drag-feedback-check. Terminal HUD check only.
    // GripCheck owns command/transfer checks. WestDragCheck owns natural contact traces.
    [DefaultExecutionOrder(-1000)]
    public sealed class DragFeedbackCheck : MonoBehaviour
    {
        private readonly WaitForEndOfFrame frame = new WaitForEndOfFrame();
        private readonly Queue<(Texture2D image,string name)> pending = new();
        private PrototypeSessionManager manager;
        private PrototypePlayer player;
        private PrototypeCarcass body;
        private Keyboard keys;
        private BoxCollider obstacle;
        private string folder, report, phase = "startup";
        private bool finished, away, latched;
        private float deadline;
        private int captures;
        private Vector3 Center => body.Body.worldCenterOfMass;
        private float Distance => Vector3.Distance(Center,player.transform.position);
        private string Mode => latched ? "tap" : "held";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Requested()
        {
            var args=Environment.GetCommandLineArgs();
            if (!Debug.isDebugBuild || Application.isBatchMode ||
                args.Count(a=>a=="-csdev")!=1 || args.Count(a=>a=="-cs-drag-feedback-check")!=1 ||
                args.Any(a=>a.StartsWith("-cs",StringComparison.OrdinalIgnoreCase) &&
                    a!="-csdev" && a!="-cs-drag-feedback-check")) return;
            var check=new GameObject("Drag feedback capture").AddComponent<DragFeedbackCheck>();
            check.folder=Path.Combine(Directory.GetParent(Application.dataPath).FullName,"DragFeedbackChecks",
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-UTC");
            check.deadline=Time.realtimeSinceStartup+60;
            Application.runInBackground=true;
            check.StartCoroutine(check.Guard());
        }

        private static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        private IEnumerator Guard()
        {
            var work=Run();
            while (!finished)
            {
                object next;
                try
                {
                    if (!work.MoveNext()) { Finish(true,"Eight HUD frames"); yield break; }
                    next=work.Current;
                }
                catch (Exception error) { Finish(false,error.ToString()); yield break; }
                yield return next;
            }
        }

        private void Update()
        {
            if (finished) return;
            if (Time.realtimeSinceStartup>deadline) { Finish(false,"60 second timeout"); return; }
            if (keys==null) return;
            if (!Application.isFocused || Keyboard.current!=keys)
            {
                Finish(false,"Lost focus or virtual keyboard");
                return;
            }
            if (player && body && body.Body) player.AimForGripCheck(body,away);
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(folder);
            report="Focused solo host. Temporary collider. Distance loss by staged host reposition, not natural motion.\n";
            File.WriteAllText(Path.Combine(folder,"result.txt"),"RUNNING\n"+report);
            yield return null;
            manager=FindAnyObjectByType<PrototypeSessionManager>();
            Require(Application.isFocused && manager && manager.mode==NetworkManagerMode.Offline &&
                manager.SaveCheckClosed && !NetworkServer.active && !NetworkClient.active,"Focused offline scene required");
            NetworkServer.listen=false;
            manager.StartHost();
            while (!NetworkClient.ready || !NetworkClient.localPlayer) yield return null;
            player=NetworkClient.localPlayer.GetComponent<PrototypePlayer>();
            Require(player && player.isOwned && player.isServer && player.InShip && manager.SaveCheckClosed &&
                !NetworkServer.listen && NetworkServer.connections.Count==1,"Expected slotless solo host");
            manager.BeginOrEndNight(player);
            Require(manager.Run && manager.Run.IsNightActive,"Could not deploy");

            // Same known staging area as GripCheck. Only the AI is paused, never cargo physics.
            phase="settle";
            PrototypeHuntTarget animal=null;
            foreach (var target in FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
            {
                target.enabled=false;
                if (!target.IsDead && target.GetComponent<PrototypeCarcass>().SpeciesKey=="Compsognathus" &&
                    (!animal || target.netId<animal.netId)) animal=target;
            }
            Require(animal,"No live Compy");
            body=animal.GetComponent<PrototypeCarcass>();
            var motor=animal.GetComponent<CharacterController>();
            motor.enabled=false;
            animal.transform.SetPositionAndRotation(new Vector3(-5.5f,.15f,3.5f),Quaternion.Euler(0,90,0));
            player.PlaceForGripCheck(new Vector3(-5.5f,.3f,1));
            Physics.SyncTransforms();
            motor.enabled=true;
            yield return new WaitForFixedUpdate();
            animal.TakeDamage(10000);
            yield return new WaitForSeconds(2);
            Require(animal.IsDead && body.netId!=0 && body.Body && !body.Body.isKinematic,"No dynamic cargo");
            obstacle=new GameObject("Temporary drag path obstruction").AddComponent<BoxCollider>();
            obstacle.enabled=false;
            obstacle.size=new Vector3(1.2f,1f,.08f);
            keys=InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            report+=$"player={player.netId} cargo={body.netId} Use={FieldKeys.Label(FieldAction.Use)} Drag={FieldKeys.Label(FieldAction.Drag)}\n";
            foreach (bool tap in new[]{true,false})
            {
                latched=tap;
                foreach (var wait in Trial()) yield return wait;
            }
            Require(captures==8 && manager.SaveCheckClosed,"Missing frames or unexpected slot");
        }

        private void SetBlock(bool enabled)
        {
            obstacle.enabled=false;
            if (enabled)
            {
                Vector3 toHand=Vector3.ProjectOnPlane(player.transform.position-Center,Vector3.up);
                Require(toHand.magnitude>1.3f,"Insufficient space for obstruction");
                obstacle.transform.SetPositionAndRotation(Center+toHand*.5f,Quaternion.LookRotation(toHand));
                obstacle.enabled=true;
            }
            Physics.SyncTransforms();
        }

        private bool IntersectsBlock()
        {
            Vector3 toHand=Vector3.ProjectOnPlane(player.transform.position-Center,Vector3.up);
            return obstacle.enabled && obstacle.Raycast(new Ray(Center,toHand.normalized),out _,toHand.magnitude);
        }

        private void Press(FieldAction action) =>
            InputSystem.QueueStateEvent(keys,new KeyboardState(FieldKeys.For(action)));
        private void Release() => InputSystem.QueueStateEvent(keys,new KeyboardState());

        private IEnumerable Acquire()
        {
            away=false;
            yield return frame;
            while (!player.GripGrounded) yield return frame;
            Require(player.GripFoot && !player.IsDragging && !body.IsAttached && Distance<4,"Invalid acquisition pose");
            Press(latched ? FieldAction.Use : FieldAction.Drag);
            yield return frame;
            if (latched)
            {
                Require(player.GripPendingBody==body.netId,player.GripProbe(body));
                Release();
            }
            float until=Time.realtimeSinceStartup+2;
            while (!player.IsDragging)
            {
                if (Time.realtimeSinceStartup>until) throw new InvalidOperationException(player.GripProbe(body));
                yield return frame;
            }
            away=true;
            yield return frame;
            Require(player.GripLatched==latched && player.DraggedCarcass==body,"Wrong grip or target");
        }

        private IEnumerable WaitForPull(bool blocked)
        {
            float start=Time.fixedTime;
            do
            {
                yield return frame;
                Require(player.IsDragging && body.IsClaimedBy(player.netId) && IntersectsBlock()==blocked,
                    "Lost grip or unexpected obstruction: "+player.DragStatus);
            } while (Time.fixedTime-start<3*Time.fixedDeltaTime);
            Require(player.DragStatus==(blocked ? "Blocked; move around the obstruction" : "Dragging"),
                "Unexpected pull status: "+player.DragStatus);
        }

        private IEnumerable Trial()
        {
            phase=Mode+" acquire";
            // Keep the held trial at the same reach even if the first pull moved the body.
            if (!latched)
            {
                var start=Center-Vector3.forward*2.8f;
                start.y=.3f;
                player.PlaceForGripCheck(start);
            }
            foreach (var wait in Acquire()) yield return wait;
            phase=Mode+" blocked";
            SetBlock(true);
            foreach (var wait in WaitForPull(true)) yield return wait;
            Capture("blocked");
            phase=Mode+" clear";
            SetBlock(false);
            foreach (var wait in WaitForPull(false)) yield return wait;
            Capture("clear");

            phase=Mode+" staged distance loss";
            SetBlock(true);
            foreach (var wait in WaitForPull(true)) yield return wait;
            Vector3 feet=player.transform.position;
            var offset=Vector3.ProjectOnPlane(feet-Center,Vector3.up);
            player.PlaceForGripCheck(feet+offset.normalized*(6.25f-offset.magnitude));
            Require(Distance>5.5f && IntersectsBlock(),"Did not stage beyond leash");
            while (player.IsDragging) yield return frame;
            Require(!body.IsAttached && !player.GripLatched && player.DragStatus=="Cargo too far away" &&
                Distance>5.5f,"Wrong cancellation: "+player.DragStatus);
            Capture("lost");
            Release();
            SetBlock(false);
            yield return frame;
            WriteFrames();
            // Let the normal neutral input reach the server before pressing Drag again.
            yield return new WaitForSeconds(.15f);
            phase=Mode+" regrab";
            player.PlaceForGripCheck(feet);
            foreach (var wait in Acquire()) yield return wait;
            foreach (var wait in WaitForPull(false)) yield return wait;
            Capture("regrab");
            if (latched) { Press(FieldAction.Use); yield return frame; }
            Release();
            while (player.IsDragging) yield return frame;
            Require(!body.IsAttached && player.DragStatus=="Drag released","Unexpected release");
            WriteFrames();
            yield return new WaitForSeconds(.15f);
        }

        private static int Pixels(Texture2D image,int x,int y,int width,Color32 ink)
        {
            float s=Mathf.Min(image.width/1280f,image.height/720f);
            int left=Mathf.RoundToInt(image.width*.5f+(x-640)*s);
            int bottom=Mathf.RoundToInt(image.height*.5f+(360-y-33)*s);
            int count=0;
            foreach (Color32 c in image.GetPixels(left,bottom,Mathf.RoundToInt(width*s),Mathf.RoundToInt(33*s)))
                if (Math.Abs(c.r-ink.r)<=18 && Math.Abs(c.g-ink.g)<=18 && Math.Abs(c.b-ink.b)<=18) count++;
            return count;
        }

        private void Capture(string stage)
        {
            bool held=stage!="lost", warning=!held && latched;
            Require(Application.isFocused && player.GripFoot && player.isLocalPlayer && player.isServer &&
                manager.SaveCheckClosed && !NetworkServer.listen && NetworkServer.connections.Count==1 &&
                manager.Run.IsNightActive && !PrototypeEnvironmentBuildCheck.HideInspectionHud &&
                player.IsDragging==held && player.GripLatched==(held && latched) &&
                body.IsClaimedBy(player.netId)==held && keys[FieldKeys.For(FieldAction.Drag)].isPressed==!latched,
                "Capture state mismatch");
            var image=ScreenCapture.CaptureScreenshotAsTexture();
            Require(image,"Readback failed");
            try
            {
                Color ink=warning ? FieldMenu.Coral : FieldMenu.Paper;
                bool linear=QualitySettings.activeColorSpace==ColorSpace.Linear;
                int stripe=Pixels(image,338,620,3,warning ? FieldMenu.Coral : FieldMenu.Amber);
                int label=Pixels(image,354,620,580,linear ? ink.linear : ink);
                int second=Pixels(image,338,659,3,FieldMenu.Amber);
                int drop=Pixels(image,354,659,580,linear ? FieldMenu.Paper.linear : FieldMenu.Paper);
                string name=Mode+"-"+stage+".png";
                report+=$"{name} {image.width}x{image.height} frame={Time.frameCount} fixed={Time.fixedTime:F3} " +
                    $"claim={held} latched={player.GripLatched} distance={Distance:F3} obstruction={IntersectsBlock()} " +
                    $"status={player.DragStatus} stripe={stripe} glyphs={label} lowerStripe={second} lowerGlyphs={drop}\n";
                pending.Enqueue((image,name));
                image=null;
                Require(stripe>=6 && label>=20 && (held ? second>=6 && drop>=20 : second<6),
                    "Unexpected prompt pixels. Review "+name);
                captures++;
            }
            finally { if (image) Destroy(image); }
        }

        // Encoding under grip could starve the ordinary input heartbeat and end the claim.
        private void WriteFrames()
        {
            while (pending.Count>0)
            {
                var (image,name)=pending.Dequeue();
                try
                {
                    byte[] data=image.EncodeToPNG();
                    Require(data!=null && data.Length>0,"PNG failed");
                    using var file=File.Open(Path.Combine(folder,name),FileMode.CreateNew);
                    file.Write(data,0,data.Length);
                }
                finally { Destroy(image); }
            }
        }

        private void Finish(bool pass,string detail)
        {
            if (finished) return;
            finished=true;
            try { WriteFrames(); }
            catch (Exception error) { detail+=" "+error; pass=false; }
            Cleanup();
            try
            {
                File.WriteAllText(Path.Combine(folder,"result.txt"),$"{(pass?"PASS":"FAIL")} {phase} {detail}\n"+report);
            }
            catch (Exception error) { Debug.LogError(error); pass=false; }
            Application.Quit(pass?0:1);
        }

        private void OnDestroy() => Cleanup();
        private void Cleanup()
        {
            while (pending.Count>0) Destroy(pending.Dequeue().image);
            if (keys!=null && keys.added) InputSystem.RemoveDevice(keys);
            keys=null;
            if (obstacle) { obstacle.enabled=false; Destroy(obstacle.gameObject); obstacle=null; }
        }
    }
}
#endif
