using System;
using System.IO;
using System.Net;
using System.Text;

namespace TufMonitor.Services
{
    public sealed class UpdateInfo { public Version Version; public string Url; public bool IsNewer; }

    /// <summary>
    /// Interroge GitHub Releases, uniquement à la demande ou si l'utilisateur active la vérification hebdomadaire.
    /// Rien n'est téléchargé ni exécuté : la page officielle s'ouvre dans le navigateur.
    /// </summary>
    public static class UpdateChecker
    {
        public const string Project = "https://github.com/yacerHb/TUF-Monitor/";
        private const string Api = "https://api.github.com/repos/yacerHb/TUF-Monitor/releases/latest";
        public sealed class Release { public string tag_name { get; set; } public string html_url { get; set; } public bool draft { get; set; } public bool prerelease { get; set; } }

        public static UpdateInfo Parse(string json, Version current)
        {
            Release r = JsonStore.Deserialize<Release>(json);
            Version version;
            if (r == null || r.draft || r.prerelease || !Version.TryParse((r.tag_name ?? string.Empty).TrimStart('v', 'V'), out version)) return null;
            // Une adresse étrangère au projet n'est jamais ouverte.
            string url = r.html_url != null && r.html_url.StartsWith(Project, StringComparison.OrdinalIgnoreCase) ? r.html_url : Project + "releases";
            return new UpdateInfo { Version = version, Url = url, IsNewer = Comparable(version) > Comparable(current) };
        }

        private static Version Comparable(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }

        /// <summary>Null si aucune version n'est encore publiée.</summary>
        public static UpdateInfo Check(Version current)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(Api);
            request.UserAgent = "TUF-Monitor/" + current.ToString(3);
            request.Accept = "application/vnd.github+json";
            request.Timeout = request.ReadWriteTimeout = 10000;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8)) return Parse(reader.ReadToEnd(), current);
            }
            catch (WebException ex)
            {
                var response = ex.Response as HttpWebResponse;
                if (response != null && response.StatusCode == HttpStatusCode.NotFound) return null;
                throw;
            }
        }
    }
}
