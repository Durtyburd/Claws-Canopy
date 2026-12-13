using Mirror;
using UnityEngine;
using static ClawCanopy.Prototype.FieldMenu;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Read-only F5 panel for the local development host. No scene setup or replicated
    /// fields. Match WildlifeCheck's host samples, independently of the meal animation.
    /// The inspection never supplies a target to an action or changes the camera.
    /// </summary>
    public sealed partial class PrototypePlayer
    {
        private PrototypeHuntTarget _inspectedAnimal;
        private uint _inspectedId;

        private bool CanInspectWildlife => _debugMenu && MayUseDevelopmentTools && IsAlive &&
            isLocalPlayer && isOwned && NetworkServer.active && NetworkClient.isConnected;

        private void ClearWildlifeInspection()
        {
            _inspectedAnimal = null;
            _inspectedId = 0;
        }

        public override void OnStopAuthority()
        {
            ClearWildlifeInspection();
            base.OnStopAuthority();
        }

        private void OnDisable() => ClearWildlifeInspection();

        // Use the last rendered aim before the cursor unlocks. No search behind the first
        // solid collider and no reacquisition as animals cross the view during inspection.
        private void SetWildlifeInspection(bool open)
        {
            ClearWildlifeInspection();
            if (!open || !CanInspectWildlife || !_camera) return;
            var view = _camera.transform;
            if (!Physics.Raycast(view.position, view.forward, out var hit, 100f, ~0,
                    QueryTriggerInteraction.Ignore)) return;
            var animal = hit.collider.GetComponentInParent<PrototypeHuntTarget>();
            if (!animal || !animal.isServer || animal.netId == 0) return;
            _inspectedAnimal = animal;
            _inspectedId = animal.netId;
        }

        // Validate both identity and original ID. Pooling or ID reuse must never swap
        // a locked subject for a different spawn.
        private PrototypeHuntTarget InspectedAnimal()
        {
            if (CanInspectWildlife && _inspectedAnimal && _inspectedAnimal.isServer &&
                _inspectedAnimal.netId == _inspectedId &&
                NetworkServer.spawned.TryGetValue(_inspectedId, out var identity) &&
                identity && identity == _inspectedAnimal.netIdentity)
                return _inspectedAnimal;
            ClearWildlifeInspection();
            return null;
        }

        private static string InspectionPoint(Vector3 point) =>
            System.FormattableString.Invariant($"{point.x:F2}   {point.y:F2}   {point.z:F2}");

        private void DrawWildlifeInspection()
        {
            var animal = InspectedAnimal();
            if (!CanInspectWildlife) return;
            var matrix = GUI.matrix;
            var color = GUI.color;
            try
            {
                BeginView();
                Block(new Rect(24,20,468,animal ? 416 : 132),Ink);
                Block(new Rect(24,20,468,4),Amber);
                Label(new Rect(44,36,428,30),"WILDLIFE   /   HOST INSPECTION",Amber,17);
                if (!animal)
                {
                    Label(new Rect(44,74,428,26),"No animal selected",Paper,17);
                    Label(new Rect(44,106,428,26),"Close F5, aim within 100 m and reopen.",Muted,15);
                    return;
                }

                var brain = animal.Animal;
                bool active = !animal.IsDead && animal.isActiveAndEnabled && brain != null;
                bool sampling = active && !animal.WaitingInCover;
                string species = animal.TryGetComponent<PrototypeCarcass>(out var body)
                    ? body.SpeciesKey : "Unknown species";
                string state = animal.IsDead ? "Dead" : !active ? "Inactive" :
                    animal.WaitingInCover ? "In cover" : brain.State.ToString();
                uint? target = sampling ? brain.SampleTargetId : null;
                Vector3? goal = sampling ? brain.SampleGoal : null;
                Label(new Rect(44,76,428,32),species,Paper,21);
                Label(new Rect(44,112,428,26),$"netId  {_inspectedId}    Seed  {Wildlife.NightSeed}",Muted,15);
                Label(new Rect(44,148,428,30),"Activity    " + state,Amber,17);
                Label(new Rect(44,184,428,26),active ?
                    $"Hunger  {brain.Hunger:F3}    Thirst  {brain.Thirst:F3}" : "Needs unavailable",Paper,16);
                Label(new Rect(44,224,428,24),"POSITION   /   X Y Z   (m)",Muted,14);
                Label(new Rect(44,248,428,28),InspectionPoint(animal.transform.position),Paper,16);
                Label(new Rect(44,288,428,26),"Wildlife target netId   " + (target?.ToString() ?? "--"),Paper,16);
                Label(new Rect(44,326,428,24),"SAMPLED GOAL   /   X Y Z   (m)",Muted,14);
                Label(new Rect(44,350,428,28),goal.HasValue ? InspectionPoint(goal.Value) : "--",Paper,16);
                Label(new Rect(44,394,428,26),"Locked until close. Reopen F5 to re-aim.",Muted,15);
            }
            finally { GUI.matrix = matrix; GUI.color = color; }
        }
    }
}
