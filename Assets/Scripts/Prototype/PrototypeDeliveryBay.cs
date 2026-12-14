using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Scene anchor for both transport systems. Each peer builds the same static
    /// set. The server processes specimens, rescues and casualties once per launch.</summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class PrototypeDeliveryBay : MonoBehaviour
    {
        public static readonly Vector3 Pod = new Vector3(-7.5f,0,-11);
        public static readonly Vector3 Ship = new Vector3(800,0,0);
        public static PrototypeDeliveryBay Current { get; private set; }
        private OrbitalPadArt _pad;
        private PrototypeRun _run;
        private Vector3 _center;
        private bool _animating;
        private TextMesh[] _labels;

        private void Awake()
        {
            Current = this;
            _center = new Vector3(transform.position.x,0.16f,transform.position.z);
            GetComponent<BoxCollider>().size = new Vector3(10,5,10);
            var platform = GameObject.Find("Processing platform");
            if (platform) platform.transform.localScale = new Vector3(10,0.12f,10);
            foreach (var sign in FindObjectsByType<TextMesh>(FindObjectsSortMode.None))
                if (sign.text.StartsWith("DELIVERY /") || sign.text.StartsWith("BASE: N"))
                    sign.gameObject.SetActive(false);
            var root = new GameObject("Orbital logistics").transform;
            root.SetParent(transform,true);
            ForestRiverBanks.Build(root);
            OrbitalArt.Build(root,Pod,Ship);
            _pad = new OrbitalPadArt(root,_center);
            _labels = root.GetComponentsInChildren<TextMesh>();
        }

        // Legacy font materials draw through geometry. Cull the reverse face of each
        // console so the entry sign and inside launch instructions never overlap.
        private void LateUpdate()
        {
            var camera = Camera.main;
            if (!camera) return;
            var eye = camera.transform.position;
            foreach (var label in _labels)
            {
                var offset = label.transform.position-eye;
                bool visible = offset.sqrMagnitude<225 && Vector3.Dot(label.transform.forward,offset)>0;
                if (label.gameObject.activeSelf != visible) label.gameObject.SetActive(visible);
            }
        }

        private void OnDestroy() { if (Current == this) Current = null; }

        private void Update()
        {
            if (!_run) _run = FindAnyObjectByType<PrototypeRun>(FindObjectsInactive.Include);
            if (!_run) return;
            float elapsed = (float)(NetworkTime.time - _run.LaunchTime);
            bool active = _run.LaunchTime > 0 && elapsed >= 0 && elapsed < 4;
            if (active || _animating) _pad.Animate(active ? elapsed : 0);
            _animating = active;
        }

        // Use the root, so a passing tail or a hand reaching for the switch never counts.
        private bool OnPad(Vector3 point)
        {
            var delta = point - _center;
            return Mathf.Abs(delta.x)<=5 && Mathf.Abs(delta.z)<=5 && delta.y>=-0.5f && delta.y<5;
        }

        /// <summary>Caller validates the switch ray. Trucks must clear the entire pad.
        /// G unloads a secured body beside the truck using the original winch release.</summary>
        public string Launch(PrototypeRun run)
        {
            if (!NetworkServer.active || !run || !run.IsNightActive) return "No active hunt";
            if (run.LaunchTime>0 && NetworkTime.time-run.LaunchTime<4) return "Launch in progress";
            foreach (var part in Physics.OverlapBox(_center+Vector3.up*2.5f,new Vector3(5,2.6f,5),
                         Quaternion.identity,~0,QueryTriggerInteraction.Ignore))
                if (part.GetComponentInParent<PrototypeTruck>()) return "Unload with G and move the truck clear";
            int count = 0;
            foreach (var body in FindObjectsByType<PrototypeCarcass>(FindObjectsSortMode.None))
                if (!body.IsAttached && !body.IsSecured && OnPad(body.transform.position) && body.TryDeliver(run)) count++;

            // Resolve dead crew before killing any occupants. A casualty or a body
            // released when its carrier dies can only qualify on a later launch.
            int rescued = 0;
            foreach (var player in PrototypePlayer.Active)
            {
                if (!player || !player.RecoverableBody || player.IsCarriedByCrew ||
                    !OnPad(player.transform.position)) continue;
                player.ReviveAtPod();
                if (player.IsAlive) rescued++;
            }
            if (count == 0 && rescued == 0) return "Place a loose carcass or fallen crewmate on the pad";
            run.LaunchTime = NetworkTime.time;
            foreach (var player in PrototypePlayer.Active)
                if (player && player.IsAlive && OnPad(player.transform.position)) player.LostOnExpedition();
            if (count == 0) return $"Crew revived at pod ({rescued})";
            string cargoNotice = count == 1 ? "Launched 1 specimen" : $"Launched {count} specimens";
            return rescued == 0 ? cargoNotice : $"{cargoNotice}. Crew revived at pod ({rescued})";
        }
    }
}
