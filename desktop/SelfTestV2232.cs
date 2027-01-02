// v2.2.32: lean checks for the Verify files window and direct download links.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2232
    {
        class FakeFs : ISwitchFs
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            public int Deletes;
            public string Describe() { return "test"; }
            public bool Exists(string rel) { lock (Files) return Files.ContainsKey(rel.Replace('\\', '/')); }
            public List<FsEntry> List(string relDir) { return new List<FsEntry>(); }
            public byte[] ReadBytes(string rel, int maxBytes) { lock (Files) { byte[] b; return Files.TryGetValue(rel.Replace('\\', '/'), out b) ? (byte[])b.Clone() : null; } }
            public byte[] ReadRange(string rel, long offset, int count)
            {
                var b = ReadBytes(rel, int.MaxValue);
                if (b == null) return null;
                return b.Skip((int)offset).Take(count).ToArray();
            }
            public bool DeleteFile(string rel) { Deletes++; return false; }
        }

        static bool Pump(Func<bool> until)
        {
            var end = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < end)
            {
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);
                if (until()) return true;
                Thread.Sleep(15);
            }
            return until();
        }

        public static void Run(Action<string, bool, string> check)
        {
            string prevCustom = SourceLinks.CustomPathOverride;
            var prevDl = SourceLinks.DownloadHookForTest;
            var prevVdl = VerifyFilesV2223.DownloadHookForTest;
            var prevAssets = VerifyFilesV2223.AssetUrlsHookForTest;
            var prevInst = VerifyFilesV2223.InstalledHookForTest;
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v2232_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            MainWindow win = null;
            var emuPrev = EmulatorModeV200.Active;
            try
            {
                SourceLinks.CustomPathOverride = Path.Combine(tmp, "custom_sources.json");
                try
                {
                    string[] good = {
                        "https://example.com/download/12345",
                        "https://example.com/download?id=123",
                        "https://example.com/download/?id=123",
                        "https://example.com/download.php?id=123",
                        "https://gamebanana.com/dl/12345",
                        "https://raw.githubusercontent.com/owner/repo/main/switch/app.nro",
                        "https://example.com/releases/app.7z?token=abc",
                        "https://gitlab.com/owner/repo/-/releases/v1.0/downloads/app.zip"
                    };
                    var bad = new List<string>();
                    foreach (var u in good)
                    {
                        var n = SourceLinks.Normalize(u);
                        if (!n.Ok || n.DirectUrl != u) bad.Add(u);
                    }
                    var gh = SourceLinks.Normalize("https://github.com/owner/repo/");
                    var api = SourceLinks.Normalize("https://api.github.com/repos/owner/repo");
                    if (!gh.Ok || gh.Repo != "owner/repo" || gh.DirectUrl.Length != 0) bad.Add("github");
                    if (!api.Ok || api.Repo != "owner/repo") bad.Add("api.github");
                    if (SourceLinks.Normalize("https://example.com/index.html").Ok) bad.Add("html accepted");
                    if (SourceLinks.Normalize("https://example.com/").Ok) bad.Add("home accepted");
                    check("v2.2.32 legitimate extensionless downloads and GitHub links are still accepted", bad.Count == 0, string.Join(", ", bad.ToArray()));
                }
                catch (Exception ex) { check("v2.2.32 direct link normalization", false, ex.ToString()); }

                byte[] installed = Encoding.UTF8.GetBytes("PPSSPP-test-binary");
                byte[] archive = Convert.FromBase64String("N3q8ryccAASH7b3IigAAAAAAAAAUAAAAAAAAAI91mG4BABFQUFNTUFAtdGVzdC1iaW5hcnkA4AB8AGxdAACBMweuD89dLwwHsMPaKtdYZKyzeM5U3aaNkbYbBEh+mHarMbJDwt+GOfrguOS2qC7oPm+JLJkHYJ7gPTUlSNNIOH/uAkySOzc1YoB2V/bbUpBKXVM6B7PiYEXXE9foCbpibaCwXDOWAAAAAAAXBhYBCXQABwsBAAEhIQEYDH0AAA==");
                var fs = new FakeFs();
                try
                {
                    fs.Files["switch/ppsspp/PPSSPP_GL.nro"] = (byte[])installed.Clone();
                    var row = new ComponentRow { Component = "PPSSPP v2232 test", CatalogId = "hb-ppsspp", Category = "Homebrew App", Installed = "v1.9.3-476", SwitchPath = "switch/ppsspp/PPSSPP_GL.nro", OnSwitch = "yes" };
                    bool saved = CategoryBulkLinkV1420.Save(new BulkLinkCandidateV1420 { Row = row, LinkTarget = "https://www.ppsspp.org/legacybuilds/", CandidateName = "PPSSPP", Mode = "single" });
                    byte[] served = archive;
                    string requested = "";
                    SourceLinks.DownloadHookForTest = (url, dest) => { requested = url; File.WriteAllBytes(dest, served); return true; };
                    SourceLinks.ApplyToRow(row, fs, true);
                    string same = row.Status;
                    string sameCompat = row.Compat;
                    fs.Files["switch/ppsspp/PPSSPP_GL.nro"] = new byte[] { 1, 2, 3 };
                    SourceLinks.ApplyToRow(row, fs, true);
                    string different = row.Status;
                    served = Encoding.UTF8.GetBytes("<!DOCTYPE html><html><body>not a file</body></html>");
                    string tag, detail;
                    string html = SourceLinks.DownloadRelease(SourceLinks.ResolveRow(row), "Homebrew App", Path.Combine(tmp, "html"), out tag, out detail);
                    bool ok = saved && requested == "https://www.ppsspp.org/files/Switch/Release_PPSSPP_Standalone_11.09.2024.7z"
                        && same == "Up to date" && different == "Update available" && html.Length == 0 && detail.Contains("web page") && fs.Deletes == 0;
                    string sevenPath = Path.Combine(tmp, "selected-test.7z");
                    File.WriteAllBytes(sevenPath, archive);
                    string sevenDir = Path.Combine(tmp, "selected-test");
                    System.Collections.Generic.List<string> sevenFiles;
                    string sevenErr;
                    bool sevenOk = EmbeddedSharpCompressV1771.TryExtract7zSelectedV2232(sevenPath, sevenDir,
                        all => (Func<string, bool>)(n => n.EndsWith("PPSSPP_GL.nro", StringComparison.OrdinalIgnoreCase)), out sevenFiles, out sevenErr);
                    sevenOk = sevenOk && Directory.Exists(sevenDir) && Directory.GetFiles(sevenDir, "PPSSPP_GL.nro", SearchOption.AllDirectories)
                        .Any(f => File.ReadAllBytes(f).SequenceEqual(installed));
                    ok = ok && sevenOk;
                    check("v2.2.32 saved PPSSPP link checks the .7z member and refuses HTML downloads", ok,
                        "same=" + same + " different=" + different + " html=" + detail + " requested=" + requested + " " + (ok ? "" : sameCompat));
                }
                catch (Exception ex) { check("v2.2.32 PPSSPP update check", false, ex.ToString()); }

                try
                {
                    EmulatorModeV200.Leave();
                    win = new MainWindow(true);
                    win.Show();
                    var bar = win.ToolbarBarForTest;
                    var btn = win.VerifyButtonForTestV2232;
                    double opacity = btn.Opacity;
                    bar.Children.Add(new Button { Content = "Later utility" });
                    win.UpdateLayout();
                    Pump(() => bar.Children[bar.Children.Count - 1] == btn);
                    bool last = bar.Children[bar.Children.Count - 1] == btn;
                    bar.Children.Remove(btn);
                    bar.Children.Insert(0, btn);
                    win.ReorderUtilitiesForTestV2232();
                    last = last && bar.Children[bar.Children.Count - 1] == btn;

                    var page = win.PageRowsForTestV1425(false);
                    page.Clear();
                    win.PageRowsForTestV1425(true).Clear();
                    var all = (List<ComponentRow>)typeof(MainWindow).GetField("allRows", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(win);
                    all.Clear();

                    var fs2 = new FakeFs();
                    fs2.Files["switch/a.nro"] = (byte[])installed.Clone();
                    fs2.Files["switch/b.nro"] = new byte[] { 9 };
                    ISwitchFs current = null;
                    int opens = 0;
                    bool block = false;
                    var release = new ManualResetEvent(false);
                    win.VerifySourceHookForTestV2232 = () => { Interlocked.Increment(ref opens); return current; };

                    win.StartVerifyForTestV2232(false);
                    bool missing = Pump(() => win.VerifyRunForTestV2232.Finished) && win.VerifyRunForTestV2232.Message.Contains("No Switch or SD card");
                    win.VerifyRunForTestV2232.Window.Close();

                    current = fs2;
                    win.StartVerifyForTestV2232(false);
                    bool empty = Pump(() => win.VerifyRunForTestV2232.Finished) && win.VerifyRunForTestV2232.Message.Contains("no files to verify");
                    win.VerifyRunForTestV2232.Window.Close();

                    page.Add(new ComponentRow { Component = "A", Category = "Homebrew App", Repo = "test/a", Installed = "1.0", SwitchPath = "switch/a.nro" });
                    page.Add(new ComponentRow { Component = "B", Category = "Homebrew App", Repo = "test/b", Installed = "1.0", SwitchPath = "switch/b.nro" });
                    page.Add(new ComponentRow { Component = "C", Category = "Homebrew App", Repo = "", Installed = "1.0", SwitchPath = "switch/c.nro" });
                    VerifyFilesV2223.InstalledHookForTest = null;
                    VerifyFilesV2223.AssetUrlsHookForTest = (repo, tag) => new List<string> { "https://github.com/" + repo + "/releases/download/" + tag + "/" + repo.Substring(repo.Length - 1) + ".nro" };
                    VerifyFilesV2223.DownloadHookForTest = (url, tag) => { if (block) release.WaitOne(10000); return installed; };

                    block = true;
                    int before = opens;
                    win.StartVerifyForTestV2232(true);
                    var auto = win.VerifyRunForTestV2232;
                    bool notice = auto.Window == null && win.VerifyNoticeForTestV2232 != null && win.VerifyNoticeForTestV2232.Visibility == Visibility.Visible;
                    win.StartVerifyForTestV2232(true);
                    bool duplicate = Object.ReferenceEquals(auto, win.VerifyRunForTestV2232);
                    win.StartVerifyForTestV2232(false);
                    duplicate = duplicate && Object.ReferenceEquals(auto, win.VerifyRunForTestV2232) && auto.Window != null && auto.Window.IsVisible;
                    release.Set();
                    bool finished = Pump(() => auto.Finished);
                    block = false;
                    bool results = finished && auto.Results.Count == 3 &&
                        auto.Results.Count(r => r.Result == VerifyFilesV2223.Verified) == 1 &&
                        auto.Results.Count(r => r.Result == VerifyFilesV2223.Differs) == 1 &&
                        auto.Results.Count(r => r.Result == VerifyFilesV2223.Couldnt) == 1 &&
                        VerifyFilesV2223.SortedV2232(auto.Results)[0].Name == "B";
                    bool fits = auto.Window != null && auto.Window.Width <= 1366 && auto.Window.Height <= 768;
                    string detail = "missing=" + missing + " empty=" + empty + " notice=" + notice + " duplicate=" + duplicate + " last=" + last +
                                    " results=" + string.Join("; ", auto.Results.Select(r => r.Name + ":" + r.Result + ":" + r.Detail).ToArray()) + " opens=" + (opens - before);
                    int opensDuringDuplicateCheck = opens - before;
                    if (auto.Window != null) auto.Window.Close();

                    // Automatic completion without an open window leaves a non-modal notice.
                    win.StartVerifyForTestV2232(true);
                    var auto2 = win.VerifyRunForTestV2232;
                    bool autoDone = Pump(() => auto2.Finished) && auto2.Window == null && win.VerifyNoticeForTestV2232.Visibility == Visibility.Visible;

                    block = true;
                    release.Reset();
                    win.StartVerifyForTestV2232(false);
                    var cancel = win.VerifyRunForTestV2232;
                    cancel.Window.CancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    release.Set();
                    bool cancelled = Pump(() => cancel.Finished) && cancel.Cancelled;
                    cancel.Window.Close();
                    block = false;

                    win.VerifySourceHookForTestV2232 = () => { throw new IOException("test connection error"); };
                    win.StartVerifyForTestV2232(false);
                    var error = win.VerifyRunForTestV2232;
                    bool errored = Pump(() => error.Finished) && error.Window.Status.Text.Contains("test connection error");
                    error.Window.Close();

                    string sd = Path.Combine(tmp, "emu");
                    Directory.CreateDirectory(sd);
                    EmulatorModeV200.Enter(new EmulatorTargetV200 { Name = "Test emulator", SdRoot = sd });
                    win.VerifySourceHookForTestV2232 = () => fs2;
                    win.StartVerifyForTestV2232(false);
                    var em = win.VerifyRunForTestV2232;
                    bool emu = Pump(() => em.Finished) && em.Results.Count == 3 && em.Window.Title.Contains("Emulator Mode");
                    em.Window.Close();
                    EmulatorModeV200.Leave();

                    bool readOnly = fs2.Deletes == 0 && fs2.Files.Count == 2 && fs2.Files["switch/b.nro"][0] == 9;
                    bool ok = last && btn.Opacity == opacity && missing && empty && notice && duplicate && results && fits && autoDone && cancelled && errored && emu && readOnly && opensDuringDuplicateCheck == 1;
                    check("v2.2.32 Verify files stays last and shows read-only results, automatic notices, cancellation and errors", ok,
                        detail + " fits=" + fits + " autoDone=" + autoDone + " cancelled=" + cancelled + " errored=" + errored + " emu=" + emu + " readOnly=" + readOnly);
                }
                catch (Exception ex) { check("v2.2.32 Verify files window", false, ex.ToString()); }
            }
            finally
            {
                EmulatorModeV200.Leave();
                if (emuPrev != null) EmulatorModeV200.Enter(emuPrev);
                try
                {
                    if (win != null)
                    {
                        var r = win.VerifyRunForTestV2232;
                        if (r != null && r.Window != null && !r.Window.IsClosedV2232) r.Window.Close();
                        win.Close();
                    }
                }
                catch { }
                SourceLinks.CustomPathOverride = prevCustom;
                SourceLinks.DownloadHookForTest = prevDl;
                VerifyFilesV2223.DownloadHookForTest = prevVdl;
                VerifyFilesV2223.AssetUrlsHookForTest = prevAssets;
                VerifyFilesV2223.InstalledHookForTest = prevInst;
                try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
