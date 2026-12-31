using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace SwitchAutoUpdater
{
    // v2.2.12: one offline test for the Wi-Fi / USB limit warning and read-only Full check.
    public static class SelfTestV2212
    {
        sealed class Usb : RemoteUsbFsV210
        {
            readonly FakeFtpFsV221 f;
            public int Writes;
            public Usb(FakeFtpFsV221 f) { this.f = f; }
            public override string Kind { get { return "usb"; } }
            public override string Describe() { return "fake USB Bridge"; }
            public override bool Alive() { return true; }
            protected override List<FsEntry> ListCore(string dir) { return f.List(dir); }
            protected override FsEntry StatCore(string rel) { return null; }
            protected override void ReadCore(string rel, long offset, long count, Stream dst)
            {
                var b = f.ReadBytes(rel, int.MaxValue - 1);
                if (b == null) throw new FileNotFoundException(rel);
                for (int o = (int)offset; o < b.Length && o < offset + count; o += 65536)
                    dst.Write(b, o, (int)Math.Min(65536, Math.Min(b.Length - o, offset + count - o)));
            }
            protected override void WriteCore(string rel, Stream src, long length) { Writes++; throw new IOException("write"); }
            protected override void MkDirCore(string rel) { Writes++; throw new IOException("write"); }
            protected override void DeleteCore(string rel, bool dir) { Writes++; throw new IOException("write"); }
        }

        static List<FrameworkElement> Find(DependencyObject d, string tag)
        {
            var res = new List<FrameworkElement>();
            if (d == null) return res;
            var fe = d as FrameworkElement;
            if (fe != null && (fe.Tag as string) == tag && fe.Visibility == Visibility.Visible) res.Add(fe);
            foreach (var c in LogicalTreeHelper.GetChildren(d)) { var dc = c as DependencyObject; if (dc != null) res.AddRange(Find(dc, tag)); }
            return res;
        }

        static DeepFileMatchV2211.ArcEntry Entry(string p, byte[] b)
        {
            return new DeepFileMatchV2211.ArcEntry { Path = "Pack/" + p, Size = b.Length, Crc32 = DeepFileMatchV2211.Crc32Bytes(b, 0, b.Length), HasCrc = true };
        }

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v2212_" + Guid.NewGuid().ToString("N"));
            var prevFs = RemoteModScanV221.FsOverrideForTest;
            string prevRoot = SourceRankerV2200.RootOverride, prevDir = ScanResultCacheV226.DirOverrideForTest;
            var prevHttp = SourceRankerV2200.HttpHookForTest;
            var prevUps = DeepFileMatchV2211.UploadsHookForTest;
            var prevEntry = DeepFileMatchV2211.EntryBytesHookForTest;
            var prevLookup = BulkLinkEngineV2125.LookupHookForTest;
            var prevScan = BulkLinkEngineV2125.ScanHookForTestV2200;
            var prevConfirm = WifiLimitV2212.ConfirmForTest;
            bool prevIgnore = ScanResultCacheV226.IgnoreCacheV226;
            var prevProg = ScanProgressV2210.Current;
            var windows = new List<Window>();
            const string name = "201. v2.2.12: Wi-Fi and USB limits show a notice and cached per-mod marker, settled matches stay unmarked, Full check streams and caches CRCs, honors Cancel, and local SD and Emulator Mode show nothing";
            try
            {
                Directory.CreateDirectory(tmp);
                SourceRankerV2200.RootOverride = Path.Combine(tmp, "none");
                ScanResultCacheV226.DirOverrideForTest = Path.Combine(tmp, "cache");
                ScanResultCacheV226.IgnoreCacheV226 = false;
                BulkLinkEngineV2125.LookupHookForTest = null;
                BulkLinkEngineV2125.ScanHookForTestV2200 = null;
                SourceRankerV2200.ClearCache();

                var ftp = new FakeFtpFsV221();
                var a = new byte[5 * 1024 * 1024]; for (int i = 0; i < a.Length; i += 4096) a[i] = (byte)(i / 4096 + 3);
                var b2 = new byte[5 * 1024 * 1024 + 17]; b2[123] = 77;
                string mod = "Zenvoria2212", settledMod = "ZenvoriaSettled2212";
                ftp.Add("ultimate/mods/" + mod + "/ui/zen_a.dat", a);
                ftp.Add("ultimate/mods/" + mod + "/ui/zen_b.dat", b2);
                byte[] info = Encoding.UTF8.GetBytes("display_name = \"Zenvoria Settled Interface\"\nauthors = \"ZenAuthor\"\n");
                ftp.Add("ultimate/mods/" + settledMod + "/ui/zen_a.dat", a);
                ftp.Add("ultimate/mods/" + settledMod + "/ui/zen_b.dat", b2);
                ftp.Add("ultimate/mods/" + settledMod + "/info.toml", info);
                RemoteModScanV221.FsOverrideForTest = ftp;

                var row = new ComponentRow { Component = mod, ModFolder = mod, IsCosmeticMod = true, SwitchPath = "ultimate/mods/" + mod };
                var row2 = new ComponentRow { Component = settledMod, ModFolder = settledMod, IsCosmeticMod = true, SwitchPath = "ultimate/mods/" + settledMod };
                bool useSettled = false;
                SourceRankerV2200.HttpHookForTest = u =>
                {
                    if (u.Contains("ProfilePage")) return "";
                    return "{\"_aRecords\":[{\"_idRow\":" + (useSettled ? "991213" : "991212") + ",\"_sModelName\":\"Mod\",\"_sName\":\"" + (useSettled ? "Zenvoria Settled Interface" : mod) + "\",\"_aSubmitter\":{\"_sName\":\"ZenAuthor\"}}]}";
                };
                DeepFileMatchV2211.UploadsHookForTest = id =>
                {
                    var es = new List<DeepFileMatchV2211.ArcEntry>();
                    if (useSettled && id == "991214") es.Add(Entry("info.toml", info));
                    else if (useSettled) { es.Add(Entry("ui/zen_a.dat", a)); es.Add(Entry("ui/zen_b.dat", b2)); }
                    else { es.Add(Entry("ui/zen_a.dat", a)); es.Add(Entry("ui/zen_b.dat", b2)); }
                    return new List<DeepFileMatchV2211.UploadIndex> { new DeepFileMatchV2211.UploadIndex { UploadId = "1", FileName = "z.zip", Url = "https://example.invalid/z2212.zip", FileSize = a.Length + b2.Length, Entries = es } };
                };
                DeepFileMatchV2211.EntryBytesHookForTest = (u, ae) => ae.Path.EndsWith("info.toml") ? info : null;

                var first = BulkLinkEngineV2125.ScanItem(row, BulkLinkEngineV2125.Deep, CancellationToken.None);
                var limit = first.WifiLimitV2212;
                bool limited = limit != null && limit.Count() == 2 && limit.Total() == a.Length + b2.Length && ftp.StreamReadsV2212 == 0;
                var reopened = BulkLinkEngineV2125.ScanItem(row, BulkLinkEngineV2125.Auto, CancellationToken.None);
                bool persisted = reopened.WifiLimitV2212 != null && reopened.WifiLimitV2212.Count() == 2 && ScanResultCacheV226.SCORING_VERSION == "2.2.11-1";

                // An older 2.2.11 cache entry has no marker field and must remain usable.
                bool legacy = false;
                var cacheFiles = Directory.Exists(ScanResultCacheV226.DirOverrideForTest) ? Directory.GetFiles(ScanResultCacheV226.DirOverrideForTest, "*.json") : new string[0];
                foreach (var cf in cacheFiles)
                {
                    var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                    var dict = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(cf));
                    string original = File.ReadAllText(cf);
                    dict.Remove("WifiLimitV2212");
                    File.WriteAllText(cf, ser.Serialize(dict));
                    bool stale;
                    legacy = ScanResultCacheV226.TryGet(row, BulkLinkEngineV2125.Deep, 1, out stale) != null;
                    File.WriteAllText(cf, original);
                    break;
                }

                useSettled = true; SourceRankerV2200.ClearCache();
                var hs = SourceRankerV2200.Inspect(row2, true);
                // The large files are skipped for the first candidate; info.toml then verifies the second candidate.
                var settled = DeepFileMatchV2211.RunForNonSkin(hs, new List<RankedCandidateV2200> {
                    new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "991213", Name = "A" }, Confidence = 45, Order = 45 },
                    new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "991214", Name = "B" }, Confidence = 40, Order = 40 }
                }, "", CancellationToken.None, null);
                bool settledOk = hs.WifiLimitV2212 == null && settled.Count > 0 && settled[0].Confidence >= 90;
                useSettled = false; SourceRankerV2200.ClearCache();

                var rows = new List<ComponentRow> { row };
                var all = new BulkLinkSourcesDialogV2125(null, null, rows); windows.Add(all);
                var cat = new BulkLinkSourcesDialogV2125(null, "UI", rows); windows.Add(cat);
                bool ui = true;
                foreach (var d in new[] { all, cat })
                {
                    d.StartScan(BulkLinkEngineV2125.Deep);
                    d.SetShowAllForTestV2210();
                    foreach (var it in d.ItemsForTest) it.Checked = true;
                    d.SetShowAllForTestV2210();
                    ui = ui && Find(d, "WifiLimitNoticeV2212").Count == 1 && Find(d, "WifiLimitMarkerV2212").Count == 1
                        && Find(d, "FullCheckV2212").Count == 1 && Find(d, "FullCheckSelectedV2212").Count == 1;
                }
                var single = SourceRankerV2200.DeepForDialog(row, ftp, CancellationToken.None, null);
                var sd = new GameBananaCandidatesDialog(null, row, l => { }, () => { }, single, true); windows.Add(sd);
                bool singleOk = Find(sd, "WifiLimitNoticeV2212").Count == 1 && Find(sd, "FullCheckV2212").Count == 1;

                // Cancel in the middle of a streamed download: no partial CRC is cached and the marker stays.
                string confirmed = "";
                WifiLimitV2212.ConfirmForTest = t => { confirmed = t; return true; };
                ftp.StreamHookV2212 = null;
                bool cancelOk;
                {
                    int before = ftp.StreamReadsV2212;
                    var cts = new CancellationTokenSource();
                    ftp.StreamHookV2212 = () => cts.Cancel();
                    var rt = RemoteModScanV221.OpenFor(row, ftp);
                    uint c;
                    bool threw = false;
                    try { WifiLimitV2212.Check(rt, "ui/zen_a.dat", false, cts.Token, out c); }
                    catch (OperationCanceledException) { threw = true; }
                    ftp.StreamHookV2212 = null;
                    cancelOk = threw && ftp.StreamReadsV2212 == before + 1 && !WifiLimitV2212.TryCached(rt, "ui/zen_a.dat", out c);
                }

                var tree = RemoteModScanV221.OpenFor(row, ftp);
                bool limitedRead = tree.ReadImage("ui/zen_a.dat", 4 * 1024 * 1024) == null;
                int progress = 0;
                // The dialog sets its own progress callback; its per-mod state records the outcome.
                var target = all.ItemsForTest.First(i => i.Row == row);
                all.FullCheckV2212(new List<BulkLinkItemV2125> { target });
                bool fullOk = target.WifiLimitV2212 == null && target.Confidence == 100 && target.DeepStateV2210 == "done"
                    && ftp.StreamBytesV2212 > 0 && confirmed.Contains("Download size: 10.0 MB");
                int streamed = ftp.StreamReadsV2212;

                var again = BulkLinkEngineV2125.ScanItem(row, BulkLinkEngineV2125.Auto, CancellationToken.None);
                ScanResultCacheV226.BypassThreadV226 = true;
                BulkLinkItemV2125 repeat;
                try
                {
                    ScanProgressV2210.Current = (d, t, m) => { if (m.StartsWith("Full check:")) progress++; };
                    WifiLimitV2212.Full = new FullCheckRequestV2212 { Info = limit, Ct = CancellationToken.None };
                    repeat = BulkLinkEngineV2125.ScanItem(row, BulkLinkEngineV2125.Deep, CancellationToken.None);
                }
                finally { ScanResultCacheV226.BypassThreadV226 = false; WifiLimitV2212.Full = null; ScanProgressV2210.Current = prevProg; }
                bool cacheOk = streamed > 0 && ftp.StreamReadsV2212 == streamed && again.WifiLimitV2212 == null && again.Confidence == 100
                    && repeat.WifiLimitV2212 == null && repeat.Confidence == 100 && progress == 0;

                var usb = new Usb(ftp);
                string prevPrefs2213 = UiPrefsV166.OverridePathForTest;
                UiPrefsV166.OverridePathForTest = Path.Combine(tmp, "ui_prefs.json");
                FileReadLimitV2213.SdUsbMb = 4;   // v2.2.13: USB default is now 100 MB; use 4 MB so the USB marker still applies
                var usbTree = new RemoteModTreeV221(usb, "ultimate/mods/" + mod);
                var uh = new ScanHintsV2200 { Display = mod, Folder = mod, Kind = "ui", Dir = "remote:/" + usbTree.Base, TreeV226 = usbTree, DeepV226 = true };
                DeepFileMatchV2211.RunForNonSkin(uh, new List<RankedCandidateV2200> { new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "991212", Name = mod }, Confidence = 40, Order = 40 } }, "", CancellationToken.None, null);
                bool usbOk = uh.WifiLimitV2212 != null && uh.WifiLimitV2212.Connection == "USB Bridge" && WifiLimitV2212.Notice(usb).StartsWith("USB Bridge:");
                WifiLimitV2212.Full = new FullCheckRequestV2212 { Info = uh.WifiLimitV2212, Ct = CancellationToken.None };
                try { DeepFileMatchV2211.RunForNonSkin(uh, new List<RankedCandidateV2200> { new RankedCandidateV2200 { Gb = new GbSearchCandidate { ModId = "991212", Name = mod }, Confidence = 40, Order = 40 } }, "", CancellationToken.None, null); }
                finally { WifiLimitV2212.Full = null; }
                usbOk = usbOk && uh.WifiLimitV2212 == null && usb.Writes == 0;
                FileReadLimitV2213.SdUsbMb = FileReadLimitV2213.DefaultSdUsbMb;
                UiPrefsV166.OverridePathForTest = prevPrefs2213;

                RemoteModScanV221.FsOverrideForTest = new LocalSdFs(tmp);
                all.SetShowAllForTestV2210();
                bool localOk = WifiLimitV2212.Notice(RemoteModScanV221.RemoteSource(null)).Length == 0 && Find(all, "WifiLimitMarkerV2212").Count == 0
                    && Find(all, "WifiLimitNoticeV2212").Count == 0 && Find(all, "FullCheckSelectedV2212").Count == 0;
                RemoteModScanV221.FsOverrideForTest = ftp;
                bool emuOk;
                try
                {
                    EmulatorModeV200.Enter(new EmulatorTargetV200 { SdRoot = tmp, ModsRoot = tmp, DataRoot = tmp });
                    all.SetShowAllForTestV2210();
                    emuOk = WifiLimitV2212.Notice(ftp).Length == 0 && Find(all, "WifiLimitMarkerV2212").Count == 0 && Find(all, "WifiLimitNoticeV2212").Count == 0;
                }
                finally { EmulatorModeV200.Leave(); }
                bool readOnly = ftp.Writes == 0 && usb.Writes == 0;

                bool ok = limited && persisted && legacy && settledOk && ui && singleOk && cancelOk && limitedRead && fullOk && cacheOk && usbOk && localOk && emuOk && readOnly;
                check(name, ok, "limited=" + limited + " persisted=" + persisted + " legacy=" + legacy + " settled=" + settledOk + " (" + (settled.Count > 0 ? settled[0].Confidence.ToString() : "-") + ") ui=" + ui
                    + " single=" + singleOk + " cancel=" + cancelOk + " limitedRead=" + limitedRead + " full=" + fullOk + " (" + target.Confidence + "%, " + target.DeepStateV2210 + ") cache=" + cacheOk
                    + " usb=" + usbOk + " local=" + localOk + " emu=" + emuOk + " readonly=" + readOnly);
            }
            catch (Exception ex) { check(name, false, ex.ToString()); }
            finally
            {
                foreach (var w in windows) try { w.Close(); } catch { }
                WifiLimitV2212.Full = null;
                WifiLimitV2212.ConfirmForTest = prevConfirm;
                ScanProgressV2210.Current = prevProg;
                RemoteModScanV221.FsOverrideForTest = prevFs;
                SourceRankerV2200.RootOverride = prevRoot;
                ScanResultCacheV226.DirOverrideForTest = prevDir;
                ScanResultCacheV226.IgnoreCacheV226 = prevIgnore;
                SourceRankerV2200.HttpHookForTest = prevHttp;
                SourceRankerV2200.ClearCache();
                DeepFileMatchV2211.UploadsHookForTest = prevUps;
                DeepFileMatchV2211.EntryBytesHookForTest = prevEntry;
                BulkLinkEngineV2125.LookupHookForTest = prevLookup;
                BulkLinkEngineV2125.ScanHookForTestV2200 = prevScan;
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
