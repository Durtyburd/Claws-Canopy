using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    /// <summary>Local field menu. The server keeps running while this peer sends neutral input.
    /// The 1280 x 720 reference frame scales uniformly, including the mouse hit rectangles.</summary>
    internal sealed partial class FieldMenu
    {
        internal static readonly Color Amber = new Color32(255,174,56,255);
        internal static readonly Color Paper = new Color32(244,241,230,255);
        internal static readonly Color Coral = new Color32(249,162,144,255);
        private static readonly string[] Entries = {"RESUME HUNT","CREW & VOICE","CONTRACT","SETTINGS","LEAVE SESSION"};
        private static readonly Dictionary<string, GUIStyle> Styles = new Dictionary<string, GUIStyle>();
        private static Font _title, _body, _mono;
        private static Texture2D _shade, _pine;
        private readonly List<PrototypePlayer> _crew = new List<PrototypePlayer>();
        private int _row, _page;
        private Vector2 _lastMouse;
        private bool _confirmLeave;
        private float _volume = PlayerPrefs.GetFloat("FieldMenu.Master",1);
        internal float Sensitivity {get; private set;} = PlayerPrefs.GetFloat("FieldMenu.Sensitivity",0.12f);
        internal bool Open {get; private set;}

        internal FieldMenu()
        {
            AudioListener.volume=_volume;
        }

        internal void Toggle()
        {
            Open=!Open;
            _page=_row=0;
            _showKeys=false;
            _capture=-1;
            _lastMouse=Mouse.current!=null ? Mouse.current.position.ReadValue() : Vector2.zero;
            _crew.Clear();
            if(Open) RefreshCrew();
        }

        // Act on disconnect in Update, outside the IMGUI layout/repaint sequence.
        internal void HandleKeys(Keyboard keys, PrototypeSessionManager manager)
        {
            if (_confirmLeave)
            {
                _confirmLeave=false;
                Toggle();
                if (NetworkServer.active) manager.StopHost(); else manager.StopClient();
                return;
            }
            if (_showKeys) { HandleBindingKeys(keys); return; }
            if (keys.escapeKey.wasPressedThisFrame)
            {
                if (_page!=0) _page=0; else Toggle();
                return;
            }
            if (_page<=1) RefreshCrew();
            if (_page!=0) return;
            if (keys.downArrowKey.wasPressedThisFrame || keys.sKey.wasPressedThisFrame) _row=(_row+1)%5;
            if (keys.upArrowKey.wasPressedThisFrame || keys.wKey.wasPressedThisFrame) _row=(_row+4)%5;
            if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame) Select(_row);
        }

        private void RefreshCrew()
        {
            _crew.Clear();
            foreach (var pair in NetworkClient.spawned)
                if (pair.Value && pair.Value.TryGetComponent<PrototypePlayer>(out var player)) _crew.Add(player);
        }

        private void Select(int row)
        {
            if (row==0) Toggle();
            else _page=_row=row;
        }

        private static void Prepare()
        {
            if (_shade && _title) return;
            Styles.Clear();
            _title=Font.CreateDynamicFontFromOSFont(new[]{"Impact","Arial Black","Arial"},88);
            _body=Font.CreateDynamicFontFromOSFont(new[]{"Bahnschrift","Segoe UI","Arial"},21);
            _mono=Font.CreateDynamicFontFromOSFont(new[]{"Consolas","Courier New","Arial"},14);
            _shade=new Texture2D(256,1,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            for(int x=0;x<256;x++)
                _shade.SetPixel(x,0,new Color(0.032f,0.05f,0.055f,0.96f*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(48,174,x)))));
            _shade.Apply(false,true);
            _pine=new Texture2D(40,40,TextureFormat.RGBA32,false){filterMode=FilterMode.Bilinear};
            for(int y=0;y<40;y++)
            for(int x=0;x<40;x++)
            {
                bool tree=(y<=32 && y>=6 && Mathf.Abs(x-16)<(33-y)*0.61f) || (y<=6 && Mathf.Abs(x-16)<3);
                bool second=x>=24 && y>=16 && Mathf.Abs(x-29)<(40-y)*0.52f && x>=(36-y)*0.55f+18;
                _pine.SetPixel(x,y,tree || second ? Amber : Color.clear);
            }
            _pine.Apply(false,true);
        }

        internal static void Block(Rect r,Color color)
        {
            GUI.color=color;
            GUI.DrawTexture(r,Texture2D.whiteTexture);
            GUI.color=Color.white;
        }

        internal static void Label(Rect r,string value,Color color,int size=14,bool right=false,Font font=null)
        {
            if (!font) font=_mono;
            string key=font.GetInstanceID()+"-"+size+"-"+right;
            if (!Styles.TryGetValue(key,out var style))
            {
                style=new GUIStyle{font=font,fontSize=size,alignment=right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft,
                    fontStyle=font==_title ? FontStyle.Normal : FontStyle.Bold,clipping=TextClipping.Clip};
                Styles[key]=style;
            }
            style.normal.textColor=color;
            GUI.Label(r,value,style);
        }

        private static bool Action(float y,string title,Color text)
        {
            var r=new Rect(68,y,365,46);
            Block(r,r.Contains(Event.current.mousePosition)?new Color(1,1,1,.19f):new Color(1,1,1,.06f));
            Label(new Rect(84,y,335,46),title,text,18,false,_body);
            return GUI.Button(r,GUIContent.none,GUIStyle.none);
        }

        internal void Draw(PrototypeRun run,PrototypePlayer viewer)
        {
            Prepare();
            Matrix4x4 old=GUI.matrix;
            Color previous=GUI.color;
            GUI.color=Color.white;
            float scale=Mathf.Min(Screen.height/720f,Screen.width/1280f);
            var offset=new Vector3(0,(Screen.height-720*scale)*.5f,0);
            GUI.matrix=Matrix4x4.TRS(offset,Quaternion.identity,Vector3.one*scale);
            float width=Screen.width/scale;
            GUI.DrawTexture(new Rect(0,-offset.y/scale,1280,Screen.height/scale),_shade);
            GUI.DrawTexture(new Rect(67,43,38,38),_pine);
            Label(new Rect(117,41,380,43),"REDWOOD  /  RECOVERY",Amber,22,false,_title);
            bool live=run && run.IsNightActive;
            bool returning=viewer.ReturningToShip(run);
            int remaining=run ? Mathf.CeilToInt(run.SecondsRemaining):0;
            var status=new Rect(width-267,44,201,40);
            Block(status,new Color(.03f,.06f,.07f,.92f));
            Block(new Rect(status.x+14,60,8,8),Amber);
            Label(new Rect(status.x+34,44,160,40),live ? $"HUNT LIVE   {remaining/60:00}:{remaining%60:00}" :
                returning ? "RETURNING" : viewer.IsSpectator ? "WAITING" : "ABOARD SHIP",Paper,15);
            Label(new Rect(68,111,221,25),$"NIGHT  {(run ? run.Day : 1):00}  OF  {(run ? run.NightsPerQuota : 3):00}",Amber);
            for(int i=0;i<12;i++)
            for(int j=0;j<10;j++) Block(new Rect(313+i*10+j*.6f,129-j,5,1.2f),Amber);

            if (_showKeys) DrawBindings();
            else if (_page==0) DrawMain(!viewer.IsAlive);
            else DrawPage(run,viewer);
            float ratio=run && run.QuotaTarget>0 ? Mathf.Clamp01((float)run.QuotaCredit/run.QuotaTarget) : 0;
            Label(new Rect(68,591,180,32),$"QUOTA   {ratio:P0}",Paper);
            if(run) Label(new Rect(200,591,233,32),$"${run.QuotaCredit} / ${run.QuotaTarget}",Amber,14,true);
            Block(new Rect(68,626,365,5),new Color(1,1,1,.18f));
            Block(new Rect(68,626,365*ratio,5),Amber);
            Label(new Rect(68,656,480,34),_page==0 ? "[ESC]  RESUME    [UP/DOWN]  NAVIGATE" : "[ESC]  BACK",Paper,13);
            Label(new Rect(width-520,656,454,34),live && viewer.RecoverableBody ?
                (viewer.SpectatingCrew ? "DOWNED  /  SPECTATING CREW" : "DOWNED") :
                live && viewer.SpectatingCrew ? "SPECTATING CREW" :
                viewer.IsSpectator ? "SPECTATOR  /  WAITING FOR NEXT DEPLOYMENT" :
                returning ? "RETURNING TO SHIP" :
                live ? "HUNT CONTINUES WHILE MENU IS OPEN" : "ORBITAL SUPPLY",Paper,13,true);
            GUI.matrix=old;
            GUI.color=previous;
        }

        private void DrawMain(bool observing)
        {
            Label(new Rect(65,132,370,97),"FIELD",Paper,82,false,_title);
            Label(new Rect(65,207,370,97),"MENU",Paper,82,false,_title);
            var mouse=Mouse.current!=null ? Mouse.current.position.ReadValue() : Vector2.zero;
            for(int i=0;i<5;i++)
            {
                var r=new Rect(68,315+54*i,365,49);
                if (mouse!=_lastMouse && r.Contains(Event.current.mousePosition)) _row=i;
                bool active=_row==i;
                Color ink=active ? (Color)new Color32(15,23,24,255) : i==4 ? Coral : Paper;
                if(i<4 || active) Block(r,active?Amber:new Color(1,1,1,.055f));
                if(!active && i<4) Block(new Rect(r.x,r.y,3,49),new Color(1,1,1,.14f));
                Label(new Rect(88,r.y,249,49),observing && i==0 ? "RESUME" : Entries[i],ink,i==4 ? 16 : 20,false,_body);
                string hint=i==0?"ESC":i==1?$"{_crew.Count:00} / 04":i==2?"--":i==3?">":">";
                Label(new Rect(328,r.y,88,49),hint,ink,13,true);
                if(GUI.Button(r,GUIContent.none,GUIStyle.none)) Select(i);
            }
            _lastMouse=mouse;
        }

        private void DrawPage(PrototypeRun run,PrototypePlayer viewer)
        {
            Label(new Rect(66,149,520,80),Entries[_page],Paper,50,false,_title);
            if(_page==1)
            {
                int i=0;
                foreach(var player in _crew)
                {
                    if(!player)continue;
                    float y=246+44*i++;
                    Label(new Rect(68,y,240,40),player.isLocalPlayer?"YOU":"CREW "+player.netId,Paper,19,false,_body);
                    Label(new Rect(270,y,163,40),player.IsSpectator?"SPECTATOR":
                        player.ReturningToShip(run) ? "RETURNING" :
                        run && run.IsNightActive && player.RecoverableBody ? "DOWNED" : !player.IsAlive?"LOST":
                        player.Seated?"BOARDED":player.InShip?"ON SHIP":"IN FIELD",Amber,14,true);
                }
                Label(new Rect(68,440,400,40),"VOICE CHAT UNAVAILABLE",Paper);
            }
            else if (_page==2)
            {
                if (!run || !run.IsNightActive) Label(new Rect(68,246,480,44),"OFFERS ARRIVE ON LANDING",Paper);
                else
                {
                    // A downed viewer can temporarily have no living camera target.
                    bool readOnly=!viewer.IsAlive;
                    string status=run.OfferPaid ? "BONUS PAID" : run.SelectedOffer>=0 ? "CONTRACT ACCEPTED" :
                        readOnly ? "CONTRACTS  /  VIEW ONLY" :
                        viewer.IsAtBase ? "OPTIONAL   /   SELECT ONE" : "RETURN TO CAMP TO SELECT";
                    Label(new Rect(68,221,480,34),status+"    +"+run.BonusPercent+"%",Amber);
                    for(int i=0;i<run.Offers.Count;i++)
                    {
                        string[] offer=run.Offers[i].Split('|');
                        float y=263+i*73;
                        bool chosen=i==run.SelectedOffer;
                        string title=(chosen?"* ":"")+offer[0].ToUpperInvariant();
                        if (readOnly)
                            Label(new Rect(84,y,335,46),title,chosen ? Amber : Paper,18,false,_body);
                        else if(Action(y,title,chosen ? Amber : Paper)
                            && viewer.IsAtBase && run.SelectedOffer<0) viewer.CmdPickOffer(i);
                        Label(new Rect(76,y+44,440,23),"LAST SEEN   "+offer[1],Paper,13);
                    }
                }
            }
            else if (_page==3)
            {
                if(Action(434,"KEY BINDINGS",Amber)) _showKeys=true;
                Label(new Rect(68,250,365,38),$"MASTER VOLUME   {_volume:P0}",Paper);
                float volume=GUI.HorizontalSlider(new Rect(68,298,365,28),_volume,0,1);
                Label(new Rect(68,348,365,38),$"MOUSE SENSITIVITY   {Sensitivity/.12f:0.00}x",Paper);
                float look=GUI.HorizontalSlider(new Rect(68,396,365,28),Sensitivity,.03f,.36f);
                if(volume!=_volume || look!=Sensitivity)
                {
                    AudioListener.volume=_volume=volume;
                    Sensitivity=look;
                    PlayerPrefs.SetFloat("FieldMenu.Master",volume);
                    PlayerPrefs.SetFloat("FieldMenu.Sensitivity",look);
                }
            }
            else if (_page==4)
            {
                string warning=viewer.HostSaveWarning;
                bool unsaved=!string.IsNullOrEmpty(warning);
                string message=!NetworkServer.active ? "Disconnect and return to the lobby?" :
                    unsaved ? "Ending this session disconnects the crew.\nLeaving now discards the unsaved checkpoint." :
                    "Ending this session disconnects the crew.\nRun progress will be lost.";
                Label(new Rect(68,245,480,80),message,Paper,18,false,_body);
                if (unsaved) Label(new Rect(68,330,480,42),warning,Coral,18,false,_body);
                if(Action(394,NetworkServer.active?"END SESSION FOR EVERYONE":"DISCONNECT",Coral))_confirmLeave=true;
            }
            if(Action(497,"BACK",Amber))_page=0;
        }
    }
}
