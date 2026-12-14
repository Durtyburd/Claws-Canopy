using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Mirror;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>Only a local Host selection opens a slot. LAN guests and automated
    /// StartHost calls never select one. Save the settled shop, never the live forest.</summary>
    public sealed partial class PrototypeSessionManager
    {
        [Serializable] internal sealed class Camp
        {
            public int version, slot;
            public float hostHealth;
            public QuotaSnapshot economy;
        }

        [Serializable] private sealed class Envelope { public string json, digest; }
        private string _campPath;
        private int _slot;
        private Camp _loaded;
        private FileStream _slotLock;
        private byte[] _pendingCheckpoint;
        private float _retryAfter;
        internal string SaveError { get; private set; }
        private string _saveRoot;
        private string SlotPath(int slot)
        {
            if (slot<1 || slot>3) throw new ArgumentOutOfRangeException(nameof(slot));
            return Path.Combine(_saveRoot ?? Path.Combine(Application.persistentDataPath,"HostSaves"),"camp-"+slot+".json");
        }

        private static string Digest(string json)
        {
            using var sha=SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(json)));
        }

        private static Camp ReadCamp(string path,int slot)
        {
            var file=JsonUtility.FromJson<Envelope>(File.ReadAllText(path));
            if (file==null || string.IsNullOrEmpty(file.json) || file.digest!=Digest(file.json))
                throw new InvalidDataException("Checkpoint checksum failed.");
            var camp=JsonUtility.FromJson<Camp>(file.json);
            if (camp==null || camp.version!=1 || camp.slot!=slot || camp.economy==null ||
                !(camp.hostHealth>0 && camp.hostHealth<=150))
                throw new InvalidDataException("Invalid checkpoint.");
            QuotaLedger.Restore(camp.economy);
            return camp;
        }

        internal string SlotLabel(int slot)
        {
            try
            {
                string path=SlotPath(slot);
                if (!File.Exists(path)) return slot+"   NEW RUN";
                var q=ReadCamp(path,slot).economy;
                return $"{slot}   Cycle {q.Cycle}   Day {q.Day}   ${q.Cash}";
            }
            catch (Exception) { return slot+"   SAVE UNREADABLE"; }
        }

        // Mirror sets Host before binding. StopServer cannot reset its private mode
        // when Listen throws before active, so allow retry only after clean shutdown.
        private bool _hostStartRecovered;
        internal bool LobbyReady => !NetworkServer.active && !NetworkClient.active &&
            (mode == NetworkManagerMode.Offline || (_hostStartRecovered && mode == NetworkManagerMode.Host));

        internal bool TryHostSlot(int slot)
        {
            if (!LobbyReady) return false;
            bool starting = false;
            SaveError=null;
            try
            {
                _campPath=SlotPath(slot);
                Directory.CreateDirectory(Path.GetDirectoryName(_campPath));
                _slotLock=new FileStream(_campPath+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
                _slot=slot;
                _loaded=File.Exists(_campPath) ? ReadCamp(_campPath,slot) : null;
                starting = true;
                _hostStartRecovered = false;
                StartHost();
                if (NetworkServer.active) return true;
                throw new IOException("Could not start host.");
            }
            catch (Exception error)
            {
                try
                {
                    if (starting && NetworkServer.active)
                    {
                        if (NetworkServer.localConnection != null) StopHost();
                        else StopServer();
                    }
                    else if (starting && mode == NetworkManagerMode.Host && !NetworkClient.active)
                    {
                        NetworkServer.Shutdown();
                        _hostStartRecovered = !NetworkServer.active && !NetworkClient.active;
                    }
                }
                catch (Exception cleanup) { Debug.LogWarning(cleanup.ToString()); }
                finally { CloseSlot(); }
                SaveError = starting ? "Could not host. Check the network port and retry." :
                    "Cannot open slot. Check save files and other running games.";
                Debug.LogWarning(error.ToString());
                return false;
            }
        }

        private void CloseSlot()
        {
            _pendingCheckpoint=null;
            _retryAfter=0;
            _slotLock?.Dispose();
            _slotLock=null;
            _slot=0;
            _campPath=null;
            _loaded=null;
        }

        // The ledger can already be settled while the previous crew is still
        // falling. A new arrival must not spend cash before the shop is ready.
        internal bool CanBuy()
        {
            if (_transitioning || !NetworkServer.active || !Run || Run.IsNightActive) return false;
            if (_slotLock==null) return true;
            var identity=NetworkServer.localConnection?.identity;
            if (!identity) return false;
            var host=identity.GetComponent<PrototypePlayer>();
            return host && host.IsAlive && host.InShip;
        }

        // Call only after both the ledger and the purchased effect have committed.
        internal void SaveShop() => WriteShop(false, false);

        // Settlement runs synchronously after the ledger publishes. The host may
        // still be dead or in the field until the presentation coroutine completes.
        private void SaveSettledShop(bool returning) => WriteShop(true, returning);

        private void WriteShop(bool settled, bool returning)
        {
            if (_slotLock==null || !NetworkServer.active || !Run || Run.IsNightActive ||
                NetworkServer.localConnection?.identity==null) return;
            var host=NetworkServer.localConnection.identity.GetComponent<PrototypePlayer>();
            if (!host || (!settled && (!host.IsAlive || !host.InShip))) return;
            // A newer committed transaction supersedes any older retry.
            _pendingCheckpoint=null;
            try
            {
                var state=new Camp
                {
                    version=1, slot=_slot,
                    hostHealth=settled ? host.SettledShopHealth(returning && !Run.RunFailed) : host.ShopHealth,
                    economy=settled ? Run.CaptureSettledShop() : Run.CaptureShop()
                };
                var json=JsonUtility.ToJson(state);
                var bytes=Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Envelope { json=json,digest=Digest(json) }));
                PersistCheckpoint(bytes, false);
            }
            catch (Exception error)
            {
                ReportSaveError(error);
            }
        }

        // Retry only the exact shop snapshot. The crew may be in the field now.
        private void RetryCheckpoint(float elapsed)
        {
            if (_pendingCheckpoint==null || _slotLock==null || !NetworkServer.active) return;
            _retryAfter-=elapsed;
            if (_retryAfter<=0) PersistCheckpoint(_pendingCheckpoint, true);
        }

        private void PersistCheckpoint(byte[] bytes, bool retry)
        {
            try
            {
                var temp=_campPath+".tmp";
                using (var file=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None))
                {
                    file.Write(bytes,0,bytes.Length);
                    file.Flush(true);
                }
                ReadCamp(temp,_slot);
                if (File.Exists(_campPath)) File.Replace(temp,_campPath,_campPath+".bak");
                else File.Move(temp,_campPath);
                _pendingCheckpoint=null;
                SaveError=null;
            }
            catch (Exception error)
            {
                _pendingCheckpoint=bytes;
                _retryAfter=retry ? 30f : 5f;
                if (!retry) ReportSaveError(error);
            }
        }

        private void ReportSaveError(Exception error)
        {
            SaveError=_pendingCheckpoint!=null ? "Save failed. Retrying. Keep the session open." : "Save failed. Check disk space and permissions.";
            Debug.LogError(SaveError+" "+error.Message);
        }
    }

    public sealed partial class PrototypePlayer
    {
        internal float ShopHealth => health;
        // Match PrepareForNight(false, returning) without moving or reviving the actor early.
        internal float SettledShopHealth(bool returning) => returning && health <= 0 ? RecoveryHealth : 100;
        internal void LoadHostHealth(float value)
        {
            if (isServer && InShip && connectionToClient==NetworkServer.localConnection)
                health=value;
        }
    }
}
