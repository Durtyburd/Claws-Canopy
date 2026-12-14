using UnityEngine;
using static ClawCanopy.Prototype.FieldMenu;

namespace ClawCanopy.Prototype
{
    /// <summary>Local reverse mirror. No second camera renders during ordinary driving.</summary>
    public sealed partial class PrototypePlayer
    {
        private Camera _backup;
        private RenderTexture _mirror;

        private void UpdateBackupView()
        {
            var truck=ViewedTruck;
            if(!truck || !truck.Reversing || !IsAlive || _debugMenu || _menu==null || _menu.Open)
            {
                if(_backup) _backup.enabled=false;
                return;
            }
            if(!_backup)
            {
                _mirror=new RenderTexture(384,144,16,RenderTextureFormat.ARGB32) { name="Rear view" };
                _backup=new GameObject("Reverse mirror").AddComponent<Camera>();
                _backup.transform.SetParent(transform,false);
                _backup.targetTexture=_mirror;
                _backup.clearFlags=CameraClearFlags.SolidColor;
                _backup.backgroundColor=_camera.backgroundColor;
                _backup.nearClipPlane=.12f;
                _backup.farClipPlane=45;
                _backup.fieldOfView=52;
                _backup.aspect=384f/144f;
                _backup.allowHDR=false;
                _backup.allowMSAA=false;
                ForestFogView.Attach(_backup);
            }
            _backup.transform.SetPositionAndRotation(truck.transform.TransformPoint(0,2.6f,-2.95f),
                truck.transform.rotation*Quaternion.Euler(19,180,0));
            _backup.enabled=true;
        }

        private void DrawBackupView()
        {
            if(!_backup || !_backup.enabled || !_mirror) return;
            Block(new Rect(464,15,352,137),Panel);
            GUI.DrawTextureWithTexCoords(new Rect(468,19,344,129),_mirror,new Rect(1,0,-1,1));
            Block(new Rect(468,19,84,23),Panel);
            Label(new Rect(475,19,75,22),"REVERSE",Amber,13);
        }

        private void ReleaseBackupView()
        {
            if(_backup) { _backup.enabled=false; _backup.targetTexture=null; Destroy(_backup.gameObject); }
            if(_mirror) { _mirror.Release(); Destroy(_mirror); }
        }
    }
}
