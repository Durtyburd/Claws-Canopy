using System;
using System.Collections;
using ClawCanopy.Prototype;
using UnityEngine;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Editor-host checks for the saved forest's truck route. Called by RecoveryPlayValidation;
    /// samples solid road support and a 3.6 m vehicle envelope, then physically drives both bridges.
    /// This does not establish loaded-corner handling, water safety, art quality or remote co-op.
    /// </summary>
    public static class ForestRouteValidation
    {
        private static readonly Vector3[] Loop = {
            new Vector3(0,0,12), new Vector3(0,0,140), new Vector3(65,0,140),
            new Vector3(65,0,40), new Vector3(0,0,40)
        };

        public static IEnumerator Verify(PrototypeTruck truck, Action<string> complete)
        {
            // Isolate terrain from moving hunt actors. Restore their colliders even on early failure;
            // the subsequent recovery test must still exercise ordinary collisions and delivery.
            var disabled = new System.Collections.Generic.List<Collider>();
            foreach (var target in UnityEngine.Object.FindObjectsByType<PrototypeHuntTarget>(FindObjectsSortMode.None))
                foreach (var collider in target.GetComponentsInChildren<Collider>())
                    if (collider.enabled) { collider.enabled = false; disabled.Add(collider); }
            try { yield return VerifyEmptyRoad(truck, complete); }
            finally { foreach (var collider in disabled) if (collider != null) collider.enabled = true; }
        }

        private static IEnumerator VerifyEmptyRoad(PrototypeTruck truck, Action<string> complete)
        {
            Physics.SyncTransforms();
            for (int segment = 1; segment < Loop.Length; segment++)
            {
                Vector3 start = Loop[segment - 1], end = Loop[segment];
                Vector3 Route(float t)
                {
                    Vector3 raw = Vector3.Lerp(start,end,t);
                    if (segment==2) return ForestRidgeRoad.Centre(ForestRidgeRoad.Ridge,raw.x);
                    if (segment==1 || segment==3)
                        return ForestRidgeRoad.Centre(segment==1 ? ForestRidgeRoad.West : ForestRidgeRoad.East,raw.z);
                    return raw;
                }
                int steps = Mathf.CeilToInt(Vector3.Distance(start, end));
                for (int sample = 0; sample <= steps; sample++)
                {
                    Vector3 point = Route(sample/(float)steps);
                    Vector3 direction = (Route((sample+1f)/steps)-Route((sample-1f)/steps)).normalized;
                    Quaternion rotation = Quaternion.LookRotation(direction);
                    foreach (Collider obstacle in Physics.OverlapBox(point + Vector3.up * 2.05f,
                        new Vector3(1.8f, 1.65f, 3.4f), rotation, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (obstacle.attachedRigidbody != null || obstacle.GetComponentInParent<PrototypePlayer>() != null) continue;
                        complete("Forest route blocked at " + point + " by " + obstacle.name); yield break;
                    }
                    foreach (float offset in new[] { -1.5f, 0f, 1.5f })
                    {
                        Vector3 origin = point + Vector3.Cross(Vector3.up, direction) * offset + Vector3.up * 0.8f;
                        if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 1f, ~0, QueryTriggerInteraction.Ignore) ||
                            !hit.collider.name.StartsWith("Dirt route") || Mathf.Abs(hit.point.y-point.y)>0.28f)
                        { complete("Missing road support at " + point); yield break; }
                    }
                }
            }

            // Teleport only to the approach. Propulsion must carry the actual Rigidbody across water.
            foreach (float bridgeX in new[] { 0f, 65f })
            {
                truck.SetDriven(false);
                truck.Body.position = new Vector3(bridgeX, 0.5f, 54);
                truck.Body.rotation = Quaternion.identity;
                truck.Body.linearVelocity = Vector3.zero; truck.Body.angularVelocity = Vector3.zero;
                yield return new WaitForSeconds(0.4f);
                truck.SetDriven(true);
                float deadline = Time.time + 12f;
                while (truck.Body.position.z < 85 && Time.time < deadline)
                {
                    truck.SetDriverInput(1, 0, false);
                    yield return new WaitForFixedUpdate();
                    if (truck.Body.position.y < -0.2f || Mathf.Abs(truck.Body.position.x - bridgeX) > 3f)
                    { truck.SetDriven(false); complete("Truck left bridge surface at x=" + bridgeX); yield break; }
                }
                truck.SetDriven(false);
                if (truck.Body.position.z < 85)
                { complete("Truck failed to cross bridge at x=" + bridgeX); yield break; }
            }
            // Drive the actual empty truck uphill and downhill with a short look-ahead.
            truck.Body.position = new Vector3(5,0.5f,140);
            truck.Body.rotation = Quaternion.Euler(0,90,0);
            truck.Body.linearVelocity = Vector3.zero; truck.Body.angularVelocity = Vector3.zero;
            yield return new WaitForSeconds(0.4f);
            truck.SetDriven(true);
            float crest = 0, ridgeDeadline = Time.time + 21;
            while (truck.Body.position.x < 59 && Time.time < ridgeDeadline)
            {
                var here = truck.Body.position;
                var aim = ForestRidgeRoad.Centre(ForestRidgeRoad.Ridge,here.x+5f);
                var forward = Vector3.ProjectOnPlane(truck.transform.forward,Vector3.up);
                var angle = Vector3.SignedAngle(forward,Vector3.ProjectOnPlane(aim-here,Vector3.up),Vector3.up);
                float steer = Mathf.Clamp(angle*0.067f-truck.Body.angularVelocity.y*1.6f,-1,1);
                float throttle = Mathf.Clamp01((5.6f-truck.SpeedMetresPerSecond)*0.7f);
                truck.SetDriverInput(throttle,steer,truck.SpeedMetresPerSecond>6.4f);
                crest = Mathf.Max(crest,here.y);
                if (Mathf.Abs(here.z-ForestRidgeRoad.Centre(ForestRidgeRoad.Ridge,here.x).z)>3.2f)
                { truck.SetDriven(false); complete("Truck left ridge at "+here); yield break; }
                yield return new WaitForFixedUpdate();
            }
            truck.SetDriven(false);
            if (crest<3 || truck.Body.position.x<59 || truck.Body.position.y>0.8f)
            { complete("Ridge drive incomplete at "+truck.Body.position+" peak "+crest); yield break; }
            Debug.Log("Unloaded ridge drive reached "+crest+" m and returned to junction.");
            // Compare real brush contact with the firm ridge. Hunt actors are
            // temporarily isolated by Verify, so the soil probe can use this clearing.
            truck.Body.position=new Vector3(-66.5f,0.45f,111);
            truck.Body.rotation=Quaternion.identity;
            truck.Body.linearVelocity=Vector3.zero; truck.Body.angularVelocity=Vector3.zero;
            yield return new WaitForSeconds(0.45f);
            truck.SetDriven(true);
            for (int i=0;i<65;i++)
            {
                truck.SetDriverInput(1,0,false);
                yield return new WaitForFixedUpdate();
            }
            truck.SetDriven(false);
            if (truck.BrushResistance<0.9f || truck.SpeedMetresPerSecond>4.5f || truck.Body.position.z<112)
            { complete("Brush drive failed at "+truck.Body.position+" resistance "+truck.BrushResistance+" speed "+truck.SpeedMetresPerSecond); yield break; }
            Debug.Log("Forest soil drive reached "+truck.SpeedMetresPerSecond+" m/s.");
            // The west branch must still admit a real unloaded truck between the
            // staggered shoulders. Start aligned, then coast into the pull-off.
            truck.Body.position = new Vector3(-11, 0.45f, 38);
            truck.Body.rotation = Quaternion.Euler(0, -90, 0);
            truck.Body.linearVelocity = Vector3.zero;
            truck.Body.angularVelocity = Vector3.zero;
            yield return new WaitForSeconds(0.4f);
            truck.SetDriven(true);
            float limit = Time.time + 14;
            while (truck.Body.position.x > -42 && Time.time < limit)
            {
                truck.SetDriverInput(truck.SpeedMetresPerSecond < 4 ? 0.65f : 0, 0, false);
                yield return new WaitForFixedUpdate();
            }
            truck.SetDriven(false);
            if (truck.Body.position.x > -42 || Mathf.Abs(truck.Body.position.z - 38) > 2)
            { complete("West spur did not reach parking bay: " + truck.Body.position); yield break; }
            // Check the same opening with a walking capsule and a truck chassis.
            Vector3 gate = new Vector3(-55, 0, 38);
            if (Physics.CapsuleCast(gate + new Vector3(3, 0.65f, 0), gate + new Vector3(3, 1.55f, 0),
                0.42f, Vector3.left, 6, ~0, QueryTriggerInteraction.Ignore))
            { complete("West gate blocks the on-foot route"); yield break; }
            if (!Physics.CheckBox(gate + Vector3.up * 1.15f, new Vector3(1.8f, 0.75f, 1.3f),
                Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
            { complete("West gate leaves room for a truck chassis"); yield break; }
            // Approach slowly with the actual truck. A tapered decorative mesh can
            // overlap a test box and still let the front wheels climb over it.
            truck.SetDriven(true);
            float approachEnd = Time.time + 5f;
            while (Time.time < approachEnd)
            {
                truck.SetDriverInput(truck.SpeedMetresPerSecond < 4 ? 0.65f : 0, 0, false);
                yield return new WaitForFixedUpdate();
                if (truck.Body.position.x < -55)
                { truck.SetDriven(false); complete("Truck breached the walk-in gap"); yield break; }
            }
            truck.SetDriven(false);
            if (truck.Body.position.x > -49)
            { complete("Truck stopped short of the west gate at " + truck.Body.position); yield break; }
            truck.Body.position = new Vector3(0, 0.4f, 0);
            truck.Body.rotation = Quaternion.identity;
            truck.Body.linearVelocity = Vector3.zero; truck.Body.angularVelocity = Vector3.zero;
            yield return new WaitForSeconds(0.4f);
            complete(null);
        }
    }
}
