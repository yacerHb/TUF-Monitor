using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using TufMonitor.Remote;
using TufMonitor.Services;

namespace TufMonitor.Tests
{
    public sealed class RemoteTests
    {
        private sealed class FakeBackend : IRemoteBackend
        {
            public readonly List<string> Calls = new List<string>();
            public RemoteStatus Status() { return new RemoteStatus { pc = "TEST", cpu = 12.5, cpuTemp = null, power = true }; }
            public RemoteSeries History() { return new RemoteSeries { cpu = new List<double?> { 1, null, 3 } }; }
            public string Execute(string action, string value)
            {
                Calls.Add(action + "=" + value);
                if (action == "bad") throw new ArgumentException("Refus de test");
                return "ok";
            }
        }

        private sealed class Rig : IDisposable
        {
            public DateTime Now = new DateTime(2026, 12, 30, 20, 0, 0, DateTimeKind.Utc);
            public readonly string Folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            public readonly FakeBackend Backend = new FakeBackend();
            public readonly DeviceStore Devices;
            public readonly RemoteSecurity Security;
            public readonly RemoteApi Api;
            public string Id, Key;
            private int _nonce;

            public Rig()
            {
                Devices = new DeviceStore(Path.Combine(Folder, "devices.json"));
                Security = new RemoteSecurity(Devices, () => Now);
                Api = new RemoteApi(Security, Backend, h => h == "pc:8765");
            }

            public HttpResponse Pair(string code)
            {
                const string nonce = "0123456789abcdef0123";
                string body = JsonStore.Serialize(new PairRequest { nonce = nonce, name = "iPhone <script>", proof = RemoteCrypto.Hmac(code, "pair\n" + nonce) });
                HttpResponse r = Api.Handle(Plain("POST", "/api/pair", body));
                if (r.Status == 200)
                {
                    var reply = JsonStore.Deserialize<PairReply>(Encoding.UTF8.GetString(r.Body));
                    Id = reply.id;
                    Key = RemoteCrypto.Hmac(code, "key\n" + nonce + "\n" + reply.nonce);
                    Assert.Equal(RemoteCrypto.Hmac(Key, "paired\n" + Id), reply.proof);
                }
                return r;
            }

            public static HttpRequest Plain(string method, string path, string body)
            {
                var r = new HttpRequest { Method = method, Path = path, Body = Encoding.UTF8.GetBytes(body ?? ""), Peer = "192.168.1.9" };
                r.Headers["Host"] = "pc:8765";
                return r;
            }

            public HttpRequest Signed(string method, string path, string body = "")
            {
                HttpRequest r = Plain(method, path, body);
                string time = RemoteSecurity.Milliseconds(Now).ToString(), nonce = "nonce-0000000" + _nonce++;
                r.Headers["X-TUF-Device"] = Id;
                r.Headers["X-TUF-Time"] = time;
                r.Headers["X-TUF-Nonce"] = nonce;
                r.Headers["X-TUF-Sign"] = RemoteCrypto.Hmac(Key, RemoteSecurity.CanonicalRequest(method, path, time, nonce, r.Body));
                return r;
            }

            public RemoteReply Command(string action, string value, string confirm = null)
            {
                HttpResponse r = Api.Handle(Signed("POST", "/api/command", JsonStore.Serialize(new RemoteCommand { action = action, value = value, confirm = confirm })));
                Assert.Equal(200, r.Status);
                return JsonStore.Deserialize<RemoteReply>(Encoding.UTF8.GetString(r.Body));
            }

            public void Dispose() { try { Directory.Delete(Folder, true); } catch { } }
        }

        [Test]
        public void Pairing_IsSingleUseExpiresAndNeverStoresPlainKey()
        {
            using (var rig = new Rig())
            {
                Assert.Equal(401, rig.Pair("ABCDEFGHJKMNPQRS").Status);
                string code = rig.Security.BeginPairing();
                Assert.Equal(16, code.Length);
                Assert.Equal(200, rig.Pair(code).Status);
                Assert.Equal(401, rig.Pair(code).Status, "Le code ne doit servir qu'une fois.");
                string file = File.ReadAllText(Path.Combine(rig.Folder, "devices.json"));
                Assert.DoesNotContain(rig.Key, file);
                Assert.DoesNotContain("<", file);
                Assert.Equal(rig.Key, new DeviceStore(Path.Combine(rig.Folder, "devices.json")).KeyOf(rig.Id));
                code = rig.Security.BeginPairing();
                rig.Now = rig.Now.AddMinutes(6);
                Assert.Equal(401, rig.Pair(code).Status);
            }
        }

        [Test]
        public void Pairing_CodeDiesAfterFiveFailures()
        {
            using (var rig = new Rig())
            {
                string code = rig.Security.BeginPairing();
                for (int i = 0; i < 5; i++) Assert.Equal(401, rig.Pair("ZZZZZZZZZZZZZZZZ").Status);
                Assert.False(rig.Security.PairingActive);
                Assert.Equal(401, rig.Pair(code).Status);
            }
        }

        [Test]
        public void SignedRequests_WorkAndResponsesAreAuthenticated()
        {
            using (var rig = new Rig())
            {
                rig.Pair(rig.Security.BeginPairing());
                HttpRequest request = rig.Signed("GET", "/api/status");
                HttpResponse r = rig.Api.Handle(request);
                Assert.Equal(200, r.Status);
                string json = Encoding.UTF8.GetString(r.Body);
                Assert.Contains("\"cpu\":12.5", json);
                Assert.Contains("\"cpuTemp\":null", json, "Un capteur absent doit rester null.");
                Assert.Equal(RemoteCrypto.Hmac(rig.Key, request.Header("X-TUF-Nonce") + "\n" + RemoteCrypto.Sha256(r.Body)), r.Headers["X-TUF-Sign"]);
            }
        }

        [Test]
        public void ReplayTamperingClockSkewAndRevocation_AreRejected()
        {
            using (var rig = new Rig())
            {
                rig.Pair(rig.Security.BeginPairing());
                HttpRequest original = rig.Signed("GET", "/api/status");
                Assert.Equal(200, rig.Api.Handle(original).Status);
                Assert.Equal(401, rig.Api.Handle(original).Status, "Rejeu accepté.");
                HttpRequest tampered = rig.Signed("POST", "/api/command", "{\"action\":\"volume\",\"value\":\"10\"}");
                tampered.Body = Encoding.UTF8.GetBytes("{\"action\":\"volume\",\"value\":\"99\"}");
                Assert.Equal(401, rig.Api.Handle(tampered).Status);
                HttpRequest old = rig.Signed("GET", "/api/status");
                rig.Now = rig.Now.AddSeconds(90);
                Assert.Equal(401, rig.Api.Handle(old).Status);
                rig.Devices.Remove(rig.Id);
                Assert.Equal(401, rig.Api.Handle(rig.Signed("GET", "/api/status")).Status);
                Assert.Empty(rig.Backend.Calls);
            }
        }

        [Test]
        public void UnauthenticatedCallsAreRefusedThenBlocked()
        {
            using (var rig = new Rig())
            {
                for (int i = 0; i < 20; i++) Assert.Equal(401, rig.Api.Handle(Rig.Plain("GET", "/api/status", null)).Status);
                Assert.Equal(429, rig.Api.Handle(Rig.Plain("GET", "/api/status", null)).Status);
                HttpRequest foreign = Rig.Plain("GET", "/", null);
                foreign.Headers["Host"] = "attaquant.example";
                Assert.Equal(403, rig.Api.Handle(foreign).Status);
            }
        }

        [Test]
        public void PowerCommands_NeedTwoSignedRequests()
        {
            using (var rig = new Rig())
            {
                rig.Pair(rig.Security.BeginPairing());
                foreach (string action in new[] { "sleep", "restart", "shutdown" })
                {
                    RemoteReply first = rig.Command("power", action);
                    Assert.False(first.ok);
                    Assert.NotNull(first.confirm);
                    Assert.False(rig.Command("power", action, "FAUXJETON0000000").ok);
                }
                Assert.Empty(rig.Backend.Calls);
                RemoteReply sleep = rig.Command("power", "sleep");
                Assert.False(rig.Command("power", "shutdown", sleep.confirm).ok, "Un jeton de veille ne doit pas arrêter le PC.");
                RemoteReply again = rig.Command("power", "shutdown");
                Assert.True(rig.Command("power", "shutdown", again.confirm).ok);
                Assert.SequenceEqual(new[] { "power=shutdown" }, rig.Backend.Calls);
                Assert.True(rig.Command("power", "lock").ok);
                Assert.Contains("Refus de test", rig.Command("bad", "x").message);
            }
        }

        [Test]
        public void NetworkScope_AcceptsOnlySamePrivateSubnet()
        {
            Func<string, IPAddress> ip = IPAddress.Parse;
            Assert.True(LocalNetwork.IsPrivate(ip("192.168.1.20")));
            Assert.True(LocalNetwork.IsPrivate(ip("172.20.10.2")));
            Assert.False(LocalNetwork.IsPrivate(ip("172.32.0.1")));
            Assert.False(LocalNetwork.IsPrivate(ip("8.8.8.8")));
            Assert.True(LocalNetwork.SameSubnet(ip("192.168.1.2"), ip("192.168.1.200"), ip("255.255.255.0")));
            Assert.False(LocalNetwork.SameSubnet(ip("192.168.1.2"), ip("192.168.2.2"), ip("255.255.255.0")));
            Assert.False(LocalNetwork.IsAllowedPeer(ip("8.8.8.8")));
            Assert.True(RemoteService.HostAllowed("127.0.0.1:8765", 8765));
            Assert.True(RemoteService.HostAllowed(Environment.MachineName + ".local:8765", 8765));
            Assert.False(RemoteService.HostAllowed("evil.example:8765", 8765));
        }

        [Test]
        public void Backend_ValidatesRanges()
        {
            Assert.Equal(50, AppRemoteBackend.Number("50", 0, 100));
            foreach (string bad in new[] { "101", "-1", "abc", "", null, "5;calc" }) Assert.Throws<ArgumentException>(() => AppRemoteBackend.Number(bad, 0, 100));
        }

        private static string Send(int port, string raw)
        {
            using (var client = new TcpClient("127.0.0.1", port))
            {
                client.ReceiveTimeout = 12000;
                byte[] data = Encoding.ASCII.GetBytes(raw);
                client.GetStream().Write(data, 0, data.Length);
                try { return new StreamReader(client.GetStream(), Encoding.UTF8).ReadToEnd(); } catch (IOException) { return string.Empty; }
            }
        }

        [Test]
        public void HttpServer_ServesPageAndRejectsMalformedRequests()
        {
            using (var rig = new Rig())
            using (var server = new HttpServer(IPAddress.Loopback, 0, a => true, rig.Api.Handle))
            {
                string page = Send(server.Port, "GET / HTTP/1.1\r\nHost: pc:8765\r\n\r\n");
                Assert.Contains("HTTP/1.1 200 OK", page);
                Assert.Contains("TUF CONTROL", page);
                Assert.Contains("frame-ancestors 'none'", page);
                Assert.Contains("400", Send(server.Port, "GET http://x HTTP/1.1\r\n\r\n").Split('\r')[0]);
                Assert.Contains("400", Send(server.Port, "POST /api/pair HTTP/1.1\r\nHost: pc:8765\r\nContent-Length: 999999\r\n\r\n").Split('\r')[0]);
                Assert.Contains("400", Send(server.Port, "GET / HTTP/1.1\r\nX: " + new string('a', 9000) + "\r\n\r\n").Split('\r')[0]);
            }
            using (var rig = new Rig())
            using (var server = new HttpServer(IPAddress.Loopback, 0, a => false, rig.Api.Handle))
                Assert.Equal(string.Empty, Send(server.Port, "GET / HTTP/1.1\r\nHost: pc:8765\r\n\r\n"));
        }

        [Test]
        public void QrCode_HasExpectedStructure()
        {
            QrCode q = QrCode.Encode("http://192.168.1.23:8765/#p=ABCDEFGHJKMNPQRS");
            Assert.Equal(q.Version * 4 + 17, q.Size);
            foreach (var corner in new[] { new[] { 0, 0 }, new[] { q.Size - 7, 0 }, new[] { 0, q.Size - 7 } })
            {
                Assert.True(q[corner[0], corner[1]] && q[corner[0] + 3, corner[1] + 3] && q[corner[0] + 6, corner[1] + 6]);
                Assert.False(q[corner[0] + 1, corner[1] + 1]);
            }
            Assert.Throws<ArgumentException>(() => QrCode.Encode(new string('x', 400)));
        }
    }
}
