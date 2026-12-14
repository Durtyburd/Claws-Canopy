#requires -Version 7.0
# pwsh -NoProfile -File Tools/Build/CheckDeliveryReceipts.ps1
# In-memory accounting test. No Unity, Mirror transport, save files or user input.
$ErrorActionPreference = 'Stop'
$scripts = Join-Path $PSScriptRoot '../../Assets/Scripts'
$bay = Get-Content -Raw (Join-Path $scripts 'Prototype/PrototypeDeliveryBay.cs')
$body = Get-Content -Raw (Join-Path $scripts 'Prototype/PrototypeCarcass.cs')
$run = Get-Content -Raw (Join-Path $scripts 'Economy/PrototypeRun.cs')
$ledger = Get-Content -Raw (Join-Path $scripts 'Economy/QuotaLedger.cs')

function Get-DeliveryMember($source, $pattern) {
    $found = [regex]::Matches($source, "(?ms)^        $pattern")
    if ($found.Count -ne 1) { throw "Review delivery source for $pattern" }
    $found[0].Value
}
function Get-DeliveryMethod($source, $signature) {
    Get-DeliveryMember $source ([regex]::Escape($signature) + '\(.*?\n        \}')
}

$source = @"
$ledger
namespace ClawCanopy.Prototype
{
    static class NetworkServer
    {
        public static bool active = true;
        public static readonly List<string> Removed = new List<string>();
        public static void Destroy(PrototypeCarcass body) => Removed.Add(body.cargoId);
    }
    static class NetworkTime { public static double time; }
    enum FindObjectsSortMode { None }
    enum QueryTriggerInteraction { Ignore }
    struct Quaternion { public static Quaternion identity => default; }
    struct Vector3
    {
        public float x,y,z;
        public Vector3(float a,float b,float c) { x=a; y=b; z=c; }
        public static Vector3 up => new Vector3(0,1,0);
        public static Vector3 operator +(Vector3 a,Vector3 b) => new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b) => new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float n) => new Vector3(a.x*n,a.y*n,a.z*n);
    }
    static class Mathf
    {
        public static float Abs(float v) => Math.Abs(v);
        public static int Max(int a,int b) => Math.Max(a,b);
        public static int RoundToInt(float v) => (int)Math.Round(v);
    }
    class Transform { public Vector3 position = default; }
    class PrototypeTruck { public static implicit operator bool(PrototypeTruck truck) => truck != null; }
    class Collider { public T GetComponentInParent<T>() => throw new Exception("Unexpected truck"); }
    static class Physics
    {
        public static Collider[] OverlapBox(Vector3 p,Vector3 size,Quaternion q,int mask,QueryTriggerInteraction mode)
            => Array.Empty<Collider>();
    }
    class PrototypePlayer
    {
        public static PrototypePlayer[] Active;
        public static implicit operator bool(PrototypePlayer p) => p != null;
        public readonly Transform transform = new Transform();
        public bool IsAlive, IsCarriedByCrew;
        public bool RecoverableBody => !IsAlive;
        public void ReviveAtPod() { IsAlive=true; transform.position=new Vector3(20,0,0); }
        public void LostOnExpedition() => throw new Exception("Unexpected occupant");
    }
    class PrototypeHuntTarget { public bool IsDead => true; }
    class PrototypeCarcass
    {
        public readonly Transform transform = new Transform();
        public string cargoId, SpeciesKey;
        public int value;
        public bool naturalKill=false, attached=false, secured=false, delivered=false;
        public byte meals=0;
        bool CanMutate => NetworkServer.active;
        PrototypeCarcass gameObject => this;
        void Destroy(object o) => throw new Exception("Unexpected offline delivery");
        bool TryGetComponent<T>(out T target) where T:new() { target=new T(); return true; }
$(Get-DeliveryMember $body 'public int Value => [^;]+;')
$(Get-DeliveryMember $body 'public bool IsAttached => [^;]+;')
$(Get-DeliveryMember $body 'public bool IsSecured => [^;]+;')
$(Get-DeliveryMethod $body 'public bool TryDeliver')
    }
    class PrototypeRun
    {
        public static implicit operator bool(PrototypeRun r) => r != null;
        readonly QuotaLedger _ledger = new QuotaLedger(500,3,100,150);
        public PrototypeRun() { Publish(); }
        void EnsureLedger() { if (_ledger == null) throw new Exception("Missing ledger"); }
        bool CanMutate => NetworkServer.active;
        public double LaunchTime=0;
        public bool OfferPaid=false;
        public int cash,quotaCredit,quotaTarget,day,cycle;
        bool isNightActive=true, _settling=false, runFailed;
        public bool IsNightActive => isNightActive;
        public QuotaSnapshot Snapshot => _ledger.Capture();
        readonly List<string> Offers = new List<string>{"Raptor|test region"};
        const int SelectedOffer=0, contractBonusPercent=25;
$(Get-DeliveryMember $run 'internal bool MatchesContract[^;]+;')
$(Get-DeliveryMember $run 'internal void CloseContract[^;]+;')
$(Get-DeliveryMethod $run 'public bool TryDeliver')
$(Get-DeliveryMethod $run 'private void Publish')
    }
    class PrototypeDeliveryBay
    {
        readonly Vector3 _center=default;
        public PrototypeCarcass[] cargo;
        T[] FindObjectsByType<T>(FindObjectsSortMode mode) => (T[])(object)cargo;
$(Get-DeliveryMethod $bay 'private bool OnPad')
$(Get-DeliveryMethod $bay 'public string Launch')
    }

    public static class DeliveryReceiptCheck
    {
        static PrototypeCarcass Body(string id,int value,string species="Raptor") =>
            new PrototypeCarcass { cargoId=id, value=value, SpeciesKey=species };

        public static void Verify(bool reverse)
        {
            var bay=new PrototypeDeliveryBay();
            var run=new PrototypeRun();
            NetworkServer.Removed.Clear();
            void Attempt(double now,string expected,int amount,int rescued,bool paid,params string[] ids)
            {
                var before=run.Snapshot;
                double stamp=run.LaunchTime;
                int removed=NetworkServer.Removed.Count;
                NetworkTime.time=now;
                string result=bay.Launch(run);
                var after=run.Snapshot;
                int revived=Array.FindAll(PrototypePlayer.Active,p=>p.IsAlive).Length;
                var added=new HashSet<string>(after.DeliveryReceipts);
                added.ExceptWith(before.DeliveryReceipts);
                var destroyed=NetworkServer.Removed.GetRange(removed,NetworkServer.Removed.Count-removed);
                if (result!=expected || after.Cash-before.Cash!=amount || after.QuotaCredit-before.QuotaCredit!=amount ||
                    run.cash!=after.Cash || run.quotaCredit!=after.QuotaCredit || revived!=rescued ||
                    run.OfferPaid!=paid || after.DeliveryReceipts.Length!=before.DeliveryReceipts.Length+ids.Length ||
                    !added.SetEquals(ids) || !new HashSet<string>(after.DeliveryReceipts).IsSupersetOf(before.DeliveryReceipts) ||
                    destroyed.Count!=ids.Length || !added.SetEquals(destroyed) ||
                    run.LaunchTime!=(rescued+ids.Length>0 ? now : stamp))
                    throw new Exception("reverse="+reverse+" t="+now+" result="+result+" cash/credit="+
                        after.Cash+"/"+after.QuotaCredit+" revived="+revived+" paid="+run.OfferPaid+
                        " receipts="+String.Join(",",after.DeliveryReceipts)+" removed="+String.Join(",",destroyed));
            }

            PrototypePlayer.Active=Array.Empty<PrototypePlayer>();
            bay.cargo=new[]{Body("prior",40,"Iguanodon")};
            Attempt(10,"Launched 1 specimen",40,0,false,"prior");

            // A different root reuses a paid ID. Its matching species cannot consume the offer.
            var duplicate=Body("prior",999);
            bay.cargo=new[]{duplicate};
            PrototypePlayer.Active=new[]{new PrototypePlayer(),new PrototypePlayer{IsCarriedByCrew=true}};
            Attempt(14,"Crew revived at pod (1)",0,1,false);

            // FindObjectsSortMode.None provides no stable order. Exercise both first matches.
            var a=Body("a",83);
            var b=Body("b",120);
            bay.cargo=new[]{duplicate,Body("other",40,"Iguanodon"),reverse ? b : a,reverse ? a : b};
            PrototypePlayer.Active=new[]{new PrototypePlayer(),new PrototypePlayer()};
            Attempt(17.99,"Launch in progress",0,0,false);
            Attempt(18,"Launched 3 specimens. Crew revived at pod (2)",reverse ? 273 : 263,2,true,"other","a","b");
            if (duplicate.delivered || !a.delivered || !b.delivered) throw new Exception("Wrong accepted roots");

            PrototypePlayer.Active=Array.Empty<PrototypePlayer>();
            bay.cargo=new[]{Body("next",80)};
            Attempt(18.2,"Launch in progress",0,0,true);
            Attempt(22,"Launched 1 specimen",80,0,true,"next");

            bay.cargo=new[]{Body("pair1",30),Body("pair2",40)};
            Attempt(26,"Launched 2 specimens",70,0,true,"pair1","pair2");
            PrototypePlayer.Active=new[]{new PrototypePlayer()};
            bay.cargo=new[]{duplicate,Body("solo",60)};
            Attempt(30,"Launched 1 specimen. Crew revived at pod (1)",60,1,true,"solo");
        }
    }
}
"@
Add-Type -TypeDefinition $source
foreach ($reverse in $false,$true) {
    [ClawCanopy.Prototype.DeliveryReceiptCheck]::Verify($reverse)
    Write-Output "PASS 8 launch attempts, first matching value $(if ($reverse) {120} else {83}), mixed credit $(if ($reverse) {273} else {263})"
}
