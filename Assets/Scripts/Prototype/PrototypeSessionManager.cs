using System.Collections;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// LAN/localhost session and expedition coordinator for the recovery test scene.
    /// Configure player/target prefabs and transport in the Editor builder. The Saves
    /// partial owns host checkpoints. Session changes invalidate delayed crew resets.
    /// </summary>
    public sealed partial class PrototypeSessionManager : NetworkManager
    {
        [Header("Prototype hunt prefabs")]
        [SerializeField] private GameObject smallTargetPrefab;
        [SerializeField] private GameObject largeTargetPrefab;
        [Tooltip("Optional scene-authored hunt locations. Empty arrays retain the isolated yard layout.")]
        [SerializeField] private Transform[] smallHuntLocations;
        [SerializeField] private Transform[] largeHuntLocations;
        [Tooltip("Additional registered large species. Matching hunt points are authored by the forest roster builder.")]
        [SerializeField] private GameObject[] additionalLargeTargetPrefabs;
        [SerializeField] private Transform[] additionalLargeHuntLocations;

        private GameObject _compy, _pachy;
        private System.Random _nightRandom;
        private PrototypeRun _run;
        private PrototypeRun _subscribedRun;
        private readonly List<GameObject> _spawnedTargets = new List<GameObject>();
        private bool _transitioning;
        private uint _sessionGeneration;
        private readonly FieldMenu.Lobby _lobby = new FieldMenu.Lobby();

        /// <summary>Scene run state; inactive lookup supports Mirror's initial scene-object setup.</summary>
        public PrototypeRun Run
        {
            get
            {
                if (_run == null) _run = FindAnyObjectByType<PrototypeRun>(FindObjectsInactive.Include);
                return _run;
            }
        }

        public override void Awake()
        {
            maxConnections = 4;
            _compy=Resources.Load<GameObject>("CompsognathusTarget");
            _pachy=Resources.Load<GameObject>("PachycephalosaurusTarget");
            RegisterTargetDefinitions();
            base.Awake();
        }

        /// <summary>Editor-builder setup. Prefabs remain registered for pure clients as well as hosts.</summary>
        public void ConfigureTargets(GameObject small, GameObject large)
        {
            smallTargetPrefab = small;
            largeTargetPrefab = large;
            RegisterTargetDefinitions();
        }

        /// <summary>Editor scene setup: place hunts in clearings without changing prefab definitions.</summary>
        public void ConfigureHuntLocations(Transform[] small, Transform[] large)
        {
            smallHuntLocations = small;
            largeHuntLocations = large;
        }

        /// <summary>Editor-owned species roster; order is shared by authored starts and host development spawn buttons.</summary>
        public void ConfigureAdditionalTargets(GameObject[] prefabs, Transform[] starts)
        {
            additionalLargeTargetPrefabs = prefabs;
            additionalLargeHuntLocations = starts;
            RegisterTargetDefinitions();
        }

        private void RegisterTargetDefinitions()
        {
            if (_compy && !spawnPrefabs.Contains(_compy)) spawnPrefabs.Add(_compy);
            if (_pachy && !spawnPrefabs.Contains(_pachy)) spawnPrefabs.Add(_pachy);
            if (smallTargetPrefab != null && !spawnPrefabs.Contains(smallTargetPrefab)) spawnPrefabs.Add(smallTargetPrefab);
            if (largeTargetPrefab != null && !spawnPrefabs.Contains(largeTargetPrefab)) spawnPrefabs.Add(largeTargetPrefab);
            if (additionalLargeTargetPrefabs != null)
                foreach (var prefab in additionalLargeTargetPrefabs)
                    if (prefab != null && !spawnPrefabs.Contains(prefab)) spawnPrefabs.Add(prefab);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _transitioning = false;
            SubscribeToRun();
            if (Run == null) Debug.LogError("Prototype session needs a scene PrototypeRun.", this);
        }

        public override void OnStopServer()
        {
            // This manager survives a return to the lobby, including outstanding coroutines.
            _sessionGeneration++;
            UnsubscribeFromRun();
            _spawnedTargets.Clear();
            _transitioning = false;
            CloseSlot();
            base.OnStopServer();
        }

        public override void OnServerAddPlayer(NetworkConnectionToClient connection)
        {
            if (playerPrefab == null)
            {
                Debug.LogError("Assign the prototype player prefab before accepting crew.", this);
                return;
            }
            // Distinct crew positions keep the first host and late joiners out of the truck collider.
            // The run is a scene identity. Its SyncLists are only initialized after
            // Mirror spawns scene objects, later than the manager OnStartServer callback.
            if (_slotLock!=null && connection==NetworkServer.localConnection && Run)
                Run.LoadShop(_loaded?.economy);
            bool waiting = Run != null && Run.IsNightActive;
            Vector3 spawn = PrototypePlayer.ShopSpawn(PrototypePlayer.Active.Count);
            GameObject instance = Instantiate(playerPrefab, spawn, Quaternion.identity);
            instance.name = $"Prototype crew [connId={connection.connectionId}]";
            // Include spectator state in the very first spawn snapshot. The connection
            // keeps its identity so menus and roster work through the night boundary.
            var player = instance.GetComponent<PrototypePlayer>();
            if (waiting) player.WaitForDeployment();
            NetworkServer.AddPlayerForConnection(connection, instance);
            if (!waiting) player.PrepareForNight();
            if (!waiting && connection==NetworkServer.localConnection && _slotLock!=null)
            {
                if (_loaded!=null) player.LoadHostHealth(_loaded.hostHealth);
                else SaveShop();
                _loaded=null;
            }
        }

        private void SubscribeToRun()
        {
            if (Run == null || _subscribedRun == Run) return;
            UnsubscribeFromRun();
            _subscribedRun = Run;
            _subscribedRun.NightExpired += OnNightExpired;
            _subscribedRun.NightSettled += SaveSettledShop;
        }

        private void UnsubscribeFromRun()
        {
            if (_subscribedRun == null) return;
            _subscribedRun.NightExpired -= OnNightExpired;
            _subscribedRun.NightSettled -= SaveSettledShop;
            _subscribedRun = null;
        }

        /// <summary>
        /// Deploy from orbit. The pod handles return separately. The run ledger alone advances days and settles quota.
        /// </summary>
        public void BeginOrEndNight(PrototypePlayer requester)
        {
            if (!NetworkServer.active || requester == null || !requester.IsAtBase || !requester.IsAlive || _transitioning) return;
            if (requester.connectionToClient == null || requester.connectionToClient.identity != requester.netIdentity) return;
            SubscribeToRun();
            if (Run == null) return;
            _transitioning = true;
            try
            {
                if (Run.IsNightActive) return;
                if (smallTargetPrefab == null || largeTargetPrefab == null)
                {
                    Debug.LogError("Assign both hunt target prefabs before beginning an expedition.", this);
                    return;
                }
                if (Run.RunFailed) Run.RestartRun();
                ClearExpeditionCargo();
                foreach (PrototypePlayer player in PrototypePlayer.Active)
                    if (player != null) player.PrepareForNight(true);
#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
                int seed=WildlifeCheck.ObservationSeed ?? System.Guid.NewGuid().GetHashCode();
#else
                int seed=System.Guid.NewGuid().GetHashCode();
#endif
                _nightRandom=new System.Random(seed);
                Wildlife.BeginNight(seed);
                SpawnHuntTargets();
                Run.RollOffers(_spawnedTargets,seed);
                Run.BeginNight();
            }
            finally { _transitioning = false; }
        }

        // Start once. Boarding early shortens the warning, and a vacated pod cannot depart.
        internal void RequestDeparture(PrototypePlayer pilot)
        {
            if (!NetworkServer.active || _transitioning || !Run.IsNightActive || !pilot.Seated ||
                !pilot.IsAlive || Run.DepartureTime > 0) return;
            Run.DepartureTime = NetworkTime.time+30;
        }

        private bool TickDeparture()
        {
            if (Run.DepartureTime <= 0) return false;
            bool aboard = false, outside = false;
            foreach (var player in PrototypePlayer.Active)
            {
                if (!player || !player.IsAlive) continue;
                if (player.Seated) aboard = true;
                else outside = true;
            }
            if (!aboard) { Run.DepartureTime = 0; return false; }
            if (outside && NetworkTime.time < Run.DepartureTime) return false;
            _transitioning = true;
            foreach (var player in PrototypePlayer.Active)
                if (player && player.IsAlive && !player.Seated) player.LostOnExpedition();
            ClearExpeditionCargo();
            Run.EndNightEarly();
            StartCoroutine(ResetCrewAfterSettlement(_sessionGeneration,returning:true));
            return true;
        }

        private void SpawnHuntTargets()
        {
            if (smallHuntLocations != null && smallHuntLocations.Length > 0 &&
                largeHuntLocations != null && largeHuntLocations.Length > 0)
            {
                foreach (var point in smallHuntLocations)
                    if (point != null) SpawnForest(smallTargetPrefab, point.position);
                foreach (var point in largeHuntLocations)
                    if (point != null) SpawnForest(largeTargetPrefab, point.position);
                SpawnAdditionalHunts();
                SpawnForest(_compy,new Vector3(-39,0,39),5);
                SpawnForest(_pachy,new Vector3(34,0,108),2);
                return;
            }
            SpawnTarget(smallTargetPrefab, new Vector3(-12f, 1.1f, 35f));
            SpawnTarget(smallTargetPrefab, new Vector3(0f, 1.1f, 35f));
            SpawnTarget(smallTargetPrefab, new Vector3(12f, 1.1f, 35f));
            SpawnTarget(largeTargetPrefab, new Vector3(0f, 1.8f, 55f));
        }

        // Pick a new home for each animal or group on the host. The authored
        // clearings remain fallback points for maps without shaped terrain.
        private void SpawnForest(GameObject prefab, Vector3 fallback, int count=1)
        {
            if (!prefab) return;
            var motor=prefab.GetComponent<CharacterController>();
            var size=prefab.GetComponent<PrototypeCarcass>().FittedDimensionsMetres;
            float radius=Mathf.Max(.55f,motor.radius,size.x*.5f);
            Vector3 home=fallback;
            for(int member=0; member<count; member++)
            {
                bool placed=false;
                for(int attempt=0;attempt<120;attempt++)
                {
                    float x,z;
                    if(member==0)
                    {
                        x=_nightRandom.Next(-118,119);
                        z=_nightRandom.Next(2)==0 ? _nightRandom.Next(3,56) : _nightRandom.Next(85,135);
                    }
                    else
                    {
                        x=home.x+_nightRandom.Next(-10,11);
                        z=home.z+_nightRandom.Next(-10,11);
                    }
                    if(Mathf.Abs(x)>128 || z>140 || Mathf.Abs(z-70)<12 ||
                       x*x+z*z<35*35 || !Physics.Raycast(new Vector3(x,50,z),Vector3.down,out var hit,
                           55,~0,QueryTriggerInteraction.Ignore) || hit.normal.y<.90f ||
                       !hit.collider.name.Contains("shaped forest terrain")) continue;
                    var at=hit.point+Vector3.up*.08f;
                    bool crowded=false;
                    foreach(var other in _spawnedTargets)
                    {
                        if(!other) continue;
                        var gap=at-other.transform.position;
                        gap.y=0;
                        float separation=member==0 ? 24f : Mathf.Max(2f,
                            .51f*(size.z+other.GetComponent<PrototypeCarcass>().FittedDimensionsMetres.z));
                        if(gap.sqrMagnitude<separation*separation) { crowded=true; break; }
                    }
                    if(crowded || Physics.CheckCapsule(at+Vector3.up*radius,at+Vector3.up*(radius+motor.height),
                        radius,~0,QueryTriggerInteraction.Ignore)) continue;
                    var rotation=Quaternion.Euler(0,_nightRandom.Next(360),0);
                    var forward=rotation*Vector3.forward;
                    if(!ForestHabitat.CanStep(at,at+forward*Mathf.Max(1f,size.z*.5f),motor) ||
                       !ForestHabitat.CanStep(at,at-forward*Mathf.Max(.5f,size.z*.45f),motor)) continue;
                    if(member==0) home=at;
                    SpawnTarget(prefab,at,rotation);
                    placed=true;
                    break;
                }
                if(!placed && member==0) SpawnTarget(prefab,fallback);
            }
        }

        private void SpawnAdditionalHunts()
        {
            if (additionalLargeTargetPrefabs == null || additionalLargeHuntLocations == null) return;
            for (int i = 0; i < Mathf.Min(additionalLargeTargetPrefabs.Length, additionalLargeHuntLocations.Length); i++)
                if (additionalLargeTargetPrefabs[i] != null && additionalLargeHuntLocations[i] != null)
                {
                    var prefab=additionalLargeTargetPrefabs[i];
                    var point=additionalLargeHuntLocations[i].position;
                    SpawnForest(prefab,point,prefab.GetComponent<PrototypeCarcass>()?.SpeciesKey=="Parasaurolophus" ? 3 : 1);
                }
        }

        private void SpawnTarget(GameObject prefab, Vector3 position, Quaternion? facing=null)
        {
            GameObject instance = Instantiate(prefab, position, facing ?? Quaternion.identity);
            NetworkServer.Spawn(instance);
            _spawnedTargets.Add(instance);
        }

        /// <summary>Development host spawns only registered definitions, with bounded count and clear ground placement.</summary>
        public bool DebugSpawnTarget(PrototypePlayer requester, bool large, bool corpse, Vector3 requestedPosition)
        {
            return DebugSpawnSpecies(requester, large ? 1 : 0, corpse, requestedPosition);
        }

        /// <summary>Host-only registered species selection: 0 raptor, 1 iguanodon, then the authored additional roster. No client prefab references.</summary>
        public bool DebugSpawnSpecies(PrototypePlayer requester, int speciesIndex, bool corpse, Vector3 requestedPosition)
        {
            if (!PrototypePlayer.DevelopmentCheatsEnabled || !NetworkServer.active || requester == null ||
                requester.connectionToClient != NetworkServer.localConnection ||
                !float.IsFinite(requestedPosition.x) || !float.IsFinite(requestedPosition.z)) return false;
            _spawnedTargets.RemoveAll(item => item == null);
            if (_spawnedTargets.Count >= 24) return false;
            GameObject prefab = speciesIndex == 4 ? _compy : speciesIndex == 5 ? _pachy : speciesIndex == 0 ? smallTargetPrefab : speciesIndex == 1 ? largeTargetPrefab :
                (additionalLargeTargetPrefabs != null && speciesIndex >= 2 && speciesIndex - 2 < additionalLargeTargetPrefabs.Length ? additionalLargeTargetPrefabs[speciesIndex - 2] : null);
            if (prefab == null || Mathf.Abs(requestedPosition.x) > 145 || requestedPosition.z < -55 || requestedPosition.z > 165) return false;
            if (!Physics.Raycast(new Vector3(requestedPosition.x, 150, requestedPosition.z), Vector3.down,
                out var ground, 200, ~0, QueryTriggerInteraction.Ignore) || ground.normal.y < 0.7f) return false;
            Vector3 position = ground.point + Vector3.up * 0.1f;
            Vector3 halfSize = prefab.GetComponent<PrototypeCarcass>().FittedDimensionsMetres * 0.5f;
            if (Physics.CheckBox(position + Vector3.up * (halfSize.y + 0.05f), halfSize, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) return false;
            var instance = Instantiate(prefab, position, Quaternion.identity);
            NetworkServer.Spawn(instance); _spawnedTargets.Add(instance);
            if (corpse) instance.GetComponent<PrototypeHuntTarget>().TakeDamage(10000);
            return true;
        }

        private void OnNightExpired()
        {
            if (!NetworkServer.active) return;
            _transitioning = true;
            // Run has already closed delivery before invoking this event. Never advance the day here.
            foreach (PrototypePlayer player in PrototypePlayer.Active)
                if (player != null && player.IsAlive) player.LostOnExpedition();
            ClearExpeditionCargo();
            StartCoroutine(ResetCrewAfterSettlement(_sessionGeneration));
        }

        private void ClearExpeditionCargo()
        {
            // Targets carry cargo identity on the same root; the second query also catches future
            // separately spawned corpses. Delivered receipts already live in the ledger, not these objects.
            foreach (GameObject target in _spawnedTargets)
                if (target != null) NetworkServer.Destroy(target);
            _spawnedTargets.Clear();
            foreach (PrototypeCarcass body in FindObjectsByType<PrototypeCarcass>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (body != null && !body.IsDelivered && body.netId != 0) NetworkServer.Destroy(body.gameObject);
        }

        public override void Update()
        {
            base.Update();
            RetryCheckpoint(Time.unscaledDeltaTime);
            if (!NetworkServer.active || _transitioning || Run == null || !Run.IsNightActive) return;
            SubscribeToRun();
            if (TickDeparture()) return;
            bool hasCrew = false;
            foreach (PrototypePlayer player in PrototypePlayer.Active)
            {
                if (player == null || player.IsSpectator) continue;
                hasCrew = true;
                if (player.IsAlive) return;
            }
            if (!hasCrew) return; // A temporarily empty server is not a charged expedition wipe.
            _transitioning = true;
            ClearExpeditionCargo();
            Run.CrewWipe();
            StartCoroutine(ResetCrewAfterSettlement(_sessionGeneration,true));
        }

        private IEnumerator ResetCrewAfterSettlement(uint generation,bool showFall=false,bool returning=false)
        {
            // Deadline handlers run inside ledger settlement. Wait until it has published the next
            // day before preparing active crew. Spectators wait for deployment.
            if (showFall) yield return new WaitForSeconds(3f);
            else yield return null;
            if (generation != _sessionGeneration) yield break;
            if (NetworkServer.active)
            {
                if (Run.RunFailed)
                {
                    Run.RestartRun();
                    returning=false;
                }
                ResetActorsAtBase(returning);
                // A second successful write would rotate the same checkpoint into the backup.
                if (!string.IsNullOrEmpty(SaveError)) SaveShop();
            }
            _transitioning = false;
        }

        private void ResetActorsAtBase(bool returning)
        {
            // Clear seat references before moving the truck. Already-cleared expedition cargo is
            // discarded; this is free prototype safety recovery, not the final repair/charging economy.
            foreach (PrototypePlayer player in PrototypePlayer.Active)
                if (player != null) player.PrepareForNight(false,returning);
            foreach (PrototypeTruck truck in FindObjectsByType<PrototypeTruck>(FindObjectsSortMode.None))
                truck.ResetAtBase(new Vector3(0f, 0.3f, 0f), Quaternion.identity);
        }

        public override void OnServerDisconnect(NetworkConnectionToClient connection)
        {
            // Mirror may quit in Host mode after a bind failed before local connection setup.
            if (connection == null) return;
            // Player.OnStopServer owns seat and interaction cleanup before its object is destroyed.
            base.OnServerDisconnect(connection);
        }

        public override void OnClientDisconnect()
        {
            _lobby.Disconnected();
            base.OnClientDisconnect();
        }

        private void OnApplicationFocus(bool focused)
        {
            _lobby.FocusChanged(focused);
        }

        private void OnGUI()
        {
            // Deliberately limited to the pre-session lobby; gameplay input/HUD belongs to the local player.
            if (NetworkServer.active || NetworkClient.isConnected) return;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _lobby.Draw(this);
        }
    }
}
