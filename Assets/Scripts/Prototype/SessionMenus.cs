using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Shares the field menu fonts and palette. The manager owns the lobby and
    /// each local player owns its cheat view. Neither view needs scene references.</summary>
    internal sealed partial class FieldMenu
    {
        internal static readonly Color Ink = new Color32(10,21,24,255);
        internal static readonly Color Muted = new Color32(175,196,190,255);

        private static bool Button(Rect area, string text, bool primary=false)
        {
            bool hover = GUI.enabled && area.Contains(Event.current.mousePosition);
            Block(area,hover ? Paper : primary ? Amber : new Color(1,1,1,.09f));
            area.xMin+=15;
            Label(area,text,hover || primary ? Ink : Paper,18,false,_body);
            area.xMin-=15;
            return GUI.Button(area,GUIContent.none,GUIStyle.none);
        }

        internal static void BeginView()
        {
            Prepare();
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
            GUI.color=Color.white;
            GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1280*scale)/2,
                (Screen.height-720*scale)/2,0),Quaternion.identity,Vector3.one*scale);
        }

        internal sealed class Lobby
        {
            private static readonly string[] Choices={"HOST GAME","JOIN LAN GAME","QUIT GAME"};
            private static readonly string[] ChoiceHints =
            {
                "Host to play solo or invite crew over LAN.",
                "Enter a host address to join a LAN game.",
                "Quit the game and return to the desktop."
            };
            private static Texture2D _forest;
            private static string _build;

            private static string BuildLabel()
            {
                if (Application.isEditor) return "EDITOR";
                string id=System.Guid.TryParse(Application.buildGUID,out var guid) && guid!=System.Guid.Empty
                    ? guid.ToString("N").Substring(0,8).ToUpperInvariant() : "";
                try
                {
                    var path=System.IO.Path.Combine(Application.dataPath,"..","BUILD_INFO.txt");
                    using var reader=System.IO.File.OpenText(path);
                    const string prefix="Built UTC: ";
                    string line=reader.ReadLine();
                    if (line!=null && line.StartsWith(prefix,System.StringComparison.Ordinal) &&
                        System.DateTime.TryParseExact(line.Substring(prefix.Length),"O",
                            System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,
                            out var utc) && utc.Kind==System.DateTimeKind.Utc)
                        return "BUILD "+utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture)+
                            " LOCAL"+(id.Length==0 ? "" : " / "+id);
                }
                catch (System.IO.IOException) { }
                catch (System.UnauthorizedAccessException) { }
                return id.Length>0 ? "BUILD "+id : "VERSION "+Application.version;
            }
            private int _row;
            private bool _joining, _focusAddress;
            private readonly string[] _slots=new string[3];
            private int _slotRow;
            private bool _choosingSlot;
            private int _heldEnterMask;
            private bool _unfocused;
            private int _refocusFrame=-1;
            private string _notice="";
            private GUIStyle _input;

            // IMGUI may lose KeyUp outside the window. Keep held keys latched
            // through the first frame back while the Input System resyncs.
            internal void FocusChanged(bool focused)
            {
                if (focused && _unfocused) _refocusFrame=Time.frameCount;
                _unfocused=!focused;
            }

            internal void Disconnected()
            {
                _joining=_focusAddress=_choosingSlot=false;
                _heldEnterMask=0;
                _notice="Disconnected from session.";
            }

            internal void Draw(PrototypeSessionManager manager)
            {
                var matrix=GUI.matrix;
                var color=GUI.color;
                try
                {
                    Block(new Rect(0,0,Screen.width,Screen.height),Ink);
                    BeginView();
                    if (!_forest) _forest=PaintForest();
                    GUI.DrawTexture(new Rect(0,0,1280,720),_forest);
                    GUI.DrawTexture(new Rect(0,0,1280,720),_shade);
                    GUI.DrawTexture(new Rect(68,52,40,40),_pine);
                    Label(new Rect(119,52,400,40),"REDWOOD  /  RECOVERY",Amber,22,false,_title);
                    Label(new Rect(66,128,720,110),"CLAW & CANOPY",Paper,92,false,_title);
                    Label(new Rect(71,244,530,32),"RECOVERY PROTOTYPE    /    1 - 4 PLAYERS",Amber,16);
                    Block(new Rect(72,300,432,2),Amber);
                    DrawActions(manager);
                    Label(new Rect(72,565,620,36),_notice,Coral,16,false,_body);
                    Label(new Rect(72,651,660,30),NetworkClient.active || _joining ?
                        "[ESC]  BACK" : _choosingSlot ? "[UP/DOWN]  SELECT     [ENTER]  CONFIRM     [ESC]  BACK" :
                        "[UP/DOWN]  SELECT     [ENTER]  CONFIRM",Muted);
                    Label(new Rect(810,615,400,30),_build ??= BuildLabel(),Muted,14,true);
                    if (PrototypePlayer.DevelopmentCheatsEnabled)
                        Label(new Rect(810,651,400,30),"DEVELOPER MODE    /    F5 IN SESSION",Amber,14,true);
                }
                finally { GUI.matrix=matrix; GUI.color=color; }
            }

            private void DrawActions(PrototypeSessionManager manager)
            {
                var e=Event.current;
                var key=e.type==EventType.KeyDown ? e.keyCode : KeyCode.None;
                // Both return keys must be released before another keyboard action.
                int bit=e.keyCode==KeyCode.Return ? 1 : e.keyCode==KeyCode.KeypadEnter ? 2 : 0;
                bool released=e.type==EventType.KeyUp && bit!=0;
                if (released) _heldEnterMask &= ~bit;
                if (!_unfocused && _refocusFrame>=0 && Time.frameCount!=_refocusFrame &&
                    (e.type==EventType.Repaint || released))
                {
                    var keyboard=UnityEngine.InputSystem.Keyboard.current;
                    // Without a device snapshot, only an actual release can rearm Enter.
                    bool neutral=keyboard==null ? released && _heldEnterMask==0 :
                        !keyboard.enterKey.isPressed && !keyboard.numpadEnterKey.isPressed;
                    if (neutral)
                    {
                        _heldEnterMask=0;
                        _refocusFrame=-1;
                    }
                }
                bool enter=e.type==EventType.KeyDown && bit!=0 && _heldEnterMask==0 &&
                    !_unfocused && _refocusFrame<0;
                if (e.type==EventType.KeyDown && bit!=0) _heldEnterMask |= bit;
                if ((bit!=0 && e.type==EventType.KeyDown) || key==KeyCode.Escape) e.Use();
                if (NetworkClient.active)
                {
                    Label(new Rect(72,338,680,45),"Connecting to "+manager.networkAddress,Paper,20,false,_body);
                    if (Button(new Rect(72,411,432,52),"CANCEL CONNECTION") || key==KeyCode.Escape)
                        manager.StopClient();
                    return;
                }
                // Mirror clears active before the transport finishes disconnecting.
                if (!manager.LobbyReady)
                {
                    Label(new Rect(72,338,432,45),"Disconnecting...",Paper,20,false,_body);
                    return;
                }
                if (_choosingSlot)
                {
                    DrawSlots(manager,key,enter);
                    return;
                }
                if (_joining)
                {
                    Label(new Rect(72,321,540,34),"HOST ADDRESS    /    LOCALHOST FOR THIS PC",Muted);
                    _input ??= new GUIStyle(GUI.skin.textField){font=_body,fontSize=20,
                        alignment=TextAnchor.MiddleLeft,padding=new RectOffset(14,14,0,0)};
                    GUI.SetNextControlName("HostAddress");
                    manager.networkAddress=GUI.TextField(new Rect(72,363,432,50),manager.networkAddress,64,_input);
                    if (_focusAddress)
                    {
                        GUI.FocusControl("HostAddress");
                        _focusAddress=false;
                    }
                    if (Button(new Rect(72,432,432,52),"CONNECT",true) || enter)
                    {
                        manager.networkAddress=string.IsNullOrWhiteSpace(manager.networkAddress) ?
                            "localhost" : manager.networkAddress.Trim();
                        _joining=false;
                        GUI.FocusControl(null);
                        manager.StartClient();
                    }
                    else if (Button(new Rect(72,495,432,52),"BACK") || key==KeyCode.Escape)
                    {
                        GUI.FocusControl(null);
                        _joining=false;
                    }
                    return;
                }
                if (key==KeyCode.DownArrow) _row=(_row+1)%Choices.Length;
                if (key==KeyCode.UpArrow) _row=(_row+Choices.Length-1)%Choices.Length;
                for (int i=0;i<Choices.Length;i++)
                {
                    var area=new Rect(72,333+i*66,432,54);
                    if (e.type==EventType.MouseDown && area.Contains(e.mousePosition)) _row=i;
                    if (!Button(area,Choices[i],i==_row) && !(enter && i==_row)) continue;
                    _notice="";
                    if (i==0)
                    {
                        // Snapshot previews once on entry. The manager owns load errors.
                        for (int slot=1;slot<=_slots.Length;slot++) _slots[slot-1]=manager.SlotLabel(slot);
                        _slotRow=0;
                        _choosingSlot=true;
                    }
                    else if (i==1) _joining=_focusAddress=true;
                    else Application.Quit();
                    return;
                }
                Label(new Rect(72,527,520,33),ChoiceHints[_row],Muted,17,false,_body);
            }

            private void DrawSlots(PrototypeSessionManager manager,KeyCode key,bool enter)
            {
                var e=Event.current;
                int rows=_slots.Length+1;
                if (key==KeyCode.DownArrow) _slotRow=(_slotRow+1)%rows;
                if (key==KeyCode.UpArrow) _slotRow=(_slotRow+rows-1)%rows;
                if (key==KeyCode.Escape)
                {
                    _choosingSlot=false;
                    _notice="";
                    return;
                }
                Label(new Rect(72,315,432,32),"HOST GAME    /    SELECT SAVE FILE",Muted);
                for (int i=0;i<rows;i++)
                {
                    bool back=i==_slots.Length;
                    var area=new Rect(72,356+i*53,432,45);
                    if (e.type==EventType.MouseDown && area.Contains(e.mousePosition)) _slotRow=i;
                    if (!Button(area,back ? "BACK" : _slots[i],i==_slotRow) && !(enter && i==_slotRow)) continue;
                    _notice="";
                    if (back || manager.TryHostSlot(i+1)) _choosingSlot=false;
                    else
                    {
                        _choosingSlot=true;
                        if (enter) _heldEnterMask |= key==KeyCode.Return ? 1 : 2;
                        _notice=manager.SaveError;
                    }
                    return;
                }
            }

            // Bake the moon and three pine ridges once. Keep gameplay random streams untouched.
            private static Texture2D PaintForest()
            {
                const int w=1280,h=720;
                var pixels=new Color32[w*h];
                var random=new System.Random(73);
                Color sky=new Color32(20,40,49,255), mist=new Color32(108,142,135,255);
                for(int y=0;y<h;y++)
                for(int x=0;x<w;x++)
                {
                    float d=Mathf.Sqrt((x-932)*(x-932)+(y-483)*(y-483));
                    var c=Color.Lerp(mist,sky,(y-250)/470f);
                    pixels[y*w+x]=Color.Lerp(c,Amber,d<92 ? 1 : .32f*Mathf.Exp((92-d)/77));
                }
                for(int layer=0;layer<3;layer++)
                {
                    Color32 shade=Color.Lerp(new Color32(54,88,88,255),Ink,layer*.5f);
                    for(int x=0;x<w;x++)
                    {
                        int ridge=285-layer*98+(int)(51*Mathf.Sin(x*.007f+layer)+17*Mathf.Cos(x*.016f));
                        for(int y=0;y<ridge;y++) pixels[y*w+x]=shade;
                        if (x%(8+layer*14)!=0) continue;
                        int height=random.Next(38,110+layer*65);
                        if(layer==2 && x>1090) height+=210;
                        for(int j=0;j<height;j++)
                        {
                            int radius=(int)(j*(.10f+.08f*(j*6%height)/height))+random.Next(2);
                            for(int k=Mathf.Max(0,x-radius);k<=Mathf.Min(w-1,x+radius);k++)
                                pixels[(ridge+height-j-1)*w+k]=shade;
                        }
                    }
                }
                var texture=new Texture2D(w,h,TextureFormat.RGBA32,false);
                texture.SetPixels32(pixels);
                texture.Apply(false,true);
                return texture;
            }
        }

        /// <summary>Returns existing command IDs. Authority and rate limits remain on the player.</summary>
        internal sealed class Cheats
        {
            internal const int Close=-2;
            private static readonly string[] Species={"Raptor","Iguanodon","Parasaurolophus","T. rex","Compy","Pachy"};

            internal int Draw(bool host,bool alive,bool flight,bool god,string message)
            {
                var matrix=GUI.matrix;
                var color=GUI.color;
                try
                {
                    BeginView();
                    Block(new Rect(512,20,744,680),Ink);
                    Block(new Rect(512,20,5,680),Amber);
                    Label(new Rect(544,34,500,46),"DEVELOPER TOOLS",Paper,34,false,_title);
                    if (Button(new Rect(1064,39,162,38),"CLOSE   /   F5")) return Close;
                    Label(new Rect(544,82,678,30),host ? message : "Only the session host can use cheats.",Amber,16,false,_body);
                    if (!host) return -1;

                    if (Button(new Rect(544,124,209,42),flight?"FLIGHT   ON":"FLIGHT   OFF",flight)) return 0;
                    if (Button(new Rect(764,124,209,42),god?"GOD MODE   ON":"GOD MODE   OFF",god)) return 1;
                    if (Button(new Rect(984,124,242,42),"RESET VITALS TO 100")) return 2;
                    Label(new Rect(544,171,690,25),$"Double Space for flight  /  Space up  /  Left Ctrl down  /  {FieldKeys.Label(FieldAction.Sprint)} fast",Muted);
                    Label(new Rect(544,197,690,25),"Clear solid objects before disabling flight. The hunt stays live.",Muted);
                    Label(new Rect(544,233,690,32),"SPAWN AHEAD    /    24 TARGET LIMIT    /    LEAVE ROOM",Amber);
                    for(int i=0;i<Species.Length;i++)
                    {
                        float y=271+42*i;
                        Label(new Rect(544,y,280,36),Species[i],Paper,18,false,_body);
                        if (Button(new Rect(840,y,184,36),"ALIVE")) return 10+2*i;
                        if (Button(new Rect(1034,y,192,36),"CORPSE")) return 11+2*i;
                    }
                    bool enabled = GUI.enabled;
                    try
                    {
                        GUI.enabled = enabled && alive;
                        if (Button(new Rect(544,534,335,42),"KILL AIMED DINOSAUR")) return 6;
                    }
                    finally { GUI.enabled = enabled; }
                    if (Button(new Rect(891,534,335,42),"RETURN TO BASE")) return 3;
                    if (Button(new Rect(544,586,335,42),"REPAIR & CHARGE TRUCK")) return 4;
                    if (Button(new Rect(891,586,335,42),"RECOVER EMPTY TRUCK")) return 5;
                    if (Button(new Rect(544,638,335,42),"DEPLOY FROM SHIP")) return 7;
                    Label(new Rect(891,638,335,42),"[ESC]  RETURN TO GAME",Muted,14,true);
                    return -1;
                }
                finally { GUI.matrix=matrix; GUI.color=color; }
            }
        }
    }
}
