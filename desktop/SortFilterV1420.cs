// v1.4.20: 3-state left-click column sort cycle (primary -> reverse -> default order) + dark right-click
// filter & sort menu on every sortable column header (Switch Mods and Smash Mods), state-first sorting,
// and a ~10% more transparent mod list (see TableBg / TableAltBg in SwitchAutoUpdater.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchAutoUpdater
{
    public static class ColumnSortV1420
    {
        public const string TopUnknown = "unknown";
        public const string TopIncompatible = "incompatible";
        public const string TopCompatible = "compatible";

        // "Put <state> on top": the chosen state ranks 0, the remaining states keep their primary order.
        public static int CompareTop(ComponentRow a, ComponentRow b, string key, string top)
        {
            if (key == ColumnSortV1419.Compat)
            {
                string ba = RowFiltersV1419.CompatBucket(a), bb = RowFiltersV1419.CompatBucket(b);
                int c = Rank(ba == top).CompareTo(Rank(bb == top));
                return c != 0 ? c : ColumnSortV1419.CompatRank(a).CompareTo(ColumnSortV1419.CompatRank(b));
            }
            if (key == ColumnSortV1419.Safety)
            {
                string ba = RowFiltersV1419.SafetyBucket(a), bb = RowFiltersV1419.SafetyBucket(b);
                int c = Rank(ba == top).CompareTo(Rank(bb == top));
                return c != 0 ? c : ColumnSortV1419.SafetyRank(a).CompareTo(ColumnSortV1419.SafetyRank(b));
            }
            return ColumnSortV1419.Compare(a, b, key, false);
        }

        static int Rank(bool isTop) { return isTop ? 0 : 1; }

        public static List<ComponentRow> SortTop(IEnumerable<ComponentRow> rows, string key, string top)
        {
            var list = rows.ToList();
            var idx = new Dictionary<ComponentRow, int>();
            for (int i = 0; i < list.Count; i++) if (!idx.ContainsKey(list[i])) idx[list[i]] = i;
            list.Sort((x, y) => { int c = CompareTop(x, y, key, top); if (c != 0) return c; return idx[x].CompareTo(idx[y]); });
            return list;
        }
    }

    public static class HeaderSortMenuV1420
    {
        public const string Tooltip = "Click to sort (3rd click resets) · Right-click for filter & sort menu";
        public static readonly Color MenuBg = Color.FromRgb(0x1C, 0x22, 0x30);
        public static readonly Color MenuFg = Color.FromRgb(0xE8, 0xEE, 0xF8);
        public static readonly Color MenuBorder = Color.FromRgb(0x3A, 0x45, 0x5C);
        public static readonly Color MenuHover = Color.FromRgb(0x2E, 0x3A, 0x52);
        public static readonly Color MenuAccent = Color.FromRgb(0x4C, 0x8D, 0xFF);

        public class Entry
        {
            public string Label;          // null = separator
            public string Kind;           // "filter" | "sort" | "reset" | "sep"
            public string Filter;         // filter value for "filter"
            public string Key;            // sort key for "sort"
            public bool Flipped;
            public string TopState;       // non-null for "Put <state> on top"
            public static Entry Sep() { return new Entry { Kind = "sep" }; }
        }

        static Entry F(string label, string filter) { return new Entry { Label = label, Kind = "filter", Filter = filter }; }
        static Entry S(string label, string key, bool flipped, string top = null) { return new Entry { Label = label, Kind = "sort", Key = key, Flipped = flipped, TopState = top }; }
        static Entry R(string label = "Reset to Default Order") { return new Entry { Label = label, Kind = "reset" }; }

        // Menu layout for a sortable column on the given page.
        public static List<Entry> EntriesFor(string key, bool smash)
        {
            var e = new List<Entry>();
            string all = RowSearch.All;
            switch (key)
            {
                case ColumnSortV1419.Compat:
                    e.Add(F("Filter: Show All", all));
                    e.Add(F("Filter: Compatible", RowFiltersV1419.Compatible));
                    e.Add(F("Filter: Unknown Compatibility", RowFiltersV1419.UnknownCompat));
                    e.Add(F("Filter: Incompatible", RowFiltersV1419.Incompatible));
                    e.Add(Entry.Sep());
                    e.Add(S("Sort: Compatible First", key, false));
                    e.Add(S("Sort: Unknown First", key, false, ColumnSortV1420.TopUnknown));
                    e.Add(S("Sort: Incompatible First", key, false, ColumnSortV1420.TopIncompatible));
                    e.Add(R("Reset Sort"));
                    break;
                case ColumnSortV1419.Safety:
                    if (smash)
                    {
                        e.Add(F("Filter: Show All", all));
                        e.Add(F("Filter: Wi-Fi Unsafe / Offline", RowFiltersV1419.WifiUnsafe));
                        e.Add(F("Filter: Wi-Fi Caution", RowFiltersV1419.WifiCaution));
                        e.Add(F("Filter: Wi-Fi Unknown", RowFiltersV1419.WifiUnknown));
                        e.Add(F("Filter: Wi-Fi Safe", RowFiltersV1419.WifiSafe));
                        e.Add(Entry.Sep());
                        e.Add(S("Sort: Unsafe → Safe", key, false));
                        e.Add(S("Sort: Safe → Unsafe", key, true));
                        e.Add(S("Sort: Unknown First", key, false, ColumnSortV1420.TopUnknown));
                    }
                    else
                    {
                        e.Add(F("Filter: Show All", all));
                        e.Add(F("Filter: High / Offline", RowFiltersV1419.RiskHigh));
                        e.Add(F("Filter: Caution", RowFiltersV1419.RiskCaution));
                        e.Add(F("Filter: Unknown", RowFiltersV1419.RiskUnknown));
                        e.Add(F("Filter: Low", RowFiltersV1419.RiskLow));
                        e.Add(Entry.Sep());
                        e.Add(S("Sort: High → Low", key, false));
                        e.Add(S("Sort: Low → High", key, true));
                        e.Add(S("Sort: Unknown First", key, false, ColumnSortV1420.TopUnknown));
                    }
                    e.Add(R("Reset Sort"));
                    break;
                case ColumnSortV1419.Status:
                    e.Add(F("Filter: Show All", all));
                    e.Add(F("Filter: Updates Available", RowSearch.Updates));
                    e.Add(F("Filter: Disabled", RowSearch.Disabled));
                    e.Add(F("Filter: Unmatched / Unknown", RowSearch.Unmatched));
                    e.Add(F("Filter: Installed / Up to Date", RowSearch.UpToDate));
                    e.Add(Entry.Sep());
                    e.Add(S("Sort: Updates Available First", key, false));
                    e.Add(S("Sort: Reverse Order", key, true));
                    e.Add(R("Reset Sort"));
                    break;
                case ColumnSortV1419.Conflicts:
                    e.Add(F("Filter: Show All", all));
                    e.Add(F("Filter: Has Conflicts", RowFiltersV1419.HasConflicts));
                    e.Add(Entry.Sep());
                    e.Add(S("Sort: Most Conflicts First", key, false));
                    e.Add(S("Sort: Least First", key, true));
                    e.Add(R("Reset Sort"));
                    break;
                case ColumnSortV1419.Component:
                    e.Add(S("Sort: A → Z", key, false));
                    e.Add(S("Sort: Z → A", key, true));
                    e.Add(R());
                    break;
                case ColumnSortV1419.Installed:
                case ColumnSortV1419.Latest:
                    e.Add(S("Sort: Lowest Version First", key, false));
                    e.Add(S("Sort: Highest Version First", key, true));
                    e.Add(R());
                    break;
                default:
                    e.Add(S("Sort: A → Z", key, false));
                    e.Add(S("Sort: Z → A", key, true));
                    e.Add(R());
                    break;
            }
            return e;
        }

        static SolidColorBrush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        static ControlTemplate ItemTemplate()
        {
            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='MenuItem'>" +
                "<Border x:Name='bd' Background='{TemplateBinding Background}' Padding='10,5,18,5'>" +
                "<Grid><Grid.ColumnDefinitions><ColumnDefinition Width='18'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>" +
                "<TextBlock x:Name='chk' Text='✓' Foreground='#4C8DFF' FontWeight='Bold' VerticalAlignment='Center' Visibility='Collapsed'/>" +
                "<ContentPresenter Grid.Column='1' ContentSource='Header' VerticalAlignment='Center' RecognizesAccessKey='False'/>" +
                "</Grid></Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsHighlighted' Value='True'><Setter TargetName='bd' Property='Background' Value='#2E3A52'/></Trigger>" +
                "<Trigger Property='IsChecked' Value='True'><Setter TargetName='chk' Property='Visibility' Value='Visible'/></Trigger>" +
                "<Trigger Property='IsEnabled' Value='False'><Setter Property='Foreground' Value='#6B7280'/></Trigger>" +
                "</ControlTemplate.Triggers></ControlTemplate>";
            var t = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
            t.Seal();
            return t;
        }

        static ControlTemplate SepTemplate()
        {
            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Separator'>" +
                "<Border Height='1' Margin='8,4,8,4' Background='#3A455C'/></ControlTemplate>";
            var t = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
            t.Seal();
            return t;
        }

        public static MenuItem MakeItem(string label)
        {
            return new MenuItem
            {
                Header = label, Background = B(MenuBg), Foreground = B(MenuFg), Template = ItemTemplate(),
                FontFamily = new FontFamily("Segoe UI"), FontSize = 13
            };
        }
    }

    public partial class MainWindow
    {
        readonly Dictionary<DataGridColumn, ContextMenu> headerMenusV1420 = new Dictionary<DataGridColumn, ContextMenu>();

        void AttachHeaderMenusV1420()
        {
            foreach (var kv in sortKeys)
            {
                if (headerMenusV1420.ContainsKey(kv.Key)) continue;
                var col = kv.Key;
                string key = kv.Value;
                var cm = new ContextMenu
                {
                    Background = new SolidColorBrush(HeaderSortMenuV1420.MenuBg),
                    Foreground = new SolidColorBrush(HeaderSortMenuV1420.MenuFg),
                    BorderBrush = new SolidColorBrush(HeaderSortMenuV1420.MenuBorder),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(2)
                };
                cm.Opened += (s, e) => PopulateHeaderMenuV1420(cm, key);
                headerMenusV1420[col] = cm;
                if (col.HeaderStyle != null)
                {
                    var st = new Style(typeof(DataGridColumnHeader), col.HeaderStyle);
                    st.Setters.Add(new Setter(FrameworkElement.ContextMenuProperty, cm));
                    col.HeaderStyle = st;
                }
            }
        }

        void PopulateHeaderMenuV1420(ContextMenu cm, string key)
        {
            cm.Items.Clear();
            bool smash = activePage == AppPage.Smash;
            foreach (var en in HeaderSortMenuV1420.EntriesFor(key, smash))
            {
                if (en.Kind == "sep") { cm.Items.Add(new Separator { Template = SepTemplateV1420() }); continue; }
                var mi = HeaderSortMenuV1420.MakeItem(en.Label);
                var entry = en;
                if (en.Kind == "filter") mi.IsChecked = statusFilter == en.Filter;
                else if (en.Kind == "sort") mi.IsChecked = IsSortActiveV1420(en);
                else if (en.Kind == "reset") mi.IsEnabled = sortKey != null;
                mi.Click += (s, e) => ApplyHeaderMenuEntryV1420(entry);
                cm.Items.Add(mi);
            }
        }

        static ControlTemplate sepTplV1420;
        static ControlTemplate SepTemplateV1420()
        {
            if (sepTplV1420 == null)
            {
                string xaml = "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Separator'><Border Height='1' Margin='8,4,8,4' Background='#3A455C'/></ControlTemplate>";
                sepTplV1420 = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
                sepTplV1420.Seal();
            }
            return sepTplV1420;
        }

        bool IsSortActiveV1420(HeaderSortMenuV1420.Entry en)
        {
            if (sortKey != en.Key) return false;
            if (en.TopState != null) return sortTopState == en.TopState;
            if (sortTopState != null) return false;
            return sortFlipped == en.Flipped;
        }

        public void ApplyHeaderMenuEntryV1420(HeaderSortMenuV1420.Entry en)
        {
            if (en == null) return;
            if (en.Kind == "filter") SetStatusFilterV1420(en.Filter);
            else if (en.Kind == "sort") SetSortV1420(en.Key, en.Flipped, en.TopState);
            else if (en.Kind == "reset") ClearSortV1419();
        }

        // Sets the same statusFilter the top dropdown drives, and keeps the dropdown selection in sync.
        public void SetStatusFilterV1420(string f)
        {
            if (string.IsNullOrEmpty(f)) f = RowSearch.All;
            statusFilter = f;
            if (statusFilterBox != null)
            {
                bool prev = resettingSearchUi;
                resettingSearchUi = true;
                try
                {
                    if (statusFilterBox.Items.Contains(f)) statusFilterBox.SelectedItem = f;
                }
                finally { resettingSearchUi = prev; }
            }
            ApplyRowFilter();
        }

        // ---------------- test hooks ----------------
        public Dictionary<DataGridColumn, ContextMenu> HeaderMenusForTest { get { SetupSortAndFiltersV1419(); AttachHeaderMenusV1420(); return headerMenusV1420; } }
        public string SortTopStateForTest { get { return sortTopState; } }
        public string StatusFilterValueForTest { get { return statusFilter; } }
        public ContextMenu OpenHeaderMenuForTest(string key)
        {
            SetupSortAndFiltersV1419(); AttachHeaderMenusV1420();
            foreach (var kv in sortKeys) if (kv.Value == key) { var cm = headerMenusV1420[kv.Key]; PopulateHeaderMenuV1420(cm, key); return cm; }
            return null;
        }
        public void ClickHeaderMenuItemForTest(string key, string label)
        {
            var cm = OpenHeaderMenuForTest(key);
            if (cm == null) return;
            foreach (var o in cm.Items) { var mi = o as MenuItem; if (mi != null && Equals(mi.Header, label)) { ApplyHeaderMenuEntryV1420(FindEntryV1420(key, label)); return; } }
        }
        HeaderSortMenuV1420.Entry FindEntryV1420(string key, string label)
        {
            return HeaderSortMenuV1420.EntriesFor(key, activePage == AppPage.Smash).FirstOrDefault(x => x.Label == label);
        }
        public List<string> HeaderMenuLabelsForTest(string key)
        {
            var cm = OpenHeaderMenuForTest(key);
            var res = new List<string>();
            if (cm == null) return res;
            foreach (var o in cm.Items) { var mi = o as MenuItem; res.Add(mi != null ? Convert.ToString(mi.Header) : "---"); }
            return res;
        }
    }
}
