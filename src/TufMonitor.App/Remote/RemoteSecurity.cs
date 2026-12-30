using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using TufMonitor.Services;

namespace TufMonitor.Remote
{
    public static class RemoteCrypto
    {
        // Sans 0/O, 1/I/L : saisie manuelle possible sans ambiguïté.
        private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

        public static string RandomCode(int length)
        {
            var result = new StringBuilder(length);
            using (var random = RandomNumberGenerator.Create())
            {
                var one = new byte[1];
                while (result.Length < length)
                {
                    random.GetBytes(one);
                    if (one[0] < 248) result.Append(Alphabet[one[0] % 31]); // 248 = 8 × 31 : tirage non biaisé
                }
            }
            return result.ToString();
        }

        public static string Hex(byte[] data)
        {
            var s = new StringBuilder(data.Length * 2);
            foreach (byte b in data) s.Append(b.ToString("x2"));
            return s.ToString();
        }

        public static string Sha256(byte[] data) { using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(data)); }

        public static string Hmac(string key, string message)
        {
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key))) return Hex(hmac.ComputeHash(Encoding.UTF8.GetBytes(message)));
        }

        public static bool SameText(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }

    public sealed class PairedDevice
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public DateTime PairedAt { get; set; }
        public DateTime LastSeen { get; set; }
        /// <summary>Clé chiffrée par DPAPI : lisible uniquement par ce compte Windows, sur ce PC.</summary>
        public string ProtectedKey { get; set; }
    }

    public sealed class DeviceStore
    {
        public sealed class DeviceFile { public List<PairedDevice> Devices { get; set; } }
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("TUFMonitor.Remote.v1");
        private readonly object _gate = new object();
        private readonly string _path;
        private readonly List<PairedDevice> _devices;
        private readonly Dictionary<string, string> _keys = new Dictionary<string, string>();

        public DeviceStore(string path = null)
        {
            _path = path ?? Path.Combine(ConfigStore.DataFolder, "devices.json");
            _devices = JsonStore.Load<DeviceFile>(_path).Devices ?? new List<PairedDevice>();
        }

        public PairedDevice[] All() { lock (_gate) return _devices.ToArray(); }

        public string KeyOf(string id)
        {
            lock (_gate)
            {
                string key;
                if (_keys.TryGetValue(id ?? string.Empty, out key)) return key;
                PairedDevice d = _devices.FirstOrDefault(x => x.Id == id);
                if (d == null) return null;
                try { key = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(d.ProtectedKey), Entropy, DataProtectionScope.CurrentUser)); }
                catch (Exception ex) { AppLog.Error("Clé d'appareil illisible", ex); return null; }
                return _keys[id] = key;
            }
        }

        public void Add(string id, string name, string key, DateTime now)
        {
            lock (_gate)
            {
                _devices.Add(new PairedDevice
                {
                    Id = id, Name = name, PairedAt = now, LastSeen = now,
                    ProtectedKey = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key), Entropy, DataProtectionScope.CurrentUser))
                });
                _keys[id] = key;
                Save();
            }
        }

        public void Seen(string id, DateTime now)
        {
            lock (_gate)
            {
                PairedDevice d = _devices.FirstOrDefault(x => x.Id == id);
                if (d == null) return;
                bool persist = now - d.LastSeen > TimeSpan.FromHours(1);
                d.LastSeen = now;
                if (persist) Save();
            }
        }

        public void Remove(string id) { lock (_gate) { _devices.RemoveAll(d => d.Id == id); _keys.Remove(id); Save(); } }
        private void Save() { JsonStore.Save(_path, new DeviceFile { Devices = _devices }); }
    }

    /// <summary>
    /// Association et authentification. Le code d'association passe par le QR code ou la saisie manuelle, jamais par le réseau.
    /// Chaque requête est signée (HMAC-SHA256), datée et porte un numéro unique : ni falsification, ni rejeu.
    /// </summary>
    public sealed class RemoteSecurity
    {
        public static readonly TimeSpan PairingLifetime = TimeSpan.FromMinutes(5);
        public const long ClockToleranceMs = 60000;
        private readonly object _gate = new object();
        private readonly DeviceStore _devices;
        private readonly Func<DateTime> _utcNow;
        private readonly Dictionary<string, DateTime> _nonces = new Dictionary<string, DateTime>();
        private readonly Dictionary<string, Queue<DateTime>> _failures = new Dictionary<string, Queue<DateTime>>();
        private string _pairingCode;
        private DateTime _pairingExpires;
        private int _pairingFailures;

        public RemoteSecurity(DeviceStore devices, Func<DateTime> utcNow = null) { _devices = devices; _utcNow = utcNow ?? (() => DateTime.UtcNow); }

        public static long Milliseconds(DateTime utc) { return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }
        public long ServerTime { get { return Milliseconds(_utcNow()); } }

        public string BeginPairing()
        {
            lock (_gate)
            {
                _pairingCode = RemoteCrypto.RandomCode(16); // ≈ 79 bits
                _pairingExpires = _utcNow() + PairingLifetime;
                _pairingFailures = 0;
                return _pairingCode;
            }
        }

        public void CancelPairing() { lock (_gate) _pairingCode = null; }
        public bool PairingActive { get { lock (_gate) return _pairingCode != null && _utcNow() < _pairingExpires; } }

        /// <summary>Retourne (identifiant, numéro serveur, preuve serveur), ou null si l'association est refusée.</summary>
        public string[] Pair(string clientNonce, string name, string proof)
        {
            lock (_gate)
            {
                if (!PairingActive || clientNonce == null || clientNonce.Length < 16 || clientNonce.Length > 64) return null;
                name = CleanName(name);
                if (!RemoteCrypto.SameText(proof, RemoteCrypto.Hmac(_pairingCode, "pair\n" + clientNonce)))
                {
                    if (++_pairingFailures >= 5) _pairingCode = null;
                    return null;
                }
                string serverNonce = RemoteCrypto.RandomCode(24), id = RemoteCrypto.RandomCode(10);
                string key = RemoteCrypto.Hmac(_pairingCode, "key\n" + clientNonce + "\n" + serverNonce);
                _pairingCode = null; // usage unique
                _devices.Add(id, name, key, _utcNow().ToLocalTime());
                return new[] { id, serverNonce, RemoteCrypto.Hmac(key, "paired\n" + id) };
            }
        }

        private static string CleanName(string name)
        {
            string clean = new string((name ?? string.Empty).Where(c => char.IsLetterOrDigit(c) || " -_.'".IndexOf(c) >= 0).Take(40).ToArray()).Trim();
            return clean.Length == 0 ? "iPhone" : clean;
        }

        public static string CanonicalRequest(string method, string path, string time, string nonce, byte[] body)
        {
            return method + "\n" + path + "\n" + time + "\n" + nonce + "\n" + RemoteCrypto.Sha256(body ?? new byte[0]);
        }

        /// <summary>Vérifie la requête. Retourne la clé de l'appareil, ou null.</summary>
        public string Authenticate(string device, string time, string nonce, string signature, string method, string path, byte[] body)
        {
            lock (_gate)
            {
                long sent;
                DateTime now = _utcNow();
                if (string.IsNullOrEmpty(device) || nonce == null || nonce.Length < 12 || nonce.Length > 64 || !long.TryParse(time, out sent)) return null;
                if (Math.Abs(Milliseconds(now) - sent) > ClockToleranceMs) return null;
                string key = _devices.KeyOf(device);
                if (key == null || !RemoteCrypto.SameText(signature, RemoteCrypto.Hmac(key, CanonicalRequest(method, path, time, nonce, body)))) return null;
                foreach (string old in _nonces.Where(p => p.Value < now).Select(p => p.Key).ToArray()) _nonces.Remove(old);
                string unique = device + ":" + nonce;
                if (_nonces.ContainsKey(unique)) return null;
                _nonces[unique] = now.AddMilliseconds(2 * ClockToleranceMs);
                _devices.Seen(device, now.ToLocalTime());
                return key;
            }
        }

        /// <summary>Limite les échecs : 20 par minute et par adresse.</summary>
        public bool IsBlocked(string address, bool addFailure)
        {
            lock (_gate)
            {
                Queue<DateTime> queue;
                if (!_failures.TryGetValue(address, out queue))
                {
                    if (!addFailure) return false;
                    if (_failures.Count > 200) _failures.Clear();
                    _failures[address] = queue = new Queue<DateTime>();
                }
                DateTime now = _utcNow();
                while (queue.Count > 0 && now - queue.Peek() > TimeSpan.FromMinutes(1)) queue.Dequeue();
                if (addFailure) queue.Enqueue(now);
                return queue.Count >= 20;
            }
        }
    }

    public static class LocalNetwork
    {
        public static bool IsPrivate(IPAddress address)
        {
            if (IPAddress.IsLoopback(address)) return true;
            byte[] b = address.GetAddressBytes();
            return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168));
        }

        public static bool SameSubnet(IPAddress a, IPAddress b, IPAddress mask)
        {
            byte[] x = a.GetAddressBytes(), y = b.GetAddressBytes(), m = mask.GetAddressBytes();
            if (x.Length != 4 || y.Length != 4 || m.Length != 4 || m.All(v => v == 0)) return false;
            for (int i = 0; i < 4; i++) if ((x[i] & m[i]) != (y[i] & m[i])) return false;
            return true;
        }

        private static IEnumerable<UnicastIPAddressInformation> Interfaces()
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .OrderByDescending(n => n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork && IsPrivate(u.Address));
        }

        /// <summary>Adresses privées du PC, l'interface reliée à une passerelle en premier.</summary>
        public static List<IPAddress> Addresses() { return Interfaces().Select(u => u.Address).ToList(); }

        /// <summary>N'accepte que la boucle locale et les appareils du même sous-réseau privé.</summary>
        public static bool IsAllowedPeer(IPAddress remote)
        {
            if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
            if (IPAddress.IsLoopback(remote)) return true;
            return IsPrivate(remote) && Interfaces().Any(u => SameSubnet(u.Address, remote, u.IPv4Mask));
        }
    }
}
