using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using static ClawCanopy.Prototype.FieldMenu;

namespace ClawCanopy.Prototype
{
    /// <summary>Local repaint-only HUD. Reads Mirror state without issuing commands.
    /// PrototypePlayer.OnGUI handles capture and menu gates. No prefab setup required.</summary>
    public sealed partial class PrototypePlayer
    {
        private static readonly Color Panel=new Color32(8,19,21,224);

        private static void Meter(float x,float y,string name,float value,bool percent=false,bool exposure=false)
        {
            float fill=Mathf.Clamp01(value/100f);
            Color accent=(exposure ? fill>.8f : fill<=.2f) ? Coral : Amber;
            Label(new Rect(x,y,116,24),name,Paper);
            Label(new Rect(x+116,y,64,24),percent ? $"{value:0}%" : $"{value:0}",accent,15,true);
            Block(new Rect(x,y+26,180,4),new Color(1,1,1,.2f));
            Block(new Rect(x,y+26,180*fill,4),accent);
        }

        // Resolve on repaint so swaps, resets and local keyboard layouts appear immediately.
        private static string KeyName(FieldAction action) => FieldKeys.Label(action);

        private static void Prompt(float y,string text,bool warning=false)
        {
            Block(new Rect(338,y,604,33),Panel);
            Block(new Rect(338,y,3,33),warning ? Coral : Amber);
            // Leave room for longer modifier and numpad names at the 720p reference size.
            int size = text.Length <= 66 ? 15 : text.Length <= 77 ? 13 : 12;
            Label(new Rect(354,y,580,33),text,warning ? Coral : Paper,size);
        }

        private void DrawFieldHud(PrototypeRun run)
        {
            var matrix=GUI.matrix;
            var color=GUI.color;
            try
            {
                BeginView();
                bool following=SpectatingCrew;
                bool observing=following || IsSpectator;
                if (run)
                {
                    int seconds=Mathf.Max(0,Mathf.CeilToInt(run.SecondsRemaining));
                    Block(new Rect(24,22,356,56),Panel);
                    Label(new Rect(38,26,325,22),$"NIGHT {run.Day:00}    QUOTA  ${run.QuotaCredit} / ${run.QuotaTarget}",Paper,16);
                    Label(new Rect(38,49,325,23),$"CASH  ${run.Cash}    /    ESC  FIELD MENU",Amber);
                    Block(new Rect(1070,22,186,40),Panel);
                    Label(new Rect(1084,22,158,40),run.IsNightActive ? $"HUNT   {seconds/60:00}:{seconds%60:00}" : "ABOARD SHIP",
                        run.IsNightActive && seconds<=60 ? Coral : Amber,19,true);
                    if (!observing && run.DepartureTime>0)
                        Prompt(96,$"BOARD NOW   {Mathf.Max(0,Mathf.CeilToInt((float)(run.DepartureTime-NetworkTime.time)))}s   /   Unseated crew will be lost",true);
                    else if (!observing && run.RunFailed) Prompt(96,$"Quota failed   /   {KeyName(FieldAction.Deploy)}  Restart from ship",true);
                }
                // Both fallen crew and late arrivals can follow a living teammate.
                if (following) { Prompt(610,"SPECTATING   /   Left click  Next    Right click  Previous"); return; }
                if (IsSpectator) { Prompt(610,"SPECTATOR   /   Waiting for the next deployment"); return; }
                if (!IsAlive) { Prompt(610,"Crew member lost   /   Reset on next expedition",true); return; }
                Block(new Rect(638,358,4,4),Paper);
                Block(new Rect(24,606,208,92),Panel);
                Meter(38,613,"HEALTH",health);
                // Store upgrades add up to 50 HP above the standard 100.
                if (health>100) Block(new Rect(38,640,180*Mathf.Clamp01((health-100)/50),2),Paper);
                Meter(38,654,"STAMINA",stamina);
                Block(new Rect(1048,606,208,92),Panel);
                Meter(1062,613,!BeamActive ? "LIGHT OFF" : whiteLight ? "WHITE" : "RED",charge,true);
                Meter(1062,654,"VISIBILITY",100*Mathf.Clamp01(Visibility/1.5f),true,true);
                if (truckId!=0 && NetworkClient.spawned.TryGetValue(truckId,out var vehicle) &&
                    vehicle.TryGetComponent<PrototypeTruck>(out var truck))
                {
                    Block(new Rect(1048,558,208,46),Panel);
                    Meter(1062,565,"TRUCK POWER",truck.BatteryFraction*100,true);
                }
                if (DevelopmentCheatsEnabled)
                {
                    // Keep the hint on a dark surface even when looking at the lit pod ceiling.
                    Rect hint=debugFlight ? new Rect(996,65,260,26) : new Rect(1070,65,186,26);
                    Block(hint,Panel);
                    hint.xMax-=14;
                    Label(hint,debugFlight ? "F5  CHEATS   /   FLIGHT ON" : "F5  CHEATS",Amber,14,true);
                }
                DrawFieldPrompts(run);
            }
            finally { GUI.matrix=matrix; GUI.color=color; }
        }

        private float _lightHintUntil;

        // Mirror PrototypeDeliveryBay.OnPad for the local root only. The server
        // determines casualties at activation, including anyone who presses the switch.
        private bool OnCargoPad()
        {
            var bay=PrototypeDeliveryBay.Current;
            if (!bay) return false;
            var center=bay.transform.position;
            center.y=.16f;
            var delta=transform.position-center;
            return Mathf.Abs(delta.x)<=5 && Mathf.Abs(delta.z)<=5 && delta.y>=-.5f && delta.y<5;
        }

        private void DrawFieldPrompts(PrototypeRun run)
        {
            bool inField=run && run.IsNightActive && !InShip;
            if (Seated)
            {
                bool leaving=run && run.DepartureTime>0;
                if (inField) Prompt(585,"Pod departure forfeits all unpaid cargo",true);
                Prompt(624,leaving ? "Departure pending   /   Stay seated" : $"Look up + hold {KeyName(FieldAction.Use)} to launch  /  {KeyName(FieldAction.Brake)} to stand");
                if (!leaving)
                {
                    // The full rail remains visible before the hold starts and as it fills.
                    Block(new Rect(338,657,604,6),new Color32(67,83,85,255));
                    Block(new Rect(338,657,604*Mathf.Clamp01(_boarding),6),Amber);
                }
                return;
            }
            // Check aim even when a drag or flight hint takes priority over the Use hint.
            Collider aimed=null;
            if (truckId==0 && !InShip && _camera && Physics.Raycast(_camera.transform.position,
                _camera.transform.forward,out var hit,4,~0,QueryTriggerInteraction.Ignore))
                aimed=hit.collider;
            if (inField)
            {
                if (OnCargoPad()) Prompt(503,"Leave the cargo pad now. Launch kills everyone on it.",true);
                else if (aimed && aimed.name=="OrbitalButton" && aimed.GetComponentInParent<PrototypeDeliveryBay>())
                    Prompt(503,"Cargo launch kills everyone on the pad. Check it first.",true);
            }
            // The shared delivery notice originates on the host. Show the local release key.
            if (!string.IsNullOrEmpty(_launchNotice))
                Prompt(542,_launchNotice == "Unload with G and move the truck clear"
                    ? $"{KeyName(FieldAction.Release)}  Unload and move the truck clear" : _launchNotice);
            var winch=_winch;
            if (!winch && winchId!=0 && NetworkClient.spawned.TryGetValue(winchId,out var identity))
                winch=identity.GetComponent<PrototypeWinch>();
            if (winch && winch.Status!="Hook ready") Prompt(581,"WINCH   /   "+winch.Status);
            if (truckId!=0) Prompt(620,$"{KeyName(FieldAction.Brake)} Brake   {KeyName(FieldAction.Use)} Exit truck   {KeyName(FieldAction.Release)} Unload");
            else if (IsDragging || _dragHeld || Keyboard.current?[FieldKeys.For(FieldAction.Drag)].isPressed==true)
                Prompt(620,$"{KeyName(FieldAction.Drag)} Drag  /  {DragStatus}");
            else if (InShip)
            {
                Prompt(510,$"ORBITAL SHOP    /    Press {KeyName(FieldAction.Deploy)} to land in the forest");
                string healthHint=health>=150 ? "Health full" : $"{KeyName(FieldAction.Buy)}  Buy 25 health ($40)";
                Prompt(620,$"{KeyName(FieldAction.Service)}  Recharge    {healthHint}");
            }
            else if (debugFlight) Prompt(620,$"Space  Rise    Left Ctrl  Descend    {KeyName(FieldAction.Sprint)}  Fast");
            else
            {
                string hint=AimedPrompt(aimed);
                if (hint!=null) Prompt(620,hint);
                else if (Mathf.Abs(transform.position.x-PrototypeDeliveryBay.Pod.x)<3.3f &&
                    Mathf.Abs(transform.position.z-PrototypeDeliveryBay.Pod.z)<3.1f)
                    Prompt(620,$"{KeyName(FieldAction.Forward)}  Walk out through the open hatch");
                else if (IsAtBase && run && run.IsNightActive)
                    Prompt(620,transform.position.x>3 ? $"{KeyName(FieldAction.Release)} Unload   Clear pad   {KeyName(FieldAction.Use)} Red switch" :
                        $"{KeyName(FieldAction.Use)} Board pod chair   {KeyName(FieldAction.Service)} Service");
            }
            if (winch && winch.Target && truckId==0) Prompt(659,$"Hold {KeyName(FieldAction.Reel)} Reel   {KeyName(FieldAction.Secure)} Secure   {KeyName(FieldAction.Release)} Release");
            else if (!InShip && truckId==0 && charge<=20) Prompt(659,$"Low flashlight power   /   {KeyName(FieldAction.Service)}  Recharge at base",true);
            else if (truckId==0 && !InShip && (Mouse.current!=null && Mouse.current.scroll.ReadValue().y!=0 ||
                Keyboard.current?[FieldKeys.For(FieldAction.Light)].wasPressedThisFrame==true || Mouse.current?.middleButton.wasPressedThisFrame==true))
                _lightHintUntil=Time.unscaledTime+3;
            if (Time.unscaledTime<_lightHintUntil && (!winch || !winch.Target) && !InShip && truckId==0 && charge>20)
                Prompt(659,$"{KeyName(FieldAction.Light)}  Light    Middle click  Lens    Scroll  Focus {_focus:P0}");
        }

        // Reflect the server interaction ray. The server still resolves range and ownership.
        private string AimedPrompt(Collider part)
        {
            if (!part) return null;
            if (part.name.StartsWith("OrbitalSeat",System.StringComparison.Ordinal)) return $"{KeyName(FieldAction.Use)}  Sit in pod";
            if (part.name=="OrbitalButton") return $"{KeyName(FieldAction.Use)}  Launch cargo";
            var vehicle=part.GetComponentInParent<PrototypeTruck>();
            if (vehicle) return vehicle.IsDriven ? "Truck occupied" : $"{KeyName(FieldAction.Use)}  Drive truck";
            var body=part.GetComponentInParent<PrototypeCarcass>();
            var animal=part.GetComponentInParent<PrototypeHuntTarget>();
            if (body && (!animal || animal.IsDead) && !body.IsDelivered && !body.IsAttached)
                return $"Hold {KeyName(FieldAction.Drag)} Drag body   {KeyName(FieldAction.Use)} Hook to nearby truck";
            return null;
        }
    }
}
