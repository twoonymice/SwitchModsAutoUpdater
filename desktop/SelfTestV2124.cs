// v2.1.24 lean self-tests (headless, synthetic fixtures, mocked HTTP).
using System.Windows;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public static class SelfTestV2124
    {
        static BitmapSource Art(int w, int h)
        {
            var px = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    bool alt = ((x * 8 / w) + (y * 6 / h)) % 2 == 0;
                    px[i] = (byte)(alt ? 60 : 200); px[i + 1] = (byte)(alt ? 180 : 90); px[i + 2] = (byte)(alt ? 230 : 120); px[i + 3] = 255;
                }
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            b.Freeze();
            return b;
        }
        static byte[] Png(BitmapSource b)
        {
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(b));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }

        public static void Run(Action<string, bool, string> check)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sua_v2124_test_" + Guid.NewGuid().ToString("N"));
            var prevDl = ImageLightbox.DownloadHook;
            var prevSearch = ModSourceDiscoveryV2117.SearchHttpHookForTestV2117;
            var prevGb = DeepScanEngineV1423.GbSectionSearchHookForTest;
            var prevQuick = GameBananaDiscovery.SearchHookForTestV2124;
            try
            {
                string mods = Path.Combine(tmp, "ultimate", "mods");
                string dark = Path.Combine(mods, "Dark Final Destination");
                string results = Path.Combine(mods, "Vaporwave Results 2124");
                Directory.CreateDirectory(Path.Combine(dark, "stage", "end", "normal", "model"));
                File.WriteAllBytes(Path.Combine(dark, "stage", "end", "normal", "model", "a.nutexb"), new byte[64]);
                Directory.CreateDirectory(Path.Combine(results, "stage", "resultstage", "normal", "model"));
                File.WriteAllBytes(Path.Combine(results, "stage", "resultstage", "normal", "model", "r.nutexb"), new byte[64]);

                // 168: an auto-matched GameBanana source is labeled as an auto-match (not linked) and loads the full-size image.
                FullResExpandV2123.InSelfTest = true;
                FullResExpandV2123.ClearCache();
                ImageLightbox.ClearCache();
                ModSourceDiscoveryV2117.ClearCacheForTest();
                ModSourceDiscoveryV2117.SearchHttpHookForTestV2117 = url =>
                    url.IndexOf("Dark%20Final%20Destination%202124", StringComparison.OrdinalIgnoreCase) >= 0
                        ? "{\"_aRecords\":[{\"_idRow\":145514,\"_sModelName\":\"Mod\",\"_sName\":\"Dark Final Destination v0.91\",\"_aSubmitter\":{\"_sName\":\"BruhLookAtThis\"}}]}"
                        : "{\"_aRecords\":[]}";
                var asked = new List<string>();
                byte[] big = Png(Art(1280, 720)), small = Png(Art(220, 124));
                ImageLightbox.DownloadHook = u => { asked.Add(u); return u.IndexOf("220-90_", StringComparison.Ordinal) >= 0 ? small : big; };
                FullResExpandV2123.GalleryHookForTest = u => new List<string> { "https://images.gamebanana.com/img/ss/mods/220-90_darkfd2124.png" };
                var cardThumb = Art(128, 72);
                ThumbSourceLabelV188.Set(cardThumb, ThumbSourceLabelV188.GameBananaPreview);
                var res = FullResExpandV2123.Resolve(new FullResRequestV2123
                {
                    ModDir = dark, ModName = "Dark Final Destination", Thumb = cardThumb,
                    Kind = ModThumbnailsV161.ThumbKindOnlineV17129
                });
                string lab = res != null ? res.Label ?? "" : "";
                int w = res != null && res.Image != null ? res.Image.PixelWidth : 0;
                bool fullAsked = asked.Any(u => u.EndsWith("/darkfd2124.png", StringComparison.OrdinalIgnoreCase));
                bool smallAsked = asked.Any(u => u.IndexOf("220-90_", StringComparison.OrdinalIgnoreCase) >= 0);
                bool autoOk = res != null && w == 1280 && fullAsked && !smallAsked
                    && lab.StartsWith("Auto-matched on GameBanana", StringComparison.Ordinal) && lab.IndexOf("not linked", StringComparison.Ordinal) >= 0
                    && lab != "Linked source" && lab != ThumbSourceLabelV188.GameBananaPreview;
                bool notLinked = UserLinkedSourceV2118.UrlForFolder(dark).Length == 0;

                // An in-mod picture beats the auto-matched GameBanana page.
                string own = Path.Combine(dark, "preview.png");
                File.WriteAllBytes(own, Png(Art(900, 600)));
                FullResExpandV2123.ClearCache();
                var res2 = FullResExpandV2123.Resolve(new FullResRequestV2123
                {
                    ModDir = dark, ModName = "Dark Final Destination", Thumb = cardThumb,
                    Kind = ModThumbnailsV161.ThumbKindOnlineV17129
                });
                bool ownWins = res2 != null && res2.Image != null && res2.Image.PixelWidth == 900
                    && (res2.Label ?? "").IndexOf("Auto-matched", StringComparison.Ordinal) < 0;
                check("168. Auto-matched GameBanana source is labeled as an auto-match (not linked) and the viewer loads the full-size image; an in-mod picture wins over the auto-match",
                    autoOk && notLinked && ownWins,
                    "w=" + w + " label=" + lab + " full=" + fullAsked + " small=" + smallAsked + " unlinked=" + notLinked + " own=" + ownWins + " ownW=" + (res2 != null && res2.Image != null ? res2.Image.PixelWidth : 0) + " ownLabel=" + (res2 != null ? res2.Label : ""));

                // 169: results-only mod with no image -> standard Smash Ball placeholder (no neutral Results Stage card).
                var vanilla = ThumbFallbackV217.VanillaStageV217("resultstage");
                var mainFb = ThumbFallbackV217.MainListStageFallbackV2116(results);
                string k;
                var snd = SoundsThumbResolverV2118.Resolve(results, "Vaporwave Results 2124", "resultstage", false, out k);
                FullResExpandV2123.ClearCache();
                var view = FullResExpandV2123.Resolve(new FullResRequestV2123
                {
                    ModDir = results, ModName = "Vaporwave Results 2124", StageFolder = "resultstage",
                    Kind = ModThumbnailsV161.ThumbKindStageFallbackV2116
                });
                bool placeholderOk = vanilla == null && (mainFb == null || mainFb.Image == null) && (snd == null || snd.Image == null) && (view == null || view.Image == null);
                check("169. Results-only mod with no image resolves to the standard Smash Ball placeholder in the main list, Sounds Manager and viewer",
                    placeholderOk, "vanilla=" + (vanilla != null) + " main=" + (mainFb != null && mainFb.Image != null) + " sounds=" + k + " viewer=" + (view != null && view.Image != null));

                // 170: Link Source tabs renamed; Deep Scan lists Mod results only.
                var row = new ComponentRow { Component = "Dark Final Destination", ModFolder = "Dark Final Destination", IsCosmeticMod = true, SwitchPath = "ultimate/mods/Dark Final Destination" };
                var deep = new DeepScanGbResult();
                deep.Candidates.Add(new DeepScanGbCandidate { Candidate = new GbSearchCandidate { ModId = "145514", Name = "Dark Final Destination v0.91", Author = "BruhLookAtThis", ProfileUrl = "https://gamebanana.com/mods/145514" }, DeepScore = 80 });
                var dlg = new GameBananaCandidatesDialog(null, row, null, null, deep, true);
                string t1 = Convert.ToString(dlg.Page1BtnForTest.Content), t2 = Convert.ToString(dlg.Page2BtnForTest.Content);
                bool tabsOk = t1 == "Quick Match" && t2.StartsWith("Deep Scan Results", StringComparison.Ordinal);
                bool thumbsOk = false;
                try
                {
                    var found = new List<System.Windows.FrameworkElement>();
                    FindTagged(dlg.Content as System.Windows.DependencyObject, "DeepScanThumbV2124", found);
                    thumbsOk = found.Count == 1;
                }
                catch { }
                dlg.Close();

                DeepScanEngineV1423.GbSectionSearchHookForTest = (q, model) => new List<GbSearchCandidate>
                {
                    new GbSearchCandidate { ModId = "1491583", Name = "kalomaze", ProfileUrl = "https://gamebanana.com/members/1491583" },
                    new GbSearchCandidate { ModId = "145515", Name = "Dark Rainbow Final Destination", Author = "kalomaze", ProfileUrl = "https://gamebanana.com/mods/145515" }
                };
                GameBananaDiscovery.SearchHookForTestV2124 = q => new List<GbSearchCandidate>
                {
                    new GbSearchCandidate { ModId = "145514", Name = "Dark Final Destination v0.91", Author = "BruhLookAtThis", ProfileUrl = "https://gamebanana.com/mods/145514" }
                };
                var scan = DeepScanEngineV1423.ScanGameBananaMod(row, null, System.Threading.CancellationToken.None, null);
                bool modsOnly = scan.Candidates.Count > 0 && scan.Candidates.All(c => (c.Candidate.ProfileUrl ?? "").IndexOf("/mods/", StringComparison.OrdinalIgnoreCase) >= 0);
                bool hasQuick = scan.Candidates.Any(c => c.Candidate.ModId == "145514");
                bool noAuthor = !scan.Candidates.Any(c => c.Candidate.ModId == "1491583" || c.Candidate.Name == "kalomaze");
                check("170. Link Source tabs are \"Quick Match\" and \"Deep Scan Results\", Deep Scan rows have thumbnails, and Deep Scan lists only Mod results (authors dropped, Quick Match mods included)",
                    tabsOk && thumbsOk && modsOnly && hasQuick && noAuthor,
                    "tabs=" + t1 + " | " + t2 + " thumbs=" + thumbsOk + " modsOnly=" + modsOnly + " quick=" + hasQuick + " noAuthor=" + noAuthor + " n=" + scan.Candidates.Count + " err=" + scan.Error + " cancelled=" + scan.Cancelled + " q=" + string.Join(";", scan.Queries.ToArray()) + " title=" + scan.DetectedTitle);
            }
            catch (Exception ex) { check("168-170. v2.1.24", false, ex.ToString()); }
            finally
            {
                FullResExpandV2123.InSelfTest = false; FullResExpandV2123.GalleryHookForTest = null; FullResExpandV2123.ClearCache();
                ImageLightbox.DownloadHook = prevDl;
                ModSourceDiscoveryV2117.SearchHttpHookForTestV2117 = prevSearch;
                DeepScanEngineV1423.GbSectionSearchHookForTest = prevGb;
                GameBananaDiscovery.SearchHookForTestV2124 = prevQuick;
                try { Directory.Delete(tmp, true); } catch { }
            }
        }

        static void FindTagged(System.Windows.DependencyObject d, string tag, List<System.Windows.FrameworkElement> found)
        {
            if (d == null) return;
            var fe = d as System.Windows.FrameworkElement;
            if (fe != null && Convert.ToString(fe.Tag) == tag) found.Add(fe);
            int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) FindTagged(System.Windows.Media.VisualTreeHelper.GetChild(d, i), tag, found);
            if (n == 0)
            {
                foreach (object c in LogicalTreeHelperChildren(d))
                {
                    var cd = c as System.Windows.DependencyObject;
                    if (cd != null) FindTagged(cd, tag, found);
                }
            }
        }
        static System.Collections.IEnumerable LogicalTreeHelperChildren(System.Windows.DependencyObject d)
        {
            try { return LogicalTreeHelper.GetChildren(d); } catch { return new object[0]; }
        }
    }
}
