using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using TufMonitor.Services;

namespace TufMonitor.Remote
{
    // Noms en minuscules : ils forment directement le JSON lu par la page mobile.
    public sealed class RemoteStatus
    {
        public string pc { get; set; }
        public double? cpu { get; set; }
        public double? cpuTemp { get; set; }
        public double? gpu { get; set; }
        public double? gpuTemp { get; set; }
        public double? ram { get; set; }
        public double? ramUsed { get; set; }
        public double? ramTotal { get; set; }
        public double? disk { get; set; }
        public double? diskUsed { get; set; }
        public int? battery { get; set; }
        public bool? ac { get; set; }
        public bool? charging { get; set; }
        public int? volume { get; set; }
        public bool? muted { get; set; }
        public int? brightness { get; set; }
        public int? profile { get; set; }
        public int? keyboard { get; set; }
        public string game { get; set; }
        public double? fps { get; set; }
        public bool power { get; set; }
        public List<RemoteItem> apps { get; set; }
        public List<RemoteItem> games { get; set; }
        public List<RemoteItem> scenes { get; set; }
    }

    public sealed class RemoteItem { public string id { get; set; } public string name { get; set; } }
    public sealed class RemoteSeries
    {
        public List<double?> cpu { get; set; }
        public List<double?> gpu { get; set; }
        public List<double?> ram { get; set; }
        public List<double?> cpuTemp { get; set; }
        public List<double?> gpuTemp { get; set; }
        public int seconds { get; set; }
    }
    public sealed class RemoteCommand { public string action { get; set; } public string value { get; set; } public string confirm { get; set; } }
    public sealed class RemoteReply { public bool ok { get; set; } public string message { get; set; } public string confirm { get; set; } }
    public sealed class PairRequest { public string nonce { get; set; } public string name { get; set; } public string proof { get; set; } }
    public sealed class PairReply { public string id { get; set; } public string nonce { get; set; } public string proof { get; set; } }
    public sealed class HelloReply { public string app { get; set; } public long time { get; set; } public bool pairing { get; set; } }

    public interface IRemoteBackend
    {
        RemoteStatus Status();
        RemoteSeries History();
        /// <summary>Exécute une commande déjà authentifiée. Lève une exception au message lisible en cas de refus.</summary>
        string Execute(string action, string value);
    }

    public sealed class RemoteApi
    {
        private static readonly string[] NeedConfirmation = { "sleep", "restart", "shutdown" };
        private readonly RemoteSecurity _security;
        private readonly IRemoteBackend _backend;
        private readonly Func<string, bool> _hostAllowed;
        private readonly Dictionary<string, Tuple<string, string, DateTime>> _pending = new Dictionary<string, Tuple<string, string, DateTime>>();
        private readonly byte[] _page, _icon;
        public event Action<string> Activity;

        public RemoteApi(RemoteSecurity security, IRemoteBackend backend, Func<string, bool> hostAllowed)
        {
            _security = security;
            _backend = backend;
            _hostAllowed = hostAllowed;
            _page = Translate(Resource("remote.html"));
            _icon = Resource("remote-icon.png");
        }

        private static byte[] Resource(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TufMonitor." + name))
            {
                if (s == null) return new byte[0];
                var memory = new MemoryStream();
                s.CopyTo(memory);
                return memory.ToArray();
            }
        }

        /// <summary>Même table que l'interface du PC : textes « >…< » du HTML et chaînes « '…' » du script.</summary>
        public static byte[] Translate(byte[] page)
        {
            if (!L.English) return page;
            var html = new StringBuilder(Encoding.UTF8.GetString(page)).Replace("lang=\"fr\"", "lang=\"en\"");
            foreach (var pair in L.LoadTable().OrderByDescending(p => p.Key.Length))
            {
                if (pair.Key == pair.Value || pair.Key.IndexOf('<') >= 0) continue;
                html.Replace(">" + pair.Key + "<", ">" + pair.Value + "<");
                if (pair.Key.IndexOf('\'') >= 0) continue;
                string value = pair.Value.Replace("'", "\\'");
                foreach (string pad in new[] { "", " " })
                    foreach (string end in new[] { "", " " }) html.Replace("'" + pad + pair.Key + end + "'", "'" + pad + value + end + "'");
            }
            return Encoding.UTF8.GetBytes(html.ToString());
        }

        private void Log(string text) { Action<string> handler = Activity; if (handler != null) handler(text); }
        private static HttpResponse Error(int status, string message) { return HttpResponse.Text(status, JsonStore.Serialize(new RemoteReply { message = message })); }

        public HttpResponse Handle(HttpRequest r)
        {
            // Un nom d'hôte étranger signale une attaque par réassociation DNS.
            if (!_hostAllowed(r.Header("Host"))) return Error(403, L.T("Adresse non reconnue."));
            if (r.Method == "GET" && (r.Path == "/" || r.Path == "/index.html")) return new HttpResponse { ContentType = "text/html; charset=utf-8", Body = _page };
            if (r.Method == "GET" && (r.Path == "/icon.png" || r.Path.StartsWith("/apple-touch-icon", StringComparison.Ordinal))) return new HttpResponse { ContentType = "image/png", Body = _icon };
            if (r.Method == "GET" && r.Path == "/api/hello")
                return HttpResponse.Text(200, JsonStore.Serialize(new HelloReply { app = "TUF Monitor", time = _security.ServerTime, pairing = _security.PairingActive }));
            if (_security.IsBlocked(r.Peer, false)) return Error(429, L.T("Trop d'essais. Réessayez dans une minute."));
            if (r.Method == "POST" && r.Path == "/api/pair") return Pair(r);

            string key = _security.Authenticate(r.Header("X-TUF-Device"), r.Header("X-TUF-Time"), r.Header("X-TUF-Nonce"), r.Header("X-TUF-Sign"), r.Method, r.Path, r.Body);
            if (key == null) { _security.IsBlocked(r.Peer, true); return Error(401, L.T("Appareil non associé.")); }

            HttpResponse response;
            if (r.Method == "GET" && r.Path == "/api/status") response = HttpResponse.Text(200, JsonStore.Serialize(_backend.Status()));
            else if (r.Method == "GET" && r.Path == "/api/history") response = HttpResponse.Text(200, JsonStore.Serialize(_backend.History()));
            else if (r.Method == "POST" && r.Path == "/api/command") response = Command(r);
            else response = Error(404, "Inconnu.");
            // Le téléphone vérifie que la réponse vient bien du PC associé.
            response.Headers["X-TUF-Sign"] = RemoteCrypto.Hmac(key, r.Header("X-TUF-Nonce") + "\n" + RemoteCrypto.Sha256(response.Body));
            return response;
        }

        private HttpResponse Pair(HttpRequest r)
        {
            PairRequest p;
            try { p = JsonStore.Deserialize<PairRequest>(Encoding.UTF8.GetString(r.Body)); } catch { return Error(400, L.T("Requête invalide.")); }
            string[] result = p == null ? null : _security.Pair(p.nonce, p.name, p.proof);
            if (result == null)
            {
                _security.IsBlocked(r.Peer, true);
                Log("Association refusée depuis " + r.Peer);
                return Error(401, L.T("Code invalide ou expiré. Affichez un nouveau code sur le PC."));
            }
            Log("Appareil associé depuis " + r.Peer);
            return HttpResponse.Text(200, JsonStore.Serialize(new PairReply { id = result[0], nonce = result[1], proof = result[2] }));
        }

        private HttpResponse Command(HttpRequest r)
        {
            RemoteCommand c;
            try { c = JsonStore.Deserialize<RemoteCommand>(Encoding.UTF8.GetString(r.Body)); } catch { c = null; }
            if (c == null || string.IsNullOrEmpty(c.action)) return Error(400, L.T("Commande invalide."));
            string device = r.Header("X-TUF-Device");
            if (c.action == "power" && NeedConfirmation.Contains(c.value))
            {
                // Deux requêtes signées sont nécessaires ; le jeton expire en 20 secondes.
                lock (_pending)
                {
                    Tuple<string, string, DateTime> expected;
                    bool confirmed = c.confirm != null && _pending.TryGetValue(device, out expected) && RemoteCrypto.SameText(expected.Item1, c.confirm)
                        && expected.Item2 == c.value && DateTime.UtcNow < expected.Item3;
                    _pending.Remove(device);
                    if (!confirmed)
                    {
                        string token = RemoteCrypto.RandomCode(16);
                        _pending[device] = Tuple.Create(token, c.value, DateTime.UtcNow.AddSeconds(20));
                        return HttpResponse.Text(200, JsonStore.Serialize(new RemoteReply { ok = false, message = L.T("Confirmation requise."), confirm = token }));
                    }
                }
            }
            try
            {
                string message = _backend.Execute(c.action, c.value);
                Log(message);
                return HttpResponse.Text(200, JsonStore.Serialize(new RemoteReply { ok = true, message = message }));
            }
            catch (Exception ex)
            {
                Log("Refusé : " + ex.Message);
                return HttpResponse.Text(200, JsonStore.Serialize(new RemoteReply { ok = false, message = ex.Message }));
            }
        }
    }
}
