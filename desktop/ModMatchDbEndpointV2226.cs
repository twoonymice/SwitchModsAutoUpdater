// v2.2.26: collector endpoint comes from collector_endpoint.json in twoonymice/SwitchModsMatchDB, so it can change or be
// disabled without an app release. HTTPS only. Sharing UI and the one-time prompt are hidden while no endpoint is configured.
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;

namespace SwitchAutoUpdater
{
    public static partial class ModMatchDbV2225
    {
        public const string EndpointConfigUrlV2226 = "https://raw.githubusercontent.com/twoonymice/SwitchModsMatchDB/main/collector_endpoint.json";
        public static Func<string> EndpointHookForTestV2226;
        static string endpointCacheV2226;
        static bool endpointLoadedV2226;

        static string EndpointCachePathV2226 { get { return Path.Combine(StoreDir, "collector_endpoint.json"); } }

        // Returns the HTTPS submit URL, or "" when sharing is disabled or not configured.
        public static string ParseEndpointConfigV2226(string json)
        {
            if (string.IsNullOrEmpty(json)) return "";
            var en = Regex.Match(json, "\"enabled\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
            if (en.Success && en.Groups[1].Value.Equals("false", StringComparison.OrdinalIgnoreCase)) return "";
            var m = Regex.Match(json, "\"submitUrl\"\\s*:\\s*\"([^\"]*)\"");
            if (!m.Success) return "";
            string url = m.Groups[1].Value.Trim();
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != Uri.UriSchemeHttps) return "";
            return url;
        }

        public static string SubmitUrlV2226
        {
            get
            {
                if (EndpointHookForTestV2226 != null) return ParseEndpointConfigV2226(EndpointHookForTestV2226());
                lock (gate)
                {
                    if (!endpointLoadedV2226)
                    {
                        endpointLoadedV2226 = true;
                        try { endpointCacheV2226 = File.Exists(EndpointCachePathV2226) ? File.ReadAllText(EndpointCachePathV2226, Encoding.UTF8) : ""; }
                        catch { endpointCacheV2226 = ""; }
                    }
                    return ParseEndpointConfigV2226(endpointCacheV2226);
                }
            }
        }

        public static bool SharingAvailableV2226 { get { return !string.IsNullOrEmpty(SubmitUrlV2226); } }

        public static void RefreshEndpointV2226()
        {
            if (Program.SelfTestRunV1422 && DownloadHookForTest == null) return;
            try
            {
                string json = null;
                if (DownloadHookForTest != null)
                {
                    byte[] b = DownloadHookForTest(EndpointConfigUrlV2226);
                    if (b != null) json = Encoding.UTF8.GetString(b);
                }
                else
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    var req = (HttpWebRequest)WebRequest.Create(EndpointConfigUrlV2226);
                    req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                    req.Timeout = 10000;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                        json = sr.ReadToEnd();
                }
                if (json == null || json.Length > 16384 || json.IndexOf("submitUrl", StringComparison.Ordinal) < 0) return;
                string tmp = EndpointCachePathV2226 + ".tmp";
                File.WriteAllText(tmp, json, Encoding.UTF8);
                if (File.Exists(EndpointCachePathV2226)) File.Delete(EndpointCachePathV2226);
                File.Move(tmp, EndpointCachePathV2226);
                lock (gate) { endpointCacheV2226 = json; endpointLoadedV2226 = true; }
            }
            catch { }
        }

        // Startup: refresh the database and endpoint in the background, then offer the one-time opt-in choice.
        public static void StartStartupV2226(Window owner)
        {
            if (Program.SelfTestRunV1422) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    RefreshEndpointV2226();
                    EnsureBackgroundRefresh();
                    if (owner == null || !SharingAvailableV2226 || SharePromptShown || ShareOptIn) return;
                    owner.Dispatcher.BeginInvoke(new Action(() => { try { MaybePromptOptInOnce(owner); } catch { } }));
                }
                catch { }
            });
        }
    }
}
