// v2.2.17: lean self-tests for scan progress ETAs, background ETAs, provisional cached results and the saved Switch page install source.
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2217
    {
        static T FindTag<T>(DependencyObject d, string tag) where T : FrameworkElement
        {
            if (d == null) return null;
            var fe = d as T;
            if (fe != null && Equals(fe.Tag, tag)) return fe;
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) { var r = FindTag<T>(VisualTreeHelper.GetChild(d, i), tag); if (r != null) return r; }
            var p = d as Panel;
            if (p != null) foreach (UIElement c in p.Children) { if (VisualTreeHelper.GetParent(c) == null) { var r = FindTag<T>(c, tag); if (r != null) return r; } }
            return null;
        }

        static int CountTag(DependencyObject d, string tag)
        {
            if (d == null) return 0;
            int c = 0;
            var fe = d as FrameworkElement;
            if (fe != null && Equals(fe.Tag, tag)) c++;
            foreach (object o in LogicalTreeHelper.GetChildren(d)) { var dd = o as DependencyObject; if (dd != null) c += CountTag(dd, tag); }
            return c;
        }

        public static void Run(Action<string, bool, string> check)
        {
            const string n1 = "213. v2.2.17: ETA estimator: steady rate gives the right time, smoothing limits jitter, 'Estimating…' before enough data, historical seed used, never negative";
            try
            {
                ScanEtaV2217.NoPersistForTest = true;
                ScanEtaV2217.ClearMemoryRatesForTest();
                double clock = 100;
                ScanEtaV2217.ClockForTest = () => clock;

                // Not enough data yet.
                var e = new ScanEtaV2217("t_deep", "sd", 0, false);
                string t0 = e.TextAt(clock);
                clock += 0.2; e.ObserveAt(1, 10, "step", clock);
                string t1 = e.TextAt(clock);
                bool estimating = t0 == ScanEtaV2217.Estimating && t1 == ScanEtaV2217.Estimating;

                // Steady: 1 unit per second, 10 units -> after 3 s, about 7 s left.
                var s = new ScanEtaV2217("t_deep", "sd", 0, false);
                for (int i = 1; i <= 3; i++) { clock += 1; s.ObserveAt(i, 10, "step", clock); }
                double rem = s.RemainingSeconds(clock);
                string ts = s.TextAt(clock);
                bool steady = Math.Abs(rem - 7) < 0.6 && ts.EndsWith("s left") && ts.StartsWith("~");

                // Jitter: a brief stall must not make the ETA jump up a lot.
                double before = s.ShownSecondsForTest;
                clock += 1;
                double afterStall = s.RemainingSeconds(clock);
                string tj = s.TextAt(clock);
                double shownAfter = s.ShownSecondsForTest;
                bool jitter = shownAfter <= Math.Max(0, before - 1) + 3.0 * 1 + 0.25 * Math.Max(0, before - 1) + 0.01;

                // Historical seed gives an estimate before live samples.
                ScanEtaV2217.SaveRate("t_hist", "wifi", 2.0);   // 2 units / s
                var h = new ScanEtaV2217("t_hist", "wifi", 0, false);
                h.ObserveAt(0, 20, null, clock);
                double hr = h.RemainingSeconds(clock);
                bool seeded = h.HistoricalRateForTest > 1.9 && Math.Abs(hr - 10) < 0.5;
                var other = new ScanEtaV2217("t_hist", "sd", 0, false);
                bool separate = other.HistoricalRateForTest == 0;

                // Budget cap and never negative.
                var b = new ScanEtaV2217("t_deep", "sd", 55, false);
                for (int i = 1; i <= 3; i++) { clock += 10; b.ObserveAt(i, 1000, "slow", clock); }
                double br = b.RemainingSeconds(clock);
                clock += 100;
                double bn = b.RemainingSeconds(clock);
                bool budget = br <= 25.01 && bn >= 0;

                // Multi-mod: 4 mods left after 2 of 6 at 5 s each -> about 20 s.
                var m = new ScanEtaV2217("t_batch", "sd", 0, true);
                m.SetMods(0, 6);
                for (int i = 0; i < 2; i++) { clock += 5; m.ModFinishedAt(clock); m.SetMods(i + 1, 6); }
                double mr = m.RemainingSeconds(clock);
                bool multi = Math.Abs(mr - 20) < 1.0;

                bool fmt = ScanEtaV2217.Format(80) == "~1m 20s left" && ScanEtaV2217.Format(-4) == "~0s left";
                ScanEtaV2217.ClockForTest = null;
                check(n1, estimating && steady && jitter && seeded && separate && budget && multi && fmt,
                    "estimating=" + estimating + " steady=" + steady + " rem=" + rem.ToString("0.0") + " text=" + ts + " jitter=" + jitter + " stall=" + afterStall.ToString("0.0") + " shown=" + shownAfter.ToString("0.0")
                    + " seeded=" + seeded + " separate=" + separate + " budget=" + budget + " br=" + br.ToString("0.0") + " multi=" + multi + " mr=" + mr.ToString("0.0") + " fmt=" + fmt + " tj=" + tj);
            }
            catch (Exception ex) { ScanEtaV2217.ClockForTest = null; check(n1, false, ex.ToString()); }

            const string n2 = "214. v2.2.17: per-mod Deep Scan progress bar in Link Sources shows an ETA label, and background jobs show an ETA in the toolbar readout";
            BulkLinkSourcesDialogV2125 dlg = null;
            MainWindow mw = null;
            try
            {
                mw = new MainWindow(true);
                mw.Left = -20000; mw.Top = -20000; mw.ShowInTaskbar = false;
                mw.Show();
                var rows = new List<ComponentRow> { new ComponentRow { Component = "ETA Mod", ModFolder = "ETA Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/ETA Mod" } };
                dlg = new BulkLinkSourcesDialogV2125(mw, null, rows);
                dlg.Left = -20000; dlg.Top = -20000; dlg.ShowInTaskbar = false;
                dlg.Show();
                dlg.UpdateLayout();
                var it = dlg.ItemsForTestV2217();
                bool label = false; string txt = "items=" + (it != null);
                if (it != null)
                {
                    dlg.ShowRunningDeepForTestV2217(it);
                    dlg.UpdateLayout();
                    var lab = FindTag<TextBlock>(dlg, ScanEtaUiV2217.Tag);
                    var pb = FindTag<ProgressBar>(dlg, "BulkDeepProgressV2210");
                    label = lab != null && pb != null;
                    int pbs = CountTag(dlg, "BulkDeepProgressV2210"), labs = CountTag(dlg, ScanEtaUiV2217.Tag);
                    txt = (lab != null ? lab.Text : "") + " pbs=" + pbs + " labs=" + labs + " state=" + it.DeepStateV2210 + " shown=" + dlg.ShownForTest.Count;
                }
                double w = dlg.ActualWidth;
                bool sizeOk = w < 1366;

                BackgroundEtaV2217.Start("bgdeep", "Background Deep Scan", 40, "mods", true, 55);
                BackgroundEtaV2217.Report("bgdeep", 12, 40, null);
                string bg = BackgroundEtaV2217.Describe();
                BackgroundEtaV2217.End("bgdeep");
                bool bgOk = bg.StartsWith("Background Deep Scan: 12 of 40 mods") && (bg.Contains("left") || bg.Contains("Estimating") || bg.Contains("Almost done"));
                bool bgGone = BackgroundEtaV2217.Describe().Length == 0;
                var bgLabel = mw.FindName("x") as TextBlock;
                check(n2, label && sizeOk && bgOk && bgGone, "label=" + label + " text='" + txt + "' width=" + w + " bg='" + bg + "' bgGone=" + bgGone + " named=" + (bgLabel != null));
            }
            catch (Exception ex) { check(n2, false, ex.ToString()); }
            finally { if (dlg != null) try { dlg.Close(); } catch { } if (mw != null) try { mw.Close(); } catch { } }

            const string n3 = "215. v2.2.17: cached results from an earlier scoring version are shown as provisional and refreshed in the background; skin index versions stay accepted";
            try
            {
                string tmp = Path.Combine(Path.GetTempPath(), "sua_v2217_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmp);
                string prev = ScanResultCacheV226.DirOverrideForTest;
                ScanResultCacheV226.DirOverrideForTest = Path.Combine(tmp, "cache");
                var row = new ComponentRow { Component = "Prov Mod", ModFolder = "Prov Mod", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Prov Mod" };
                ScanResultCacheV226.Put(row, BulkLinkEngineV2125.Quick, 1, new List<BulkCandV2200> { new BulkCandV2200 { Title = "Prov Mod", Confidence = 80 } });
                string f = Directory.GetFiles(ScanResultCacheV226.DirOverrideForTest, "*.json")[0];
                File.WriteAllText(f, File.ReadAllText(f).Replace(ScanResultCacheV226.SCORING_VERSION, "2.2.11-1"));
                bool stale;
                var hit = ScanResultCacheV226.TryGet(row, BulkLinkEngineV2125.Quick, 1, out stale);
                bool prov = hit != null && hit.Count == 1 && stale && ScanResultCacheV226.LastHitProvisionalV2217;
                bool idx = SkinIndexV228.IndexVersionOkV2210("2.2.11-1") && SkinIndexV228.IndexVersionOkV2210("2.2.18-1");
                bool ver = ScanResultCacheV226.SCORING_VERSION == "2.2.31-1";
                ScanResultCacheV226.DirOverrideForTest = prev;
                check(n3, prov && idx && ver, "prov=" + prov + " stale=" + stale + " idx=" + idx + " ver=" + ver);
            }
            catch (Exception ex) { check(n3, false, ex.ToString()); }

            const string n4 = "216. v2.2.17: Switch page Install from Link saves the source in custom_sources.json, reloads it, and keeps a manual link unless replacement is confirmed";
            try
            {
                string tmp = Path.Combine(Path.GetTempPath(), "sua_v2217src_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmp);
                string prev = SourceLinks.CustomPathOverride;
                SourceLinks.CustomPathOverride = Path.Combine(tmp, "custom_sources.json");
                var row = new ComponentRow { Component = "ETA Tool", Category = "Homebrew App" };
                bool saved = SwitchInstallSourceV2217.Save(row, "owner/etatool", null, null, null);
                var reloaded = SourceLinks.LoadCustom();
                CustomSource c;
                bool persisted = saved && reloaded.TryGetValue(SourceLinks.RowKey(row), out c) && c.Repo == "owner/etatool";
                SwitchInstallSourceV2217.ConfirmReplaceForTest = (a, b, d) => false;
                bool kept = !SwitchInstallSourceV2217.Save(row, "other/etatool", null, null, null) && SourceLinks.LoadCustom()[SourceLinks.RowKey(row)].Repo == "owner/etatool";
                SwitchInstallSourceV2217.ConfirmReplaceForTest = (a, b, d) => true;
                bool replaced = SwitchInstallSourceV2217.Save(row, "other/etatool", null, null, null) && SourceLinks.LoadCustom()[SourceLinks.RowKey(row)].Repo == "other/etatool";
                var row2 = new ComponentRow { Component = "Direct Only" };
                bool direct = !SwitchInstallSourceV2217.Save(row2, "", "https://example.com/file.zip", null, null) && !SourceLinks.LoadCustom().ContainsKey(SourceLinks.RowKey(row2));
                SwitchInstallSourceV2217.ConfirmReplaceForTest = null;
                SourceLinks.CustomPathOverride = prev;
                check(n4, persisted && kept && replaced && direct, "persisted=" + persisted + " kept=" + kept + " replaced=" + replaced + " direct=" + direct);
            }
            catch (Exception ex) { check(n4, false, ex.ToString()); }
            finally { ScanEtaV2217.NoPersistForTest = false; }
        }
    }
}
