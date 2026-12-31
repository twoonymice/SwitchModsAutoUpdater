// v1.7.0: Smash Mod Details dialog (opened from the "Details" button on the Installed column of the Smash Mods page).
// Defaults to ARCropolis metadata (info.toml) with thumbnail on the left and details on the right.
// Fallbacks when metadata is missing: character render art thumbnail + GameBanana description + "No description found."
// message, with a visible indeterminate loading progress indicator while fetching.
// Includes a Sounds view with tabbed lists for Music (with stage preview thumbnails when applicable) and Sound Effects,
// plus an integrated media player (reusing MusicPreviewPlayerV161 + vgmstream-cli / direct WAV/MP3 playback).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SwitchAutoUpdater
{
    public sealed class SmashModSoundEntryV170
    {
        public string FilePath = "";
        public string RelPath = "";
        public string FileName = "";
        public string Kind = "Sfx";           // "Music" | "Sfx"
        public string CategoryLabel = "SFX";  // "BGM" | "Fighter SFX" | "Voice" | "Stage SFX" | "Common SFX" | "Narration" | "SFX"
        public string TrackId = "";
        public string SongName = "";
        public string Series = "";
        public string StageName = "";
        public string StageFolder = "";
        public long FileSize = 0;

        public string DisplayTitle
        {
            get
            {
                if (Kind == "Music")
                {
                    if (!string.IsNullOrEmpty(SongName)) return SongName + " (" + TrackId + ")";
                    if (!string.IsNullOrEmpty(TrackId)) return TrackId;
                }
                return FileName;
            }
        }

        public string Subtitle
        {
            get
            {
                var parts = new List<string>();
                if (Kind == "Music")
                {
                    if (!string.IsNullOrEmpty(Series)) parts.Add(Series);
                    if (!string.IsNullOrEmpty(StageName)) parts.Add("Stage: " + StageName);
                }
                else
                {
                    if (!string.IsNullOrEmpty(CategoryLabel)) parts.Add(CategoryLabel);
                    if (!string.IsNullOrEmpty(RelPath)) parts.Add(RelPath);
                }
                if (FileSize > 0) parts.Add(StorageReportV1514.Fmt(FileSize));
                return string.Join("  ·  ", parts.ToArray());
            }
        }
    }

    public static class SmashModSoundScannerV170
    {
        static readonly string[] AudioExts = new string[] { ".nus3audio", ".lopus", ".wav", ".mp3", ".ogg", ".flac", ".idsp", ".bfstm" };

        static bool IsAudioFile(string path)
        {
            string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            for (int i = 0; i < AudioExts.Length; i++) if (ext == AudioExts[i]) return true;
            return false;
        }

        public static List<SmashModSoundEntryV170> Scan(string modDir)
        {
            var result = new List<SmashModSoundEntryV170>();
            if (string.IsNullOrEmpty(modDir) || !Directory.Exists(modDir)) return result;

            string detectedStage = DetectFirstSubfolder(Path.Combine(modDir, "stage"));
            string soundRoot = Path.Combine(modDir, "sound");
            if (!Directory.Exists(soundRoot)) return result;

            string[] files;
            try { files = Directory.GetFiles(soundRoot, "*.*", SearchOption.AllDirectories); }
            catch { return result; }

            foreach (var f in files.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                if (!IsAudioFile(f)) continue;
                string rel = f.Substring(modDir.Length).TrimStart('\\', '/').Replace('\\', '/');
                string relLower = rel.ToLowerInvariant();
                string fileName = Path.GetFileName(f) ?? "";
                string fileLower = fileName.ToLowerInvariant();

                bool isMusic = relLower.IndexOf("/bgm/", StringComparison.Ordinal) >= 0
                    || relLower.StartsWith("sound/bgm/", StringComparison.Ordinal)
                    || fileLower.StartsWith("bgm_", StringComparison.Ordinal);

                long size = 0;
                try { size = new FileInfo(f).Length; } catch { }

                var entry = new SmashModSoundEntryV170
                {
                    FilePath = f,
                    RelPath = rel,
                    FileName = fileName,
                    Kind = isMusic ? "Music" : "Sfx",
                    FileSize = size
                };

                if (isMusic)
                {
                    entry.CategoryLabel = "BGM";
                    entry.TrackId = BgmCatalogV1514.Normalize(Path.GetFileNameWithoutExtension(fileName));
                    var cat = BgmCatalogV1514.Lookup(entry.TrackId);
                    if (cat != null)
                    {
                        entry.SongName = cat.Name ?? "";
                        entry.Series = cat.Series ?? "";
                        entry.StageName = cat.Stage ?? "";
                    }
                    entry.StageFolder = !string.IsNullOrEmpty(detectedStage) ? detectedStage : InferStageHint(entry.StageName);
                }
                else
                {
                    entry.CategoryLabel = ClassifySfxCategory(relLower);
                }
                result.Add(entry);
            }
            return result;
        }

        static string ClassifySfxCategory(string relLower)
        {
            if (relLower.IndexOf("fighter_voice", StringComparison.Ordinal) >= 0 || relLower.IndexOf("/vc_", StringComparison.Ordinal) >= 0) return "Voice";
            if (relLower.IndexOf("/fighter/", StringComparison.Ordinal) >= 0 || relLower.IndexOf("/se_fighter", StringComparison.Ordinal) >= 0) return "Fighter SFX";
            if (relLower.IndexOf("/stage/", StringComparison.Ordinal) >= 0 || relLower.IndexOf("/se_stage", StringComparison.Ordinal) >= 0) return "Stage SFX";
            if (relLower.IndexOf("/narration/", StringComparison.Ordinal) >= 0 || relLower.IndexOf("vc_narration", StringComparison.Ordinal) >= 0) return "Narration";
            if (relLower.IndexOf("/common/", StringComparison.Ordinal) >= 0) return "Common SFX";
            return "SFX";
        }

        internal static string DetectFirstSubfolder(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return "";
                var subs = Directory.GetDirectories(dir);
                if (subs.Length == 0) return "";
                Array.Sort(subs, StringComparer.OrdinalIgnoreCase);
                return Path.GetFileName(subs[0]) ?? "";
            }
            catch { return ""; }
        }

        static string InferStageHint(string stageName)
        {
            if (string.IsNullOrWhiteSpace(stageName)) return "";
            return Regex.Replace(stageName.Trim().ToLowerInvariant(), @"[^a-z0-9]+", "_").Trim('_');
        }
    }

    public sealed class SmashModDetailsDataV170
    {
        public const string NoDescriptionFoundMessage = "No description found.";

        public string ModName = "";
        public string ModDir = "";
        public string DisplayName = "";
        public string Authors = "";
        public string Version = "";
        public string Category = "";
        public string Description = "";
        public string DescriptionSource = "none";   // "arcropolis" | "gamebanana" | "none"
        public bool HasArcMetadata = false;
        public string DetectedFighter = "";
        public string DetectedStage = "";
        public string ThumbnailPath = "";
        public string ThumbnailSourceLabel = "No thumbnail";
        public BitmapSource ThumbnailBitmap = null;
        public string GameBananaId = "";
        public ComponentRow Row;   // v1.7.127
        public bool NeedsRemoteFallback = false;
    }

    public static class SmashModDetailsLoaderV170
    {
        // Test hooks so self-tests run deterministically without live network access.
        public static Func<string, GbModProfile> FetchGbProfileHookForTest = null;
        public static Func<string, BitmapSource> FetchRenderArtHookForTest = null;
        public static int FetchDelayMsForTest = 0;

        public const string RenderArtBaseUrl = "https://raw.githubusercontent.com/reframedultimate/ReFramed/master/application/res/ssbu_renders/chara_1_";

        public static SmashModDetailsDataV170 LoadLocal(string modDir, ComponentRow row)
        {
            var data = new SmashModDetailsDataV170();
            data.ModDir = modDir ?? "";
            data.Row = row;
            data.ModName = row != null && !string.IsNullOrWhiteSpace(row.Component)
                ? row.Component
                : (!string.IsNullOrEmpty(modDir) ? Path.GetFileName(modDir.TrimEnd('\\', '/')) : "Smash Mod");
            data.DisplayName = data.ModName;

            if (row != null)
            {
                if (!string.IsNullOrWhiteSpace(row.ModAuthors)) data.Authors = row.ModAuthors;
                if (!string.IsNullOrWhiteSpace(row.ModSubType)) data.Category = row.ModSubType;
                else if (!string.IsNullOrWhiteSpace(row.Category)) data.Category = row.Category;
                if (!string.IsNullOrWhiteSpace(row.Installed) && !row.Installed.Equals("Installed", StringComparison.OrdinalIgnoreCase))
                    data.Version = row.Installed;
                data.GameBananaId = ExtractGbId(row.GameBananaId, row.GameBananaUrl);
            }

            if (!string.IsNullOrEmpty(modDir) && Directory.Exists(modDir))
            {
                data.DetectedFighter = SmashModSoundScannerV170.DetectFirstSubfolder(Path.Combine(modDir, "fighter"));
                data.DetectedStage = SmashModSoundScannerV170.DetectFirstSubfolder(Path.Combine(modDir, "stage"));

                string infoPath = Path.Combine(modDir, "info.toml");
                if (File.Exists(infoPath))
                {
                    try
                    {
                        string toml = File.ReadAllText(infoPath);
                        var parsed = GameBananaClient.ParseInfoToml(toml);
                        if (parsed != null)
                        {
                            bool anyField = false;
                            if (!string.IsNullOrWhiteSpace(parsed.DisplayName)) { data.DisplayName = parsed.DisplayName.Trim(); anyField = true; }
                            if (!string.IsNullOrWhiteSpace(parsed.Authors)) { data.Authors = parsed.Authors.Trim(); anyField = true; }
                            if (!string.IsNullOrWhiteSpace(parsed.Version)) { data.Version = parsed.Version.Trim(); anyField = true; }
                            if (!string.IsNullOrWhiteSpace(parsed.Category)) { data.Category = parsed.Category.Trim(); anyField = true; }
                            if (!string.IsNullOrWhiteSpace(parsed.Description))
                            {
                                data.Description = parsed.Description.Trim();
                                data.DescriptionSource = "arcropolis";
                                anyField = true;
                            }
                            if (string.IsNullOrEmpty(data.GameBananaId))
                                data.GameBananaId = ExtractGbId(parsed.GameBananaId, parsed.GameBananaUrl);
                            data.HasArcMetadata = anyField;
                        }
                    }
                    catch { }
                }

                bool preferStage = string.IsNullOrEmpty(data.DetectedFighter) && !string.IsNullOrEmpty(data.DetectedStage);
                string hint = !string.IsNullOrEmpty(data.DetectedFighter) ? data.DetectedFighter : data.DetectedStage;
                string thumbPath = ModThumbnailsV161.Resolve(modDir, data.ModName, preferStage, hint, null);
                if (!string.IsNullOrEmpty(thumbPath))
                {
                    var bmp = ModThumbnailsV161.LoadNoLock(thumbPath);
                    if (bmp != null)
                    {
                        data.ThumbnailPath = thumbPath;
                        data.ThumbnailBitmap = bmp;
                        data.ThumbnailSourceLabel = thumbPath.IndexOf("thumb_cache", StringComparison.OrdinalIgnoreCase) >= 0
                            ? "Character / mod render (.bntx)"
                            : "ARCropolis preview";
                    }
                }
            }

            bool missingDesc = string.IsNullOrWhiteSpace(data.Description);
            bool missingThumb = data.ThumbnailBitmap == null;
            data.NeedsRemoteFallback = (missingDesc && !string.IsNullOrEmpty(data.GameBananaId))
                || (missingThumb && (!string.IsNullOrEmpty(data.DetectedFighter) || !string.IsNullOrEmpty(data.GameBananaId)));

            if (missingDesc && !data.NeedsRemoteFallback)
            {
                data.Description = SmashModDetailsDataV170.NoDescriptionFoundMessage;
                data.DescriptionSource = "none";
            }
            return data;
        }

        public static void FetchRemoteFallback(SmashModDetailsDataV170 data)
        {
            if (data == null) return;
            if (FetchDelayMsForTest > 0)
            {
                try { System.Threading.Thread.Sleep(FetchDelayMsForTest); } catch { }
            }

            // 1. Character render art fallback when no local thumbnail exists and a fighter folder was detected.
            if (data.ThumbnailBitmap == null && !string.IsNullOrEmpty(data.DetectedFighter))
            {
                BitmapSource render = FetchCharacterRenderArt(data.DetectedFighter);
                if (render != null)
                {
                    data.ThumbnailBitmap = render;
                    data.ThumbnailSourceLabel = "Character render art (" + FighterSlotsV1514.DisplayName(data.DetectedFighter) + ")";
                }
            }

            // 2. GameBanana description (and thumbnail if still missing) when ARCropolis description is absent.
            if ((string.IsNullOrWhiteSpace(data.Description) || data.Description == SmashModDetailsDataV170.NoDescriptionFoundMessage || data.ThumbnailBitmap == null)
                && !string.IsNullOrEmpty(data.GameBananaId))
            {
                GbModProfile prof = null;
                try
                {
                    prof = FetchGbProfileHookForTest != null
                        ? FetchGbProfileHookForTest(data.GameBananaId)
                        : GameBananaClient.FetchProfile(data.GameBananaId, true);
                }
                catch { prof = null; }

                if (prof != null)
                {
                    if (string.IsNullOrWhiteSpace(data.Authors) && !string.IsNullOrWhiteSpace(prof.Author)) data.Authors = prof.Author.Trim();
                    if (string.IsNullOrWhiteSpace(data.Category) && !string.IsNullOrWhiteSpace(prof.Category)) data.Category = prof.Category.Trim();
                    if (string.IsNullOrWhiteSpace(data.Version) && !string.IsNullOrWhiteSpace(prof.Version)) data.Version = prof.Version.Trim();

                    if (string.IsNullOrWhiteSpace(data.Description) || data.Description == SmashModDetailsDataV170.NoDescriptionFoundMessage)
                    {
                        string cleaned = ArcMetadataV1430.CleanHtmlDescription(prof.Description ?? "");
                        if (!string.IsNullOrWhiteSpace(cleaned))
                        {
                            data.Description = cleaned.Trim();
                            data.DescriptionSource = "gamebanana";
                        }
                    }

                    if (data.ThumbnailBitmap == null && !string.IsNullOrWhiteSpace(prof.ThumbnailUrl))
                    {
                        try
                        {
                            var bmp = DownloadBitmap(prof.ThumbnailUrl);
                            if (bmp != null)
                            {
                                data.ThumbnailBitmap = bmp;
                                data.ThumbnailSourceLabel = "GameBanana preview";
                            }
                        }
                        catch { }
                    }
                }
            }

            // v2.1.16 (Eric): stage mod with no preview and no GameBanana image -> same vanilla stage artwork fallback
            // the Stage Mod Manager uses (shared resolver).
            if (data.ThumbnailBitmap == null)
            {
                var stageFb = ThumbFallbackV217.MainListStageFallbackV2116(data.ModDir);
                if (stageFb != null && stageFb.Image != null)
                {
                    data.ThumbnailBitmap = stageFb.Image;
                    data.ThumbnailSourceLabel = "Vanilla stage artwork (no mod preview)";
                }
            }

            // 3. Final description fallback message when neither ARCropolis nor GameBanana provided one.
            if (string.IsNullOrWhiteSpace(data.Description))
            {
                data.Description = SmashModDetailsDataV170.NoDescriptionFoundMessage;
                data.DescriptionSource = "none";
            }
        }

        static BitmapSource FetchCharacterRenderArt(string codename)
        {
            if (string.IsNullOrWhiteSpace(codename)) return null;
            if (FetchRenderArtHookForTest != null)
            {
                try { return FetchRenderArtHookForTest(codename); } catch { return null; }
            }
            string norm = StockIconsV167.NormalizeCodename(codename);
            string cacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwitchModsAutoUpdater", "fighter_renders");
            string cachePath = Path.Combine(cacheDir, norm + ".png");
            if (File.Exists(cachePath))
            {
                var cached = StockIconsV167.LoadPng(cachePath);
                if (cached != null) return cached;
            }

            // Try high-res character render first, then fall back to the verified ReFramed stock icon URL.
            string[] urls = new string[] { RenderArtBaseUrl + norm + "_00.png", StockIconsV167.UrlFor(norm) };
            for (int i = 0; i < urls.Length; i++)
            {
                var bmp = DownloadBitmapAndCache(urls[i], cachePath);
                if (bmp != null) return bmp;
            }
            return null;
        }

        internal static BitmapSource DownloadBitmapAndCache(string url, string cachePath)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "SwitchModsAutoUpdater/" + RemoteSources.AppVersion;
                req.Timeout = 8000;
                req.ReadWriteTimeout = 10000;
                using (var resp = req.GetResponse())
                using (var s = resp.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    byte[] bytes = ms.ToArray();
                    if (bytes.Length < 64) return null;
                    var bmp = ImageLightbox.DecodeFull(bytes);
                    if (bmp != null && !string.IsNullOrEmpty(cachePath))
                    {
                        try
                        {
                            if (!StorageJanitorV2218.SkipOptionalCaching) { Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
                            File.WriteAllBytes(cachePath, bytes); }
                        }
                        catch { }
                    }
                    return bmp;
                }
            }
            catch { return null; }
        }

        static BitmapSource DownloadBitmap(string url)
        {
            return DownloadBitmapAndCache(url, null);
        }

        static string ExtractGbId(string id, string url)
        {
            if (!string.IsNullOrWhiteSpace(id))
            {
                var m = Regex.Match(id, @"\d+");
                if (m.Success) return m.Value;
            }
            if (!string.IsNullOrWhiteSpace(url))
            {
                var m = Regex.Match(url, @"gamebanana\.com/mods/(\d+)", RegexOptions.IgnoreCase);
                if (m.Success) return m.Groups[1].Value;
            }
            return "";
        }
    }

    public partial class SmashModDetailsDialogV170 : Window
    {
        public static SmashModDetailsDialogV170 LastOpenedForTest = null;
        public static bool NonModalForTest = false;

        readonly SmashModDetailsDataV170 data;
        readonly List<SmashModSoundEntryV170> sounds;

        internal Border GbThumbTopForTestV2218;
        internal Image GbThumbTopImageForTestV2218;

        // v2.2.18 (Eric): GameBanana thumbnail at the top of Details, above the fetched description.
        // Clicking it opens the GameBanana picture gallery (_aPreviewMedia) in the existing gallery viewer.
        void AddGbThumbTopV2218(DockPanel rightDock)
        {
            string id = data != null ? (data.GameBananaId ?? "") : "";
            if (id.Length == 0) return;
            var img = new Image { Stretch = Stretch.Uniform, SnapsToDevicePixels = true, MaxHeight = 150 };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var placeholder = new TextBlock
            {
                Text = "Loading GameBanana thumbnail…", FontSize = 11.5, Foreground = B(0x8C, 0x97, 0xAD),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            var grid = new Grid { MinHeight = 60 };
            grid.Children.Add(placeholder);
            grid.Children.Add(img);
            var border = new Border
            {
                Tag = "DetailsGbThumbTopV2218", MaxHeight = 160, Margin = new Thickness(0, 0, 0, 8),
                CornerRadius = new CornerRadius(8), Background = B(0x16, 0x1D, 0x2F), BorderBrush = B(0x33, 0x41, 0x5E),
                BorderThickness = new Thickness(1), ClipToBounds = true, Child = grid, Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = "Open the GameBanana picture gallery", HorizontalAlignment = HorizontalAlignment.Left
            };
            GbThumbTopForTestV2218 = border;
            GbThumbTopImageForTestV2218 = img;
            string pageUrl = "https://gamebanana.com/mods/" + id;
            border.MouseLeftButtonUp += (s, ev) =>
            {
                ev.Handled = true;
                var cached = EssentialsDetailsFetcherV171.Cached(pageUrl);
                if (cached != null && cached.ImageUrls != null && cached.ImageUrls.Count > 0)
                    ImageLightbox.ShowGallery(this, data.DisplayName ?? "", cached.ImageUrls, 0, img.Source, null);
                else
                    ImageLightbox.ShowGallery(this, data.DisplayName ?? "", new List<string>(), 0, img.Source, () =>
                    {
                        var d = EssentialsDetailsFetcherV171.Fetch(pageUrl);
                        return d != null && d.ImageUrls != null ? d.ImageUrls : new List<string>();
                    });
            };
            DockPanel.SetDock(border, Dock.Top);
            rightDock.Children.Add(border);

            var existing = data.ThumbnailBitmap;
            bool gbLabel = (data.ThumbnailSourceLabel ?? "") == "GameBanana preview";
            if (existing != null && gbLabel)
            {
                img.Source = existing;
                placeholder.Visibility = Visibility.Collapsed;
                return;
            }
            System.Threading.Tasks.Task.Run(() =>
            {
                BitmapSource bmp = null;
                try
                {
                    var d = EssentialsDetailsFetcherV171.Cached(pageUrl) ?? EssentialsDetailsFetcherV171.Fetch(pageUrl);
                    string url = "";
                    if (d != null && d.ImageUrls != null && d.ImageUrls.Count > 0) url = d.ImageUrls[0];
                    if (url.Length == 0)
                    {
                        var prof = GameBananaClient.FetchProfile(id, true);
                        if (prof != null) url = prof.ThumbnailUrl ?? "";
                    }
                    if (url.Length > 0)
                    {
                        string cache = Path.Combine(Program.BaseDir ?? ".", "thumb_cache", "details_gb_" + id + ".img");
                        if (File.Exists(cache)) bmp = ImageLightbox.DecodeFull(File.ReadAllBytes(cache));
                        if (bmp == null) bmp = SmashModDetailsLoaderV170.DownloadBitmapAndCache(url, cache);
                    }
                }
                catch { }
                try
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (bmp != null) { img.Source = bmp; placeholder.Visibility = Visibility.Collapsed; }
                        else placeholder.Text = "No GameBanana thumbnail";
                    }));
                }
                catch { }
            });
        }

        readonly MusicPreviewPlayerV161 player;
        readonly Func<string> downloadVgmstream;

        readonly Button metadataTabBtn, soundsTabBtn;
        internal Panel contentHostForTabsV226;
        readonly Border metadataPanel, soundsPanel, loadingPanel, thumbBorder;
        readonly Image thumbImage;
        readonly TextBlock thumbFallback, thumbSourceText, loadingText, descText, metaSourceText;
        readonly TextBlock authorsVal, versionVal, categoryVal, detectedVal;
        readonly ProgressBar loadingBar;
        readonly TabControl soundsTabs;
        readonly ListBox musicList, sfxList;
        readonly TextBlock soundStatusText;

        public Task FallbackLoadTaskForTest { get; private set; }
        public SmashModDetailsDataV170 DataForTest { get { return data; } }
        public List<SmashModSoundEntryV170> SoundsForTest { get { return sounds; } }
        public Border MetadataPanelForTest { get { return metadataPanel; } }
        public Border SoundsPanelForTest { get { return soundsPanel; } }
        public Border LoadingPanelForTest { get { return loadingPanel; } }
        public ProgressBar LoadingBarForTest { get { return loadingBar; } }
        public TextBlock DescriptionTextForTest { get { return descText; } }
        public Image ThumbImageForTest { get { return thumbImage; } }
        public TextBlock ThumbSourceTextForTest { get { return thumbSourceText; } }
        public Button MetadataViewBtnForTest { get { return metadataTabBtn; } }
        public Button SoundsViewBtnForTest { get { return soundsTabBtn; } }
        public TabControl SoundsTabControlForTest { get { return soundsTabs; } }
        public ListBox MusicListForTest { get { return musicList; } }
        public ListBox SfxListForTest { get { return sfxList; } }
        public MusicPreviewPlayerV161 MediaPlayerForTest { get { return player; } }

        static Brush B(byte r, byte g, byte bl) { var b = new SolidColorBrush(Color.FromRgb(r, g, bl)); b.Freeze(); return b; }

        public SmashModDetailsDialogV170(Window owner, string modDir, ComponentRow row, Func<string> downloadVgmstreamFn)
        {
            downloadVgmstream = downloadVgmstreamFn;
            data = SmashModDetailsLoaderV170.LoadLocal(modDir, row);
            sounds = SmashModSoundScannerV170.Scan(modDir);

            Title = "Mod Details — " + data.DisplayName;
            Width = 780;
            Height = 560;
            MinWidth = 640;
            MinHeight = 440;
            Background = B(0x10, 0x15, 0x22);
            Foreground = Brushes.White;
            FontFamily = new FontFamily("Segoe UI");
            WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null && owner.IsVisible) Owner = owner;
            ownerWindowV171 = owner;   // v1.7.1: keep the main window reference for under-thumbnail quick actions
            UiThemeV1423.ApplyToWindow(this);

            var root = new DockPanel { Margin = new Thickness(14), LastChildFill = true };

            // Header bar with mod title + Metadata / Sounds view switcher
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            // v1.7.1: Metadata / Sounds are a real tab strip above the content (built below), not floating header buttons.
            metadataTabBtn = MakeTabButtonV171("Metadata", true);
            soundsTabBtn = MakeTabButtonV171("Sounds (" + sounds.Count + ")", false);

            var titleStack = new StackPanel();
            titleStack.Children.Add(new TextBlock
            {
                Text = data.DisplayName,
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            string subInfo = !string.IsNullOrEmpty(data.ModDir) ? data.ModDir : (row != null ? (row.SwitchPath ?? "") : "");
            titleStack.Children.Add(new TextBlock
            {
                Text = subInfo,
                FontSize = 11.5,
                Foreground = B(0x9A, 0xA6, 0xBC),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            header.Children.Add(titleStack);
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // Loading progress strip (visible while fetching GameBanana description / character render art)
            loadingBar = new ProgressBar
            {
                IsIndeterminate = true,
                Height = 6,
                Margin = new Thickness(0, 0, 0, 4),
                Foreground = B(0x4C, 0x8D, 0xFF),
                Background = B(0x1E, 0x26, 0x3A),
                BorderThickness = new Thickness(0)
            };
            loadingText = new TextBlock
            {
                Text = "Fetching fallback metadata (character render / GameBanana description)…",
                FontSize = 11.5,
                Foreground = B(0xA8, 0xC5, 0xFF)
            };
            var loadStack = new StackPanel();
            loadStack.Children.Add(loadingBar);
            loadStack.Children.Add(loadingText);
            loadingPanel = new Border
            {
                Tag = "ModDetailsLoadingBarV170",
                Background = B(0x16, 0x21, 0x36),
                BorderBrush = B(0x2F, 0x4A, 0x7A),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 10),
                Visibility = Visibility.Collapsed,
                Child = loadStack
            };
            DockPanel.SetDock(loadingPanel, Dock.Top);
            root.Children.Add(loadingPanel);

            var tabStripV171 = new Border
            {
                Tag = "ModDetailsTabStripV171",
                BorderBrush = B(0x3A, 0x4A, 0x6E),
                BorderThickness = new Thickness(0, 0, 0, 2),
                Margin = new Thickness(0, 0, 0, 10),
                Background = Brushes.Transparent
            };
            var tabRowV171 = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4, 0, 0, -2) };
            tabRowV171.Children.Add(metadataTabBtn);
            tabRowV171.Children.Add(soundsTabBtn);
            tabStripV171.Child = tabRowV171;
            DockPanel.SetDock(tabStripV171, Dock.Top);
            root.Children.Add(tabStripV171);
            TabStripForTestV171 = tabStripV171;

            // Bottom close button bar
            var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var closeBtn = MakeViewButton("Close", false);
            closeBtn.Click += (s, e) => Close();
            DockPanel.SetDock(closeBtn, Dock.Right);
            footer.Children.Add(closeBtn);
            metaSourceText = new TextBlock
            {
                FontSize = 11.5,
                Foreground = B(0x8C, 0x97, 0xAD),
                VerticalAlignment = VerticalAlignment.Center
            };
            footer.Children.Add(metaSourceText);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            // ---------- View 1: Metadata (default) — Thumbnail on Left, Details on Right ----------
            var metaGrid = new Grid();
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(224) });
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            thumbImage = new Image { Stretch = Stretch.Uniform, SnapsToDevicePixels = true };
            RenderOptions.SetBitmapScalingMode(thumbImage, BitmapScalingMode.HighQuality);
            thumbFallback = new TextBlock
            {
                Text = "★",
                FontSize = 54,
                Foreground = B(0x6E, 0x82, 0xA8),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var thumbGrid = new Grid();
            thumbGrid.Children.Add(thumbFallback);
            thumbGrid.Children.Add(thumbImage);
            thumbBorder = new Border
            {
                Tag = "ModDetailsThumbV170",
                Width = 216,
                Height = 216,
                CornerRadius = new CornerRadius(10),
                Background = B(0x16, 0x1D, 0x2F),
                BorderBrush = B(0x33, 0x41, 0x5E),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Child = thumbGrid
            };
            Action openV2123 = null;
            if (FullResExpandV2123.Active) openV2123 = () =>
            {
                var src = thumbImage.Source as BitmapSource;
                string lab = data.ThumbnailSourceLabel ?? "";
                bool render = lab.StartsWith("Character render art", StringComparison.Ordinal);
                bool gb = lab == "GameBanana preview";
                bool pref = string.IsNullOrEmpty(data.DetectedFighter) && !string.IsNullOrEmpty(data.DetectedStage);
                var req = new FullResRequestV2123
                {
                    ModDir = data.ModDir ?? "", ModName = data.ModName ?? "", Thumb = src,
                    Url = !string.IsNullOrEmpty(data.GameBananaId) ? "https://gamebanana.com/mods/" + data.GameBananaId : "",
                    Kind = gb ? ModThumbnailsV161.ThumbKindOnlineV17129 : (string.IsNullOrEmpty(data.ThumbnailPath) && !render ? ModThumbnailsV161.ThumbKindStageFallbackV2116 : ""),
                    PreferPath = string.IsNullOrEmpty(data.ThumbnailPath) ? "?:none" : data.ThumbnailPath,
                    PreferStage = pref, HintName = (pref ? data.DetectedStage : data.DetectedFighter) ?? "",
                    KeepLocal = !gb && !string.IsNullOrEmpty(data.ThumbnailPath), GalleryAllowed = !render
                };
                if (render) { ImageLightbox.Show(this, data.DisplayName ?? "", "", src); return; }   // rendered art is already full size
                FullResExpandV2123.Open(this, thumbBorder, data.DisplayName, src, req);
            };
            ModThumbnailsV161.AttachPreview(thumbBorder, this, data.DisplayName, () => thumbImage.Source, () => data.DisplayName, openV2123);

            thumbSourceText = new TextBlock
            {
                FontSize = 11,
                Foreground = B(0x8C, 0x97, 0xAD),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            };
            var leftStack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            leftStack.Children.Add(thumbBorder);
            leftStack.Children.Add(thumbSourceText);
            AddUnderThumbActionsV171(leftStack);   // v1.7.1: fighter / stage quick actions under the thumbnail
            Grid.SetColumn(leftStack, 0);
            metaGrid.Children.Add(leftStack);

            // Right side: structured metadata fields + description box
            var rightDock = new DockPanel { LastChildFill = true };
            var infoCard = new Border
            {
                Background = B(0x15, 0x1C, 0x2D),
                BorderBrush = B(0x2B, 0x35, 0x4D),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 10)
            };
            var infoGrid = new Grid();
            infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
            infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            authorsVal = AddMetaRow(infoGrid, 0, "Authors:");
            versionVal = AddMetaRow(infoGrid, 1, "Version:");
            categoryVal = AddMetaRow(infoGrid, 2, "Category:");
            detectedVal = AddMetaRow(infoGrid, 3, "Detected:");
            infoCard.Child = infoGrid;
            DockPanel.SetDock(infoCard, Dock.Top);
            rightDock.Children.Add(infoCard);

            var descHeader = new TextBlock
            {
                Text = "Description",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = B(0xB8, 0xC4, 0xDC),
                Margin = new Thickness(2, 0, 0, 4)
            };
            AddGbThumbTopV2218(rightDock);   // v2.2.18: GameBanana thumbnail above the description
            if (data != null && data.Row != null && !string.IsNullOrEmpty(data.GameBananaId))
            {
                var uploadMapV2218 = UploadMatchV2218.GetMapping(GbLinkHelper.FolderOf(data.Row));
                if (uploadMapV2218 != null && uploadMapV2218.ModId == data.GameBananaId)
                {
                    var uploadPanelV2218 = UploadMatchV2218.CreatePanel(this, uploadMapV2218.Folder, uploadMapV2218.ModId, uploadMapV2218.Name, false);
                    DockPanel.SetDock(uploadPanelV2218, Dock.Top);
                    rightDock.Children.Add(uploadPanelV2218);
                }
            }
            DockPanel.SetDock(descHeader, Dock.Top);
            rightDock.Children.Add(descHeader);

            descText = new TextBlock
            {
                Tag = "ModDetailsDescriptionV170",
                FontSize = 12.5,
                Foreground = B(0xE6, 0xEC, 0xF6),
                TextWrapping = TextWrapping.Wrap
            };
            var descScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = descText
            };
            var descCard = new Border
            {
                Background = B(0x15, 0x1C, 0x2D),
                BorderBrush = B(0x2B, 0x35, 0x4D),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Child = descScroll
            };
            rightDock.Children.Add(descCard);
            Grid.SetColumn(rightDock, 2);
            metaGrid.Children.Add(rightDock);

            metadataPanel = new Border { Tag = "ModDetailsMetadataPanelV170", Child = metaGrid };

            // ---------- View 2: Sounds (Tabbed Music & Sound Effects + Integrated Media Player) ----------
            var soundsDock = new DockPanel { LastChildFill = true };
            player = new MusicPreviewPlayerV161();
            Closed += (s, e) => player.Dispose();
            DockPanel.SetDock(player.Bar, Dock.Bottom);
            soundsDock.Children.Add(player.Bar);

            soundStatusText = new TextBlock
            {
                Text = sounds.Count > 0 ? "Select a track to cue it, or double-click / press ▶ Play to preview." : "No audio files found in this mod's sound/ folder.",
                FontSize = 11.5,
                Foreground = B(0x9A, 0xA6, 0xBC),
                Margin = new Thickness(2, 4, 2, 4)
            };
            DockPanel.SetDock(soundStatusText, Dock.Bottom);
            soundsDock.Children.Add(soundStatusText);

            var musicEntries = sounds.Where(x => x.Kind == "Music").ToList();
            var sfxEntries = sounds.Where(x => x.Kind == "Sfx").ToList();

            musicList = MakeSoundListBox();
            foreach (var m in musicEntries) musicList.Items.Add(BuildSoundRow(m, true));
            if (musicEntries.Count == 0)
                musicList.Items.Add(new ListBoxItem { Content = "No music tracks found in this mod.", Foreground = Brushes.Gray, IsEnabled = false });

            sfxList = MakeSoundListBox();
            foreach (var sx in sfxEntries) sfxList.Items.Add(BuildSoundRow(sx, false));
            if (sfxEntries.Count == 0)
                sfxList.Items.Add(new ListBoxItem { Content = "No sound effects found in this mod.", Foreground = Brushes.Gray, IsEnabled = false });

            soundsTabs = new TabControl { Tag = "ModDetailsSoundsTabsV170" };
            soundsTabs.Items.Add(new TabItem { Header = "Music (" + musicEntries.Count + ")", Content = musicList });
            soundsTabs.Items.Add(new TabItem { Header = "Sound Effects (" + sfxEntries.Count + ")", Content = sfxList });
            TabThemeV167.Apply(soundsTabs);
            soundsDock.Children.Add(soundsTabs);

            soundsPanel = new Border { Tag = "ModDetailsSoundsPanelV170", Child = soundsDock, Visibility = Visibility.Collapsed };

            // Host both views in a Grid
            var contentHost = new Grid();
            contentHost.Children.Add(metadataPanel);
            contentHost.Children.Add(soundsPanel);
            contentHostForTabsV226 = contentHost;
            try { SourceCandidatesTabV226.AttachSmash(this, row, modDir, tabRowV171, contentHost, MakeTabButtonV171, StyleTabButtonV171, null); } catch { }   // v2.2.6
            root.Children.Add(contentHost);
            Content = root;

            // Wire view switcher
            metadataTabBtn.Click += (s, e) => SwitchView(false);
            soundsTabBtn.Click += (s, e) => SwitchView(true);

            // Wire sound selection / playback
            WireSoundList(musicList);
            WireSoundList(sfxList);

            // Populate initial local data
            ApplyDataToUi();

            // Start async remote fallback if needed (with visible loading progress bar)
            if (!data.NeedsRemoteFallback && data.ThumbnailBitmap == null && !string.IsNullOrEmpty(data.ModDir))
            {
                // v2.1.16: no source to fetch; still try the shared stage artwork fallback off the UI thread.
                var dispS = Dispatcher;
                Task.Run(() =>
                {
                    var stageFb = ThumbFallbackV217.MainListStageFallbackV2116(data.ModDir);
                    if (stageFb == null || stageFb.Image == null) return;
                    try
                    {
                        dispS.BeginInvoke(new Action(() =>
                        {
                            if (data.ThumbnailBitmap != null) return;
                            data.ThumbnailBitmap = stageFb.Image;
                            data.ThumbnailSourceLabel = "Vanilla stage artwork (no mod preview)";
                            ApplyDataToUi();
                        }));
                    }
                    catch { }
                });
            }
            if (data.NeedsRemoteFallback)
            {
                loadingPanel.Visibility = Visibility.Visible;
                var disp = Dispatcher;
                FallbackLoadTaskForTest = Task.Run(() =>
                {
                    try { SmashModDetailsLoaderV170.FetchRemoteFallback(data); } catch { }
                    try
                    {
                        disp.BeginInvoke(new Action(() =>
                        {
                            loadingPanel.Visibility = Visibility.Collapsed;
                            ApplyDataToUi();
                        }));
                    }
                    catch { }
                });
            }
        }

        public void SwitchView(bool showSounds)
        {
            SourceCandidatesTabV226.HideIn(contentHostForTabsV226);   // v2.2.6
            metadataPanel.Visibility = showSounds ? Visibility.Collapsed : Visibility.Visible;
            soundsPanel.Visibility = showSounds ? Visibility.Visible : Visibility.Collapsed;
            StyleTabButtonV171(metadataTabBtn, !showSounds);
            StyleTabButtonV171(soundsTabBtn, showSounds);
        }

        void ApplyDataToUi()
        {
            authorsVal.Text = !string.IsNullOrWhiteSpace(data.Authors) ? data.Authors : "Unknown";
            versionVal.Text = !string.IsNullOrWhiteSpace(data.Version) ? data.Version : "—";
            categoryVal.Text = !string.IsNullOrWhiteSpace(data.Category) ? data.Category : "Cosmetic Mod";

            var det = new List<string>();
            if (!string.IsNullOrEmpty(data.DetectedFighter)) det.Add("Fighter: " + FighterSlotsV1514.DisplayName(data.DetectedFighter));
            if (!string.IsNullOrEmpty(data.DetectedStage)) det.Add("Stage: " + data.DetectedStage);
            detectedVal.Text = det.Count > 0 ? string.Join("  ·  ", det.ToArray()) : "General / UI / Audio";

            if (data.ThumbnailBitmap != null)
            {
                thumbImage.Source = data.ThumbnailBitmap;
                thumbFallback.Visibility = Visibility.Collapsed;
            }
            else
            {
                thumbImage.Source = null;
                thumbFallback.Visibility = Visibility.Visible;
            }
            thumbSourceText.Text = data.ThumbnailSourceLabel ?? "No thumbnail";

            string desc = !string.IsNullOrWhiteSpace(data.Description) ? data.Description : SmashModDetailsDataV170.NoDescriptionFoundMessage;
            descText.Text = desc;
            bool isNone = desc == SmashModDetailsDataV170.NoDescriptionFoundMessage;
            descText.FontStyle = isNone ? FontStyles.Italic : FontStyles.Normal;
            descText.Foreground = isNone ? B(0x8C, 0x97, 0xAD) : B(0xE6, 0xEC, 0xF6);

            if (data.DescriptionSource == "arcropolis") metaSourceText.Text = "Metadata source: ARCropolis info.toml";
            else if (data.DescriptionSource == "gamebanana") metaSourceText.Text = "Metadata source: GameBanana fallback";
            else metaSourceText.Text = data.HasArcMetadata ? "Metadata source: ARCropolis info.toml (no description)" : "Metadata source: Local folder scan";
        }

        ListBox MakeSoundListBox()
        {
            return new ListBox
            {
                Background = B(0x13, 0x1A, 0x2A),
                Foreground = Brushes.White,
                BorderBrush = B(0x2B, 0x35, 0x4D),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 4, 0, 4)
            };
        }

        ListBoxItem BuildSoundRow(SmashModSoundEntryV170 entry, bool isMusic)
        {
            var panel = new DockPanel { Margin = new Thickness(2, 2, 2, 2), Tag = isMusic ? "ModDetailsMusicRowV170" : "ModDetailsSfxRowV170" };
            if (isMusic)
            {
                string stageHint = !string.IsNullOrEmpty(entry.StageFolder) ? entry.StageFolder : entry.StageName;
                var thumb = ModThumbnailsV161.MakeBox(data.ModDir, data.ModName, 44, 28, "♪", "ModDetailsMusicThumbV170", true, stageHint, null, true);
                if (FullResExpandV2123.Active)
                    ModThumbnailsV161.AttachPreview(thumb, this, entry.DisplayTitle, null, null, () =>
                    {
                        var s0 = ModThumbnailsV161.ExtractImageSource(thumb);
                        FullResExpandV2123.Open(this, thumb, entry.DisplayTitle, s0, new FullResRequestV2123 { ModDir = data.ModDir ?? "", ModName = data.ModName ?? "", Thumb = s0 as BitmapSource, PreferPath = "?:none", PreferStage = true, HintName = stageHint ?? "", KeepLocal = true, SameOnly = true, GalleryAllowed = false, StageFolder = stageHint ?? "" });
                    });
                else ModThumbnailsV161.AttachPreview(thumb, this, entry.DisplayTitle);
                DockPanel.SetDock(thumb, Dock.Left);
                panel.Children.Add(thumb);
            }
            else
            {
                var badge = new Border
                {
                    Width = 34, Height = 26, CornerRadius = new CornerRadius(5),
                    Background = B(0x1D, 0x29, 0x42), BorderBrush = B(0x38, 0x4A, 0x6E), BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = "🔊", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White }
                };
                DockPanel.SetDock(badge, Dock.Left);
                panel.Children.Add(badge);
            }

            var txtStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            txtStack.Children.Add(new TextBlock { Text = entry.DisplayTitle, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
            txtStack.Children.Add(new TextBlock { Text = entry.Subtitle, FontSize = 11, Foreground = B(0x9A, 0xA6, 0xBC), TextTrimming = TextTrimming.CharacterEllipsis });
            panel.Children.Add(txtStack);

            return new ListBoxItem { Content = panel, Tag = entry, Foreground = Brushes.White };
        }

        void WireSoundList(ListBox lb)
        {
            lb.SelectionChanged += (s, e) =>
            {
                var lbi = lb.SelectedItem as ListBoxItem;
                var entry = lbi != null ? lbi.Tag as SmashModSoundEntryV170 : null;
                if (entry != null) CueOrPlaySound(entry, false);
            };
            lb.MouseDoubleClick += (s, e) =>
            {
                var lbi = lb.SelectedItem as ListBoxItem;
                var entry = lbi != null ? lbi.Tag as SmashModSoundEntryV170 : null;
                if (entry != null) CueOrPlaySound(entry, true);
            };
        }

        void CueOrPlaySound(SmashModSoundEntryV170 entry, bool autoPlay)
        {
            if (entry == null) return;
            player.StopAndClose();
            player.SetThumbnail(data.ModDir, data.ModName);
            string ext = (Path.GetExtension(entry.FilePath) ?? "").ToLowerInvariant();
            string label = entry.DisplayTitle;

            // Direct WAV/MP3 playback without requiring vgmstream (copy to temp so StopAndClose never deletes mod files)
            if (ext == ".wav" || ext == ".mp3")
            {
                string tmpCopy = Path.Combine(Path.GetTempPath(), "sua_details_" + Guid.NewGuid().ToString("N") + ext);
                try { File.Copy(entry.FilePath, tmpCopy, true); }
                catch (Exception ex) { soundStatusText.Text = "Could not copy preview audio: " + ex.Message; return; }
                if (autoPlay)
                {
                    if (player.Open(tmpCopy, label)) soundStatusText.Text = "Playing: " + label;
                    else soundStatusText.Text = "Could not play " + entry.FileName;
                }
                else
                {
                    player.Cue(tmpCopy, label);
                    soundStatusText.Text = "Selected: " + label + " — press ▶ Play or double-click to play.";
                }
                return;
            }

            if (!VgmstreamV1514.Installed)
            {
                player.NowPlayingText.Text = "Selected: " + label + " (requires vgmstream-cli)";
                if (!autoPlay)
                {
                    soundStatusText.Text = "Selected " + entry.FileName + ". Double-click to download vgmstream-cli and play.";
                    return;
                }
                if (Program.SelfTestRunV1422 || downloadVgmstream == null)
                {
                    soundStatusText.Text = "vgmstream-cli not installed (download offered on first Play).";
                    return;
                }
                var res = MessageBox.Show(this, "Audio preview needs vgmstream-cli, which is not bundled. Download the official vgmstream-win64.zip from GitHub (vgmstream/vgmstream) into tools/vgmstream/?",
                    "Download vgmstream-cli?", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (res != MessageBoxResult.Yes) return;
                soundStatusText.Text = downloadVgmstream();
                if (!VgmstreamV1514.Installed) return;
            }

            string wav = Path.Combine(Path.GetTempPath(), "sua_details_" + Guid.NewGuid().ToString("N") + ".wav");
            string err;
            if (VgmstreamV1514.DecodeToWav(entry.FilePath, wav, out err).Length == 0)
            {
                soundStatusText.Text = string.IsNullOrEmpty(err) ? "Could not decode " + entry.FileName : err;
                return;
            }
            if (autoPlay)
            {
                if (player.Open(wav, label)) soundStatusText.Text = "Playing: " + label;
                else soundStatusText.Text = "Could not open decoded preview for " + entry.FileName;
            }
            else
            {
                player.Cue(wav, label);
                soundStatusText.Text = "Selected: " + label + " — press ▶ Play or double-click to play.";
            }
        }

        static TextBlock AddMetaRow(Grid g, int rowIdx, string label)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var lbl = new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = B(0x9A, 0xA6, 0xBC), Margin = new Thickness(0, 2, 8, 2) };
            var val = new TextBlock { Text = "—", FontSize = 12, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) };
            Grid.SetRow(lbl, rowIdx); Grid.SetColumn(lbl, 0);
            Grid.SetRow(val, rowIdx); Grid.SetColumn(val, 1);
            g.Children.Add(lbl);
            g.Children.Add(val);
            return val;
        }

        public Border TabStripForTestV171;

        // v1.7.1: tab styling — rounded top corners only, active tab highlighted and joined to the content surface with a
        // bottom accent indicator; inactive tabs muted and flat.
        Button MakeTabButtonV171(string text, bool active)
        {
            var btn = new Button
            {
                Content = text,
                Padding = new Thickness(18, 6, 18, 6),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1, 1, 1, 0),
                Margin = new Thickness(0, 0, 2, 0),
                Tag = "ModDetailsTabV171"
            };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border), "tabBorderV171");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7, 7, 0, 0));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var dock = new FrameworkElementFactory(typeof(DockPanel));
            var accent = new FrameworkElementFactory(typeof(Border), "tabAccentV171");
            accent.SetValue(DockPanel.DockProperty, Dock.Bottom);
            accent.SetValue(Border.HeightProperty, 3.0);
            accent.SetValue(Border.MarginProperty, new Thickness(-18, 4, -18, -6));
            accent.SetValue(Border.BackgroundProperty, active ? (Brush)B(0x5B, 0x8C, 0xFF) : Brushes.Transparent);
            dock.AppendChild(accent);
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            dock.AppendChild(cp);
            bd.AppendChild(dock);
            tpl.VisualTree = bd;
            btn.Template = tpl;
            StyleTabButtonV171(btn, active);
            return btn;
        }

        static void StyleTabButtonV171(Button btn, bool active)
        {
            btn.Background = active ? B(0x1F, 0x2C, 0x4A) : B(0x12, 0x17, 0x26);
            btn.BorderBrush = active ? B(0x4C, 0x6F, 0xB8) : B(0x24, 0x2C, 0x40);
            btn.Foreground = active ? Brushes.White : B(0x8E, 0x9A, 0xB5);
            btn.FontWeight = active ? FontWeights.Bold : FontWeights.SemiBold;
            try
            {
                btn.ApplyTemplate();
                var accent = btn.Template != null ? btn.Template.FindName("tabAccentV171", btn) as Border : null;
                if (accent != null) accent.Background = active ? (Brush)B(0x5B, 0x8C, 0xFF) : Brushes.Transparent;
            }
            catch { }
        }

        static Button MakeViewButton(string text, bool active)
        {
            var btn = new Button
            {
                Content = text,
                Padding = new Thickness(12, 4, 12, 4),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1)
            };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            btn.Template = tpl;
            StyleViewButton(btn, active);
            return btn;
        }

        static void StyleViewButton(Button btn, bool active)
        {
            btn.Background = active ? B(0x25, 0x4E, 0xA8) : B(0x1B, 0x22, 0x35);
            btn.BorderBrush = active ? B(0x5B, 0x8C, 0xFF) : B(0x36, 0x42, 0x5E);
            btn.Foreground = active ? Brushes.White : B(0xC0, 0xCB, 0xE0);
        }
    }

    // v1.7.1: quick actions under the thumbnail of the Installed Details modal.
    public partial class SmashModDetailsDialogV170
    {
        public Border FighterSlotBadgeForTestV171;
        public Button OpenSlotManagerBtnForTestV171, OpenModFolderBtnForTestV171, OpenGameBananaBtnForTestV171, OpenStageManagerBtnForTestV171, SyncMetadataBtnForTestV17127;
        public Window LastSlotManagerForTestV171, LastStageManagerForTestV171;
        public string LastOpenedFolderForTestV171 = "", LastOpenedUrlForTestV171 = "";

        Window ownerWindowV171;

        Button ActionBtnV171(string text, string tag)
        {
            var b = new Button
            {
                Content = text, Tag = tag, FontSize = 12, FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 6, 0, 0),
                Width = 216, Cursor = Cursors.Hand,
                Background = B(0x1B, 0x22, 0x35), Foreground = B(0xE6, 0xEE, 0xFF),
                BorderBrush = B(0x36, 0x42, 0x5E), BorderThickness = new Thickness(1)
            };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            b.Template = tpl;
            return b;
        }

        internal static List<string> DetectFighterSlotsV171(string modDir, string fighter)
        {
            var slots = new List<string>();
            try
            {
                if (string.IsNullOrEmpty(modDir) || string.IsNullOrEmpty(fighter)) return slots;
                string fd = Path.Combine(modDir, "fighter", fighter);
                if (!Directory.Exists(fd)) return slots;
                foreach (var model in Directory.GetDirectories(fd))
                    foreach (var c in Directory.GetDirectories(model))
                    {
                        string n = Path.GetFileName(c) ?? "";
                        if (Regex.IsMatch(n, @"^c\d{2,3}$", RegexOptions.IgnoreCase) && !slots.Contains(n.ToLowerInvariant())) slots.Add(n.ToLowerInvariant());
                    }
                slots.Sort(StringComparer.OrdinalIgnoreCase);
            }
            catch { }
            return slots;
        }

        void AddUnderThumbActionsV171(StackPanel leftStack)
        {
            try
            {
                bool fighter = !string.IsNullOrWhiteSpace(data.DetectedFighter);
                bool stage = !fighter && !string.IsNullOrWhiteSpace(data.DetectedStage);
                bool localDir = !string.IsNullOrEmpty(data.ModDir) && Directory.Exists(data.ModDir);
                string gbId = data.GameBananaId ?? "";
                var mw = (Owner as MainWindow) ?? (ownerWindowV171 as MainWindow);

                if (fighter)
                {
                    var slots = DetectFighterSlotsV171(data.ModDir, data.DetectedFighter);
                    string name = FighterSlotsV1514.DisplayName(data.DetectedFighter);
                    string text = slots.Count > 0 ? name + " · " + string.Join(", ", slots.ToArray()) : "Fighter: " + name;
                    var badgeText = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                    var badge = new Border
                    {
                        Tag = "ModDetailsFighterSlotBadgeV171", Child = badgeText,
                        Background = B(0x25, 0x3A, 0x6B), BorderBrush = B(0x5B, 0x8C, 0xFF), BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 8, 0, 0),
                        HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 216
                    };
                    FighterSlotBadgeForTestV171 = badge;
                    leftStack.Children.Add(badge);

                    var openSlots = ActionBtnV171("Open in Slot Manager", "ModDetailsOpenSlotManagerV171");
                    openSlots.Background = B(0x25, 0x4E, 0xA8);
                    openSlots.ToolTip = "Open Fighter Slots with " + name + " pre-selected.";
                    string codename = data.DetectedFighter;
                    openSlots.Click += (s, e) =>
                    {
                        try
                        {
                            if (mw == null) return;
                            if (!string.IsNullOrEmpty(codename)) MainWindow.PendingFighterSlotsFighterV171 = codename;   // pre-select without changing the remembered fighter
                            var w = mw.BuildFighterSlotsDialogV1514();
                            LastSlotManagerForTestV171 = w;
                            mw.ShowToolFromSettingsV166(w);
                        }
                        catch { }
                    };
                    OpenSlotManagerBtnForTestV171 = openSlots;
                    leftStack.Children.Add(openSlots);
                }
                // v2.1.17: Stage Mod Manager was removed and folded into the expanded Sounds Mod Manager.
                if ((fighter || stage) && localDir)
                {
                    var folder = ActionBtnV171("Open Mod Folder", "ModDetailsOpenModFolderV171");
                    string dir = data.ModDir;
                    folder.Click += (s, e) =>
                    {
                        LastOpenedFolderForTestV171 = dir;
                        if (Program.SelfTestRunV1422) return;
                        try { System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\""); } catch { }
                    };
                    OpenModFolderBtnForTestV171 = folder;
                    leftStack.Children.Add(folder);
                }
                // v1.7.127 (Eric): Sync ARCropolis Metadata in the
                // Details-button menu too, unsourced mods included.
                if (mw != null && data.Row != null && ArcMetadataV1430.IsArcModV17127(data.Row))
                {
                    var sync127 = ActionBtnV171("Sync ARCropolis Metadata…", "ModDetailsSyncMetadataV17127");
                    var row127 = data.Row;
                    sync127.Click += (s, e) => { try { mw.OpenPerModMetadataDialogV1430(row127); } catch { } };
                    SyncMetadataBtnForTestV17127 = sync127;
                    leftStack.Children.Add(sync127);
                }
                if ((fighter || stage) && gbId.Length > 0)
                {
                    var gb = ActionBtnV171("Open on GameBanana", "ModDetailsOpenGameBananaV171");
                    string url = "https://gamebanana.com/mods/" + gbId;
                    gb.Click += (s, e) => { LastOpenedUrlForTestV171 = url; if (!Program.SelfTestRunV1422) BrowserLinks.Open(url); };
                    OpenGameBananaBtnForTestV171 = gb;
                    leftStack.Children.Add(gb);
                }
            }
            catch { }
        }
    }

    public partial class MainWindow
    {
        internal string ResolveLocalModDirForDetailsV170(ComponentRow row)
        {
            if (row == null) return "";
            string root = ToolSdRootV1514();
            if (string.IsNullOrEmpty(root)) return "";
            if (!string.IsNullOrWhiteSpace(row.SwitchPath))
            {
                string cand = EmulatorModeV200.Map(root, row.SwitchPath.Split(',')[0].Trim()) ?? Path.Combine(root, row.SwitchPath.Split(',')[0].Trim().Trim('/').Replace('/', '\\'));
                if (Directory.Exists(cand)) return cand;
            }
            // v1.8.5: homebrew rows point at a loose .nro file (switch/daybreak.nro etc.), not a folder.
            string nro185 = HomebrewNroThumbV185.FindLocalNro(root, row);
            if (nro185.Length > 0) return nro185;
            string folder = !string.IsNullOrWhiteSpace(row.ModFolder) ? row.ModFolder : ModConflictDetector.ExtractModFolderName(row);
            if (!string.IsNullOrWhiteSpace(folder))
            {
                string enabledDir = Path.Combine(root, "ultimate", "mods", folder);
                if (Directory.Exists(enabledDir)) return enabledDir;
                string disabledDir = Path.Combine(root, "ultimate", "disabled_mods", folder);
                if (Directory.Exists(disabledDir)) return disabledDir;
            }
            return "";
        }

        public SmashModDetailsDialogV170 OpenSmashModDetailsV170(ComponentRow row, string modDirOverride = null, string banner = null, Window origin = null)
        {
            if (row == null && string.IsNullOrEmpty(modDirOverride)) { NotifyDetailsErrorV1777(origin ?? this, "", new InvalidOperationException("No mod row is attached to this Details button.")); return null; }
            string modDir = !string.IsNullOrEmpty(modDirOverride) ? modDirOverride : ResolveLocalModDirForDetailsV170(row);
            var dlg = new SmashModDetailsDialogV170(origin ?? this, modDir, row, DownloadVgmstreamV1514);
            SmashModDetailsDialogV170.LastOpenedForTest = dlg;
            PrependBannerV1739(dlg, banner);
            ShowDetailsWindowV1777(origin ?? this, dlg);   // v1.7.77: modeless + front, never behind Push
            return dlg;
        }
    }
}
