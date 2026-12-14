using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Server-owned crew encounters. Use ordinary sight for acquisition and
    /// recheck reach and sight at contact. Player death still owns spectator entry.</summary>
    public sealed partial class PrototypeHuntTarget
    {
        private PrototypePlayer _ambush, _strikeVictim;
        private double _turnDeadline, _impactAt;
        private float _ambushReady, _strikeDamage;
        // Turning away from the grab must also suppress immediate proximity retaliation.
        // Damage still provokes normal pursuit through ReceiveShot.
        private bool AmbushActive => (_ambush && _ambush.IsAlive) || Time.time<_ambushReady;
        private const float GrabRange = 2.65f;
        private const double TurnSeconds = 1.2;

        private bool Behind(PrototypePlayer player)
        {
            var away = Vector3.ProjectOnPlane(player.transform.position-transform.position,Vector3.up);
            var look = Vector3.ProjectOnPlane(player.LookDirection,Vector3.up);
            return Vector3.Dot(away.normalized,look.normalized)>.40f;
        }

        private void ObserveEncounter(PrototypePlayer seen,float range)
        {
            ObserveRaptor(seen,range);
            if (_cargo.SpeciesKey!="Iguanodon" || _ambush || _strikeVictim || _provoked ||
                Time.time<_ambushReady || !seen || !seen.ExposedOnFoot || range>8 ||
                Animal?.State==Wildlife.Activity.Flee || !Behind(seen)) return;
            _ambush=seen;
            Animal?.Interrupt();
        }

        private void EndAmbush()
        {
            if (_ambush) _ambush.ClearRear(this);
            if (_turnDeadline>0) _ambushReady=Time.time+6;
            _approachUntil=0;
            _ambush=null;
            _turnDeadline=0;
        }

        // The approach has a finite budget so an unreachable player cannot pin the animal.
        private float _approachUntil;
        private bool UpdateEncounter()
        {
            if (_strikeVictim)
            {
                RecordMovementMode("Strike");
                if (NetworkTime.time<_impactAt) return true;
                var victim=_strikeVictim;
                _strikeVictim=null;
                if (victim.IsAlive && Vector3.Distance(transform.position,victim.transform.position)<=GrabRange &&
                    HasSight(victim) && (_strikeDamage<150 || victim.ExposedOnFoot))
                    victim.ReceiveImpact(_strikeDamage,transform.forward*8+Vector3.up*3);
                return true;
            }
            if (TickRaptor(Time.deltaTime)) return true;
            if (!_ambush) { _approachUntil=0; return false; }
            if (_approachUntil==0) _approachUntil=Time.time+8;
            Vector3 offset=_ambush.transform.position-transform.position;
            bool warning=_turnDeadline>0;
            if (!_ambush.ExposedOnFoot || !Behind(_ambush) || !HasSight(_ambush) ||
                offset.magnitude>(warning?GrabRange:8f) || (!warning && Time.time>=_approachUntil))
            {
                EndAmbush();
                _ambushReady=Time.time+6;
                _approachUntil=0;
                return true;
            }
            _watching=false;
            WaitingInCover=false;
            _meal=Wildlife.Activity.Rest;
            RecordMovementMode(warning?"RearWarning":"Sneak");
            if (offset.magnitude>GrabRange)
            {
                offset.y=0;
                if (offset.sqrMagnitude<.01f) return true;
                transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(offset),90*Time.deltaTime);
                Vector3 step=transform.forward*(1.2f*Time.deltaTime);
                if (Vector3.Dot(transform.forward,offset.normalized)>.9f &&
                    ForestHabitat.CanStep(transform.position,transform.position+step,_controller))
                    _controller.Move(step+Vector3.down*(9*Time.deltaTime));
                return true;
            }
            if (!warning)
            {
                double until=NetworkTime.time+TurnSeconds;
                if (_ambush.WarnRear(this,until)) _turnDeadline=until;
                else EndAmbush();
                return true;
            }
            if (NetworkTime.time>=_turnDeadline)
            {
                var victim=_ambush;
                EndAmbush();
                BeginStrike(victim,150f);
                _attackTimer=1.5f;
            }
            return true;
        }

        private void StrikeCrew(Vector3 delta)
        {
            bool scratch=_cargo.SpeciesKey=="Compsognathus";
            _attackTimer=scratch ? .75f : 1.5f;
            BeginStrike(_target,scratch?5f:18f);
        }

        // Wind-up precedes lethal contact so even the last survivor sees the finish.
        private void BeginStrike(PrototypePlayer victim,float damage)
        {
            bool finish=victim.LethalImpact(damage);
            _strikeVictim=victim;
            _strikeDamage=damage;
            _impactAt=NetworkTime.time+(finish ? .57 : .24);
            if (NetworkServer.active) RpcCrewStrike(finish);
            else GetComponent<PrototypeDinosaurVisual>()?.PlayAttack(finish);
        }

        [ClientRpc]
        private void RpcCrewStrike(bool finish) =>
            GetComponent<PrototypeDinosaurVisual>()?.PlayAttack(finish);
    }
}
