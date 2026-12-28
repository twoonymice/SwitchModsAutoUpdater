using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchAutoUpdater
{
    // v1.8.0: Smash Bros-style flames inside the 4 Smash ball pieces.
    // Port of the approved preview (rising crimson -> orange -> gold -> white-hot
    // tongues + drifting embers). Runs only while the Smash heartbeat glow is
    // shown active on the visible Smash Mods page.
    public partial class MainWindow
    {
        internal const int SmashBallFlamesWV180 = 160;
        internal const int SmashBallFlamesHV180 = 152;
        const double EmberRefWV180 = 295.0; // preview display width the ember sizes were tuned for

        Image smashBallFlamesImageV180;
        WriteableBitmap smashBallFlamesBmpV180;
        DispatcherTimer smashBallFlamesTimerV180;
        byte[] smashBallFlamesMaskV180;
        byte[] smashBallFlamesPixelsV180;
        DateTime smashBallFlamesStartV180;
        bool smashBallFlamesHookedV180;

        public Image SmashBallFlamesForTestV180 { get { return smashBallFlamesImageV180; } }
        public bool SmashBallFlamesTimerRunningForTestV180
        {
            get { return smashBallFlamesTimerV180 != null && smashBallFlamesTimerV180.IsEnabled; }
        }
        public byte[] SmashBallFlamesMaskForTestV180 { get { if (smashBallFlamesMaskV180 == null) BuildSmashBallFlamesMaskV180(); return smashBallFlamesMaskV180; } }

        public void SetLinkTextForTestV180(string text)
        {
            if (linkText != null) linkText.Text = text ?? "";
            UpdateConsoleStatusV167();
            LayoutConsoleScreenBorderV168();
        }

        public void SetHeartbeatTextForTestV181(string text)
        {
            if (hbText != null) hbText.Text = text ?? "";
            UpdateSmashBallFlamesV180();
        }

        // v1.8.1: flames ONLY play when heartbeat is explicitly confirmed active
        // ("Smash running" / "active"), never when Unknown, Safe, Inactive, checking, or SD-only.
        internal static bool IsHeartbeatConfirmedActiveV181(string hb)
        {
            if (string.IsNullOrWhiteSpace(hb)) return false;
            if (hb.IndexOf("unknown", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (hb.IndexOf("safe", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (hb.IndexOf("inactive", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (hb.IndexOf("\u2026", StringComparison.Ordinal) >= 0 || hb.IndexOf("...", StringComparison.Ordinal) >= 0) return false;
            // v2.0.1: in Emulator Mode the heartbeat line shows the emulator status; "Emulator: running" counts as active.
            if (hb.IndexOf("Emulator: running", StringComparison.OrdinalIgnoreCase) >= 0) return EmulatorModeV200.On;
            return hb.IndexOf("Smash running", StringComparison.OrdinalIgnoreCase) >= 0
                || hb.IndexOf("active", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public void RenderSmashBallFlamesForTestV180(double t)
        {
            RenderSmashBallFlamesV180(t);
        }

        internal void InitSmashBallFlamesV180()
        {
            try
            {
                if (consoleStatusOverlayV167 == null || smashBallFlamesImageV180 != null) return;
                // v1.8.5: the 4-piece flame mask is built lazily on the first flame frame (not during startup).
                smashBallFlamesBmpV180 = new WriteableBitmap(
                    SmashBallFlamesWV180, SmashBallFlamesHV180, 96, 96, PixelFormats.Bgra32, null);
                smashBallFlamesPixelsV180 = new byte[SmashBallFlamesWV180 * SmashBallFlamesHV180 * 4];
                smashBallFlamesImageV180 = new Image
                {
                    Tag = "SmashBallFlamesV180",
                    Source = smashBallFlamesBmpV180,
                    Stretch = Stretch.Fill,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    IsHitTestVisible = false,
                    Visibility = Visibility.Collapsed
                };
                RenderOptions.SetBitmapScalingMode(smashBallFlamesImageV180, BitmapScalingMode.Linear);

                Panel parent = VisualTreeHelper.GetParent(consoleStatusOverlayV167) as Panel;
                if (parent != null)
                {
                    int idx = parent.Children.IndexOf(consoleStatusOverlayV167);
                    if (idx >= 0) parent.Children.Insert(idx + 1, smashBallFlamesImageV180);
                    else parent.Children.Add(smashBallFlamesImageV180);
                }
                else
                {
                    consoleStatusOverlayV167.Children.Add(smashBallFlamesImageV180);
                }

                smashBallFlamesTimerV180 = new DispatcherTimer(DispatcherPriority.Render);
                smashBallFlamesTimerV180.Interval = TimeSpan.FromMilliseconds(33);
                smashBallFlamesTimerV180.Tick += delegate { OnSmashBallFlamesTickV180(); };

                if (!smashBallFlamesHookedV180)
                {
                    smashBallFlamesHookedV180 = true;
                    IsVisibleChanged += delegate { UpdateSmashBallFlamesV180(); };
                    StateChanged += delegate { UpdateSmashBallFlamesV180(); };
                    Closed += delegate { StopSmashBallFlamesV180(); };
                    var hbDpd = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
                    if (hbDpd != null && hbText != null)
                    {
                        EventHandler onHbTextV181 = (s, e) => UpdateSmashBallFlamesV180();
                        var hbRefV181 = hbText;
                        hbDpd.AddValueChanged(hbRefV181, onHbTextV181);
                        Closed += delegate { try { hbDpd.RemoveValueChanged(hbRefV181, onHbTextV181); } catch { } };
                    }
                }
                LayoutSmashBallFlamesV180();
                UpdateSmashBallFlamesV180();
            }
            catch { }
        }

        internal void LayoutSmashBallFlamesV180()
        {
            try
            {
                if (smashBallFlamesImageV180 == null || consoleStatusOverlayV167 == null) return;
                double scale, ox, oy;
                GetConsoleBgMappingV169(out scale, out ox, out oy);
                double bw = (SmashBallRV168 - SmashBallLV168) * scale;
                double bh = (SmashBallBV168 - SmashBallTV168) * scale;
                smashBallFlamesImageV180.Margin = new Thickness(ox + SmashBallLV168 * scale, oy + SmashBallTV168 * scale, 0, 0);
                smashBallFlamesImageV180.Width = bw;
                smashBallFlamesImageV180.Height = bh;
                if (bw > 1 && bh > 1)
                    smashBallFlamesImageV180.Clip = SmashBallWhiteGlowClipV17106(bw, bh);
            }
            catch { }
        }

        // Active heartbeat only: connected (non-SD-only) AND heartbeat explicitly confirmed active,
        // on the Smash Mods page, window visible. Hidden 10-click white-glow latch does NOT enable flames.
        internal bool SmashBallFlamesShouldRunV180()
        {
            if (smashBallFlamesImageV180 == null || linkText == null || hbText == null) return false;
            if (!IsVisible || WindowState == WindowState.Minimized) return false;
            if (activePage != AppPage.Smash) return false;
            string t = linkText.Text ?? "";
            bool connected = t.IndexOf("connected", StringComparison.OrdinalIgnoreCase) >= 0
                && t.IndexOf("Not connected", StringComparison.OrdinalIgnoreCase) < 0
                && t.IndexOf("Checking", StringComparison.OrdinalIgnoreCase) < 0
                && t.IndexOf("SD card", StringComparison.OrdinalIgnoreCase) < 0;
            if (!connected) return false;
            // v2.0.1: Emulator Mode flames follow the emulator running status or a ticking smash_heartbeat.txt.
            if (EmulatorModeV200.On && emuFlamesActiveV201) return true;
            return IsHeartbeatConfirmedActiveV181(hbText.Text);
        }

        internal void UpdateSmashBallFlamesV180()
        {
            try
            {
                if (smashBallFlamesImageV180 == null) return;
                if (SmashBallFlamesShouldRunV180())
                {
                    smashBallFlamesImageV180.Visibility = Visibility.Visible;
                    if (smashBallFlamesTimerV180 != null && !smashBallFlamesTimerV180.IsEnabled)
                    {
                        smashBallFlamesStartV180 = DateTime.UtcNow;
                        RenderSmashBallFlamesV180(0);
                        smashBallFlamesTimerV180.Start();
                    }
                }
                else
                {
                    StopSmashBallFlamesV180();
                }
            }
            catch { }
        }

        void StopSmashBallFlamesV180()
        {
            try
            {
                if (smashBallFlamesTimerV180 != null && smashBallFlamesTimerV180.IsEnabled)
                    smashBallFlamesTimerV180.Stop();
                if (smashBallFlamesImageV180 != null)
                    smashBallFlamesImageV180.Visibility = Visibility.Collapsed;
            }
            catch { }
        }

        void OnSmashBallFlamesTickV180()
        {
            if (!SmashBallFlamesShouldRunV180())
            {
                StopSmashBallFlamesV180();
                return;
            }
            double t = (DateTime.UtcNow - smashBallFlamesStartV180).TotalSeconds;
            RenderSmashBallFlamesV180(t);
        }

        void BuildSmashBallFlamesMaskV180()
        {
            int dw = SmashBallFlamesWV180, dh = SmashBallFlamesHV180;
            smashBallFlamesMaskV180 = new byte[dw * dh];
            byte[] src = null;
            int sw = 236, sh = 223;
            try
            {
                BitmapSource art = ModThumbnailsV161.SmashBallGreyImageV1794();
                if (art != null && art.PixelWidth == 236 && art.PixelHeight == 223)
                {
                    sw = art.PixelWidth;
                    sh = art.PixelHeight;
                    int stride = sw * 4;
                    byte[] px = new byte[stride * sh];
                    art.CopyPixels(px, stride, 0);
                    src = new byte[sw * sh];
                    for (int i = 0, p = 0; i < src.Length; i++, p += 4) src[i] = px[p + 3];
                }
            }
            catch { src = null; }

            for (int y = 0; y < dh; y++)
            {
                for (int x = 0; x < dw; x++)
                {
                    double cx = (x + 0.5) / dw;
                    double cy = (y + 0.5) / dh;
                    double dx = (cx - 0.5) / 0.5;
                    double dy = (cy - 0.5) / 0.5;
                    bool inside = dx * dx + dy * dy <= 1.0;
                    bool vgap = cx >= 50.0 / 236.0 && cx < 98.0 / 236.0;
                    bool hgap = cy >= 134.0 / 223.0 && cy < 151.0 / 223.0;
                    byte a = 0;
                    if (inside && !vgap && !hgap)
                    {
                        if (src == null) a = 255;
                        else
                        {
                            double sx = cx * sw - 0.5;
                            double sy = cy * sh - 0.5;
                            a = SampleMaskV180(src, sw, sh, sx, sy);
                        }
                    }
                    smashBallFlamesMaskV180[y * dw + x] = a;
                }
            }
        }

        static byte SampleMaskV180(byte[] src, int sw, int sh, double sx, double sy)
        {
            int x0 = (int)Math.Floor(sx);
            int y0 = (int)Math.Floor(sy);
            double fx = sx - x0;
            double fy = sy - y0;
            int x1 = x0 + 1;
            int y1 = y0 + 1;
            double v00 = MaskAtV180(src, sw, sh, x0, y0);
            double v10 = MaskAtV180(src, sw, sh, x1, y0);
            double v01 = MaskAtV180(src, sw, sh, x0, y1);
            double v11 = MaskAtV180(src, sw, sh, x1, y1);
            double v0 = v00 * (1 - fx) + v10 * fx;
            double v1 = v01 * (1 - fx) + v11 * fx;
            double v = v0 * (1 - fy) + v1 * fy;
            if (v < 0) v = 0;
            if (v > 255) v = 255;
            return (byte)Math.Round(v);
        }

        static double MaskAtV180(byte[] src, int sw, int sh, int x, int y)
        {
            if (x < 0) x = 0;
            if (y < 0) y = 0;
            if (x >= sw) x = sw - 1;
            if (y >= sh) y = sh - 1;
            return src[y * sw + x];
        }

        static double Hash2V180(double ix, double iy)
        {
            double n = Math.Sin(ix * 127.1 + iy * 311.7) * 43758.5453;
            return n - Math.Floor(n);
        }

        static double ValueNoiseV180(double x, double y)
        {
            double x0 = Math.Floor(x), y0 = Math.Floor(y);
            double fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx);
            fy = fy * fy * (3 - 2 * fy);
            double n00 = Hash2V180(x0, y0);
            double n10 = Hash2V180(x0 + 1, y0);
            double n01 = Hash2V180(x0, y0 + 1);
            double n11 = Hash2V180(x0 + 1, y0 + 1);
            double nx0 = n00 * (1 - fx) + n10 * fx;
            double nx1 = n01 * (1 - fx) + n11 * fx;
            return nx0 * (1 - fy) + nx1 * fy;
        }

        static double FbmV180(double x, double y)
        {
            double v = 0, amp = 0.5, freq = 1.0;
            for (int o = 0; o < 4; o++)
            {
                v += amp * ValueNoiseV180(x * freq, y * freq);
                freq *= 2.03;
                amp *= 0.5;
            }
            return v;
        }

        static double Clip01V180(double v)
        {
            if (v < 0) return 0;
            if (v > 1) return 1;
            return v;
        }

        static readonly double[] TongueCxV180 = { 0.14, 0.28, 0.43, 0.58, 0.73, 0.88 };
        static readonly double[] TongueWV180 = { 0.13, 0.12, 0.14, 0.12, 0.13, 0.11 };
        static readonly double[] TongueSpdV180 = { 1.7, 2.2, 1.9, 2.5, 2.0, 2.7 };
        static readonly double[] TonguePhV180 = { 0.2, 1.5, 2.7, 0.9, 3.4, 4.2 };
        static readonly double[] TongueTallV180 = { 0.92, 0.70, 1.00, 0.78, 0.94, 0.66 };

        // x, y, speed, phase, size, drift — numpy RandomState(7), same order as the preview.
        static readonly double[] EmberXV180 = {
            0.0763082894, 0.5011204637, 0.3809411331, 0.9312060197, 0.9091283749, 0.2048490903,
            0.7686475065, 0.6573994628, 0.1804516192, 0.4148859784, 0.9554683230, 0.9649709995,
            0.3087336573, 0.3244261697, 0.7963907008, 0.8004790490, 0.7967609569, 0.8128295502,
            0.0071432753, 0.8284531950, 0.2240786369, 0.5326448049
        };
        static readonly double[] EmberYV180 = {
            0.7799187922, 0.0720511334, 0.0659363469, 0.0248992276, 0.1331694458, 0.4907658891,
            0.3139946772, 0.3703510830, 0.7411188729, 0.0014268806, 0.6829138544, 0.9450482238,
            0.4629963942, 0.3004189043, 0.5223901280, 0.9391113537, 0.7172422323, 0.4277048330,
            0.4202568337, 0.9418092682, 0.5748625876, 0.7969513574
        };
        static readonly double[] EmberSpV180 = {
            0.1701454770, 0.1429502368, 0.1461032959, 0.1960878268, 0.1837460129, 0.1595815503,
            0.1916200532, 0.1734548765, 0.1675798470, 0.1147619753, 0.1085005905, 0.2357441409,
            0.2186955521, 0.1264802241, 0.1737008474, 0.1065049295, 0.1235436115, 0.1959767100,
            0.1741017949, 0.1205036566, 0.1271237958, 0.2560223490
        };
        static readonly double[] EmberPhV180 = {
            4.5433613168, 3.1392621052, 5.7122473541, 5.9668132626, 4.7125739152, 2.9980792525,
            1.7335880235, 4.5173554894, 2.6781284365, 4.4549967926, 1.9395948609, 2.9661946967,
            3.0509824363, 2.6055831318, 4.8871814177, 5.4992184322, 4.1369390662, 4.5728528582,
            0.3485368795, 1.4471046353, 4.9124053503, 1.7223439653
        };
        static readonly double[] EmberSzV180 = {
            3.7515769264, 3.0943059915, 2.0694477779, 2.1066663338, 3.0718291299, 2.4049588487,
            2.5962544516, 2.5085820241, 2.9956357110, 2.7535603129, 2.9037083121, 3.4512487728,
            1.9011274614, 2.5858654465, 3.5520356941, 2.2084387594, 1.7523545540, 3.4067007383,
            2.7911726906, 3.0501484736, 3.4853463774, 1.9720223394
        };
        static readonly double[] EmberDriftV180 = {
            0.0311548761, 0.0391121711, 0.0285637189, 0.0314546976, 0.0290325858, 0.0401375398,
            0.0255893510, 0.0421926981, 0.0306871860, 0.0358848139, 0.0220536122, 0.0189333193,
            0.0253060959, 0.0382470113, 0.0352475631, 0.0292729350, 0.0257121189, 0.0378154536,
            0.0332331225, 0.0189742197, 0.0160102261, 0.0413010279
        };

        static readonly double[] RampTV180 = { 0.00, 0.22, 0.45, 0.68, 0.86, 1.00 };
        static readonly double[] RampRV180 = { 92, 176, 255, 255, 255, 255 };
        static readonly double[] RampGV180 = { 6, 22, 92, 168, 220, 248 };
        static readonly double[] RampBV180 = { 4, 6, 12, 28, 78, 220 };

        static void RampV180(double inten, out double r, out double g, out double b)
        {
            if (inten < 0) inten = 0;
            if (inten > 1) inten = 1;
            int i = 0;
            while (i < RampTV180.Length - 2 && inten > RampTV180[i + 1]) i++;
            double a0 = RampTV180[i], a1 = RampTV180[i + 1];
            double u = a1 > a0 ? (inten - a0) / (a1 - a0) : 0;
            if (u < 0) u = 0;
            if (u > 1) u = 1;
            r = RampRV180[i] * (1 - u) + RampRV180[i + 1] * u;
            g = RampGV180[i] * (1 - u) + RampGV180[i + 1] * u;
            b = RampBV180[i] * (1 - u) + RampBV180[i + 1] * u;
        }

        double FlameIntensityV180(double fu, double fv, double t)
        {
            double tongues = 0, cores = 0;
            double fromBot = 1.0 - fv;
            for (int k = 0; k < TongueCxV180.Length; k++)
            {
                double cx = TongueCxV180[k], w = TongueWV180[k], spd = TongueSpdV180[k];
                double ph = TonguePhV180[k], tall = TongueTallV180[k];
                double sway = 0.045 * Math.Sin(t * spd + ph + fv * 8.0)
                    + 0.022 * Math.Sin(t * (spd * 1.8) + ph * 1.7 + fv * 15.0);
                double d = Math.Abs(fu - (cx + sway)) / w;
                double height = tall * (0.72 + 0.28 * Math.Sin(t * (1.6 + spd * 0.25) + ph));
                double denom = Math.Max(0.18, height);
                double tip = Clip01V180(1.0 - fromBot / denom);
                double widthScale = 0.42 + 0.58 * tip;
                double dd = d / widthScale;
                double body = Math.Pow(Clip01V180(1.0 - dd), 1.35);
                double tongue = body * (0.25 + 0.75 * tip);
                if (tongue > tongues) tongues = tongue;
                double core = Math.Pow(Clip01V180(1.0 - dd * 2.4), 1.8) * Math.Pow(tip, 1.15);
                if (core > cores) cores = core;
            }
            double swayN = 0.35 * Math.Sin(t * 2.0 + fv * 6.5) + 0.16 * Math.Sin(t * 3.4 + fu * 9.0);
            double x = fu * 9.0 + swayN;
            double y = fv * 2.6 + t * 2.05;
            double n = FbmV180(x, y);
            double ridge = Math.Pow(Clip01V180(1.0 - Math.Abs(n * 2.0 - 1.0)), 1.55);
            double nfine = FbmV180(fu * 16.0 + swayN * 1.4, fv * 5.0 + t * 2.8);
            double flick = 0.94 + 0.06 * Math.Sin(t * 9.2);
            double field = 0.04 + 0.16 * Math.Pow(fv, 1.15) + 0.14 * ridge + 0.06 * nfine;
            double inten = field + 0.72 * Math.Pow(tongues, 0.85) + 0.38 * cores;
            inten *= flick;
            return Clip01V180(inten);
        }

        double EmberAtV180(double px, double py, double t)
        {
            double layer = 0;
            double sizeScale = SmashBallFlamesWV180 / EmberRefWV180;
            for (int i = 0; i < EmberXV180.Length; i++)
            {
                double ex = (EmberXV180[i] + EmberDriftV180[i] * Math.Sin(t * 2.2 + EmberPhV180[i])) * SmashBallFlamesWV180;
                double eyf = EmberYV180[i] - t * EmberSpV180[i];
                eyf = eyf - Math.Floor(eyf);
                double ey = eyf * SmashBallFlamesHV180;
                double sz = EmberSzV180[i] * sizeScale;
                if (sz < 0.6) sz = 0.6;
                double ddx = px - ex;
                double ddy = py - ey;
                layer += Math.Exp(-(ddx * ddx + ddy * ddy) / (2 * sz * sz));
            }
            return Clip01V180(layer);
        }

        void RenderSmashBallFlamesV180(double t)
        {
            if (smashBallFlamesMaskV180 == null) BuildSmashBallFlamesMaskV180();   // v1.8.5 lazy
            if (smashBallFlamesBmpV180 == null || smashBallFlamesPixelsV180 == null || smashBallFlamesMaskV180 == null) return;
            int w = SmashBallFlamesWV180, h = SmashBallFlamesHV180;
            byte[] px = smashBallFlamesPixelsV180;
            byte[] mask = smashBallFlamesMaskV180;
            for (int y = 0; y < h; y++)
            {
                double fv = (y + 0.5) / h;
                for (int x = 0; x < w; x++)
                {
                    int mi = y * w + x;
                    int pi = mi * 4;
                    byte m = mask[mi];
                    if (m == 0)
                    {
                        px[pi] = 0; px[pi + 1] = 0; px[pi + 2] = 0; px[pi + 3] = 0;
                        continue;
                    }
                    double fu = (x + 0.5) / w;
                    double inten = FlameIntensityV180(fu, fv, t);
                    double em = EmberAtV180(x + 0.5, y + 0.5, t);
                    double r, g, b;
                    RampV180(inten, out r, out g, out b);
                    r = Math.Min(255, r + em * 140);
                    g = Math.Min(255, g + em * 120);
                    b = Math.Min(255, b + em * 55);
                    double strength = Clip01V180(0.94 + 0.06 * inten);
                    double alpha = (m / 255.0) * strength;
                    px[pi] = (byte)Math.Round(b);
                    px[pi + 1] = (byte)Math.Round(g);
                    px[pi + 2] = (byte)Math.Round(r);
                    px[pi + 3] = (byte)Math.Round(alpha * 255.0);
                }
            }
            smashBallFlamesBmpV180.WritePixels(new Int32Rect(0, 0, w, h), px, w * 4, 0);
        }
    }
}
