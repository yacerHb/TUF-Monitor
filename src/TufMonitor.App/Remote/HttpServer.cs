using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using TufMonitor.Services;

namespace TufMonitor.Remote
{
    public sealed class HttpRequest
    {
        public string Method, Path;
        public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public byte[] Body = new byte[0];
        public string Peer;
        public string Header(string name) { string v; return Headers.TryGetValue(name, out v) ? v : null; }
    }

    public sealed class HttpResponse
    {
        public int Status = 200;
        public string ContentType = "application/json; charset=utf-8";
        public byte[] Body = new byte[0];
        public Dictionary<string, string> Headers = new Dictionary<string, string>();
        public static HttpResponse Text(int status, string json) { return new HttpResponse { Status = status, Body = Encoding.UTF8.GetBytes(json) }; }
    }

    /// <summary>
    /// Serveur HTTP/1.1 minimal sur TcpListener. HttpListener exigerait des droits administrateur pour écouter hors boucle locale.
    /// Tailles, délais et nombre de connexions sont bornés ; une connexion traite une requête.
    /// </summary>
    public sealed class HttpServer : IDisposable
    {
        private const int MaxHeader = 8192, MaxBody = 8192, MaxConnections = 16;
        private readonly TcpListener _listener;
        private readonly Func<HttpRequest, HttpResponse> _handler;
        private readonly Func<IPAddress, bool> _allowPeer;
        private volatile bool _stopped;
        private int _connections;
        public int Port { get; private set; }

        public HttpServer(IPAddress address, int port, Func<IPAddress, bool> allowPeer, Func<HttpRequest, HttpResponse> handler)
        {
            _handler = handler;
            _allowPeer = allowPeer;
            _listener = new TcpListener(address, port);
            _listener.Server.ExclusiveAddressUse = true;
            _listener.Start(MaxConnections);
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            new Thread(AcceptLoop) { IsBackground = true, Name = "Remote HTTP" }.Start();
        }

        private void AcceptLoop()
        {
            while (!_stopped)
            {
                TcpClient client;
                try { client = _listener.AcceptTcpClient(); }
                catch { if (_stopped) return; Thread.Sleep(200); continue; }
                if (Interlocked.Increment(ref _connections) > MaxConnections) { Interlocked.Decrement(ref _connections); client.Close(); continue; }
                ThreadPool.QueueUserWorkItem(s =>
                {
                    try { Serve(client); }
                    catch (IOException) { }
                    catch (Exception ex) { AppLog.Error("Serveur local", ex); }
                    finally { client.Close(); Interlocked.Decrement(ref _connections); }
                });
            }
        }

        private void Serve(TcpClient client)
        {
            var peer = ((IPEndPoint)client.Client.RemoteEndPoint).Address;
            if (!_allowPeer(peer)) return; // aucune réponse hors du réseau local
            client.ReceiveTimeout = client.SendTimeout = 5000;
            using (NetworkStream stream = client.GetStream())
            {
                HttpResponse response;
                HttpRequest request = null;
                try
                {
                    request = Read(stream);
                    if (request == null) return;
                    request.Peer = peer.ToString();
                    response = _handler(request);
                }
                catch (InvalidDataException) { response = HttpResponse.Text(400, "{\"error\":\"requête invalide\"}"); }
                Write(stream, response, request != null && request.Method == "HEAD");
                // Vider ce qui reste avant de fermer : sinon Windows envoie un RST et le client perd la réponse.
                client.Client.Shutdown(SocketShutdown.Send);
                client.ReceiveTimeout = 500;
                var rest = new byte[4096];
                for (int i = 0; i < 16; i++) try { if (stream.Read(rest, 0, rest.Length) <= 0) break; } catch (IOException) { break; }
            }
        }

        public static HttpRequest Read(Stream stream)
        {
            var buffer = new byte[MaxHeader];
            int used = 0, end = -1;
            DateTime deadline = DateTime.UtcNow.AddSeconds(8);
            while (end < 0)
            {
                if (used == buffer.Length || DateTime.UtcNow > deadline) throw new InvalidDataException();
                int n = stream.Read(buffer, used, buffer.Length - used);
                if (n <= 0) { if (used == 0) return null; throw new InvalidDataException(); }
                int from = Math.Max(0, used - 3);
                used += n;
                for (int i = from; i + 3 < used; i++)
                    if (buffer[i] == 13 && buffer[i + 1] == 10 && buffer[i + 2] == 13 && buffer[i + 3] == 10) { end = i; break; }
            }
            string[] lines = Encoding.ASCII.GetString(buffer, 0, end).Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] first = lines[0].Split(' ');
            if (first.Length != 3 || !first[2].StartsWith("HTTP/1.", StringComparison.Ordinal) || !first[1].StartsWith("/", StringComparison.Ordinal)) throw new InvalidDataException();
            var request = new HttpRequest { Method = first[0], Path = first[1] };
            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon <= 0) throw new InvalidDataException();
                request.Headers[lines[i].Substring(0, colon).Trim()] = lines[i].Substring(colon + 1).Trim();
            }
            if (request.Header("Transfer-Encoding") != null) throw new InvalidDataException();
            int length = 0;
            string declared = request.Header("Content-Length");
            if (declared != null && (!int.TryParse(declared, out length) || length < 0 || length > MaxBody)) throw new InvalidDataException();
            var body = new byte[length];
            int copied = Math.Min(length, used - end - 4);
            Array.Copy(buffer, end + 4, body, 0, copied);
            while (copied < length)
            {
                int n = stream.Read(body, copied, length - copied);
                if (n <= 0 || DateTime.UtcNow > deadline) throw new InvalidDataException();
                copied += n;
            }
            request.Body = body;
            return request;
        }

        private static void Write(Stream stream, HttpResponse r, bool headOnly)
        {
            string reason = r.Status == 200 ? "OK" : r.Status == 401 ? "Unauthorized" : r.Status == 404 ? "Not Found" : "Error";
            var head = new StringBuilder("HTTP/1.1 " + r.Status + " " + reason + "\r\n");
            head.Append("Content-Type: ").Append(r.ContentType).Append("\r\nContent-Length: ").Append(r.Body.Length)
                .Append("\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer\r\n")
                .Append("Content-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'\r\n");
            foreach (var h in r.Headers) head.Append(h.Key).Append(": ").Append(h.Value).Append("\r\n");
            byte[] bytes = Encoding.ASCII.GetBytes(head.Append("\r\n").ToString());
            stream.Write(bytes, 0, bytes.Length);
            if (!headOnly) stream.Write(r.Body, 0, r.Body.Length);
            stream.Flush();
        }

        public void Dispose() { _stopped = true; try { _listener.Stop(); } catch { } }
    }
}
