using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using BetterGhPanel.Core;
using Grasshopper.GUI.Canvas;

namespace BetterGhPanel.UI
{
    internal enum CanvasMenuKind { None, Type, Sort, HeaderSort, Branch, Units, SearchMode, Comparison, Preview, DotPlacement, ValuePalette, BranchStats, DotSize, PreviewLimit, CreateSet, ShowValues, NoMatchStyle }
    internal readonly struct CanvasChoice<T>
    {
        internal CanvasChoice(T value, string label) { Value = value; Label = label; }
        internal T Value { get; }
        internal string Label { get; }
    }

    // One menu row as the next paint shows it. Each menu kind has one builder;
    // layout, paint, hit testing, hover, keys, tooltips and choosing read only rows.
    internal sealed class CanvasMenuRow
    {
        internal CanvasMenuRow(string label, bool selected = false, Action<GH_Canvas>? choose = null)
        { Label = label; Selected = selected; Choose = choose; }
        internal string Label;
        internal string Tail = string.Empty;
        internal bool Enabled = true;
        internal bool Selected;
        // A divider above the row; the strong one separates palette settings from their source.
        internal bool Section, StrongSection;
        // Headings start at the left edge, without room for a check mark.
        internal bool Heading;
        // A selected F row that F cannot serve keeps a grey check.
        internal bool CheckWhenDisabled;
        // The Search in D / F buttons, drawn and clicked by position.
        internal PanelValuePalette Swatch;
        internal string? TooltipTitle, TooltipText, TooltipDescription;
        internal Action<GH_Canvas>? Choose;
    }

    // One owner for menu lifetime, snapshot validity, layout, paging and the current rows.
    internal sealed class CanvasMenu
    {
        private const int MaximumRows = 12;
        internal const string ItemOrderDescription = "Shows each item's zero-based index, starting at 0 in each branch. Filters, sorting and selection keep these numbers. " +
            "Dots follow Preview and stay on when minimized. Curves label a point on the curve; closed solids and meshes keep their centre, while open surfaces stay on the material. " +
            "Choose Box top or Box bottom to move dots above or below their geometry. Crowded dots can overlap slightly, shrink their text, or become small colour dots that leave room for other labels. Text favours selected items and spreads across visible values. Nearby dots with the same value share one label when Show item order is off. Turn on Show all dots to keep full text on every dot, even behind objects or overlapping. " +
            "Show values can label D, F or both, with F first. When item order is on, the index comes first. D uses its chosen numeric Search value or usual measurement; circles show radius in other Search modes.";
        internal static readonly CanvasChoice<PanelSortMode>[] SortChoices =
        {
            new CanvasChoice<PanelSortMode>(PanelSortMode.SourceOrder, "Source order"),
            new CanvasChoice<PanelSortMode>(PanelSortMode.ValueAscending, "Value ascending"),
            new CanvasChoice<PanelSortMode>(PanelSortMode.ValueDescending, "Value descending")
        };
        internal static readonly CanvasChoice<PanelSortMode>[] HeaderSortChoices =
        {
            new CanvasChoice<PanelSortMode>(PanelSortMode.ValueAscending, "Sort ascending"),
            new CanvasChoice<PanelSortMode>(PanelSortMode.ValueDescending, "Sort descending"),
            new CanvasChoice<PanelSortMode>(PanelSortMode.SourceOrder, "Clear sort")
        };
        internal static readonly CanvasChoice<PanelPreviewMode>[] PreviewScopes =
        {
            new CanvasChoice<PanelPreviewMode>(PanelPreviewMode.Selected, "Selection"),
            new CanvasChoice<PanelPreviewMode>(PanelPreviewMode.FilteredResults, "Results"),
            new CanvasChoice<PanelPreviewMode>(PanelPreviewMode.PassFail, "Match / No match"),
            new CanvasChoice<PanelPreviewMode>(PanelPreviewMode.Off, "Off")
        };
        internal static readonly PanelUnitConversion[] UnitConversions =
        {
            PanelUnitConversion.None,
            PanelUnitConversion.MillimetersToMeters,
            PanelUnitConversion.MetersToMillimeters,
            PanelUnitConversion.SquareMillimetersToSquareMeters,
            PanelUnitConversion.SquareMetersToSquareMillimeters,
            PanelUnitConversion.RadiansToDegrees,
            PanelUnitConversion.DegreesToRadians,
            PanelUnitConversion.CubicMillimetersToCubicMeters,
            PanelUnitConversion.CubicMetersToCubicMillimeters
        };
        private static readonly CanvasChoice<PanelSearchMode>[] SearchChoices = new[]
        {
            new CanvasChoice<PanelSearchMode>(PanelSearchMode.Condition, "Condition · compare inputs"),
            new CanvasChoice<PanelSearchMode>(PanelSearchMode.Text, "Text search"),
            new CanvasChoice<PanelSearchMode>(PanelSearchMode.Regex, "Text · regular expression"),
            new CanvasChoice<PanelSearchMode>(PanelSearchMode.Value, "Numeric value"),
            new CanvasChoice<PanelSearchMode>(PanelSearchMode.Length, "Geometry · length"),
            new CanvasChoice<PanelSearchMode>(PanelSearchMode.Area, "Geometry · area"),
            new CanvasChoice<PanelSearchMode>(PanelSearchMode.Volume, "Geometry · volume"),
            new CanvasChoice<PanelSearchMode>(PanelSearchMode.X, "Point / vector · X"),
            new CanvasChoice<PanelSearchMode>(PanelSearchMode.Y, "Point / vector · Y"),
            new CanvasChoice<PanelSearchMode>(PanelSearchMode.Z, "Point / vector · Z"),
            new CanvasChoice<PanelSearchMode>(PanelSearchMode.ListLength, "List length · per branch")
        }.Concat(Enum.GetValues(typeof(PanelSearchMode)).Cast<PanelSearchMode>().Where(PanelProperties.IsProperty)
            .Select(mode => new CanvasChoice<PanelSearchMode>(mode, PanelProperties.Label(mode)))).ToArray();
        private PanelSnapshot _snapshot = PanelSnapshot.Empty;
        private PanelSnapshot _filterSnapshot = PanelSnapshot.Empty;
        internal int PathInputs { get; private set; }
        private int FirstPath => 2 + PathInputs;
        private string[] _types = Array.Empty<string>();
        private CanvasChoice<PanelSearchMode>[] _searchChoices = Array.Empty<CanvasChoice<PanelSearchMode>>();
        private CanvasMenuKind _paintedKind;
        private RectangleF _paintedBounds;
        private int _paintedOffset = -1, _paintedVisible = -1;
        private bool[] _paintedRows = Array.Empty<bool>();
        private bool _paintedPrevious, _paintedNext;
        private static readonly CanvasMenuRow NoRow = new CanvasMenuRow(string.Empty) { Enabled = false };
        private static readonly Func<int, CanvasMenuRow> NoRows = _ => NoRow;
        private Func<int, CanvasMenuRow> _rowAt = NoRows;
        private int _rowCount;
        // Open-time choices; the row builders read them.
        internal IReadOnlyList<string> Types => _types;
        internal IReadOnlyList<CanvasChoice<PanelSearchMode>> SearchChoicesShown => _searchChoices;
        internal PanelSearchMode ComparisonMode { get; private set; }
        internal IReadOnlyList<string> ComparisonValues { get; private set; } = Array.Empty<string>();
        internal bool Flattened { get; set; }
        internal int SearchTargetRows { get; set; }
        internal bool GroupingChoices { get; set; }
        internal bool CategoricalColours { get; set; }
        internal CanvasMenuKind Kind { get; private set; }
        internal RectangleF Bounds { get; private set; }
        internal int Offset { get; private set; }
        internal int HoveredIndex { get; private set; } = -1;
        // Typing digits in a focused Paths menu narrows the branch list.
        private string _branchFilter = string.Empty;
        private int[]? _branchMatches;
        internal string BranchFilter => _branchFilter;
        // Branch rows are built only when read: a tree can hold very many branches.
        internal int Count => Kind == CanvasMenuKind.Branch ? (_branchMatches?.Length ?? _filterSnapshot.Branches.Count) + FirstPath : _rowCount;
        internal CanvasMenuRow Row(int index) => _rowAt(index);
        internal void SetRows(IReadOnlyList<CanvasMenuRow> rows) { _rowCount = rows.Count; _rowAt = index => rows[index]; }
        internal void SetRows(Func<int, CanvasMenuRow> rowAt) { _rowCount = 0; _rowAt = rowAt; }
        private int RowLimit => Kind is CanvasMenuKind.Units or CanvasMenuKind.BranchStats ? Count : MaximumRows;
        internal int Visible => Math.Min(Count, Math.Max(1, (int)(Bounds.Height / 20) - (Count * 20 > Bounds.Height ? 1 : 0)));
        internal bool HasPaintedTargets => Kind != CanvasMenuKind.None && _paintedKind == Kind &&
            _paintedBounds == Bounds && _paintedOffset == Offset && _paintedVisible == Visible &&
            (_paintedRows.Any(painted => painted) || _paintedPrevious || _paintedNext);

        // Hit testing is valid only for the page and layout the user actually saw.
        internal void BeginPaint(bool preserve = false)
        {
            if (preserve && _paintedKind == Kind && _paintedBounds == Bounds &&
                _paintedOffset == Offset && _paintedVisible == Visible) return;
            _paintedKind = Kind;
            _paintedBounds = Bounds;
            _paintedOffset = Offset;
            _paintedVisible = Visible;
            _paintedRows = new bool[Visible];
            _paintedPrevious = _paintedNext = false;
        }

        internal void MarkRowPainted(int row) { if (row >= 0 && row < _paintedRows.Length) _paintedRows[row] = true; }
        internal void MarkPagePainted(bool previous) { if (previous) _paintedPrevious = true; else _paintedNext = true; }
        internal void InvalidatePaint() { _paintedKind = CanvasMenuKind.None; }

        internal bool IsPaintedAt(PointF point)
        {
            if (!HasPaintedTargets || !Bounds.Contains(point)) return false;
            int row = (int)((point.Y - Bounds.Y) / 20);
            if (row >= 0 && row < Visible) return _paintedRows[row];
            return Count > Visible && row == Visible &&
                (point.X < Bounds.X + Bounds.Width / 2 ? _paintedPrevious : _paintedNext);
        }

        internal static string TypeHint(PanelQueryResult result, PanelQueryOptions options)
        {
            if (options.OnlyInvalid) return "Invalid";
            if (options.TypeName != null) return ShortTypeName(options.TypeName);
            var types = TypeCounts(result);
            if (types.Count == 0) return "No data";
            var names = OrderedTypes(types)
                .Take(2).Select(pair => ShortTypeName(pair.Key));
            return string.Join("/", names) + (types.Count > 2 ? " +" + (types.Count - 2) : "");
        }

        internal static string TypeDetails(PanelQueryResult result) =>
            string.Join(", ", OrderedTypes(TypeCounts(result)).Select(pair => System.FormattableString.Invariant($"{pair.Key}: {pair.Value:N0}")));

        private static IReadOnlyDictionary<string, int> TypeCounts(PanelQueryResult result) =>
            result.Statistics.TypeCounts.Count > 0 ? result.Statistics.TypeCounts : result.Snapshot.TypeCounts;

        private static IOrderedEnumerable<KeyValuePair<string, int>> OrderedTypes(IReadOnlyDictionary<string, int> types) =>
            types.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal);

        // Abbreviations are presentation only; filters and saved settings keep the full goo type name.
        internal static string ShortTypeName(string name) => StockTypeLabels.ShortName(name);

        internal void Close()
        {
            Kind = CanvasMenuKind.None;
            InvalidatePaint();
            HoveredIndex = -1;
            _filterSnapshot = _snapshot = PanelSnapshot.Empty;
            _types = Array.Empty<string>();
            _searchChoices = Array.Empty<CanvasChoice<PanelSearchMode>>();
            _branchFilter = string.Empty;
            _branchMatches = null;
            SetRows(NoRows);
        }
        internal bool IsCurrent(PanelSnapshot snapshot) => ReferenceEquals(_snapshot, snapshot);

        // Null retains the legacy all-modes menu until the caller supplies input capabilities.
        internal void Toggle(CanvasMenuKind kind, PanelSnapshot snapshot, PanelQueryOptions options,
            IEnumerable<PanelSearchMode>? supportedSearchModes = null, PanelSearchMode? comparisonMode = null,
            PanelSnapshot? filterSnapshot = null, int pathInputs = 0)
        {
            Kind = Kind == kind ? CanvasMenuKind.None : kind;
            InvalidatePaint();
            _snapshot = snapshot;
            _filterSnapshot = filterSnapshot ?? snapshot;
            PathInputs = pathInputs;
            Offset = 0;
            HoveredIndex = -1;
            _branchFilter = string.Empty;
            _branchMatches = null;
            SetRows(NoRows);
            if (Kind == CanvasMenuKind.Type)
            {
                var keys = _filterSnapshot.TypeCounts.Keys;
                var active = options.TypeName;
                _types = keys.Concat(active != null && !keys.Contains(active) ? new[] { active } : Array.Empty<string>())
                    .OrderBy(x => x, StringComparer.Ordinal).ToArray();
            }
            // Only modes with a fixed value list (HasValueChoices) open this menu.
            if (Kind == CanvasMenuKind.Comparison)
            {
                ComparisonMode = comparisonMode ?? options.SearchMode;
                ComparisonValues = ComparisonMode == PanelSearchMode.Validity ? new[] { "Valid", "Invalid", "Unverified", "Null" } : new[] { "True", "False" };
            }
            if (Kind == CanvasMenuKind.SearchMode)
            {
                var supported = supportedSearchModes == null ? null : new HashSet<PanelSearchMode>(supportedSearchModes);
                _searchChoices = SearchChoices.Where(choice => supported == null || supported.Contains(choice.Value) || choice.Value == options.SearchMode).ToArray();
                // A saved mode must remain visible even if a future caller cannot advertise it.
                if (!_searchChoices.Any(choice => choice.Value == options.SearchMode))
                    _searchChoices = _searchChoices.Concat(new[] { new CanvasChoice<PanelSearchMode>(options.SearchMode, options.SearchMode.ToString()) }).ToArray();
            }
            if (Kind == CanvasMenuKind.None) Close();
        }

        // An empty viewport places the menu without flipping.
        internal void Layout(RectangleF panel, RectangleF type, RectangleF sort, RectangleF branch, RectangleF units = default, RectangleF search = default, RectangleF preview = default, RectangleF branchStats = default,
            RectangleF viewport = default)
        {
            if (Kind == CanvasMenuKind.None) return;
            bool grouping = Kind == CanvasMenuKind.BranchStats || Kind == CanvasMenuKind.CreateSet;
            var anchor = grouping ? branchStats : IsPreviewPage ? preview : Kind == CanvasMenuKind.Type ? type : (Kind == CanvasMenuKind.Sort || Kind == CanvasMenuKind.HeaderSort) ? sort : Kind == CanvasMenuKind.Units ? units :
                Kind == CanvasMenuKind.SearchMode || Kind == CanvasMenuKind.Comparison ? search : branch;
            float width = Math.Min(panel.Width - 28, Kind == CanvasMenuKind.BranchStats ? 238 : Kind == CanvasMenuKind.HeaderSort ? 212 : Kind == CanvasMenuKind.Sort ? 138 :
                Kind == CanvasMenuKind.Preview ? 280 : IsPreviewPage ? 246 : Kind == CanvasMenuKind.Units ? 156 :
                Kind == CanvasMenuKind.SearchMode && SearchTargetRows > 0 ? 235 :
                Kind == CanvasMenuKind.Type || Kind == CanvasMenuKind.SearchMode || Kind == CanvasMenuKind.Comparison ? 180 : 235);
            // Menus may extend beyond the panel. Units and Σ prefer to open
            // upward, others downward; a menu that overflows the viewport flips
            // when the other side has more room, and pages the rows that do not fit.
            bool rightAligned = Kind == CanvasMenuKind.Units || grouping;
            float below = viewport.IsEmpty ? float.MaxValue : viewport.Bottom - 4 - (anchor.Bottom + 2);
            float above = viewport.IsEmpty ? float.MaxValue : anchor.Top - 3 - (viewport.Top + 4);
            float preferred = rightAligned ? above : below, other = rightAligned ? below : above;
            bool upward = rightAligned != (MenuHeight(Math.Min(Count, RowLimit)) > preferred && other > preferred);
            float height = MenuHeight(RowsFitting(upward ? above : below));
            float y = upward ? anchor.Top - height - 3 : anchor.Bottom + 2;
            if (rightAligned)
            {
                float right = Math.Min(anchor.Right, panel.Right - 14);
                right = Math.Max(panel.Left + 14 + width, right);
                Bounds = new RectangleF(right - width, y, width, height);
            }
            else Bounds = new RectangleF(Math.Max(panel.Left + 14, Math.Min(anchor.X, panel.Right - width - 14)), y, width, height);
            Offset = Math.Max(0, Math.Min(Math.Max(0, Count - Visible), Offset));
        }

        // Longer menus add a paging row, which Visible fills when only one choice remains.
        private float MenuHeight(int rows) => rows * 20 + (Count > rows ? 20 : 0);

        private int RowsFitting(float room)
        {
            int rows = Math.Min(Count, RowLimit);
            return MenuHeight(rows) <= room ? rows : Math.Max(1, Math.Min(rows, (int)(room / 20) - 1));
        }

        internal bool TrySelect(PointF point, out int index)
        {
            index = -1;
            if (!Bounds.Contains(point)) { Close(); return false; }
            if (!IsPaintedAt(point)) return false;
            int row = (int)((point.Y - Bounds.Y) / 20);
            if (Count > Visible && row >= Visible)
            {
                Offset = Math.Max(0, Math.Min(Count - Visible,
                    Offset + (point.X < Bounds.X + Bounds.Width / 2 ? -Visible : Visible)));
                HoveredIndex = -1;
                return false;
            }
            index = Offset + row;
            return index >= 0 && index < Count;
        }

        internal bool Hover(PointF point)
        {
            int row = (int)((point.Y - Bounds.Y) / 20);
            int index = IsPaintedAt(point) && row >= 0 && row < Visible ? Offset + row : -1;
            if (HoveredIndex == index) return false;
            HoveredIndex = index;
            return true;
        }

        internal bool IsPreviewPage => Kind == CanvasMenuKind.Preview || Kind == CanvasMenuKind.DotPlacement || Kind == CanvasMenuKind.ValuePalette ||
            Kind == CanvasMenuKind.DotSize || Kind == CanvasMenuKind.PreviewLimit || Kind == CanvasMenuKind.ShowValues || Kind == CanvasMenuKind.NoMatchStyle;

        internal string BranchPathAt(int index) => _filterSnapshot.Branches[BranchIndex(index)].Path;
        private int BranchIndex(int index) => _branchMatches == null ? index - FirstPath : _branchMatches[index - FirstPath];

        // Row 1 jumps to a typed path; later rows are branches with their item counts.
        internal string BranchLabel(int index)
        {
            if (index == 1) return _branchFilter.Length == 0 ? "Jump to exact path…" :
                "Jump to {" + Unbraced(_branchFilter) + "}  ·  " + (_branchMatches?.Length ?? 0).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " matching";
            var branch = _filterSnapshot.Branches[BranchIndex(index)];
            var path = branch.Path.Length <= 150 ? branch.Path : branch.Path.Substring(0, 149) + "…";
            return path + "   ·   " + branch.ItemCount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        }

        internal void SetBranchFilter(string filter)
        {
            if (Kind != CanvasMenuKind.Branch) return;
            _branchFilter = filter ?? string.Empty;
            string wanted = Unbraced(_branchFilter);
            _branchMatches = wanted.Length == 0 ? null : Enumerable.Range(0, _filterSnapshot.Branches.Count)
                .Where(i => Unbraced(_filterSnapshot.Branches[i].Path).IndexOf(wanted, StringComparison.Ordinal) >= 0).ToArray();
            Offset = 0;
            HoveredIndex = _branchMatches == null ? -1 : _branchMatches.Length > 0 ? FirstPath : 1;
            if (_branchMatches != null)
            {
                int exact = Array.FindIndex(_branchMatches, i => Unbraced(_filterSnapshot.Branches[i].Path) == wanted);
                if (exact >= 0) HoveredIndex = exact + FirstPath;
                Offset = Math.Max(0, HoveredIndex - Visible + 1);
            }
            InvalidatePaint();
        }

        private static string Unbraced(string path) => path.Replace("{", "").Replace("}", "").Replace(" ", "");

        // Keyboard and wheel navigation. The hovered row is the keyboard cursor.
        internal void MoveHover(int step, bool fromEdge = false)
        {
            if (Kind == CanvasMenuKind.None || Count == 0) return;
            int candidate = fromEdge || HoveredIndex < 0 ? (step > 0 ? -1 : 0) : HoveredIndex;
            for (int visited = 0; visited < Count; visited++)
            {
                candidate = (candidate + step + Count) % Count;
                if (Row(candidate).Enabled) { HoveredIndex = candidate; break; }
            }
            // A menu with every row disabled (a header sort for a removed column) has no cursor.
            if (HoveredIndex < 0) return;
            if (HoveredIndex < Offset) Offset = HoveredIndex;
            else if (HoveredIndex >= Offset + Visible) Offset = HoveredIndex - Visible + 1;
            InvalidatePaint();
        }

        internal bool Scroll(int rows)
        {
            int next = Math.Max(0, Math.Min(Math.Max(0, Count - Visible), Offset + rows));
            if (next == Offset) return false;
            Offset = next;
            HoveredIndex = -1;
            InvalidatePaint();
            return true;
        }
        internal static string SearchModeLabel(PanelSearchMode mode) =>
            SearchChoices.FirstOrDefault(choice => choice.Value == mode).Label ?? mode.ToString();
        internal static string PreviewLabel(PanelPreviewMode mode) =>
            PreviewScopes.FirstOrDefault(choice => choice.Value == mode).Label ?? mode.ToString();
        // The header chip is sized for "Preview: Selection"; its tooltip gives the full name.
        internal static string PreviewChipLabel(PanelPreviewMode mode) => mode == PanelPreviewMode.PassFail ? "Match" : PreviewLabel(mode);
        internal static bool IsComparisonMode(PanelSearchMode mode) =>
            mode == PanelSearchMode.Value || mode == PanelSearchMode.Length || mode == PanelSearchMode.Area ||
            mode == PanelSearchMode.Volume || mode == PanelSearchMode.ListLength ||
            mode == PanelSearchMode.X || mode == PanelSearchMode.Y || mode == PanelSearchMode.Z || PanelProperties.IsProperty(mode);
        internal static bool HasValueChoices(PanelSearchMode mode) =>
            mode == PanelSearchMode.Validity || PanelProperties.Kind(mode) == PanelPropertyKind.Boolean;
        // The search field's leading chip names the mode; the hint is only the query or a placeholder.
        internal static string SearchModeChip(PanelSearchMode mode) =>
            mode == PanelSearchMode.ListLength ? "List" : PanelProperties.IsProperty(mode) ? PanelProperties.Label(mode) : mode.ToString();
        internal static string SearchHint(PanelQueryOptions options) =>
            options.DisplayFilterValue || string.IsNullOrEmpty(options.Search) ?
                options.SearchMode == PanelSearchMode.Condition ? "C1 > F AND D < 10" : options.SearchMode == PanelSearchMode.Text ? "Search…" : options.SearchMode == PanelSearchMode.Regex ? "Pattern…" : "filter…" : options.Search;

        internal static string PropertyHelp(PanelSearchMode mode) => mode == PanelSearchMode.Validity
            ? "Each item is in exactly one state: Valid, Invalid, Unverified (could not be checked safely) or Null (empty item). Pick one to filter."
            : PanelProperties.Kind(mode) switch
        {
            PanelPropertyKind.Boolean => "Pick True or False to filter. Rows without this property are excluded.",
            PanelPropertyKind.Text => "Use = or != for exact, case-sensitive matches. Double quotes preserve leading/trailing spaces, and doubled quotes represent a quote. Rows without this property are excluded from comparisons.",
            PanelPropertyKind.DateTime => "Compare with >, >=, <, <=, = or !=, entered as yyyy-MM-dd or yyyy-MM-dd HH:mm:ss (fractional seconds allowed). Times compare as stored, without timezone conversion.",
            _ => "Compares the number as shown, after units and rounding, using >, >=, <, <=, = or !=. Counts and dimensionless values ignore units. Rows without this property are excluded."
        };

        // A value row is checked when the search is exactly "= value" in the mode the menu was opened for.
        internal static bool ComparisonSelected(PanelQueryOptions options, PanelSearchMode mode, string value)
        {
            if (options.DisplayFilterValue) return false;
            string comparison = ComparisonPrefix(options.Search);
            if (options.SearchMode != mode || comparison.Length > 0 && comparison != "=") return false;
            string search = options.Search.Trim();
            if (comparison.Length > 0) search = search.Substring(search.StartsWith("==", StringComparison.Ordinal) ? 2 : 1).Trim();
            if (mode == PanelSearchMode.Validity && search.Length >= 2 && search[0] == '"' && search[search.Length - 1] == '"')
                search = search.Substring(1, search.Length - 2);
            return string.Equals(search, value,
                PanelProperties.Kind(mode) == PanelPropertyKind.Boolean ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }

        private static string ComparisonPrefix(string search)
        {
            string value = (search ?? "").TrimStart();
            foreach (string comparison in new[] { ">=", "<=", "!=", "==", ">", "<", "=" })
                if (value.StartsWith(comparison, StringComparison.Ordinal)) return comparison == "==" ? "=" : comparison;
            return "";
        }

    }
}
