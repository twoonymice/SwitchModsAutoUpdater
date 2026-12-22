// v1.5.1: built-in OFFLINE Switch serial number patch checker for Step 1 of Start from Unmodded.
// No web request: the prefix + first 6 digits are looked up locally against the serial ranges published by
// ismyswitchpatched.com (verified against the site's checker logic on Dec 21, 2026):
//   prefix -> first 6 digits as a number n:
//     n < maybe  -> Unpatched        (maybe == ok + 1, except small gaps that also count as unpatched)
//     n < no     -> Possibly Patched
//     otherwise  -> Patched
//   XAW1: unpatched n <= 7899 | possibly 7900..11999 | patched >= 12000
//   XAW4: unpatched n <= 1199 | possibly 1200..2999  | patched >= 3000
//   XAW7: unpatched n <= 1789 | possibly 1790..2999  | patched >= 3000
//   XAJ1: unpatched n <= 2099 | possibly 2100..2999  | patched >= 3000
//   XAJ4: unpatched n <= 4699 | possibly 4700..5999  | patched >= 6000
//   XAJ7: unpatched n <= 4099 | possibly 4100..4999  | patched >= 5000
//   XAK1: possibly n <= 599 | patched >= 600
//   XAW9 (refurbished): patched
//   any other prefix (XKW / XKJ V2, XJW / XWW Lite, XKQ OLED, newer prefixes): patched (Mariko generation, modchip required)
using System;
using System.Collections.Generic;
using System.Text;

namespace SwitchAutoUpdater
{
    public enum SerialPatchStatusV151 { Empty, Incomplete, Invalid, Unpatched, PossiblyPatched, Patched }

    public sealed class SerialCheckResultV151
    {
        public SerialPatchStatusV151 Status = SerialPatchStatusV151.Empty;
        public string Prefix = "";
        public string Digits = "";
        public string Badge = "";
        public string Detail = "";
    }

    public static class SwitchSerialCheckV151
    {
        struct Range { public int Ok, Maybe, No; public Range(int ok, int maybe, int no) { Ok = ok; Maybe = maybe; No = no; } }

        static readonly Dictionary<string, Range> Ranges = new Dictionary<string, Range>(StringComparer.Ordinal)
        {
            { "XAW1", new Range(7800, 7900, 12000) },
            { "XAW4", new Range(1100, 1200, 3000) },
            { "XAW7", new Range(1780, 1790, 3000) },
            { "XAJ1", new Range(2000, 2100, 3000) },
            { "XAJ4", new Range(4600, 4700, 6000) },
            { "XAJ7", new Range(4000, 4100, 5000) },
            { "XAK1", new Range(599, 599, 600) },
        };

        public const string BadgeUnpatched = "Unpatched — Ready for RCM";
        public const string BadgePossibly = "Possibly Patched — Safe to test RCM injection";
        public const string BadgePatched = "Patched — Modchip required (RCM software mod won't work)";

        public static string Normalize(string input)
        {
            var sb = new StringBuilder();
            foreach (char c in input ?? "")
                if (!char.IsWhiteSpace(c) && c != '-') sb.Append(char.ToUpperInvariant(c));
            return sb.ToString();
        }

        static bool IsPrefixShape(string p)
        {
            if (p.Length != 4) return false;
            for (int i = 0; i < 3; i++) if (p[i] < 'A' || p[i] > 'Z') return false;
            char c = p[3];
            return (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
        }

        public static SerialCheckResultV151 Check(string input)
        {
            var r = new SerialCheckResultV151();
            string s = Normalize(input);
            if (s.Length == 0) { r.Status = SerialPatchStatusV151.Empty; r.Badge = ""; return r; }
            r.Prefix = s.Length >= 4 ? s.Substring(0, 4) : s;
            if (s.Length < 4)
            {
                r.Status = SerialPatchStatusV151.Incomplete;
                r.Badge = "Keep typing…";
                r.Detail = "Enter the prefix and the first 6 digits from the sticker on the bottom of the Switch.";
                return r;
            }
            if (!IsPrefixShape(r.Prefix))
            {
                r.Status = SerialPatchStatusV151.Invalid;
                r.Badge = "Not a Switch serial";
                r.Detail = "A Switch serial starts with three letters and a digit, e.g. XAW1.";
                return r;
            }
            r.Digits = s.Length > 4 ? s.Substring(4, Math.Min(6, s.Length - 4)) : "";

            if (r.Prefix == "XAW9")
            {
                r.Status = SerialPatchStatusV151.Patched;
                r.Badge = BadgePatched;
                r.Detail = "XAW9 is Nintendo's refurbished-unit prefix — almost certainly patched.";
                return r;
            }
            Range rg;
            if (!Ranges.TryGetValue(r.Prefix, out rg))
            {
                r.Status = SerialPatchStatusV151.Patched;
                r.Badge = BadgePatched;
                r.Detail = r.Prefix.StartsWith("XK", StringComparison.Ordinal) || r.Prefix.StartsWith("XJ", StringComparison.Ordinal) || r.Prefix.StartsWith("XT", StringComparison.Ordinal) || r.Prefix.StartsWith("XW", StringComparison.Ordinal)
                    ? r.Prefix + " units are V2 / Lite / OLED (Mariko) — always patched."
                    : r.Prefix + " is not an unpatched V1 prefix — newer units are always patched.";
                return r;
            }
            if (r.Digits.Length < 6)
            {
                r.Status = SerialPatchStatusV151.Incomplete;
                int more = 6 - r.Digits.Length;
                r.Badge = "Keep typing…";
                r.Detail = "Type " + more + " more digit" + (more == 1 ? "" : "s") + " from the sticker.";
                return r;
            }
            foreach (char c in r.Digits) if (c < '0' || c > '9')
            {
                r.Status = SerialPatchStatusV151.Invalid;
                r.Badge = "Not a Switch serial";
                r.Detail = "The 6 characters after the prefix should be digits.";
                return r;
            }
            int n = int.Parse(r.Digits, System.Globalization.CultureInfo.InvariantCulture);
            if (r.Prefix == "XAK1")
            {
                // Korean launch units: never listed as safely unpatched.
                if (n < rg.No) { r.Status = SerialPatchStatusV151.PossiblyPatched; r.Badge = BadgePossibly; r.Detail = r.Prefix + r.Digits + " (Korea) — possibly patched; safe to test RCM injection."; }
                else { r.Status = SerialPatchStatusV151.Patched; r.Badge = BadgePatched; r.Detail = r.Prefix + r.Digits + " (Korea) is in the patched range."; }
                return r;
            }
            if (n <= rg.Ok || n < rg.Maybe)
            {
                r.Status = SerialPatchStatusV151.Unpatched;
                r.Badge = BadgeUnpatched;
                r.Detail = r.Prefix + r.Digits + " is in the unpatched range.";
            }
            else if (n < rg.No)
            {
                r.Status = SerialPatchStatusV151.PossiblyPatched;
                r.Badge = BadgePossibly;
                r.Detail = r.Prefix + r.Digits + " is in the possibly-patched range — try RCM; if the screen stays black and nothing happens it is patched.";
            }
            else
            {
                r.Status = SerialPatchStatusV151.Patched;
                r.Badge = BadgePatched;
                r.Detail = r.Prefix + r.Digits + " is in the patched range.";
            }
            return r;
        }
    }
}
