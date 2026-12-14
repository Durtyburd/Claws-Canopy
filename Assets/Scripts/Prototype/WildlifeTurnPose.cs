using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Cosmetic yaw follow-through on the shared dinosaur skeleton. The caller restores
    /// offsets before Animator evaluation. Death discards history without moving live joints.
    /// </summary>
    internal sealed class WildlifeTurnPose
    {
        private readonly Transform _head, _tail, _neck, _throat;
        private readonly PrototypeHuntTarget _animal;
        private Quaternion _neckBase, _throatBase;
        private float _look, _nod;
        private Quaternion _headBase, _tailBase;
        private float _headLag, _tailLag, _yaw;
        private bool _applied;

        internal WildlifeTurnPose(Animator animator, float yaw)
        {
            _animal=animator.GetComponentInParent<PrototypeHuntTarget>();
            _yaw = yaw;
            foreach (var bone in animator.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == "Neck1_M") _neck=bone;
                if (bone.name == "Neck2_M") _throat=bone;
                if (bone.name == "Head_M") _head = bone;
                if (bone.name == "Tail1_M") _tail = bone;
            }
        }

        internal void Restore()
        {
            if (!_applied) return;
            if(_neck) _neck.localRotation=_neckBase;
            if(_throat) _throat.localRotation=_throatBase;
            _head.localRotation = _headBase;
            _tail.localRotation = _tailBase;
            _applied = false;
        }

        internal void Reset(float yaw)
        {
            _yaw = yaw;
            _look=_nod=_headLag = _tailLag = 0;
            _applied = false;
        }

        internal void Sample(float yaw, float dt, float limit, bool blocked)
        {
            Restore();
            float delta = Mathf.DeltaAngle(_yaw, yaw);
            if (blocked || !_head || !_tail || dt <= 0 || dt > .2f || Mathf.Abs(delta) > 45 || limit <= 0)
            {
                Reset(yaw);
                return;
            }
            _yaw = yaw;
            // The head catches up before the heavier tail. Exponential decay avoids
            // accumulating offsets on sustained turns or overshooting when stopping.
            _headLag = Mathf.Clamp((_headLag - delta * .55f) * Mathf.Exp(-12 * dt), -limit * .55f, limit * .55f);
            _tailLag = Mathf.Clamp((_tailLag - delta * .6f) * Mathf.Exp(-6 * dt), -limit, limit);
            // Share the turn over the whole neck. Rotate about world axes
            // because species have different imported joint orientations.
            float look=0,nod=0;
            if(_animal && _animal.Watching && _neck && _throat)
            {
                var root=_animal.transform;
                Vector3 eye=_animal.WatchPoint-_neck.position;
                var flat=Vector3.ProjectOnPlane(eye,Vector3.up);
                look=Mathf.Clamp(Vector3.SignedAngle(root.forward,flat,Vector3.up),-54,54);
                nod=Mathf.Clamp(-Mathf.Atan2(eye.y,flat.magnitude)*Mathf.Rad2Deg,-15,24);
            }
            float blend=1-Mathf.Exp(-6f*dt);
            _look=Mathf.Lerp(_look,look,blend);
            _nod=Mathf.Lerp(_nod,nod,blend);
            if(Mathf.Abs(_headLag)+Mathf.Abs(_tailLag)+Mathf.Abs(_look)+Mathf.Abs(_nod)<.01f) return;
            if(_neck) _neckBase=_neck.localRotation;
            if(_throat) _throatBase=_throat.localRotation;
            _headBase = _head.localRotation;
            _tailBase = _tail.localRotation;
            if(_animal && _neck && _throat)
            {
                var pitchAxis=Quaternion.AngleAxis(_look,Vector3.up)*_animal.transform.right;
                var offset=Quaternion.AngleAxis(_nod,pitchAxis)*Quaternion.AngleAxis(_look,Vector3.up);
                _neck.rotation=Quaternion.Slerp(Quaternion.identity,offset,.35f)*_neck.rotation;
                _throat.rotation=Quaternion.Slerp(Quaternion.identity,offset,.35f)*_throat.rotation;
                _head.rotation=Quaternion.Slerp(Quaternion.identity,offset,.30f)*_head.rotation;
            }
            _head.Rotate(Vector3.up, _headLag, Space.World);
            _tail.Rotate(Vector3.up, _tailLag, Space.World);
            _applied = true;
        }
    }
}
