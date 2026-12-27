// v1.4.30: ARCropolis Thumbnail & Description Sync (preview.webp + info.toml) for GameBanana-linked Smash mods.
// Supports per-mod preview/edit dialog (from right-click context menu) and batch sync dialog (Fill Missing Only
// by default, with optional Overwrite existing metadata, progress bar, and Cancel support).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace SwitchAutoUpdater
{
    public class ArcModMetadataV1430
    {
        public string ModFolder = "";
        public string ModRelPath = "";
        public string GameBananaId = "";
        public string DisplayName = "";
        public string Authors = "";
        public string Version = "";
        public string Category = "Misc";
        public string Description = "";
        public string Url = "";
        public List<string> PreviewUrls = new List<string>();
        public string SelectedPreviewUrl = "";
        public string CustomImagePath = "";
        public bool HasExistingInfoToml;
        public bool HasExistingPreviewWebp;
        public bool WriteInfoToml = true;
        public bool WritePreviewWebp = true;
    }

    public class ArcMetadataWriteResultV1430
    {
        public bool Ok;
        public bool WroteInfoToml;
        public bool WrotePreviewWebp;
        public string Message = "";
        public string InfoTomlContent = "";
        public byte[] WebpBytes;
    }

    public class ArcBatchItemV1430 : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        void Raise(string n) { var h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(n)); }

        public ComponentRow Row;
        public string ModName { get; set; }
        public string ModFolder { get; set; }
        public string ModRelPath { get; set; }
        public string GameBananaId { get; set; }
        public bool HasInfoToml { get; set; }
        public bool HasPreviewWebp { get; set; }

        bool selected = true;
        public bool Selected { get { return selected; } set { if (selected != value) { selected = value; Raise("Selected"); } } }

        string actionText = "";
        public string ActionText { get { return actionText; } set { if (actionText != value) { actionText = value; Raise("ActionText"); } } }

        string resultText = "";
        public string ResultText { get { return resultText; } set { if (resultText != value) { resultText = value; Raise("ResultText"); } } }

        public string InfoTomlStatus { get { return HasInfoToml ? "Exists" : "Missing"; } }
        public string PreviewWebpStatus { get { return HasPreviewWebp ? "Exists" : "Missing"; } }

        public void RefreshAction(bool overwrite)
        {
            bool doToml = overwrite || !HasInfoToml;
            bool doWebp = overwrite || !HasPreviewWebp;
            if (doToml && doWebp) ActionText = overwrite && (HasInfoToml || HasPreviewWebp) ? "Overwrite both" : "Write both";
            else if (doToml) ActionText = "Write info.toml";
            else if (doWebp) ActionText = "Write preview.webp";
            else ActionText = "Skip (already exists)";
        }
    }

    public static class ArcMetadataV1430
    {
        public static readonly string[] ArcCategories = { "Fighter", "Stage", "Effects", "UI", "Param", "Audio", "Misc" };

        // Self-test hooks (null in normal production runs)
        public static Func<string, byte[]> ImageDownloadHookForTestV1430 = null;
        public static Func<string, GbModProfile> ProfileFetchHookForTestV1430 = null;

        // v1.7.127 (Eric): sync also applies to unsourced ARCropolis
        // mods (local info.toml/preview.webp from folder + ui art).
        public static bool IsArcModV17127(ComponentRow r)
        {
            if (r == null) return false;
            if (ArcPresetToggleV1422.IsArcModsRow(r) || ArcPresetStateV1426.IsArcModsRowLoose(r)) return true;
            if (r.IsCosmeticMod && !string.IsNullOrEmpty(ModFolderRelPath(r))) return true;
            return false;
        }
        public static bool IsLinkedArcMod(ComponentRow r)
        {
            if (r == null) return false;
            if (string.IsNullOrEmpty(r.GameBananaId)) return false;
            if (ArcPresetToggleV1422.IsArcModsRow(r) || ArcPresetStateV1426.IsArcModsRowLoose(r)) return true;
            if (r.IsCosmeticMod && !string.IsNullOrEmpty(ModFolderRelPath(r))) return true;
            return false;
        }

        public static string ModFolderRelPath(ComponentRow r)
        {
            if (r == null) return "";
            string p = (r.SwitchPath ?? "").Replace('\\', '/').Trim('/');
            if (p.StartsWith("sd:/", StringComparison.OrdinalIgnoreCase)) p = p.Substring(4).Trim('/');
            if (p.StartsWith("ultimate/mods/", StringComparison.OrdinalIgnoreCase) || p.StartsWith("ultimate/disabled_mods/", StringComparison.OrdinalIgnoreCase))
            {
                string[] parts = p.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 3) return parts[0] + "/" + parts[1] + "/" + parts[2];
            }
            string folder = ModConflictDetector.ExtractModFolderName(r);
            if (!string.IsNullOrEmpty(folder)) return "ultimate/mods/" + folder;
            return "";
        }

        public static string MapGameBananaCategory(string gbCategory)
        {
            if (string.IsNullOrEmpty(gbCategory)) return "Misc";
            string c = gbCategory.Trim().ToLowerInvariant();
            if (c == "fighter" || c == "stage" || c == "effects" || c == "ui" || c == "param" || c == "audio" || c == "misc")
                return ArcCategories.First(x => string.Equals(x, c, StringComparison.OrdinalIgnoreCase));
            if (c.Contains("skin") || c.Contains("fighter") || c.Contains("moveset") || c.Contains("costume") || c.Contains("model") || c.Contains("character") || c.Contains("recolor"))
                return "Fighter";
            if (c.Contains("stage") || c.Contains("map"))
                return "Stage";
            if (c.Contains("effect") || c.Contains("vfx") || c.Contains("particle"))
                return "Effects";
            if (c.Contains("ui") || c.Contains("gui") || c.Contains("hud") || c.Contains("css") || c.Contains("menu") || c.Contains("render") || c.Contains("portrait"))
                return "UI";
            if (c.Contains("param") || c.Contains("balance") || c.Contains("gameplay") || c.Contains("mechanic"))
                return "Param";
            if (c.Contains("sound") || c.Contains("audio") || c.Contains("music") || c.Contains("bgm") || c.Contains("voice") || c.Contains("announcer"))
                return "Audio";
            return "Misc";
        }

        public static string CleanHtmlDescription(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            string s = html;
            s = Regex.Replace(s, @"<script[^>]*>[\s\S]*?<\/script>", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<style[^>]*>[\s\S]*?</style>", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"</(?:p|div|li|tr|h[1-6]|blockquote)>", "\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<li[^>]*>", "- ", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<[^>]+>", "");
            s = DecodeHtmlEntities(s);
            s = s.Replace("\r\n", "\n").Replace('\r', '\n');
            var lines = s.Split('\n').Select(l => Regex.Replace(l, @"[ \t]+", " ").Trim()).ToList();
            s = string.Join("\n", lines.ToArray());
            s = Regex.Replace(s, @"\n{3,}", "\n\n").Trim();
            if (s.Length > 2000) s = s.Substring(0, 1997).TrimEnd() + "...";
            return s;
        }

        static string DecodeHtmlEntities(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('&') < 0) return s ?? "";
            s = s.Replace("&nbsp;", " ")
                 .Replace("&amp;", "&")
                 .Replace("&lt;", "<")
                 .Replace("&gt;", ">")
                 .Replace("&quot;", "\"")
                 .Replace("&#39;", "'")
                 .Replace("&apos;", "'");
            s = Regex.Replace(s, @"&#x([0-9a-fA-F]+);", m =>
            {
                int cp;
                if (int.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out cp) && cp > 0 && cp <= 0xFFFF)
                    return ((char)cp).ToString();
                return m.Value;
            });
            s = Regex.Replace(s, @"&#(\d+);", m =>
            {
                int cp;
                if (int.TryParse(m.Groups[1].Value, out cp) && cp > 0 && cp <= 0xFFFF)
                    return ((char)cp).ToString();
                return m.Value;
            });
            return s;
        }

        public static string EscapeTomlBasicString(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length + 8);
            foreach (char ch in s)
            {
                switch (ch)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    default:
                        if (ch < 0x20 || ch == 0x7F) sb.Append("\\u").Append(((int)ch).ToString("x4"));
                        else sb.Append(ch);
                        break;
                }
            }
            return sb.ToString();
        }

        public static string FormatTomlMultilineString(string s)
        {
            string norm = (s ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            var sb = new StringBuilder(norm.Length + 16);
            sb.Append("\"\"\"\n");
            int quoteRun = 0;
            for (int i = 0; i < norm.Length; i++)
            {
                char ch = norm[i];
                if (ch == '"')
                {
                    quoteRun++;
                    if (quoteRun >= 3)
                    {
                        sb.Append("\\\"");
                        quoteRun = 0;
                    }
                    else sb.Append('"');
                    continue;
                }
                quoteRun = 0;
                if (ch == '\\') sb.Append("\\\\");
                else if (ch == '\t' || ch == '\n') sb.Append(ch);
                else if (ch < 0x20 || ch == 0x7F) sb.Append("\\u").Append(((int)ch).ToString("x4"));
                else sb.Append(ch);
            }
            // If ends with quote, escape trailing quote so closing """ stays unambiguous
            if (norm.EndsWith("\"", StringComparison.Ordinal))
            {
                sb.Length--;
                sb.Append("\\\"");
            }
            sb.Append("\n\"\"\"");
            return sb.ToString();
        }

        static string FormatManagedTomlEntry(string key, string value)
        {
            if (key == "description" && !string.IsNullOrEmpty(value) && (value.IndexOf('\n') >= 0 || value.IndexOf('\r') >= 0))
                return "description = " + FormatTomlMultilineString(value);
            return key + " = \"" + EscapeTomlBasicString(value ?? "") + "\"";
        }

        // Generates a clean ARCropolis info.toml or merges updated fields into an existing info.toml while
        // preserving unknown keys, comments, and any [table] sections.
        public static string GenerateOrMergeInfoToml(string existingToml, ArcModMetadataV1430 meta)
        {
            var managedOrder = new[] { "display_name", "authors", "version", "category", "description" };
            var managedValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "display_name", (meta.DisplayName ?? "").Trim() },
                { "authors", (meta.Authors ?? "").Trim() },
                { "version", (meta.Version ?? "").Trim() },
                { "category", string.IsNullOrWhiteSpace(meta.Category) ? "Misc" : meta.Category.Trim() },
                { "description", (meta.Description ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim() }
            };
            bool hasUrlToAdd = !string.IsNullOrWhiteSpace(meta.Url);

            if (string.IsNullOrWhiteSpace(existingToml))
            {
                var sb = new StringBuilder();
                foreach (var k in managedOrder)
                    sb.Append(FormatManagedTomlEntry(k, managedValues[k])).Append('\n');
                if (hasUrlToAdd)
                    sb.Append(FormatManagedTomlEntry("url", meta.Url.Trim())).Append('\n');
                return sb.ToString();
            }

            string cleanExisting = existingToml.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = cleanExisting.Split('\n');
            var topLines = new List<string>();
            var tailLines = new List<string>();
            var writtenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool seenUrl = false;
            bool inTable = false;

            int i = 0;
            while (i < lines.Length)
            {
                string line = lines[i];
                string trimmed = line.Trim();

                if (!inTable && ((trimmed.StartsWith("[[", StringComparison.Ordinal) && trimmed.EndsWith("]]", StringComparison.Ordinal))
                    || (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal))))
                    inTable = true;

                if (inTable)
                {
                    tailLines.Add(line);
                    i++;
                    continue;
                }

                var m = Regex.Match(line, @"^\s*([A-Za-z0-9_\-]+)\s*=\s*(.*)$");
                if (m.Success)
                {
                    string key = m.Groups[1].Value;
                    string rhs = m.Groups[2].Value.TrimStart();
                    if (string.Equals(key, "url", StringComparison.OrdinalIgnoreCase)) seenUrl = true;

                    // Detect if RHS opens a multiline string that continues on subsequent lines
                    int endLine = i;
                    if (rhs.StartsWith("\"\"\"", StringComparison.Ordinal))
                    {
                        string afterOpen = rhs.Substring(3);
                        if (!HasUnescapedTripleQuote(afterOpen))
                        {
                            endLine++;
                            while (endLine < lines.Length && !HasUnescapedTripleQuote(lines[endLine])) endLine++;
                        }
                    }
                    else if (rhs.StartsWith("'''", StringComparison.Ordinal))
                    {
                        string afterOpen = rhs.Substring(3);
                        if (afterOpen.IndexOf("'''", StringComparison.Ordinal) < 0)
                        {
                            endLine++;
                            while (endLine < lines.Length && lines[endLine].IndexOf("'''", StringComparison.Ordinal) < 0) endLine++;
                        }
                    }

                    if (managedValues.ContainsKey(key))
                    {
                        if (!writtenKeys.Contains(key))
                        {
                            topLines.Add(FormatManagedTomlEntry(key.ToLowerInvariant(), managedValues[key]));
                            writtenKeys.Add(key);
                        }
                        i = Math.Min(lines.Length, endLine + 1);
                        continue;
                    }

                    // Preserve unknown key (including all its multiline lines)
                    for (int k = i; k <= endLine && k < lines.Length; k++) topLines.Add(lines[k]);
                    i = Math.Min(lines.Length, endLine + 1);
                    continue;
                }

                topLines.Add(line);
                i++;
            }

            while (topLines.Count > 0 && string.IsNullOrWhiteSpace(topLines[topLines.Count - 1]))
                topLines.RemoveAt(topLines.Count - 1);

            foreach (var k in managedOrder)
            {
                if (!writtenKeys.Contains(k))
                    topLines.Add(FormatManagedTomlEntry(k, managedValues[k]));
            }
            if (hasUrlToAdd && !seenUrl)
                topLines.Add(FormatManagedTomlEntry("url", meta.Url.Trim()));

            var outSb = new StringBuilder();
            foreach (var l in topLines) outSb.Append(l).Append('\n');
            if (tailLines.Count > 0)
            {
                outSb.Append('\n');
                for (int t = 0; t < tailLines.Count; t++)
                {
                    if (t == tailLines.Count - 1 && tailLines[t].Length == 0) continue;
                    outSb.Append(tailLines[t]).Append('\n');
                }
            }
            return outSb.ToString();
        }

        static bool HasUnescapedTripleQuote(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            int idx = 0;
            while (idx <= s.Length - 3)
            {
                int pos = s.IndexOf("\"\"\"", idx, StringComparison.Ordinal);
                if (pos < 0) return false;
                int bs = 0;
                for (int k = pos - 1; k >= 0 && s[k] == '\\'; k--) bs++;
                if ((bs & 1) == 0) return true;
                idx = pos + 3;
            }
            return false;
        }

        public static byte[] DownloadImageBytes(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            if (ImageDownloadHookForTestV1430 != null) return ImageDownloadHookForTestV1430(url);
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
            req.AllowAutoRedirect = true;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 30000;
            using (var resp = req.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var ms = new MemoryStream())
            {
                var buf = new byte[16384];
                int n;
                int total = 0;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    total += n;
                    if (total > 15 * 1024 * 1024) throw new InvalidOperationException("Image exceeds 15 MB limit.");
                    ms.Write(buf, 0, n);
                }
                return ms.ToArray();
            }
        }

        public static ArcModMetadataV1430 FetchMetadataForRow(ComponentRow row, ISwitchFs fs, Func<string, GbModProfile> profileOverride = null)
        {
            string rel = ModFolderRelPath(row);
            string folder = ModConflictDetector.ExtractModFolderName(row);
            if (string.IsNullOrEmpty(folder) && !string.IsNullOrEmpty(rel))
                folder = rel.Split('/').Last();

            var meta = new ArcModMetadataV1430
            {
                ModFolder = folder ?? "",
                ModRelPath = rel ?? "",
                GameBananaId = row != null ? (row.GameBananaId ?? "") : "",
                DisplayName = row != null ? (row.Component ?? folder ?? "") : "",
                Authors = row != null ? (row.ModAuthors ?? "") : "",
                Version = row != null && !string.IsNullOrEmpty(row.Installed) && row.Installed != "Installed" && row.Installed != "n/a" ? row.Installed : "1.0",
                Category = "Misc",
                Url = row != null ? (row.GameBananaUrl ?? "") : ""
            };

            string existingTomlText = null;
            if (fs != null && !string.IsNullOrEmpty(rel))
            {
                try
                {
                    meta.HasExistingInfoToml = fs.Exists(rel + "/info.toml");
                    if (meta.HasExistingInfoToml)
                    {
                        var tb = fs.ReadBytes(rel + "/info.toml", 256 * 1024);
                        if (tb != null && tb.Length > 0) existingTomlText = Encoding.UTF8.GetString(tb).TrimStart('\uFEFF');
                    }
                }
                catch { }
                try { meta.HasExistingPreviewWebp = fs.Exists(rel + "/preview.webp"); } catch { }
            }

            ModInfoToml parsedExisting = !string.IsNullOrEmpty(existingTomlText) ? GameBananaClient.ParseInfoToml(existingTomlText) : (row != null ? row.GbInfoToml : null);
            if (parsedExisting != null)
            {
                if (!string.IsNullOrWhiteSpace(parsedExisting.DisplayName)) meta.DisplayName = parsedExisting.DisplayName;
                if (!string.IsNullOrWhiteSpace(parsedExisting.Authors)) meta.Authors = parsedExisting.Authors;
                if (!string.IsNullOrWhiteSpace(parsedExisting.Version)) meta.Version = parsedExisting.Version;
                if (!string.IsNullOrWhiteSpace(parsedExisting.Category)) meta.Category = parsedExisting.Category;
                if (!string.IsNullOrWhiteSpace(parsedExisting.Description)) meta.Description = parsedExisting.Description;
                if (!string.IsNullOrWhiteSpace(parsedExisting.Url)) meta.Url = parsedExisting.Url;
            }

            GbModProfile prof = null;
            if (!string.IsNullOrEmpty(meta.GameBananaId))
            {
                try
                {
                    if (profileOverride != null) prof = profileOverride(meta.GameBananaId);
                    else if (ProfileFetchHookForTestV1430 != null) prof = ProfileFetchHookForTestV1430(meta.GameBananaId);
                    else prof = GameBananaClient.FetchProfile(meta.GameBananaId, false);
                }
                catch { prof = null; }
            }

            if (prof != null)
            {
                if (!string.IsNullOrWhiteSpace(prof.Name)) meta.DisplayName = prof.Name.Trim();
                if (!string.IsNullOrWhiteSpace(prof.Author)) meta.Authors = prof.Author.Trim();
                if (!string.IsNullOrWhiteSpace(prof.Version)) meta.Version = prof.Version.Trim();
                if (!string.IsNullOrWhiteSpace(prof.Category)) meta.Category = MapGameBananaCategory(prof.Category);
                if (!string.IsNullOrWhiteSpace(prof.Description)) meta.Description = CleanHtmlDescription(prof.Description);
                if (!string.IsNullOrWhiteSpace(prof.ProfileUrl)) meta.Url = prof.ProfileUrl.Trim();
                else if (string.IsNullOrEmpty(meta.Url) && !string.IsNullOrEmpty(prof.ModId)) meta.Url = "https://gamebanana.com/mods/" + prof.ModId;

                if (prof.PreviewImageUrls != null && prof.PreviewImageUrls.Count > 0)
                    meta.PreviewUrls.AddRange(prof.PreviewImageUrls.Where(u => !string.IsNullOrWhiteSpace(u)));
                if (meta.PreviewUrls.Count == 0 && !string.IsNullOrWhiteSpace(prof.ThumbnailUrl))
                    meta.PreviewUrls.Add(prof.ThumbnailUrl);
                if (meta.PreviewUrls.Count > 0)
                    meta.SelectedPreviewUrl = meta.PreviewUrls[0];
            }

            if (string.IsNullOrEmpty(meta.Url) && !string.IsNullOrEmpty(meta.GameBananaId))
                meta.Url = "https://gamebanana.com/mods/" + meta.GameBananaId;

            return meta;
        }

        public static ArcMetadataWriteResultV1430 WriteMetadataToMod(ISwitchFs fs, IPushTarget target, ArcModMetadataV1430 meta, Func<string, byte[]> imageDownloader = null)
        {
            var res = new ArcMetadataWriteResultV1430();
            if (target == null || meta == null || string.IsNullOrWhiteSpace(meta.ModRelPath))
            {
                res.Message = "Missing Switch target or mod folder path.";
                return res;
            }
            if (!meta.WriteInfoToml && !meta.WritePreviewWebp)
            {
                res.Ok = true;
                res.Message = "Nothing selected to write for " + meta.ModFolder + ".";
                return res;
            }

            var written = new List<string>();
            try
            {
                if (meta.WriteInfoToml)
                {
                    string existing = null;
                    if (fs != null)
                    {
                        try
                        {
                            if (fs.Exists(meta.ModRelPath + "/info.toml"))
                            {
                                var b = fs.ReadBytes(meta.ModRelPath + "/info.toml", 256 * 1024);
                                if (b != null && b.Length > 0) existing = Encoding.UTF8.GetString(b).TrimStart('\uFEFF');
                            }
                        }
                        catch { }
                    }
                    string toml = GenerateOrMergeInfoToml(existing, meta);
                    string tmpToml = Path.GetTempFileName();
                    try
                    {
                        File.WriteAllText(tmpToml, toml, new UTF8Encoding(false));
                        target.Put(meta.ModRelPath + "/info.toml", tmpToml);
                    }
                    finally { try { File.Delete(tmpToml); } catch { } }
                    res.WroteInfoToml = true;
                    res.InfoTomlContent = toml;
                    written.Add("info.toml");
                }

                if (meta.WritePreviewWebp)
                {
                    byte[] rawImg = null;
                    if (!string.IsNullOrWhiteSpace(meta.CustomImagePath) && File.Exists(meta.CustomImagePath))
                        rawImg = File.ReadAllBytes(meta.CustomImagePath);
                    else if (!string.IsNullOrWhiteSpace(meta.SelectedPreviewUrl))
                        rawImg = imageDownloader != null ? imageDownloader(meta.SelectedPreviewUrl) : DownloadImageBytes(meta.SelectedPreviewUrl);

                    if (rawImg != null && rawImg.Length > 0)
                    {
                        byte[] webp = WebpEncoderV1430.ConvertImageBytesToWebp(rawImg);
                        string tmpWebp = Path.GetTempFileName();
                        try
                        {
                            File.WriteAllBytes(tmpWebp, webp);
                            target.Put(meta.ModRelPath + "/preview.webp", tmpWebp);
                        }
                        finally { try { File.Delete(tmpWebp); } catch { } }
                        res.WrotePreviewWebp = true;
                        res.WebpBytes = webp;
                        written.Add("preview.webp");
                    }
                    else if (!res.WroteInfoToml)
                    {
                        res.Message = "No preview image available for " + meta.ModFolder + ".";
                        return res;
                    }
                }

                res.Ok = true;
                res.Message = "Saved " + string.Join(" & ", written.ToArray()) + " to sd:/" + meta.ModRelPath + "/";
                return res;
            }
            catch (Exception ex)
            {
                res.Ok = false;
                res.Message = "Failed writing metadata for " + meta.ModFolder + ": " + ex.Message;
                return res;
            }
        }
    }

    // Dark-themed Per-Mod ARCropolis Metadata Preview & Edit Dialog
    public class ArcMetadataEditDialogV1430 : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x13, 0x18, 0x22));
        static readonly Brush PanelBg = new SolidColorBrush(Color.FromRgb(0x1B, 0x23, 0x32));
        static readonly Brush InputBg = new SolidColorBrush(Color.FromRgb(0x10, 0x15, 0x1F));
        static readonly Brush BorderCol = new SolidColorBrush(Color.FromRgb(0x2F, 0x3B, 0x52));
        static readonly Brush TextCol = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8));
        static readonly Brush MutedCol = new SolidColorBrush(Color.FromRgb(0x98, 0xA6, 0xBE));
        static readonly Brush AccentCol = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
        static readonly Brush WarnCol = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
        static readonly Brush OkCol = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));

        public ArcModMetadataV1430 Metadata { get; private set; }
        public bool Confirmed { get; private set; }

        readonly TextBox displayNameBox;
        readonly TextBox authorsBox;
        readonly TextBox versionBox;
        readonly ComboBox categoryBox;
        readonly TextBox descriptionBox;
        readonly CheckBox writeWebpCheck;
        readonly CheckBox writeTomlCheck;
        readonly ComboBox imagePicker;
        readonly Image previewImage;
        readonly TextBlock previewStatus;
        readonly Button saveBtn;
        readonly Button cancelBtn;

        public TextBox DisplayNameBoxForTestV1430 { get { return displayNameBox; } }
        public TextBox AuthorsBoxForTestV1430 { get { return authorsBox; } }
        public TextBox VersionBoxForTestV1430 { get { return versionBox; } }
        public ComboBox CategoryBoxForTestV1430 { get { return categoryBox; } }
        public TextBox DescriptionBoxForTestV1430 { get { return descriptionBox; } }
        public CheckBox WriteWebpCheckForTestV1430 { get { return writeWebpCheck; } }
        public CheckBox WriteTomlCheckForTestV1430 { get { return writeTomlCheck; } }
        public Button SaveButtonForTestV1430 { get { return saveBtn; } }
        public Button CancelButtonForTestV1430 { get { return cancelBtn; } }

        public ArcMetadataEditDialogV1430(Window owner, ArcModMetadataV1430 meta)
        {
            Metadata = meta ?? new ArcModMetadataV1430();
            Title = "Sync ARCropolis Metadata — " + Metadata.ModFolder;
            Width = 700;
            Height = 560;
            MinWidth = 620;
            MinHeight = 480;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null && owner.IsLoaded) Owner = owner;
            Background = Bg;
            Foreground = TextCol;
            FontFamily = new FontFamily("Segoe UI");
            ComboThemeV1424.ApplyToWindow(this);
            SelfTestWindowGuardV1423.Apply(this);

            var root = new DockPanel { Margin = new Thickness(16) };

            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            header.Children.Add(new TextBlock
            {
                Text = "ARCropolis Metadata (info.toml & preview.webp)",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextCol
            });
            header.Children.Add(new TextBlock
            {
                Text = "Mod folder: sd:/" + Metadata.ModRelPath + "/   |   GameBanana #" + Metadata.GameBananaId,
                FontSize = 11.5,
                Foreground = MutedCol,
                Margin = new Thickness(0, 2, 0, 0)
            });
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            var footer = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            var checkPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            writeWebpCheck = new CheckBox
            {
                IsChecked = Metadata.WritePreviewWebp,
                Foreground = TextCol,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0),
                Content = BuildCheckLabel("Write preview.webp", Metadata.HasExistingPreviewWebp)
            };
            writeTomlCheck = new CheckBox
            {
                IsChecked = Metadata.WriteInfoToml,
                Foreground = TextCol,
                VerticalAlignment = VerticalAlignment.Center,
                Content = BuildCheckLabel("Write info.toml", Metadata.HasExistingInfoToml)
            };
            checkPanel.Children.Add(writeWebpCheck);
            checkPanel.Children.Add(writeTomlCheck);
            DockPanel.SetDock(checkPanel, Dock.Left);
            footer.Children.Add(checkPanel);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            cancelBtn = MakeDialogButton("Cancel", false);
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += (s, e) => { Confirmed = false; if (IsLoaded) Close(); };
            saveBtn = MakeDialogButton("Save to Mod Folder", true);
            saveBtn.Click += (s, e) => { ApplyEdits(); Confirmed = true; if (IsLoaded) Close(); };
            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(saveBtn);
            DockPanel.SetDock(btnRow, Dock.Right);
            footer.Children.Add(btnRow);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var leftPanel = new StackPanel();
            leftPanel.Children.Add(new TextBlock { Text = "Thumbnail Preview (preview.webp)", FontSize = 11.5, Foreground = MutedCol, Margin = new Thickness(0, 0, 0, 4) });
            var imgBorder = new Border
            {
                Width = 236,
                Height = 148,
                Background = InputBg,
                BorderBrush = BorderCol,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                ClipToBounds = true
            };
            previewImage = new Image { Stretch = Stretch.Uniform };
            imgBorder.Child = previewImage;
            leftPanel.Children.Add(imgBorder);

            previewStatus = new TextBlock { Text = "Loading preview…", FontSize = 11, Foreground = MutedCol, Margin = new Thickness(0, 4, 0, 8), TextTrimming = TextTrimming.CharacterEllipsis };
            leftPanel.Children.Add(previewStatus);

            leftPanel.Children.Add(new TextBlock { Text = "GameBanana Preview Image", FontSize = 11.5, Foreground = MutedCol, Margin = new Thickness(0, 0, 0, 4) });
            imagePicker = new ComboBox { Height = 28, Margin = new Thickness(0, 0, 0, 8) };
            ComboThemeV1424.ApplyToCombo(imagePicker);
            for (int i = 0; i < Metadata.PreviewUrls.Count; i++)
                imagePicker.Items.Add("Preview Image #" + (i + 1));
            if (Metadata.PreviewUrls.Count > 0) imagePicker.SelectedIndex = 0;
            else imagePicker.Items.Add("(No GameBanana preview image)");
            if (imagePicker.SelectedIndex < 0) imagePicker.SelectedIndex = 0;
            imagePicker.SelectionChanged += (s, e) =>
            {
                int idx = imagePicker.SelectedIndex;
                if (idx >= 0 && idx < Metadata.PreviewUrls.Count)
                {
                    Metadata.CustomImagePath = "";
                    Metadata.SelectedPreviewUrl = Metadata.PreviewUrls[idx];
                    LoadPreviewAsync();
                }
            };
            leftPanel.Children.Add(imagePicker);

            var customBtn = MakeDialogButton("Load Custom Image…", false);
            customBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            customBtn.Click += (s, e) =>
            {
                var ofd = new OpenFileDialog
                {
                    Title = "Select Preview Image for ARCropolis",
                    Filter = "Image Files (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|All Files (*.*)|*.*"
                };
                if (ofd.ShowDialog(this) == true && File.Exists(ofd.FileName))
                {
                    Metadata.CustomImagePath = ofd.FileName;
                    LoadPreviewAsync();
                }
            };
            leftPanel.Children.Add(customBtn);
            Grid.SetColumn(leftPanel, 0);
            body.Children.Add(leftPanel);

            var rightGrid = new Grid();
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            displayNameBox = MakeInputBox(Metadata.DisplayName);
            authorsBox = MakeInputBox(Metadata.Authors);
            versionBox = MakeInputBox(Metadata.Version);
            categoryBox = new ComboBox { IsEditable = true, Height = 28 };
            ComboThemeV1424.ApplyToCombo(categoryBox);
            foreach (var c in ArcMetadataV1430.ArcCategories) categoryBox.Items.Add(c);
            categoryBox.Text = string.IsNullOrWhiteSpace(Metadata.Category) ? "Misc" : Metadata.Category;

            AddFieldRow(rightGrid, 0, "Display Name", displayNameBox);
            AddFieldRow(rightGrid, 1, "Authors", authorsBox);

            var vcGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            vcGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            vcGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            vcGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var vStack = new StackPanel();
            vStack.Children.Add(new TextBlock { Text = "Version", FontSize = 11.5, Foreground = MutedCol, Margin = new Thickness(0, 0, 0, 3) });
            vStack.Children.Add(versionBox);
            Grid.SetColumn(vStack, 0);
            vcGrid.Children.Add(vStack);
            var cStack = new StackPanel();
            cStack.Children.Add(new TextBlock { Text = "Category (ARCropolis)", FontSize = 11.5, Foreground = MutedCol, Margin = new Thickness(0, 0, 0, 3) });
            cStack.Children.Add(categoryBox);
            Grid.SetColumn(cStack, 2);
            vcGrid.Children.Add(cStack);
            Grid.SetRow(vcGrid, 2);
            rightGrid.Children.Add(vcGrid);

            var descLabel = new TextBlock { Text = "Description (HTML cleaned)", FontSize = 11.5, Foreground = MutedCol, Margin = new Thickness(0, 0, 0, 3) };
            Grid.SetRow(descLabel, 3);
            rightGrid.Children.Add(descLabel);

            descriptionBox = MakeInputBox(Metadata.Description);
            descriptionBox.AcceptsReturn = true;
            descriptionBox.TextWrapping = TextWrapping.Wrap;
            descriptionBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            descriptionBox.VerticalContentAlignment = VerticalAlignment.Top;
            descriptionBox.Height = double.NaN;
            Grid.SetRow(descriptionBox, 4);
            rightGrid.Children.Add(descriptionBox);

            Grid.SetColumn(rightGrid, 2);
            body.Children.Add(rightGrid);

            root.Children.Add(body);
            Content = root;

            Loaded += (s, e) => LoadPreviewAsync();
        }

        public void ApplyEdits()
        {
            Metadata.DisplayName = (displayNameBox.Text ?? "").Trim();
            Metadata.Authors = (authorsBox.Text ?? "").Trim();
            Metadata.Version = (versionBox.Text ?? "").Trim();
            Metadata.Category = (categoryBox.Text ?? "Misc").Trim();
            Metadata.Description = (descriptionBox.Text ?? "").Trim();
            Metadata.WritePreviewWebp = writeWebpCheck.IsChecked == true;
            Metadata.WriteInfoToml = writeTomlCheck.IsChecked == true;
        }

        void LoadPreviewAsync()
        {
            string custom = Metadata.CustomImagePath;
            string url = Metadata.SelectedPreviewUrl;
            if (string.IsNullOrWhiteSpace(custom) && string.IsNullOrWhiteSpace(url))
            {
                previewStatus.Text = "No preview image available";
                previewImage.Source = null;
                return;
            }
            previewStatus.Text = !string.IsNullOrWhiteSpace(custom) ? ("Custom: " + Path.GetFileName(custom)) : "Loading preview…";
            Task.Run(() =>
            {
                try
                {
                    byte[] raw = !string.IsNullOrWhiteSpace(custom) && File.Exists(custom)
                        ? File.ReadAllBytes(custom)
                        : ArcMetadataV1430.DownloadImageBytes(url);
                    if (raw == null || raw.Length == 0) return;
                    BitmapSource bmp = null;
                    using (var ms = new MemoryStream(raw))
                    {
                        var dec = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                        if (dec.Frames.Count > 0) { bmp = dec.Frames[0]; bmp.Freeze(); }
                    }
                    if (bmp != null)
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            previewImage.Source = bmp;
                            previewStatus.Text = bmp.PixelWidth + "×" + bmp.PixelHeight + " → preview.webp";
                        }));
                    }
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(() => { previewStatus.Text = "Preview unavailable: " + ex.Message; }));
                }
            });
        }

        static StackPanel BuildCheckLabel(string text, bool exists)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = text, Foreground = TextCol, FontSize = 12 });
            sp.Children.Add(new TextBlock
            {
                Text = exists ? " (exists)" : " (missing)",
                Foreground = exists ? WarnCol : OkCol,
                FontSize = 11,
                Margin = new Thickness(4, 1, 0, 0)
            });
            return sp;
        }

        static void AddFieldRow(Grid grid, int row, string label, Control input)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            sp.Children.Add(new TextBlock { Text = label, FontSize = 11.5, Foreground = MutedCol, Margin = new Thickness(0, 0, 0, 3) });
            sp.Children.Add(input);
            Grid.SetRow(sp, row);
            grid.Children.Add(sp);
        }

        static TextBox MakeInputBox(string text)
        {
            return new TextBox
            {
                Text = text ?? "",
                Background = InputBg,
                Foreground = TextCol,
                CaretBrush = TextCol,
                BorderBrush = BorderCol,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 4, 7, 4),
                Height = 28,
                FontSize = 12
            };
        }

        static Button MakeDialogButton(string label, bool primary)
        {
            return new Button
            {
                Content = label,
                Padding = new Thickness(12, 6, 12, 6),
                FontSize = 12,
                Cursor = System.Windows.Input.Cursors.Hand,
                Foreground = TextCol,
                Background = primary ? AccentCol : PanelBg,
                BorderBrush = primary ? AccentCol : BorderCol,
                BorderThickness = new Thickness(1)
            };
        }
    }

    // Dark-themed Batch ARCropolis Metadata Sync Dialog
    public class ArcMetadataBatchDialogV1430 : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x13, 0x18, 0x22));
        static readonly Brush PanelBg = new SolidColorBrush(Color.FromRgb(0x1B, 0x23, 0x32));
        static readonly Brush InputBg = new SolidColorBrush(Color.FromRgb(0x10, 0x15, 0x1F));
        static readonly Brush BorderCol = new SolidColorBrush(Color.FromRgb(0x2F, 0x3B, 0x52));
        static readonly Brush TextCol = new SolidColorBrush(Color.FromRgb(0xE8, 0xEE, 0xF8));
        static readonly Brush MutedCol = new SolidColorBrush(Color.FromRgb(0x98, 0xA6, 0xBE));
        static readonly Brush AccentCol = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
        static readonly Brush DangerCol = new SolidColorBrush(Color.FromRgb(0x99, 0x1B, 0x1B));

        readonly ObservableCollection<ArcBatchItemV1430> items = new ObservableCollection<ArcBatchItemV1430>();
        readonly CheckBox overwriteCheck;
        readonly ProgressBar progressBar;
        readonly TextBlock statusText;
        readonly Button startBtn;
        readonly Button cancelRunBtn;
        readonly Button closeBtn;
        readonly Func<ISwitchFs> openFs;
        readonly Action<string> logAction;
        CancellationTokenSource cts;
        bool running;

        public ObservableCollection<ArcBatchItemV1430> ItemsForTestV1430 { get { return items; } }
        public CheckBox OverwriteCheckForTestV1430 { get { return overwriteCheck; } }
        public Button StartButtonForTestV1430 { get { return startBtn; } }
        public Button CancelRunButtonForTestV1430 { get { return cancelRunBtn; } }
        public int SyncedCountForTestV1430 { get; private set; }
        public int SkippedCountForTestV1430 { get; private set; }

        public ArcMetadataBatchDialogV1430(Window owner, List<ArcBatchItemV1430> initialItems, Func<ISwitchFs> openFsProvider, Action<string> log)
        {
            openFs = openFsProvider;
            logAction = log;
            Title = "Batch Sync ARCropolis Metadata (info.toml & preview.webp)";
            Width = 760;
            Height = 520;
            MinWidth = 640;
            MinHeight = 420;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null && owner.IsLoaded) Owner = owner;
            Background = Bg;
            Foreground = TextCol;
            FontFamily = new FontFamily("Segoe UI");
            ComboThemeV1424.ApplyToWindow(this);
            SelfTestWindowGuardV1423.Apply(this);

            if (initialItems != null)
            {
                foreach (var it in initialItems)
                {
                    it.RefreshAction(false);
                    items.Add(it);
                }
            }

            var root = new DockPanel { Margin = new Thickness(16) };

            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            header.Children.Add(new TextBlock
            {
                Text = "Batch Sync ARCropolis Metadata",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextCol
            });
            header.Children.Add(new TextBlock
            {
                Text = "Pulls GameBanana descriptions and thumbnails for linked Smash ARCropolis mods and writes info.toml & preview.webp. Defaults to Fill Missing Only.",
                FontSize = 11.5,
                Foreground = MutedCol,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 8)
            });
            overwriteCheck = new CheckBox
            {
                Content = "Overwrite existing metadata (unchecked = Fill Missing Only)",
                IsChecked = false,
                Foreground = TextCol,
                FontSize = 12
            };
            overwriteCheck.Checked += (s, e) => RefreshAllActions();
            overwriteCheck.Unchecked += (s, e) => RefreshAllActions();
            header.Children.Add(overwriteCheck);
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            var progRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            cancelRunBtn = MakeBtn("Cancel", false);
            cancelRunBtn.Background = DangerCol;
            cancelRunBtn.BorderBrush = DangerCol;
            cancelRunBtn.Visibility = Visibility.Collapsed;
            cancelRunBtn.Margin = new Thickness(8, 0, 0, 0);
            cancelRunBtn.Click += (s, e) => { if (cts != null) { try { cts.Cancel(); } catch { } } statusText.Text = "Cancelling…"; };
            DockPanel.SetDock(cancelRunBtn, Dock.Right);
            progRow.Children.Add(cancelRunBtn);

            progressBar = new ProgressBar { Height = 12, Minimum = 0, Maximum = Math.Max(1, items.Count), Value = 0, Background = InputBg, Foreground = AccentCol, BorderBrush = BorderCol };
            progRow.Children.Add(progressBar);
            footer.Children.Add(progRow);

            var bottomRow = new DockPanel();
            statusText = new TextBlock { Text = BuildSummaryText(), FontSize = 11.5, Foreground = MutedCol, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(statusText, Dock.Left);
            bottomRow.Children.Add(statusText);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            closeBtn = MakeBtn("Close", false);
            closeBtn.Margin = new Thickness(0, 0, 8, 0);
            closeBtn.Click += (s, e) => { if (cts != null) { try { cts.Cancel(); } catch { } } if (IsLoaded) Close(); };
            startBtn = MakeBtn("Sync Metadata", true);
            startBtn.Click += (s, e) => StartBatchSyncAsync();
            btnRow.Children.Add(closeBtn);
            btnRow.Children.Add(startBtn);
            DockPanel.SetDock(btnRow, Dock.Right);
            bottomRow.Children.Add(btnRow);
            footer.Children.Add(bottomRow);

            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            var grid = new DataGrid
            {
                ItemsSource = items,
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                HorizontalGridLinesBrush = BorderCol,
                Background = InputBg,
                RowBackground = InputBg,
                AlternatingRowBackground = PanelBg,
                Foreground = TextCol,
                BorderBrush = BorderCol,
                BorderThickness = new Thickness(1),
                RowHeight = 28
            };
            var hdrStyle = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
            hdrStyle.Setters.Add(new Setter(BackgroundProperty, PanelBg));
            hdrStyle.Setters.Add(new Setter(ForegroundProperty, MutedCol));
            hdrStyle.Setters.Add(new Setter(PaddingProperty, new Thickness(8, 5, 8, 5)));
            hdrStyle.Setters.Add(new Setter(BorderBrushProperty, BorderCol));
            hdrStyle.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(0, 0, 0, 1)));
            grid.ColumnHeaderStyle = hdrStyle;

            grid.Columns.Add(new DataGridCheckBoxColumn { Header = "", Binding = new System.Windows.Data.Binding("Selected"), Width = 34 });
            grid.Columns.Add(new DataGridTextColumn { Header = "Mod", Binding = new System.Windows.Data.Binding("ModName"), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            grid.Columns.Add(new DataGridTextColumn { Header = "info.toml", Binding = new System.Windows.Data.Binding("InfoTomlStatus"), IsReadOnly = true, Width = 78 });
            grid.Columns.Add(new DataGridTextColumn { Header = "preview.webp", Binding = new System.Windows.Data.Binding("PreviewWebpStatus"), IsReadOnly = true, Width = 92 });
            grid.Columns.Add(new DataGridTextColumn { Header = "Action", Binding = new System.Windows.Data.Binding("ActionText"), IsReadOnly = true, Width = 135 });
            grid.Columns.Add(new DataGridTextColumn { Header = "Result", Binding = new System.Windows.Data.Binding("ResultText"), IsReadOnly = true, Width = 130 });
            root.Children.Add(grid);

            Content = root;
        }

        void RefreshAllActions()
        {
            bool ov = overwriteCheck.IsChecked == true;
            foreach (var it in items) it.RefreshAction(ov);
            statusText.Text = BuildSummaryText();
        }

        string BuildSummaryText()
        {
            bool ov = overwriteCheck != null && overwriteCheck.IsChecked == true;
            int actionable = items.Count(it => it.Selected && (ov || !it.HasInfoToml || !it.HasPreviewWebp));
            return items.Count + " linked mod(s) | " + actionable + " to sync (" + (ov ? "Overwrite mode" : "Fill Missing Only") + ")";
        }

        public void RunSyncSynchronousForTestV1430()
        {
            bool overwrite = overwriteCheck.IsChecked == true;
            ExecuteBatchCore(overwrite, CancellationToken.None, false);
        }

        void StartBatchSyncAsync()
        {
            if (running) return;
            running = true;
            bool overwrite = overwriteCheck.IsChecked == true;
            cts = new CancellationTokenSource();
            startBtn.IsEnabled = false;
            overwriteCheck.IsEnabled = false;
            cancelRunBtn.Visibility = Visibility.Visible;
            progressBar.Value = 0;
            progressBar.Maximum = Math.Max(1, items.Count(it => it.Selected));

            var token = cts.Token;
            Task.Run(() =>
            {
                ExecuteBatchCore(overwrite, token, true);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    running = false;
                    startBtn.IsEnabled = true;
                    overwriteCheck.IsEnabled = true;
                    cancelRunBtn.Visibility = Visibility.Collapsed;
                }));
            });
        }

        void ExecuteBatchCore(bool overwrite, CancellationToken token, bool onBgThread)
        {
            int synced = 0, skipped = 0, failed = 0, done = 0;
            ISwitchFs fs = null;
            IPushTarget target = null;
            try
            {
                fs = openFs != null ? openFs() : null;
                target = fs != null ? PushEngine.Wrap(fs, null) : null;
            }
            catch { }

            if (target == null)
            {
                Action failUi = () => { statusText.Text = "Switch SD / FTP is not reachable."; };
                if (onBgThread) Dispatcher.BeginInvoke(failUi); else failUi();
                return;
            }

            if (!Program.SelfTestRunV1422)
            {
                int hb = PushEngine.HeartbeatState(target);
                if (hb == 1)
                {
                    Action hbUi = () => { statusText.Text = "Smash is running on the Switch — close Smash before writing files."; };
                    if (onBgThread) Dispatcher.BeginInvoke(hbUi); else hbUi();
                    return;
                }
            }

            var work = items.Where(it => it.Selected).ToList();
            foreach (var it in work)
            {
                if (token.IsCancellationRequested) break;
                bool writeToml = overwrite || !it.HasInfoToml;
                bool writeWebp = overwrite || !it.HasPreviewWebp;
                if (!writeToml && !writeWebp)
                {
                    skipped++;
                    done++;
                    var itCap = it; int dCap = done;
                    Action skipUi = () => { itCap.ResultText = "Skipped"; progressBar.Value = dCap; };
                    if (onBgThread) Dispatcher.BeginInvoke(skipUi); else skipUi();
                    continue;
                }

                var itCur = it;
                Action progUi = () => { statusText.Text = "Syncing " + itCur.ModName + "…"; itCur.ResultText = "Syncing…"; };
                if (onBgThread) Dispatcher.BeginInvoke(progUi); else progUi();

                try
                {
                    var meta = ArcMetadataV1430.FetchMetadataForRow(it.Row, fs);
                    meta.WriteInfoToml = writeToml;
                    meta.WritePreviewWebp = writeWebp;
                    var res = ArcMetadataV1430.WriteMetadataToMod(fs, target, meta);
                    if (res.Ok)
                    {
                        synced++;
                        if (res.WroteInfoToml) it.HasInfoToml = true;
                        if (res.WrotePreviewWebp) it.HasPreviewWebp = true;
                        string rtxt = res.WroteInfoToml && res.WrotePreviewWebp ? "Wrote both" : (res.WroteInfoToml ? "Wrote info.toml" : "Wrote preview.webp");
                        done++;
                        int dCap = done;
                        Action okUi = () => { itCur.ResultText = rtxt; itCur.RefreshAction(overwrite); progressBar.Value = dCap; };
                        if (onBgThread) Dispatcher.BeginInvoke(okUi); else okUi();
                        if (logAction != null) logAction(res.Message);
                    }
                    else
                    {
                        failed++;
                        done++;
                        int dCap = done; string msg = res.Message;
                        Action errUi = () => { itCur.ResultText = "Failed"; progressBar.Value = dCap; };
                        if (onBgThread) Dispatcher.BeginInvoke(errUi); else errUi();
                        if (logAction != null) logAction(msg);
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    done++;
                    int dCap = done;
                    Action exUi = () => { itCur.ResultText = "Error"; progressBar.Value = dCap; };
                    if (onBgThread) Dispatcher.BeginInvoke(exUi); else exUi();
                    if (logAction != null) logAction("Metadata sync error for " + it.ModName + ": " + ex.Message);
                }
            }

            SyncedCountForTestV1430 = synced;
            SkippedCountForTestV1430 = skipped;
            string summary = token.IsCancellationRequested
                ? ("Cancelled — " + synced + " synced, " + skipped + " skipped, " + failed + " failed.")
                : ("Done — " + synced + " synced, " + skipped + " skipped" + (failed > 0 ? (", " + failed + " failed.") : "."));
            Action doneUi = () => { statusText.Text = summary; };
            if (onBgThread) Dispatcher.BeginInvoke(doneUi); else doneUi();
        }

        static Button MakeBtn(string label, bool primary)
        {
            return new Button
            {
                Content = label,
                Padding = new Thickness(12, 6, 12, 6),
                FontSize = 12,
                Cursor = System.Windows.Input.Cursors.Hand,
                Foreground = TextCol,
                Background = primary ? AccentCol : PanelBg,
                BorderBrush = primary ? AccentCol : BorderCol,
                BorderThickness = new Thickness(1)
            };
        }
    }

    public partial class MainWindow
    {
        Button syncMetadataBtnV1430;
        public Button SyncMetadataBtnForTestV1430 { get { return syncMetadataBtnV1430; } }

        Button BuildSyncMetadataButtonV1430()
        {
            var b = MakeButton("Sync Metadata…", false, (s, e) => OpenBatchMetadataDialogV1430());
            b.Tag = "SyncMetadataV1430";
            b.FontSize = 11.5;
            b.Padding = new Thickness(8, 3, 8, 3);
            b.Margin = new Thickness(4, 0, 2, 0);
            b.Height = 26;
            b.VerticalAlignment = VerticalAlignment.Center;
            b.ToolTip = "Batch-sync ARCropolis thumbnails (preview.webp) and descriptions (info.toml) for GameBanana-linked Smash mods.";
            b.Visibility = Visibility.Collapsed;
            syncMetadataBtnV1430 = b;
            return b;
        }

        void UpdateSyncMetadataButtonVisibilityV1430()
        {
            if (syncMetadataBtnV1430 != null)
                syncMetadataBtnV1430.Visibility = activePage == AppPage.Smash ? Visibility.Visible : Visibility.Collapsed;
            SyncArcGroupPanelV189();
        }

        public void OpenPerModMetadataDialogV1430(ComponentRow r)
        {
            if (!ArcMetadataV1430.IsArcModV17127(r))
            {
                AppendLog("Sync ARCropolis Metadata is for Smash ARCropolis mods.");
                return;
            }
            SetRowStatusMessage((string.IsNullOrEmpty(r.GameBananaId) ? "Preparing ARCropolis metadata for " : "Fetching GameBanana metadata for ") + r.Component + "…");
            Task.Run(() =>
            {
                ISwitchFs fs = null;
                ArcModMetadataV1430 meta = null;
                try
                {
                    fs = OpenArcFsV1429();
                    meta = ArcMetadataV1430.FetchMetadataForRow(r, fs);
                    if (meta != null && string.IsNullOrEmpty(meta.CustomImagePath) && meta.PreviewUrls.Count == 0)
                    {
                        string dir127 = ResolveLocalModDirForDetailsV170(r);
                        if (!string.IsNullOrEmpty(dir127))
                            meta.CustomImagePath = ModThumbnailsV161.Resolve(dir127, r.Component);
                    }
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(() => AppendLog("Could not load metadata for " + r.Component + ": " + ex.Message)));
                    return;
                }
                var fs2 = fs; var meta2 = meta;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    var dlg = new ArcMetadataEditDialogV1430(this, meta2);
                    dlg.ShowDialog();
                    if (!dlg.Confirmed)
                    {
                        AppendLog("ARCropolis metadata sync cancelled for " + r.Component + ".");
                        SetRowStatusMessage("Cancelled.");
                        return;
                    }
                    SetRowStatusMessage("Saving ARCropolis metadata for " + r.Component + "…");
                    Task.Run(() =>
                    {
                        ArcMetadataWriteResultV1430 res;
                        try
                        {
                            var writeFs = fs2 ?? OpenArcFsV1429();
                            var target = writeFs != null ? PushEngine.Wrap(writeFs, null) : null;
                            int hb = target != null && !isTestMode && !Program.SelfTestRunV1422 ? PushEngine.HeartbeatState(target) : 0;
                            if (hb == 1)
                                res = new ArcMetadataWriteResultV1430 { Ok = false, Message = "Smash is running on the Switch — close Smash before writing metadata." };
                            else
                                res = ArcMetadataV1430.WriteMetadataToMod(writeFs, target, dlg.Metadata);
                        }
                        catch (Exception ex) { res = new ArcMetadataWriteResultV1430 { Ok = false, Message = "Metadata save failed: " + ex.Message }; }
                        var r2 = res;
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            AppendLog(r2.Message);
                            SetRowStatusMessage(r2.Message);
                        }));
                    });
                }));
            });
        }

        public void OpenBatchMetadataDialogV1430()
        {
            var linked = smashRows.Where(r => ArcMetadataV1430.IsLinkedArcMod(r)).ToList();
            if (linked.Count == 0)
            {
                AppendLog("No GameBanana-linked Smash ARCropolis mods found. Link a mod to GameBanana first.");
                SetRowStatusMessage("No GameBanana-linked ARCropolis mods found.");
                return;
            }
            SetRowStatusMessage("Checking existing info.toml & preview.webp across " + linked.Count + " linked mod(s)…");
            Task.Run(() =>
            {
                ISwitchFs fs = null;
                try { fs = OpenArcFsV1429(); } catch { }
                var list = new List<ArcBatchItemV1430>();
                foreach (var r in linked)
                {
                    string rel = ArcMetadataV1430.ModFolderRelPath(r);
                    string folder = ModConflictDetector.ExtractModFolderName(r);
                    bool hasToml = false, hasWebp = false;
                    if (fs != null && !string.IsNullOrEmpty(rel))
                    {
                        try { hasToml = fs.Exists(rel + "/info.toml"); } catch { }
                        try { hasWebp = fs.Exists(rel + "/preview.webp"); } catch { }
                    }
                    list.Add(new ArcBatchItemV1430
                    {
                        Row = r,
                        ModName = !string.IsNullOrEmpty(r.Component) ? r.Component : folder,
                        ModFolder = folder,
                        ModRelPath = rel,
                        GameBananaId = r.GameBananaId,
                        HasInfoToml = hasToml,
                        HasPreviewWebp = hasWebp
                    });
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    SetRowStatusMessage("");
                    var dlg = new ArcMetadataBatchDialogV1430(this, list, () => OpenArcFsV1429(), msg => Dispatcher.BeginInvoke(new Action(() => AppendLog(msg))));
                    dlg.ShowDialog();
                }));
            });
        }
    }
}
