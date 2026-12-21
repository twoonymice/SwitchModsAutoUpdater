// v1.4.19: expanded Status/Compatibility/Online-Risk/Wi-Fi filter options + click-to-sort column headers (both pages).
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class RowFiltersV1419
    {
        public const string Compatible = "Compatible";
        public const string UnknownCompat = "Unknown Compatibility";
        public const string Incompatible = "Incompatible";

        public const string RiskHigh = "Online Risk: High / Offline";
        public const string RiskCaution = "Online Risk: Caution";
        public const string RiskLow = "Online Risk: Low";
        public const string RiskUnknown = "Online Risk: Unknown";

        public const string WifiUnsafe = "Wi-Fi Unsafe / Offline";
        public const string WifiCaution = "Wi-Fi Caution";
        public const string WifiSafe = "Wi-Fi Safe";
        public const string WifiUnknown = "Wi-Fi Unknown";

        public const string HasConflicts = "Has Conflicts";

        public static string[] FiltersFor(bool smash)
        {
            var list = new List<string>(RowSearch.StatusFilters);
            list.Add(Compatible); list.Add(UnknownCompat); list.Add(Incompatible);
            if (smash) { list.Add(WifiUnsafe); list.Add(WifiCaution); list.Add(WifiSafe); list.Add(WifiUnknown); list.Add(HasConflicts); }
            else { list.Add(RiskHigh); list.Add(RiskCaution); list.Add(RiskLow); list.Add(RiskUnknown); }
            return list.ToArray();
        }

        public static bool IsExtraFilter(string f)
        {
            return f == Compatible || f == UnknownCompat || f == Incompatible || f == RiskHigh || f == RiskCaution || f == RiskLow || f == RiskUnknown
                || f == WifiUnsafe || f == WifiCaution || f == WifiSafe || f == WifiUnknown || f == HasConflicts;
        }

        // Compatibility bucket from the Compatibility column text: "compatible" | "incompatible" | "unknown".
        public static string CompatBucket(ComponentRow r)
        {
            string c = ((r != null ? r.Compat : null) ?? "").Trim();
            if (c.Length == 0 || c == "—" || c == "-") return "unknown";
            string l = c.ToLowerInvariant();
            if (l.Contains("incompatible") || l.Contains("not compatible") || l.Contains("is built for ssbu") && l.Contains("use the")
                || l.Contains("unsupported"))
                return "incompatible";
            // Needs-verification / missing-info wording -> unknown (even if it mentions compatibility).
            if (l.Contains("verify") || l.Contains("unknown") || l.Contains("check ") || l.StartsWith("check") || l.Contains("newer ")
                || l.Contains("manually") || l.Contains("could not") || l.Contains("no public") || l.Contains("run check")
                || l.Contains("must match") || l.Contains("set the ssbu") || l.Contains("re-run") || l.Contains("not in ")
                || l.Contains("missing") || l.Contains("git hub error") || l.Contains("failed"))
                return "unknown";
            if (l.StartsWith("compatible") || l.Contains("compatible (") || l.Contains("matches ssbu") || l.StartsWith("ssbu "))
                return "compatible";
            return "unknown";
        }

        // Safety bucket: "unsafe" (High / Offline, Wi-Fi Unsafe) | "caution" | "safe" (Low, Wi-Fi Safe) | "unknown".
        public static string SafetyBucket(ComponentRow r)
        {
            string lv = ((r != null ? r.SafetyLevel : null) ?? "").Trim().ToLowerInvariant();
            if (lv == "unsafe" || lv == "high") return "unsafe";
            if (lv == "caution") return "caution";
            if (lv == "safe" || lv == "low") return "safe";
            string lab = ((r != null ? r.SafetyLabel : null) ?? "").ToLowerInvariant();
            if (lab.Contains("unsafe") || lab.Contains("high")) return "unsafe";
            if (lab.Contains("caution")) return "caution";
            if (lab.Contains("safe") || lab == "low") return "safe";
            return "unknown";
        }

        public static bool HasActiveConflicts(ComponentRow r)
        {
            return r != null && (r.ConflictCount > 0 || r.ConflictLevel == "conflict");
        }

        // Returns null when f is not one of the v1.4.19 filters.
        public static bool? MatchesExtra(ComponentRow r, string f)
        {
            if (!IsExtraFilter(f)) return null;
            if (r == null) return false;
            switch (f)
            {
                case Compatible: return CompatBucket(r) == "compatible";
                case UnknownCompat: return CompatBucket(r) == "unknown";
                case Incompatible: return CompatBucket(r) == "incompatible";
                case RiskHigh: case WifiUnsafe: return SafetyBucket(r) == "unsafe";
                case RiskCaution: case WifiCaution: return SafetyBucket(r) == "caution";
                case RiskLow: case WifiSafe: return SafetyBucket(r) == "safe";
                case RiskUnknown: case WifiUnknown: return SafetyBucket(r) == "unknown";
                case HasConflicts: return HasActiveConflicts(r);
            }
            return null;
        }

        public static bool Matches(ComponentRow r, string query, string filter)
        {
            if (r == null) return false;
            bool? ex = MatchesExtra(r, filter);
            if (ex != null)
            {
                if (!ex.Value) return false;
                var terms = RowSearch.Terms(query);
                if (terms.Length == 0) return true;
                string hay = RowSearch.Haystack(r);
                foreach (var t in terms) if (hay.IndexOf(t, StringComparison.Ordinal) < 0) return false;
                return true;
            }
            return RowSearch.Matches(r, query, filter);
        }
    }

    public static class ColumnSortV1419
    {
        public const string Component = "component";
        public const string Installed = "installed";
        public const string Latest = "latest";
        public const string Status = "status";
        public const string UpdateType = "updatetype";
        public const string Safety = "safety";
        public const string Conflicts = "conflicts";
        public const string Compat = "compat";

        public static bool IsMissingVersion(string s)
        {
            s = (s ?? "").Trim();
            if (s.Length == 0 || s == "—" || s == "-" || s == "?") return true;
            string l = s.ToLowerInvariant();
            return l.StartsWith("unknown") || l == "n/a" || l == "error" || l.StartsWith("not installed") || l.StartsWith("custom") && !Regex.IsMatch(l, @"\d");
        }

        public static int NaturalCompare(string a, string b)
        {
            a = a ?? ""; b = b ?? "";
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    int i0 = i, j0 = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    string na = a.Substring(i0, i - i0).TrimStart('0');
                    string nb = b.Substring(j0, j - j0).TrimStart('0');
                    if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                    int c = string.CompareOrdinal(na, nb);
                    if (c != 0) return c;
                }
                else
                {
                    int c = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                    if (c != 0) return c < 0 ? -1 : 1;
                    i++; j++;
                }
            }
            bool aEnd = i >= a.Length, bEnd = j >= b.Length;
            if (aEnd && bEnd) return 0;
            return aEnd ? -1 : 1;
        }

        static int VersionCompare(string a, string b, bool flipped)
        {
            bool ma = IsMissingVersion(a), mb = IsMissingVersion(b);
            if (ma || mb) { if (ma && mb) return 0; return ma ? 1 : -1; }   // blank/unknown always at bottom
            int c = NaturalCompare(a.Trim(), b.Trim());
            return flipped ? -c : c;
        }

        public static int StatusRank(ComponentRow r)
        {
            if (RowSearch.IsUpdate(r)) return 0;
            if (RowSearch.IsDisabledStatus(r)) return 1;
            if (RowSearch.IsUpToDate(r)) return 3;
            return 2;   // unknown / unmatched / checking / error / bundled
        }

        public static int SafetyRank(ComponentRow r)
        {
            switch (RowFiltersV1419.SafetyBucket(r))
            {
                case "unsafe": return 0;    // High / Offline, Wi-Fi Unsafe
                case "caution": return 1;
                case "unknown": return 2;
                default: return 3;          // Low, Wi-Fi Safe
            }
        }

        public static int CompatRank(ComponentRow r)
        {
            switch (RowFiltersV1419.CompatBucket(r))
            {
                case "compatible": return 0;
                case "incompatible": return 2;
                default: return 1;
            }
        }

        public static int ConflictCountOf(ComponentRow r)
        {
            if (r == null) return 0;
            if (r.ConflictCount > 0) return r.ConflictCount;
            if (r.ConflictLevel == "conflict")
            {
                var m = Regex.Match(r.ConflictLabel ?? "", @"\d+");
                int n; if (m.Success && int.TryParse(m.Value, out n)) return n;
                return 1;
            }
            return 0;
        }

        // flipped = second click (reverse of the primary order).
        public static int Compare(ComponentRow a, ComponentRow b, string key, bool flipped)
        {
            int c = 0;
            switch (key)
            {
                case Component: c = string.Compare(a.Component ?? "", b.Component ?? "", StringComparison.OrdinalIgnoreCase); return flipped ? -c : c;
                case UpdateType: c = string.Compare(a.UpdateType ?? "", b.UpdateType ?? "", StringComparison.OrdinalIgnoreCase); return flipped ? -c : c;
                case Installed: return VersionCompare(a.Installed, b.Installed, flipped);
                case Latest: return VersionCompare(a.Latest, b.Latest, flipped);
                case Status: c = StatusRank(a).CompareTo(StatusRank(b)); return flipped ? -c : c;
                case Safety: c = SafetyRank(a).CompareTo(SafetyRank(b)); return flipped ? -c : c;
                case Compat: c = CompatRank(a).CompareTo(CompatRank(b)); return flipped ? -c : c;
                case Conflicts: c = ConflictCountOf(b).CompareTo(ConflictCountOf(a)); return flipped ? -c : c;   // highest count first
            }
            return 0;
        }

        // Arrow shown in the header: primary direction for high-to-low columns (Conflicts) is ▼; others ▲.
        public static string Arrow(string key, bool flipped)
        {
            bool primaryDown = key == Conflicts;
            bool down = flipped ? !primaryDown : primaryDown;
            return down ? " ▼" : " ▲";
        }

        public static List<ComponentRow> Sort(IEnumerable<ComponentRow> rows, string key, bool flipped)
        {
            var list = rows.ToList();
            var idx = new Dictionary<ComponentRow, int>();
            for (int i = 0; i < list.Count; i++) if (!idx.ContainsKey(list[i])) idx[list[i]] = i;
            list.Sort((x, y) => { int c = Compare(x, y, key, flipped); if (c != 0) return c; return idx[x].CompareTo(idx[y]); });
            return list;
        }

        public class StableComparer : IComparer
        {
            public string Key; public bool Flipped;
            public string TopState;   // v1.4.20: "Put <state> on top" (null = normal primary/reverse)
            readonly Dictionary<ComponentRow, int> order = new Dictionary<ComponentRow, int>();
            public StableComparer(IEnumerable rows)
            {
                int i = 0;
                foreach (var o in rows) { var r = o as ComponentRow; if (r != null && !order.ContainsKey(r)) order[r] = i++; }
            }
            public int Compare(object x, object y)
            {
                var a = x as ComponentRow; var b = y as ComponentRow;
                if (a == null || b == null) return 0;
                int c = TopState != null ? ColumnSortV1420.CompareTop(a, b, Key, TopState) : ColumnSortV1419.Compare(a, b, Key, Flipped);   // v1.4.20
                if (c != 0) return c;
                int ia, ib;
                if (!order.TryGetValue(a, out ia)) ia = int.MaxValue;
                if (!order.TryGetValue(b, out ib)) ib = int.MaxValue;
                return ia.CompareTo(ib);
            }
        }
    }

    public partial class MainWindow
    {
        string sortKey = null;        // null = default section order
        bool sortFlipped = false;
        readonly Dictionary<DataGridColumn, string> sortKeys = new Dictionary<DataGridColumn, string>();
        readonly Dictionary<DataGridColumn, string> baseHeaders = new Dictionary<DataGridColumn, string>();
        bool sortHooked = false;

        void SetupSortAndFiltersV1419()
        {
            if (grid == null || sortHooked) return;
            sortHooked = true;
            foreach (var c in grid.Columns)
            {
                string h = Convert.ToString(c.Header) ?? "";
                string key = null;
                switch (h)
                {
                    case "Component": key = ColumnSortV1419.Component; break;
                    case "Installed": key = ColumnSortV1419.Installed; break;
                    case "Latest": key = ColumnSortV1419.Latest; break;
                    case "Status": key = ColumnSortV1419.Status; break;
                    case "Update Type": key = ColumnSortV1419.UpdateType; break;
                    case "Online Risk": case "Wi-Fi Safe": key = ColumnSortV1419.Safety; break;
                    case "Conflicts": key = ColumnSortV1419.Conflicts; break;
                    case "Compatibility": key = ColumnSortV1419.Compat; break;
                }
                baseHeaders[c] = h;
                if (key != null)
                {
                    sortKeys[c] = key;
                    c.CanUserSort = true;
                    c.SortMemberPath = key;   // enables header-click sorting for template columns; actual order comes from the semantic comparer
                }
                else c.CanUserSort = false;   // Toggle / Update / Uninstall action columns never sort
            }
            grid.CanUserSortColumns = true;
            grid.Sorting += OnColumnHeaderSortingV1419;
            ApplySortableHeaderLookV1419();
            AttachHeaderMenusV1420();   // v1.4.20: right-click filter & sort menu on sortable headers
        }

        void ApplySortableHeaderLookV1419()
        {
            foreach (var kv in sortKeys)
            {
                var st = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader), grid.ColumnHeaderStyle);
                st.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
                string h = baseHeaders[kv.Key];
                string tip = HeaderSortMenuV1420.Tooltip;   // v1.4.20: "Click to sort (3rd click resets) · Right-click for filter & sort menu"
                st.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, tip));
                var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                hover.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
                st.Triggers.Add(hover);
                kv.Key.HeaderStyle = st;
            }
        }

        void OnColumnHeaderSortingV1419(object sender, DataGridSortingEventArgs e)
        {
            e.Handled = true;   // never use the default alphabetical sort
            string key;
            if (e.Column == null || !sortKeys.TryGetValue(e.Column, out key)) return;
            ToggleSortV1419(key);
        }

        string sortTopState = null;   // v1.4.20: non-null when a right-click "Put <state> on top" sort is active

        // v1.4.20: 3-state left-click cycle on the same column: primary -> reverse -> default order.
        // A different column always starts at its primary direction. A "Put <state> on top" sort counts as the
        // primary step, so the next left-click reverses it and the one after resets.
        public void ToggleSortV1419(string key)
        {
            if (sortKey != key) { sortKey = key; sortFlipped = false; sortTopState = null; }
            else if (sortTopState != null) { sortTopState = null; sortFlipped = true; }
            else if (!sortFlipped) sortFlipped = true;
            else { sortKey = null; sortFlipped = false; sortTopState = null; }
            ApplySortV1419();
        }

        public void ClearSortV1419() { sortKey = null; sortFlipped = false; sortTopState = null; ApplySortV1419(); }

        // v1.4.20: explicit sort from the right-click header menu.
        public void SetSortV1420(string key, bool flipped, string topState)
        {
            if (key == null) { ClearSortV1419(); return; }
            sortKey = key; sortFlipped = topState == null && flipped; sortTopState = topState;
            ApplySortV1419();
        }

        void UpdateSortHeadersV1419()
        {
            foreach (var kv in sortKeys)
            {
                string baseH = baseHeaders[kv.Key];
                if (kv.Value == ColumnSortV1419.Safety) baseH = activePage == AppPage.Smash ? "Wi-Fi Safe" : "Online Risk";
                string want = sortKey == kv.Value ? baseH + (sortTopState != null ? " ▲" : ColumnSortV1419.Arrow(kv.Value, sortFlipped)) : baseH;   // v1.4.20
                if (!Equals(kv.Key.Header, want)) kv.Key.Header = want;
                kv.Key.SortDirection = null;
            }
        }

        void ApplySortV1419()
        {
            if (grid == null) return;
            SetupSortAndFiltersV1419();
            var views = new List<ListCollectionView>();
            var v1 = grid.ItemsSource as ListCollectionView; if (v1 != null) views.Add(v1);
            if (liveView != null && !views.Contains(liveView)) views.Add(liveView);
            foreach (var v in views)
            {
                try
                {
                    if (sortKey == null) { if (v.CustomSort != null) v.CustomSort = null; }
                    else
                    {
                        var cmp = new ColumnSortV1419.StableComparer(v.SourceCollection) { Key = sortKey, Flipped = sortFlipped, TopState = sortTopState };   // v1.4.20
                        v.CustomSort = cmp;
                    }
                }
                catch { }
            }
            UpdateSortHeadersV1419();
        }

        // Called after filters are (re)applied, so in-place row updates keep the active sort.
        void ReapplySortAfterFilterV1419()
        {
            if (!sortHooked) SetupSortAndFiltersV1419();
            if (sortKey != null || sortHooked) ApplySortV1419();
        }

        // ---------------- filter dropdown per page ----------------
        void RebuildStatusFilterItemsV1419()
        {
            if (statusFilterBox == null) return;
            bool smash = activePage == AppPage.Smash;
            var want = RowFiltersV1419.FiltersFor(smash);
            bool same = statusFilterBox.Items.Count == want.Length;
            if (same) for (int i = 0; i < want.Length; i++) if (!Equals(statusFilterBox.Items[i], want[i])) { same = false; break; }
            if (same) return;
            bool prev = resettingSearchUi;
            resettingSearchUi = true;
            try
            {
                statusFilterBox.Items.Clear();
                foreach (var f in want) statusFilterBox.Items.Add(f);
                statusFilterBox.SelectedItem = want.Contains(statusFilter) ? statusFilter : RowSearch.All;
                if (statusFilterBox.SelectedItem == null) statusFilterBox.SelectedIndex = 0;
            }
            finally { resettingSearchUi = prev; }
        }

        // ---------------- test hooks ----------------
        public List<string> StatusFilterItemsForTest { get { RebuildStatusFilterItemsV1419(); return statusFilterBox.Items.Cast<object>().Select(Convert.ToString).ToList(); } }
        public ComboBox StatusFilterBoxForTest { get { return statusFilterBox; } }
        public string SortKeyForTest { get { return sortKey; } }
        public bool SortFlippedForTest { get { return sortFlipped; } }
        public void ClickSortForTest(string key) { SetupSortAndFiltersV1419(); ToggleSortV1419(key); }
        public Dictionary<DataGridColumn, string> SortKeysForTest { get { SetupSortAndFiltersV1419(); return sortKeys; } }
        public List<string> DisplayedRowNamesForTest()
        {
            var res = new List<string>();
            var v = grid.ItemsSource as IEnumerable;
            if (v == null) return res;
            foreach (var o in v) { var r = o as ComponentRow; if (r != null) res.Add(r.Component); }
            return res;
        }
        public List<string> HeaderTextsForTest() { return grid.Columns.Select(c => Convert.ToString(c.Header)).ToList(); }
    }
}
