# Compare the real sight integral against independent fixed-step optical-depth samples.
$ErrorActionPreference = 'Stop'
$source = Get-Content "$PSScriptRoot/../../Assets/Scripts/Prototype/ForestFog.cs" -Raw
$source = $source.Substring($source.IndexOf('internal static readonly Vector4[]'))
$source = $source.Substring(0,$source.IndexOf('// Only consider'))
$source = $source.Replace('Mathf.', 'MathF.').Replace('v.magnitude','v.Length()').Replace('delta.magnitude','delta.Length()').Replace('.sqrMagnitude','.LengthSquared()').Replace('(Vector3)b','new Vector3(b.X,b.Y,b.Z)') -creplace '\.([xyzw])\b', { '.' + $_.Groups[1].Value.ToUpper() }
Add-Type -TypeDefinition @"
using System;
using System.Numerics;
public static class FogProbe {
$source
    static float Reference(Vector3 a,Vector3 b) {
        double depth=0;
        for(int i=0;i<1024;i++) {
            var p=Vector3.Lerp(a,b,(i+.5f)/1024);
            foreach(var bank in Banks) {
                float x=(p.X-bank.X)/bank.W, y=(p.Y-bank.Y)/Height, z=(p.Z-bank.Z)/bank.W;
                double density=Math.Max(0,1-x*x-y*y-z*z);
                depth+=density*density;
            }
        }
        return (float)Math.Exp(-Density*depth*Vector3.Distance(a,b)/1024);
    }
    public static void Check() {
        var random=new Random(913);
        float Next()=> (float)random.NextDouble()*44-22;
        foreach(var bank in Banks) {
            var c=new Vector3(bank.X,bank.Y,bank.Z);
            if(Transmission(c,c)!=1 || Transmission(c,c+Vector3.UnitZ*5)>.35 ||
               Transmission(c,c+Vector3.UnitZ*2)<.35) throw new Exception("Near/far visibility");
            for(int i=0;i<300;i++) {
                var a=c+new Vector3(Next(),Next()*.33f,Next());
                var b=c+new Vector3(Next(),Next()*.33f,Next());
                float t=Transmission(a,b);
                if(!float.IsFinite(t)||t<0||t>1.000001f||Math.Abs(t-Reference(a,b))>.00002 ||
                    Math.Abs(t-Transmission(b,a))>.00002) throw new Exception("Mismatch "+a+" "+b+" "+t);
            }
        }
    }
}
"@
[FogProbe]::Check()
Write-Output 'PASS 900 fog segments, visibility thresholds and reverse directions'
