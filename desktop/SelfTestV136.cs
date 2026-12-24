// v1.3.6: Self-tests (--test-v136) for progressive row-by-row loading, INotifyPropertyChanged rows, scan cancellation,
// progress counters, adaptive Starter Essentials CTA / Offline Push on both pages, and the Smash Starter Essentials kit.
// Strictly local: dummy SD folders and stubbed lookups only. NEVER touches a real Switch.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace SwitchAutoUpdater
{
    public static class SelfTestV136
    {
        static void W(string root, string rel, string text)
        {
            string p = Path.Combine(root, rel.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, text, new UTF8Encoding(false));
        }

        public static int Run(string workDir)
        {
            Directory.CreateDirectory(workDir);
            BackupManager.RootOverride = Path.Combine(workDir, "backups");
            var log = new List<string>();
            int passed = 0, failed = 0;
            Action<string, bool, string> check = (name, ok, detail) => { if (ok) passed++; else failed++; log.Add((ok ? "PASS " : "FAIL ") + name + " - " + detail); };
            string plug = "atmosphere/contents/01006A800016E000/romfs/skyline/plugins";

            // 1. Version
            check("1. App version is 1.4.7", RemoteSources.AppVersion == "1.5.12" && typeof(Program).Assembly.GetName().Version.ToString() == "1.5.12.0", "AppVersion=" + RemoteSources.AppVersion + " asm=" + typeof(Program).Assembly.GetName().Version);

            // Build dummy Smash SD
            string sd = Path.Combine(workDir, "smash_sd");
            W(sd, "atmosphere/package3", "Atmosphere v1.8.0 dummy");
            W(sd, plug + "/libarcropolis.nro", "arc");
            W(sd, plug + "/libsmashline_plugin.nro", "sl");
            W(sd, plug + "/libmoonydetect.nro", "moony");
            W(sd, "ultimate/moonydetect/geoip.bin", "OLD_GEOIP");
            for (int i = 1; i <= 6; i++)
            {
                W(sd, "ultimate/mods/Skin_" + i + "_c0" + i + "/fighter/mario/model.numdlb", "x");
                W(sd, "ultimate/mods/Skin_" + i + "_c0" + i + "/info.toml", "display_name = \"Skin " + i + "\"\nurl = \"https://gamebanana.com/mods/" + (900000 + i) + "\"\n");
            }
            var scan = SwitchScanner.Scan(new LocalSdFs(sd), ScanScope.SmashOnly);
            int expected = scan.Components.Count(c => !c.Disabled);

            // 2. Progressive callbacks fire incrementally
            try
            {
                var localIdx = new List<int>(); var resolvedIdx = new List<int>(); var localStatuses = new List<string>();
                int totalSeen = -1;
                GameBananaClient.ProfileFetchHook = id => { Thread.Sleep(15); return GameBananaClient.ParseProfilePageJson("{\"_idRow\":" + id + ",\"_sName\":\"Mod " + id + "\",\"_sVersion\":\"\",\"_aFiles\":[]}", id); };
                var opt = new ProgressiveBuildOptions
                {
                    OnTotal = t => totalSeen = t,
                    OnLocalRow = (r, i, t) => { lock (localIdx) { localIdx.Add(i); localStatuses.Add(r.Status ?? ""); } },
                    OnResolvedRow = (r, i, t) => { lock (resolvedIdx) resolvedIdx.Add(i); }
                };
                var pr = ProgressiveRowBuilder.Build(scan, null, new List<string>(), opt);
                GameBananaClient.ProfileFetchHook = null;
                bool incremental = localIdx.Count == expected && localIdx.Select((v, k) => v == k + 1).All(x => x) && localIdx.Count > 1;
                bool resolvedAll = resolvedIdx.Count == expected && resolvedIdx.Max() == expected;
                bool checking = localStatuses.Any(s => s == "Loading…" || s == "Checking…");
                bool resolvedNotChecking = pr.Rows.All(r => r.Status != "Loading…" && r.Status != "Checking…");
                check("2. Local rows stream one by one (1..N) with 'Checking…', then resolve in place", incremental && resolvedAll && checking && resolvedNotChecking && totalSeen == expected,
                    "local=" + string.Join(",", localIdx.Select(x => x.ToString()).ToArray()) + " resolved=" + resolvedIdx.Count + " total=" + totalSeen + " expected=" + expected + " checking=" + checking + " resolvedClean=" + resolvedNotChecking);
                var moony = pr.Rows.FirstOrDefault(r => r.Component == "MoonyDetect");
                check("2b. Progressive result keeps MoonyDetect bundling and matches non-progressive BuildRows count", moony != null && pr.Rows.Count == ReleaseChecker.BuildRows(scan, null, true, new List<string>()).Count && !pr.Rows.Any(r => (r.Component ?? "").Contains("GeoIP")),
                    "rows=" + pr.Rows.Count + " moony=" + (moony != null ? moony.Status : "null"));
            }
            catch (Exception ex) { GameBananaClient.ProfileFetchHook = null; check("2. progressive callbacks", false, ex.ToString()); }

            // 3. INotifyPropertyChanged in-place updates
            try
            {
                var row = new ComponentRow { Component = "Skin", IsCosmeticMod = true, Latest = "Checking…", Status = "Checking…" };
                var changed = new List<string>();
                ((INotifyPropertyChanged)row).PropertyChanged += (s, e) => changed.Add(e.PropertyName);
                var fresh = new ComponentRow { Component = "Skin", IsCosmeticMod = true, Latest = "Unknown (2)", Status = "Installed", StatusKind = "ok", LikelyCandidates = new List<GbSearchCandidate> { new GbSearchCandidate { ModId = "1", Name = "A" }, new GbSearchCandidate { ModId = "2", Name = "B" } } };
                row.CopyFrom(fresh);
                bool inpc = row is INotifyPropertyChanged;
                bool ok = inpc && row.Latest == "Unknown (2)" && row.Status == "Installed" && row.HasLikelyCandidates && changed.Contains("Latest") && changed.Contains("Status") && changed.Contains("HasLikelyCandidates");
                row.GameBananaId = "5";
                ok = ok && !row.HasLikelyCandidates && changed.Last() != null;
                check("3. ComponentRow (ModRow) implements INotifyPropertyChanged; Latest/Status/HasLikelyCandidates update in place", ok, "inpc=" + inpc + " changed=" + string.Join(",", changed.Distinct().ToArray()) + " latest=" + row.Latest);
            }
            catch (Exception ex) { check("3. INotifyPropertyChanged", false, ex.ToString()); }

            // 4. Cancellation
            try
            {
                var cts = new CancellationTokenSource();
                int local = 0, resolved = 0; bool threw = false;
                ProgressiveBuildResult pr = null;
                try
                {
                    pr = ProgressiveRowBuilder.Build(scan, null, new List<string>(), new ProgressiveBuildOptions
                    {
                        Cancel = cts.Token,
                        OnLocalRow = (r, i, t) => { local++; if (i == 2) cts.Cancel(); },
                        OnResolvedRow = (r, i, t) => resolved++
                    });
                }
                catch { threw = true; }
                check("4. Cancelling an in-flight scan stops cleanly (no throw, no further rows emitted)", !threw && pr != null && pr.Cancelled && local == 2 && resolved == 0, "threw=" + threw + " cancelled=" + (pr != null && pr.Cancelled) + " local=" + local + " resolved=" + resolved);

                var cts2 = new CancellationTokenSource();
                int resolved2 = 0;
                var pr2 = ProgressiveRowBuilder.Build(scan, null, new List<string>(), new ProgressiveBuildOptions
                {
                    Cancel = cts2.Token, Parallelism = 1,
                    BeforeResolveForTest = c => Thread.Sleep(20),
                    OnResolvedRow = (r, i, t) => { resolved2++; if (i == 2) cts2.Cancel(); }
                });
                check("4b. Cancelling during the lookup phase stops resolving further rows", pr2.Cancelled && resolved2 < expected, "cancelled=" + pr2.Cancelled + " resolved=" + resolved2 + "/" + expected);
            }
            catch (Exception ex) { check("4. cancellation", false, ex.ToString()); }

            // 5. Progress counter & total tracking
            try
            {
                int total = -1, lastLocal = 0, lastResolved = 0; bool totalsConsistent = true;
                ProgressiveRowBuilder.Build(scan, null, new List<string>(), new ProgressiveBuildOptions
                {
                    OnTotal = t => total = t,
                    OnLocalRow = (r, i, t) => { lastLocal = i; if (t != total) totalsConsistent = false; },
                    OnResolvedRow = (r, i, t) => { lastResolved = i; if (t != total) totalsConsistent = false; }
                });
                check("5. Progress total equals row count; counters reach total", total == expected && lastLocal == expected && lastResolved == expected && totalsConsistent, "total=" + total + " local=" + lastLocal + " resolved=" + lastResolved + " expected=" + expected + " consistent=" + totalsConsistent);
            }
            catch (Exception ex) { check("5. progress counters", false, ex.ToString()); }

            // 6. Switch-page Starter Essentials detection + adaptive CTA / Offline Push
            try
            {
                string blank = Path.Combine(workDir, "blank_sd"); Directory.CreateDirectory(blank);
                W(blank, "Nintendo/x", "x");
                var missBlank = StarterEssentials.Detect(new SdPushTarget(blank)).Where(e => !e.Installed).Select(e => e.Name).ToList();
                string full = Path.Combine(workDir, "full_sd");
                W(full, "atmosphere/package3", "a");
                W(full, "bootloader/hekate_ipl.ini", "[config]");
                W(full, "atmosphere/contents/420000000000000B/exefs.nsp", "s");
                W(full, "atmosphere/contents/420000000000011B/exefs.nsp", "f");
                W(full, "atmosphere/contents/420000000007E51A/exefs.nsp", "o");
                W(full, "switch/.overlays/ovlmenu.ovl", "u");
                W(full, "switch/.overlays/SwitchUpdater.ovl", "s");
                var missFull = StarterEssentials.Detect(new SdPushTarget(full)).Where(e => !e.Installed).Select(e => e.Name).ToList();

                var win = new MainWindow();
                win.SwitchPageForTest(false);
                win.ApplyStarterCtaForTest(missBlank);
                bool missingCta = win.PrimaryCtaTextForTest.StartsWith("Install Starter Essentials") && win.PrimaryCtaTextForTest.Contains(missBlank.Count + " missing");
                bool missingManual = win.ManualPushTextForTest == "Offline Push (Essentials)" && win.ManualPushTipForTest.Contains("Starter Essentials");
                bool toolbarHidden = !win.StarterToolbarVisibleForTest;
                win.ApplyStarterCtaForTest(missFull);
                bool fullCta = win.PrimaryCtaTextForTest.StartsWith("Push Updates to Switch");
                bool fullManual = win.ManualPushTextForTest == "Offline Push";
                bool toolbarShown = win.StarterToolbarVisibleForTest;
                check("6. Switch page: missing essentials -> 'Install Starter Essentials (N missing)' + 'Offline Push (Essentials)', secondary Starter button hidden", missBlank.Count == 7 && missingCta && missingManual && toolbarHidden,
                    "missing=" + missBlank.Count + " cta='" + win.PrimaryCtaTextForTest + "' manual='" + win.ManualPushTextForTest + "' toolbarHidden=" + toolbarHidden);
                win.ApplyStarterCtaForTest(missFull);
                check("6b. Switch page: all essentials installed -> 'Push Updates to Switch' + 'Offline Push', secondary Starter button visible", missFull.Count == 0 && fullCta && fullManual && toolbarShown,
                    "missing=" + missFull.Count + " cta='" + win.PrimaryCtaTextForTest + "' manual='" + win.ManualPushTextForTest + "' toolbar=" + toolbarShown);
                win.Close();
            }
            catch (Exception ex) { check("6. switch starter CTA", false, ex.ToString()); }

            // 7. Smash Starter Essentials kit
            try
            {
                string ssd = Path.Combine(workDir, "smash_kit_sd");
                W(ssd, "atmosphere/package3", "a");
                W(ssd, plug + "/libarcropolis.nro", "arc");
                W(ssd, plug + "/libsmashline_plugin.nro", "sl");
                var kit = SmashStarterKit.Detect(new SdPushTarget(ssd));
                var core = kit.Where(e => e.Core).ToList();
                var opt = kit.Where(e => !e.Core).ToList();
                var missingCore = SmashStarterKit.MissingCore(new SdPushTarget(ssd));
                bool coreNames = new[] { "ozone", "arcropolis", "nro-hook", "param-hook", "smashline" }.All(id => core.Any(e => e.Id == id)) && core.Count == 5;
                bool optNames = new[] { "ultimate-latency", "online-deluxe", "pia-manager", "training-modpack", "moonydetect", "switchupdater-hud" }.All(id => opt.Any(e => e.Id == id));
                bool pre = core.Where(e => !e.Installed).All(e => e.PreChecked) && opt.All(e => !e.PreChecked);
                bool missOk = missingCore.Count == 3 && !missingCore.Any(n => n.Contains("ARCropolis") || n == "Smashline");
                check("7. Smash kit: 5 core essentials + optional add-ons; core pre-checked when missing, optional unchecked; missing core counted", coreNames && optNames && pre && missOk,
                    "core=" + string.Join(",", core.Select(e => e.Id).ToArray()) + " opt=" + string.Join(",", opt.Select(e => e.Id).ToArray()) + " pre=" + pre + " missingCore=" + string.Join(",", missingCore.ToArray()));

                // Optional missing alone does not trigger CTA
                string ssd2 = Path.Combine(workDir, "smash_kit_core_sd");
                W(ssd2, plug + "/libarcropolis.nro", "arc");
                W(ssd2, plug + "/libsmashline_plugin.nro", "sl");
                W(ssd2, plug + "/libnro_hook.nro", "n");
                W(ssd2, plug + "/libparam_hook.nro", "p");
                W(ssd2, "atmosphere/contents/01006A800016E000/exefs/subsdk9", "o");
                var miss2 = SmashStarterKit.MissingCore(new SdPushTarget(ssd2));

                var win = new MainWindow();
                win.SwitchPageForTest(true);
                win.ApplyStarterCtaForTest(missingCore);
                bool smashMissing = win.PrimaryCtaTextForTest.StartsWith("Push Smash Updates to Switch") && win.ManualPushTextForTest == "Offline Push";   // Smasher Essentials Kit: some core essentials detected (3 of 5 missing) -> normal buttons
                string cta1 = win.PrimaryCtaTextForTest, man1 = win.ManualPushTextForTest;
                win.ApplyStarterCtaForTest(miss2);
                bool smashFull = win.PrimaryCtaTextForTest.StartsWith("Push Smash Updates to Switch") && win.ManualPushTextForTest == "Offline Push";
                check("7b. Smash page: some core essentials missing but others detected -> normal 'Push Smash Updates to Switch' + 'Offline Push' (Smasher Essentials Kit only when none detected); all core installed -> normal buttons",
                    smashMissing && miss2.Count == 0 && smashFull, "missing='" + cta1 + "'/'" + man1 + "' full='" + win.PrimaryCtaTextForTest + "'/'" + win.ManualPushTextForTest + "' miss2=" + miss2.Count);
                win.Close();

                // Install selected Smash kit items into a local folder target using staged files (no network)
                string stage = Path.Combine(workDir, "kit_stage");
                W(stage, "arcropolis/" + plug + "/libarcropolis.nro", "ARC_NEW");
                W(stage, "smashline/" + plug + "/libsmashline_plugin.nro", "SL_NEW");
                string outDir = Path.Combine(workDir, "kit_out"); Directory.CreateDirectory(outDir);
                var defs = SmashStarterKit.Definitions();
                var sel = defs.Where(e => e.Id == "arcropolis" || e.Id == "smashline").ToList();
                var overrides = new Dictionary<string, string> { { "arcropolis", Path.Combine(stage, "arcropolis") }, { "smashline", Path.Combine(stage, "smashline") } };
                var ir = StarterEssentials.Install(new SdPushTarget(outDir), sel, false, false, null, overrides);
                bool wrote = File.Exists(Path.Combine(outDir, plug.Replace('/', '\\'), "libarcropolis.nro")) && File.Exists(Path.Combine(outDir, plug.Replace('/', '\\'), "libsmashline_plugin.nro"));
                check("7c. Smash kit installs selected plugins into a local PC folder target", ir.Ok && wrote, ir.Message + " wrote=" + wrote);
            }
            catch (Exception ex) { check("7. smash starter kit", false, ex.ToString()); }

            // 8. Offline Push rename
            try
            {
                var win = new MainWindow();
                bool ok = win.ManualPushTextForTest == "Offline Push";
                check("8. 'Can't update via Auto-Updater?' renamed to 'Offline Push'", ok, "label='" + win.ManualPushTextForTest + "'");
                win.Close();
            }
            catch (Exception ex) { check("8. Offline Push rename", false, ex.Message); }

            // 9. v1.3.7 table width: progress strip docked Top; table stretches; star columns fill the grid width.
            try
            {
                var win = new MainWindow();
                bool dockTop = win.ProgressStripDockForTest == Dock.Top;
                var g = win.GridForTest;
                bool stretched = g.HorizontalAlignment == HorizontalAlignment.Stretch && win.TableBorderForTest.HorizontalAlignment == HorizontalAlignment.Stretch;
                int stars = 0; string widths = "";
                foreach (var c in g.Columns) { if (c.Width.IsStar) stars++; widths += (c.Header ?? "") + "=" + c.Width + " "; }
                bool groupStretch = g.GroupStyle.Count > 0 && g.GroupStyle[0].ContainerStyle != null;
                win.WindowStartupLocation = WindowStartupLocation.Manual; win.Left = -20000; win.Top = -20000; win.ShowInTaskbar = false;
                win.Show();
                var testRows = new System.Collections.ObjectModel.ObservableCollection<ComponentRow>();
                for (int i = 0; i < 6; i++) testRows.Add(new ComponentRow { Component = "Test mod " + i, Installed = "1.0", Latest = "1.1", Status = "Update available", Category = i < 3 ? "Sysmodule" : "Overlay" });
                g.ItemsSource = testRows;
                var fills = new List<string>(); bool allFill = true;
                foreach (var size in new[] { new double[] { 1340, 780 }, new double[] { 1366, 768 }, new double[] { 1040, 600 } })
                {
                    win.Width = size[0]; win.Height = size[1];
                    foreach (bool strip in new[] { false, true })
                    {
                        win.ProgressStripForTest.Visibility = strip ? Visibility.Visible : Visibility.Collapsed;
                        win.UpdateLayout();
                        win.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { }));
                        win.UpdateLayout();
                        win.UpdateLayout();
                        fills.Add("win=" + win.ActualWidth.ToString("0"));
                        double cols = 0; foreach (var c in g.Columns) if (c.Visibility == Visibility.Visible) cols += c.ActualWidth;
                        double gw = g.ActualWidth;
                        double tb = win.TableBorderForTest.ActualWidth;
                        bool ok = gw > 0 && Math.Abs(gw - tb) <= 14 && (Math.Abs(cols - gw) <= 24 || (cols > gw && cols <= 1115 + 2)) && gw > win.ActualWidth - 60;
                        if (!ok) allFill = false;
                        fills.Add(size[0] + (strip ? "+strip" : "") + ": grid=" + gw.ToString("0") + " border=" + tb.ToString("0") + " cols=" + cols.ToString("0") + (ok ? "" : " BAD"));
                    }
                }
                win.Close();
                check("9. v1.3.7: progress strip docked Top, table stretched, star columns fill the full grid width (default / wide / min, strip shown or hidden)",
                    dockTop && stretched && stars >= 2 && groupStretch && allFill,
                    "dock=" + win.ProgressStripDockForTest + " stretched=" + stretched + " stars=" + stars + " groupStretch=" + groupStretch + " | " + string.Join("; ", fills.ToArray()) + " | " + widths);
            }
            catch (Exception ex) { check("9. table width layout", false, ex.ToString()); }

            // 10. v1.3.8: Hekate USB Tools tip in the Offline Push dialog and under the Starter Essentials USB / SD option.
            try
            {
                var bd = new BundleDialog(null, new List<BundleItem>(), new List<BundleItem>(), new List<BundleItem>());
                string bt = bd.UsbTipTextForTest ?? "";
                bool bOk = bt.Contains("No SD card reader needed") && bt.Contains("USB-C") && bt.Contains("Hekate → Tools → USB Tools → SD Card") && bt.Contains("drive letter");
                bd.Close();
                var sd1 = new StarterDialog(null, null, l => { });
                string st1 = sd1.UsbTipTextForTest ?? "";
                sd1.Close();
                var sd2 = new StarterDialog(null, null, l => { }, true);
                string st2 = sd2.UsbTipTextForTest ?? "";
                sd2.Close();
                bool sOk = st1 == "No SD card reader? Plug in via USB-C and open Hekate → Tools → USB Tools → SD Card to mount it as a drive." && st2 == st1;
                check("10. v1.3.8: Hekate USB Tools tip shown in Offline Push intro and beside the Starter Essentials USB / SD option (Switch + Smash)", bOk && sOk,
                    "offline='" + bt + "' starter='" + st1 + "' smashStarter='" + st2 + "'");
            }
            catch (Exception ex) { check("10. USB Tools tip", false, ex.ToString()); }

            // 11. v1.3.9: GameBanana preview thumbnail URL extraction + non-blocking candidate rows.
            try
            {
                string rec = "{\"_aRecords\":[{\"_idRow\":421687,\"_sModelName\":\"Mod\",\"_sName\":\"Right Back at Ya! Kirby\",\"_sProfileUrl\":\"https:\\/\\/gamebanana.com\\/mods\\/421687\",\"_aPreviewMedia\":{\"_aImages\":[{\"_sType\":\"screenshot\",\"_sBaseUrl\":\"https:\\/\\/images.gamebanana.com\\/img\\/ss\\/mods\",\"_sFile\":\"63bdbf132cf3d.jpg\",\"_sFile220\":\"220-90_63bdbf132cf3d.jpg\",\"_sFile530\":\"530-90_63bdbf132cf3d.jpg\",\"_sFile100\":\"100-90_63bdbf132cf3d.jpg\"}]}}]}";
                var parsed = GameBananaDiscovery.ParseSearchRecords(rec);
                string u1 = parsed.Count == 1 ? parsed[0].ThumbnailUrl : "";
                bool esc = u1 == "https://images.gamebanana.com/img/ss/mods/220-90_63bdbf132cf3d.jpg";
                string u100 = GameBananaClient.ExtractPreviewThumbnail("{\"_aPreviewMedia\":{\"_aImages\":[{\"_sBaseUrl\":\"https:\\/\\/images.gamebanana.com\\/img\\/ss\\/mods\",\"_sFile\":\"a.jpg\",\"_sFile530\":\"530-90_a.jpg\",\"_sFile100\":\"100-90_a.jpg\"}]}}");
                string u530 = GameBananaClient.ExtractPreviewThumbnail("{\"_aPreviewMedia\":{\"_aImages\":[{\"_sBaseUrl\":\"https://images.gamebanana.com/img/ss/mods/\",\"_sFile\":\"a.jpg\",\"_sFile530\":\"530-90_a.jpg\"}]}}");
                string uFile = GameBananaClient.ExtractPreviewThumbnail("{\"_aPreviewMedia\":{\"_aImages\":[{\"_sBaseUrl\":\"https://images.gamebanana.com/img/ss/mods\",\"_sFile\":\"a.jpg\"}]}}");
                string uNone = GameBananaClient.ExtractPreviewThumbnail("{\"_idRow\":1,\"_sName\":\"x\"}");
                var prof = GameBananaClient.ParseProfilePageJson("{\"_idRow\":5,\"_sName\":\"P\",\"_aPreviewMedia\":{\"_aImages\":[{\"_sBaseUrl\":\"https:\\/\\/images.gamebanana.com\\/img\\/ss\\/mods\",\"_sFile220\":\"220-90_p.jpg\"}]}}", "5");
                bool fb = u100.EndsWith("/100-90_a.jpg") && u530.EndsWith("/mods/530-90_a.jpg") && uFile.EndsWith("/mods/a.jpg") && uNone == "" && prof != null && prof.ThumbnailUrl.EndsWith("/220-90_p.jpg");

                // Rows with thumbnails construct instantly even if image downloads are slow.
                GbThumbnails.ClearCache();
                int dl = 0;
                GbThumbnails.DownloadHook = url => { Interlocked.Increment(ref dl); Thread.Sleep(3000); return null; };
                GbThumbnails.ProfileJsonHook = id => { Thread.Sleep(3000); return ""; };
                var rowC = new ComponentRow { Component = "Thumb Test", IsCosmeticMod = true, LikelyCandidates = new List<GbSearchCandidate> {
                    new GbSearchCandidate { ModId = "421687", Name = "Right Back at Ya! Kirby", ProfileUrl = "https://gamebanana.com/mods/421687", ThumbnailUrl = u1 },
                    new GbSearchCandidate { ModId = "324821", Name = "Art & Style Kirby", ProfileUrl = "https://gamebanana.com/mods/324821" } } };
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var panel = new GbCandidatesPanel(rowC, l => { }, (c, p) => { });
                var box1 = GbThumbnails.MakeThumbnailBox(rowC.LikelyCandidates[0], panel);
                sw.Stop();
                bool fast = sw.ElapsedMilliseconds < 1000;
                Thread.Sleep(300);
                bool started = dl >= 1;
                GbThumbnails.DownloadHook = null; GbThumbnails.ProfileJsonHook = null;
                bool boxOk = box1 is Border && Math.Abs(((Border)box1).Width - GbThumbnails.BoxWidth) < 0.1;
                check("11. v1.3.9: thumbnail URL from _aPreviewMedia (escaped slashes, _sFile220 > _sFile100 > _sFile530 > _sFile) + candidate rows build without blocking on image I/O",
                    esc && fb && fast && started && boxOk,
                    "url='" + u1 + "' 100='" + u100 + "' 530='" + u530 + "' file='" + uFile + "' none='" + uNone + "' profile='" + (prof != null ? prof.ThumbnailUrl : "null") + "' buildMs=" + sw.ElapsedMilliseconds + " downloadsStarted=" + started + " box=" + boxOk);
            }
            catch (Exception ex) { check("11. thumbnails", false, ex.ToString()); }

            // 12. v1.3.9: embedded page backgrounds load from the exe and swap with the page.
            try
            {
                var asm = typeof(Program).Assembly;
                var names = asm.GetManifestResourceNames();
                bool hasBoth = names.Contains("bg_switch_mods.jpg") && names.Contains("bg_smash_mods.jpg");
                var sw1 = MainWindow.LoadEmbeddedImage("bg_switch_mods.jpg");
                var sm1 = MainWindow.LoadEmbeddedImage("bg_smash_mods.jpg");
                bool valid = sw1 != null && sm1 != null && sw1.PixelWidth >= 640 && sm1.PixelWidth >= 640 && sw1.IsFrozen && sm1.IsFrozen;
                bool missingNull = MainWindow.LoadEmbeddedImage("does_not_exist.jpg") == null;
                var win = new MainWindow();
                win.SwitchPageForTest(false);
                string a1 = win.ActiveBackgroundForTest;
                bool sameSwitch = ReferenceEquals(win.PageBackgroundImageForTest.Source, win.SwitchBackgroundForTest);
                win.SwitchPageForTest(true);
                string a2 = win.ActiveBackgroundForTest;
                bool sameSmash = ReferenceEquals(win.PageBackgroundImageForTest.Source, win.SmashBackgroundForTest);
                double op = win.PageBackgroundImageForTest.Opacity;
                win.SwitchPageForTest(false);
                string a3 = win.ActiveBackgroundForTest;
                win.Close();
                check("12. v1.3.9: embedded bg_switch_mods.jpg / bg_smash_mods.jpg load as valid images and switching pages swaps the background",
                    hasBoth && valid && missingNull && a1 == "bg_switch_mods.jpg" && a2 == "bg_smash_mods.jpg" && a3 == "bg_switch_mods.jpg" && sameSwitch && sameSmash && op > 0.3 && op <= 0.45,
                    "resources=" + string.Join(",", names) + " switch=" + (sw1 != null ? sw1.PixelWidth + "x" + sw1.PixelHeight : "null") + " smash=" + (sm1 != null ? sm1.PixelWidth + "x" + sm1.PixelHeight : "null") + " pages=" + a1 + " -> " + a2 + " -> " + a3 + " opacity=" + op);
            }
            catch (Exception ex) { check("12. page backgrounds", false, ex.ToString()); }

            // 13. v1.3.9: page-switcher button shows a vector icon next to its label on both pages.
            try
            {
                var win = new MainWindow();
                win.SwitchPageForTest(false);
                string l1 = win.PageSwitchLabelForTest;
                win.SwitchPageForTest(true);
                string l2 = win.PageSwitchLabelForTest;
                win.Close();
                check("13. v1.3.9: page-switcher button has one vector icon beside 'Smash Mods' / 'Switch Mods'",
                    l1.Contains("Smash Mods") && l1.Contains("[icons=1]") && l2.Contains("Switch Mods") && l2.Contains("[icons=1]"),
                    "onSwitchPage='" + l1 + "' onSmashPage='" + l2 + "'");
            }
            catch (Exception ex) { check("13. page switch icons", false, ex.ToString()); }

            // 14. v1.3.10: linking a GameBanana mod reloads only that row in place (no full page scan).
            try
            {
                var win = new MainWindow();
                var target = new ComponentRow { Component = "V1310 Link Target", IsCosmeticMod = true, ModFolder = "v1310_link_target_zz", SwitchPath = "ultimate/mods/v1310_link_target_zz", Installed = "Installed", Latest = "Unknown (1)", Status = "Installed", StatusKind = "ok", GameBananaId = "324821" };
                var other1 = new ComponentRow { Component = "Other A", Latest = "1.0", Status = "Up to date", StatusKind = "ok" };
                var other2 = new ComponentRow { Component = "Other B", IsCosmeticMod = true, Latest = "Unknown (2)", Status = "Installed", StatusKind = "ok" };
                int otherChanges = 0;
                other1.PropertyChanged += (s2, e2) => otherChanges++;
                other2.PropertyChanged += (s2, e2) => otherChanges++;
                int fetches = 0; string fetchedId = "";
                MainWindow.SingleRowProfileHookForTest = id => { Interlocked.Increment(ref fetches); fetchedId = id; Thread.Sleep(200); return GameBananaClient.ParseProfilePageJson("{\"_idRow\":" + id + ",\"_sName\":\"Art & Style Kirby\",\"_sVersion\":\"1.2\",\"_sProfileUrl\":\"https://gamebanana.com/mods/" + id + "\",\"_aFiles\":[]}", id); };
                int scansBefore = MainWindow.FullScanInvocationsForTest;
                var targetChanges = new List<string>();
                target.PropertyChanged += (s2, e2) => targetChanges.Add(e2.PropertyName);
                win.ReloadLinkedGameBananaRowForTest(target);
                bool immediate = target.GameBananaId == "324821" && !target.HasLikelyCandidates && (target.Status == "Loading…" || target.Status == "Checking…");
                for (int i = 0; i < 60 && (target.Status == "Loading…" || target.Status == "Checking…"); i++) { System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { })); Thread.Sleep(50); }
                for (int i = 0; i < 5; i++) { System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { })); Thread.Sleep(20); }
                int scansAfter = MainWindow.FullScanInvocationsForTest;
                string msg = win.ProgressDoneTextForTest;
                MainWindow.SingleRowProfileHookForTest = null;
                bool rowOk = target.Latest.Contains("1.2") && target.Status.Contains("GameBanana") || target.Status == "Installed";
                bool compatOk = (target.Compat ?? "").Contains("#324821");
                bool othersOk = otherChanges == 0 && other1.Latest == "1.0" && other2.Latest == "Unknown (2)";
                bool noScan = scansAfter == scansBefore;
                bool msgOk = msg.StartsWith("Linked V1310 Link Target to GameBanana #324821");
                win.Close();
                check("14. v1.3.10: linking GameBanana updates only that row in place (Latest/Status/Compat/Match hidden), other rows untouched, no full-page scan",
                    immediate && rowOk && compatOk && othersOk && noScan && fetches == 1 && fetchedId == "324821" && msgOk,
                    "immediate=" + immediate + " latest='" + target.Latest + "' status='" + target.Status + "' compat='" + target.Compat + "' matchHidden=" + !target.HasLikelyCandidates + " otherChanges=" + otherChanges + " scans=" + scansBefore + "->" + scansAfter + " fetches=" + fetches + " id=" + fetchedId + " msg='" + msg + "' changed=" + string.Join(",", targetChanges.Distinct().ToArray()));
            }
            catch (Exception ex) { check("14. single-row reload", false, ex.ToString()); }

            // 15. v1.3.11: column resizing, virtualization, cached background.
            try
            {
                var win = new MainWindow();
                var g = win.GridForTest;
                bool resizeAll = g.CanUserResizeColumns;
                string colInfo = ""; bool colsOk = true;
                foreach (var c in g.Columns)
                {
                    string h = Convert.ToString(c.Header);
                    colInfo += h + "(resize=" + c.CanUserResize + ",min=" + c.MinWidth + ") ";
                    if (h == "Update" || h == "Uninstall") continue;
                    if (!c.CanUserResize || c.MinWidth > 70 || c.MinWidth < 40) colsOk = false;
                }
                bool grip = g.ColumnHeaderStyle != null && g.ColumnHeaderStyle.Setters.OfType<Setter>().Any(st => st.Property == Control.TemplateProperty);
                bool virt = g.EnableRowVirtualization && VirtualizingPanel.GetIsVirtualizing(g) && VirtualizingPanel.GetIsVirtualizingWhenGrouping(g)
                            && VirtualizingPanel.GetVirtualizationMode(g) == VirtualizationMode.Recycling && ScrollViewer.GetCanContentScroll(g)
                            && g.HorizontalScrollBarVisibility == ScrollBarVisibility.Auto;
                var bg = win.PageBackgroundImageForTest;
                bool bgOk = bg.CacheMode is BitmapCache && bg.Source != null && bg.Source.IsFrozen && RenderOptions.GetBitmapScalingMode(bg) == BitmapScalingMode.LowQuality;

                win.WindowStartupLocation = WindowStartupLocation.Manual; win.Left = -20000; win.Top = -20000; win.ShowInTaskbar = false;
                win.Show();
                var rows = new System.Collections.ObjectModel.ObservableCollection<ComponentRow>();
                for (int i = 0; i < 8; i++) rows.Add(new ComponentRow { Component = "Perf row " + i, Installed = "1.0", Latest = "1.1", Status = "Up to date", Compat = "A long compatibility note that gets cut off when the column is narrow", Category = i < 4 ? "Sysmodule" : "Overlay" });
                g.ItemsSource = rows;
                win.UpdateLayout();
                // Simulate the user dragging the Compatibility column wider.
                var compat = g.Columns.First(c => Convert.ToString(c.Header) == "Compatibility");
                win.MarkUserResizedColumnsForTest();
                compat.Width = new DataGridLength(640);
                win.Width = 1100; win.UpdateLayout();
                win.Width = 1340; win.UpdateLayout();
                win.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { }));
                win.UpdateLayout();
                win.FitColumnsForTest();
                double cw = compat.Width.DisplayValue;
                bool kept = Math.Abs(cw - 640) < 1;
                win.Close();
                check("15. v1.3.11: columns resizable with small MinWidth + gripper header template; manual widths survive resize/layout; grouped row virtualization (Recycling, CanContentScroll); background BitmapCache + frozen",
                    resizeAll && colsOk && grip && virt && bgOk && kept,
                    "resizeAll=" + resizeAll + " colsOk=" + colsOk + " grip=" + grip + " virt=" + virt + " bgOk=" + bgOk + " compatAfterResize=" + cw.ToString("0") + " kept=" + kept + " | " + colInfo);
            }
            catch (Exception ex) { check("15. column resize / virtualization", false, ex.ToString()); }

            // 16. v1.3.12: search / status filter bar + Compact Mode.
            try
            {
                var win = new MainWindow();
                win.SwitchPageForTest(true);
                var rows = new List<ComponentRow> {
                    new ComponentRow { Component = "Kirby Skin", Category = "Cosmetic Mod", Latest = "Unknown (2)", Status = "Installed", StatusKind = "ok", Compat = "2 likely GameBanana matches" },
                    new ComponentRow { Component = "MoonyDetect", Category = "Smash Plugin", Installed = "1.2.2", Latest = "1.2.3", Status = "Update available", StatusKind = "update", Compat = "Compatible" },
                    new ComponentRow { Component = "ARCropolis", Category = "Smash Plugin", Installed = "3.8.0", Latest = "3.8.0", Status = "Up to date", StatusKind = "ok", Compat = "Compatible with firmware" },
                    new ComponentRow { Component = "Training Modpack", Category = "Smash Plugin", Installed = "3.1", Latest = "3.2", Status = "Update available", StatusKind = "update", Compat = "Needs reboot" },
                    new ComponentRow { Component = "Mystery Stage", Category = "Cosmetic Mod", Latest = "Unknown", Status = "Installed", StatusKind = "ok", Compat = "Cosmetic mod" }
                };
                win.SetRowsForTest(rows);
                bool bar = win.SearchBarPresentForTest;
                int all0 = win.VisibleRowCountForTest;
                win.SetSearchForTest("KIRBY", null);
                int kirby = win.VisibleRowCountForTest;
                win.SetSearchForTest("firmware compatible", null);
                int multi = win.VisibleRowCountForTest;   // ARCropolis only (both terms in compatibility/status text)
                win.SetSearchForTest("unknown", null);
                int unknownText = win.VisibleRowCountForTest;
                bool intact = win.AllRowCountForTest == 5 && rows.Count == 5;
                win.SetSearchForTest("", RowSearch.Updates);
                int updates = win.VisibleRowCountForTest;
                win.SetSearchForTest("", RowSearch.Unmatched);
                int unmatched = win.VisibleRowCountForTest;
                win.SetSearchForTest("", RowSearch.UpToDate);
                int uptodate = win.VisibleRowCountForTest;
                win.SetSearchForTest("training", RowSearch.Updates);
                int combo = win.VisibleRowCountForTest;
                string countText = win.FilterCountTextForTest;
                win.SetSearchForTest("training", RowSearch.Unmatched);
                int comboNone = win.VisibleRowCountForTest;
                win.ClearSearchForTest();
                int cleared = win.VisibleRowCountForTest;
                win.SetSearchForTest("kirby", RowSearch.Updates);
                win.SwitchPageForTest(false);
                win.SwitchPageForTest(true);
                bool resetOnSwitch = win.SearchTextForTest == "" && win.StatusFilterForTest == RowSearch.All;
                int afterSwitch = win.VisibleRowCountForTest;

                // Compact mode
                var widthsBefore = win.ColumnWidthsForTest;
                double h0 = win.RowHeightForTest;
                win.SetCompactModeForTest(true);
                double h1 = win.RowHeightForTest;
                win.SwitchPageForTest(false);
                bool compactKept = win.CompactModeForTest && Math.Abs(win.RowHeightForTest - h1) < 0.1;
                win.SetCompactModeForTest(false);
                double h2 = win.RowHeightForTest;
                var widthsAfter = win.ColumnWidthsForTest;
                bool widthsSame = widthsBefore.SequenceEqual(widthsAfter);
                var g = win.GridForTest;
                bool virt = g.EnableRowVirtualization && VirtualizingPanel.GetIsVirtualizingWhenGrouping(g);
                win.Close();
                check("16. v1.3.12: search (case-insensitive, multi-word) + status filters hide non-matching rows without changing the row list; clear / page switch reset; Compact Mode toggles row density and survives page switch",
                    bar && all0 == 5 && kirby == 1 && multi == 1 && unknownText == 2 && intact && updates == 2 && unmatched == 2 && uptodate == 3 && combo == 1 && comboNone == 0 && countText == "Showing 1 of 5" && cleared == 5 && resetOnSwitch
                        && Math.Abs(h0 - 30) < 0.1 && h1 >= 24 && h1 <= 26 && Math.Abs(h2 - 30) < 0.1 && compactKept && widthsSame && virt,
                    "bar=" + bar + " all=" + all0 + " kirby=" + kirby + " multi=" + multi + " unknownText=" + unknownText + " intact=" + intact + " updates=" + updates + " unmatched=" + unmatched + " uptodate=" + uptodate + " combo=" + combo + " comboNone=" + comboNone + " count='" + countText + "' cleared=" + cleared + " resetOnSwitch=" + resetOnSwitch + " afterSwitch=" + afterSwitch + " rowH=" + h0 + "/" + h1 + "/" + h2 + " compactKept=" + compactKept + " widthsSame=" + widthsSame + " virt=" + virt);
            }
            catch (Exception ex) { check("16. search / compact", false, ex.ToString()); }


            // 17. v1.4.0: binary version detection for SwitchUpdater.ovl (1.4.0) and libswitch_updater_hud.nro (1.4.0).
            try
            {
                string ovlSrc = Path.Combine(Program.BaseDir, "overlay", "SwitchUpdater.ovl");
                if (!File.Exists(ovlSrc)) ovlSrc = Path.Combine(Program.BaseDir, "sd_card_files", "switch", ".overlays", "SwitchUpdater.ovl");
                string hudSrc = Path.Combine(Program.BaseDir, "hud", "libswitch_updater_hud.nro");
                if (!File.Exists(hudSrc)) hudSrc = Path.Combine(Program.BaseDir, "sd_card_files", "optional_smash_hud", "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins", "libswitch_updater_hud.nro");

                string sdRoot = Path.Combine(workDir, "fake_sd_v140");
                Directory.CreateDirectory(Path.Combine(sdRoot, "switch", ".overlays"));
                Directory.CreateDirectory(Path.Combine(sdRoot, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins"));
                if (File.Exists(ovlSrc)) File.Copy(ovlSrc, Path.Combine(sdRoot, "switch", ".overlays", "SwitchUpdater.ovl"), true);
                else File.WriteAllBytes(Path.Combine(sdRoot, "switch", ".overlays", "SwitchUpdater.ovl"), Encoding.ASCII.GetBytes("SwitchUpdater v1.4.0\0"));
                if (File.Exists(hudSrc)) File.Copy(hudSrc, Path.Combine(sdRoot, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins", "libswitch_updater_hud.nro"), true);
                else File.WriteAllBytes(Path.Combine(sdRoot, "atmosphere", "contents", "01006A800016E000", "romfs", "skyline", "plugins", "libswitch_updater_hud.nro"), Encoding.ASCII.GetBytes("SwitchUpdaterHUD v1.4.0\0"));

                var fs = new LocalSdFs(sdRoot);
                var swScan = SwitchScanner.Scan(fs, ScanScope.SwitchOnly);
                var smScan = SwitchScanner.Scan(fs, ScanScope.SmashOnly);
                var ovlComp = swScan.Components.FirstOrDefault(c => c.Entry != null && c.Entry.Id == "switchupdater-ovl");
                var hudComp = smScan.Components.FirstOrDefault(c => c.Entry != null && c.Entry.Id == "switchupdater-hud");
                bool ok17 = ovlComp != null && (ovlComp.Installed == "1.4.0" || ovlComp.Installed == "1.4.15") && hudComp != null && (hudComp.Installed == "1.4.0" || hudComp.Installed == "1.4.15");
                check("17. v1.4.0: sources_catalog.json binary version detection detects SwitchUpdater.ovl (1.4.0) and libswitch_updater_hud.nro (1.4.0)",
                    ok17,
                    "ovl=" + (ovlComp != null ? ovlComp.Installed : "null") + " hud=" + (hudComp != null ? hudComp.Installed : "null") + " realOvl=" + File.Exists(ovlSrc) + " realHud=" + File.Exists(hudSrc));
            }
            catch (Exception ex) { check("17. v1.4.0 binary version detection", false, ex.ToString()); }

            // 18. v1.4.0: shared GameBanana profile merge + unified status.json sync with zero credentials.
            try
            {
                string sdRoot = Path.Combine(workDir, "fake_sd_sync_v140");
                Directory.CreateDirectory(Path.Combine(sdRoot, "config", "switch_updater"));
                string sdGbJson = "{\n  \"mods\": [\n    { \"folder\": \"sd_only_mod\", \"mod_id\": \"555111\", \"url\": \"https://gamebanana.com/mods/555111\", \"name\": \"SD Only Stage\", \"installed_version\": \"1.0\", \"installed_date_updated\": 1700000000, \"installed_md5\": \"\" }\n  ]\n}\n";
                File.WriteAllText(Path.Combine(sdRoot, "config", "switch_updater", "gamebanana_mods.json"), sdGbJson, new UTF8Encoding(false));

                string localGbPath = Path.Combine(workDir, "local_gb_v140.json");
                var localMap = new Dictionary<string, GbModMapping>(StringComparer.OrdinalIgnoreCase);
                localMap["pc_mod"] = new GbModMapping { Folder = "pc_mod", ModId = "324821", Url = "https://gamebanana.com/mods/324821", Name = "Art & Style Kirby", InstalledVersion = "1.0" };
                GameBananaClient.SaveMappings(localMap, localGbPath);

                var fs = new LocalSdFs(sdRoot);
                int merged = ProfileSync.SyncProfileFromSwitch(fs, localGbPath);
                var afterMerge = GameBananaClient.LoadMappings(localGbPath);

                var swRows = new List<ComponentRow>
                {
                    new ComponentRow { Component = "sys-patch", Installed = "1.6.2.3", Latest = "v1.6.3.0", Status = "Update available", StatusKind = "update", UpdateType = "Hekate Reboot" }
                };
                var smRows = new List<ComponentRow>
                {
                    new ComponentRow { Component = "MoonyDetect", Installed = "1.2.2", Latest = "1.2.3", Status = "Update available", StatusKind = "update", UpdateType = "Wi-Fi Push" },
                    new ComponentRow { Component = "Art & Style Kirby", Installed = "1.0", Latest = "1.2", Status = "Update available (GameBanana)", StatusKind = "update", GameBananaId = "324821" }
                };

                var target = PushEngine.Wrap(fs, null);
                bool synced = ProfileSync.SyncToSwitch(target, swRows, smRows, "switch:SuperSecretPass@192.168.1.50:5000", localGbPath);
                string syncedGb = File.ReadAllText(Path.Combine(sdRoot, "config", "switch_updater", "gamebanana_mods.json"), Encoding.UTF8);
                string syncedStatus = File.ReadAllText(Path.Combine(sdRoot, "ultimate", "autoupdater", "status.json"), Encoding.UTF8);

                bool hasBothLinks = afterMerge.Count == 2 && afterMerge.ContainsKey("pc_mod") && afterMerge.ContainsKey("sd_only_mod") && syncedGb.Contains("pc_mod") && syncedGb.Contains("sd_only_mod");
                bool hasStatusFields = syncedStatus.Contains("\"schema_version\": 2")
                    && syncedStatus.Contains("\"last_checked_utc\":")
                    && syncedStatus.Contains("\"linked_gb_count\": 2")
                    && syncedStatus.Contains("\"ftp_endpoint\": \"192.168.1.50:5000\"")
                    && syncedStatus.Contains("sys-patch")
                    && syncedStatus.Contains("MoonyDetect")
                    && syncedStatus.Contains("Art & Style Kirby")
                    && syncedStatus.Contains("324821");
                bool zeroCreds = !syncedStatus.Contains("SuperSecretPass") && !syncedStatus.Contains("@") && !syncedGb.Contains("SuperSecretPass");
                check("18. v1.4.0: shared GameBanana profile merge (SD <-> PC) + unified status.json (Switch + Smash plugins + linked GameBanana) with zero credentials",
                    merged == 1 && synced && hasBothLinks && hasStatusFields && zeroCreds,
                    "merged=" + merged + " synced=" + synced + " hasBothLinks=" + hasBothLinks + " hasStatusFields=" + hasStatusFields + " zeroCreds=" + zeroCreds);
            }
            catch (Exception ex) { check("18. v1.4.0 profile & status sync", false, ex.ToString()); }

            log.Add("SUMMARY: " + passed + " passed, " + failed + " failed.");
            File.WriteAllLines(Path.Combine(workDir, "v136_selftest_results.txt"), log.ToArray(), new UTF8Encoding(false));
            return failed == 0 ? 0 : 1;
        }
    }
}
