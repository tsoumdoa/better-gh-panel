using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using BetterGhPanel.Core;
using BetterGhPanel.Runtime;
using BetterGhPanel.UI;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;

#pragma warning disable CA1416
namespace BetterGhPanel
{
    internal sealed partial class BetterPanelAttributes
    {
        private const float MetricLaneWidth = 56, MetricUnitWidth = 40;
        private RectangleF _tableHeader, _horizontalTrack, _horizontalTrackHit, _headerMenuAnchor;
        private readonly List<RectangleF> _columnRects = new List<RectangleF>();
        private float _horizontalOffset, _horizontalMaximum, _frozenWidth;
        private Guid? _resizingColumn;
        private float _columnDragStart, _columnDragWidth, _columnPreviewWidth;
        private bool _horizontalDragging;
        private float _horizontalGrab;
        private int _activeTableColumn = -1;
        private Guid _headerSortColumn;
        // Widths belong to one input, view, grouping, stats source and set of titles. They only grow within it, so
        // sorting, filtering, searching and scrolling never make columns jump back and forth.
        private readonly Dictionary<Guid, float> _autoWidths = new Dictionary<Guid, float>();
        private (PanelSnapshot?, int, Guid?, Guid, string) _autoWidthKey;
        private float _headingWidth, _tableWidth;
        internal void ClearTableWidths() { _autoWidths.Clear(); _headingWidth = 0; _autoWidthKey = default; }

        // Up to 200 rows spread over the whole input, whatever the view shows of it.
        private static IEnumerable<int> WidthSample(int count) => Enumerable.Range(0, Math.Min(200, count))
            .Select(index => count <= 200 ? index : (int)((long)index * (count - 1) / 199));

        // PrepareTable measures the visible cells on every table paint. A width depends
        // only on the text, the font and the canvas scale and text hint, so paints that
        // show the same strings (hover, selection, scroll back) reuse the widths.
        private readonly Dictionary<(string Text, string Font, float Size, FontStyle Style, GraphicsUnit Unit), float> _tableTextWidths =
            new Dictionary<(string, string, float, FontStyle, GraphicsUnit), float>();
        private (SizeF Pixel, TextRenderingHint Hint) _tableTextScale;

        private float TableTextWidth(Graphics g, string text, Font font)
        {
            var key = (text, font.Name, font.Size, font.Style, font.Unit);
            if (_tableTextWidths.TryGetValue(key, out float width)) return width;
            if (_tableTextWidths.Count >= 4096) _tableTextWidths.Clear();
            return _tableTextWidths[key] = TightWidth(g, text, font);
        }
        private RectangleF HeaderTarget(int index, bool border)
        {
            // A column cut off at the panel's edge is resized from there.
            var area = ColumnArea(index, _tableHeader.Y, RowHeight);
            return border && !area.IsEmpty ? new RectangleF(area.Right - 4, area.Y, 8, area.Height) : area;
        }
        private bool HeaderTargetPainted(GH_Canvas canvas, int index, bool border = false) => index >= 0 && index < _columnRects.Count &&
            ReferenceEquals(_paintedCanvas, canvas) && RowsAreCurrent(PanelOwner.Session.Result) &&
            (border ? _paintedHeaderBorders : _paintedHeaders).TryGetValue(ColumnId(index), out var painted) && painted == HeaderTarget(index, border);

        private void FitTableOnPaint(GH_Canvas canvas, Graphics g, PanelQueryResult result, Font font)
        {
            if (_resizing || !PanelOwner.TableFitPending || !TableVisible || !PanelOwner.Session.HasCurrentResult ||
                !PanelOwner.TableSummariesCurrent) return;
            var options = PanelOwner.Session.Options;
            using var renderer = new CanvasRowRenderer(g, result.Snapshot.Rows.Count, options.SortMode != PanelSortMode.SourceOrder);
            if (PanelOwner.CreateSetTree) SizeSetColumn(g, renderer, result);
            PrepareTable(g, result, options, font, renderer);
            float before = _layout.Panel.Width;
            PanelOwner.FitTableWidth(_tableWidth + 36);
            Layout();
            // Grasshopper drew the wires first, to where the outputs were.
            if (_layout.Panel.Width != before) canvas.Invalidate();
            _preservePaintedTargets = false;
        }
        private string? SortedColumnName(PanelQueryOptions options) => options.SortColumn == Guid.Empty ? null :
            PanelOwner.TableColumns.Select((column, index) => (column, index)).Where(value => value.column.Input.InstanceGuid == options.SortColumn)
                .Select(value => PanelOwner.TableHeaderTitle(value.index + 1)).FirstOrDefault();
        private string SortChipLabel(PanelQueryOptions options) => options.SortMode == PanelSortMode.SourceOrder ? "Sort" :
            SortedColumnName(options) is string name ? name + (options.SortMode == PanelSortMode.ValueAscending ? " ▲" : " ▼") :
            options.SortMode == PanelSortMode.ValueAscending ? "Asc" : "Desc";
        private bool TableVisible => !_tableHeader.IsEmpty;
        internal bool EffectiveTableVisible => TableVisible && !PanelOwner.PanelMinimized && (_paintedCanvas?.Viewport.Zoom ?? 1f) >= 0.5f;

        private void LayoutTable()
        {
            _tableHeader = _horizontalTrack = _horizontalTrackHit = RectangleF.Empty;
            _columnRects.Clear();
            if (!PanelOwner.PanelSplit || _list.Height < 3 * RowHeight + 24) return;
            _tableHeader = new RectangleF(_list.X, _list.Y, _list.Width, RowHeight);
            _list = new RectangleF(_list.X, _list.Y + RowHeight, _list.Width, _list.Height - RowHeight);
            if (_horizontalMaximum > 0) _list.Height -= 8;
            LayoutHorizontalTrack();
            _track.Y = _trackHit.Y = _list.Y;
            _track.Height = _trackHit.Height = _list.Height;
        }

        private void DrawSplitActions(Graphics g, Font small, StringFormat trim)
        {
            if (_layout.Split.IsEmpty) return;
            bool available = PanelOwner.CanSplit || PanelOwner.PanelSplit;
            Control(g, _layout.Split, available ? "Table" : "", small, trim, PanelOwner.PanelSplit);
            if (!available) Text(g, "Table", small, PanelTheme.Disabled,
                new RectangleF(_layout.Split.X + 3, _layout.Split.Y, _layout.Split.Width - 6, _layout.Split.Height), trim);
        }

        private bool HandleSplitClick(GH_Canvas canvas, GH_CanvasMouseEvent e)
        {
            if (!_layout.Split.Contains(e.CanvasLocation)) return false;
            if (PanelOwner.CanSplit || PanelOwner.PanelSplit)
            {
                SuppressTrailingDoubleClick();
                PanelOwner.SetPanelSplit(!PanelOwner.PanelSplit);
                PerformLayout(); CanvasDoubleClickGuard.Start(canvas, e); canvas.Invalidate();
            }
            return true;
        }

        private Guid ColumnId(int index) => index == 0 ? PanelOwner.Params.Input[0].InstanceGuid : PanelOwner.TableColumns[index - 1].Input.InstanceGuid;
        private string SortArrow(int index)
        {
            var options = PanelOwner.Session.Options;
            return options.SortMode == PanelSortMode.SourceOrder || options.SortColumn != ColumnId(index) && (index > 0 || options.SortColumn != Guid.Empty) ? "" :
                options.SortMode == PanelSortMode.ValueAscending ? " ▲" : " ▼";
        }

        // Without D there is nothing to pair with yet, which is no error.
        private bool Mismatched(PanelTableColumn? column) => column != null && column.Pair == null && PanelOwner.InputBranchCount > 0;
        private static RectangleF SortButton(RectangleF header) =>
            new RectangleF(header.Right - 20, header.Y, 16, header.Height);

        private string ColumnTitle(int index) => ColumnTitle(index, SortArrow(index));
        private string ColumnTitle(int index, string arrow)
        {
            string title = PanelOwner.TableHeaderTitle(index);
            var target = PanelOwner.InputType(index == 0 ? Guid.Empty : ColumnId(index));
            if (target != PanelInputType.Automatic) title += " → " + target;
            var statsResult = DisplayResult;
            if (statsResult.BranchStats != null)
            {
                if (index == 0 ? statsResult.HasFormulaValues : PanelOwner.TableColumns[index - 1].Formula != null) title += " ƒ";
                if (statsResult.StatRows.Any(kind => kind != PanelStatKinds.Count))
                    title += (index == PanelOwner.StatsIndex(statsResult)) ? statsResult.StatHeaderSuffix :
                        statsResult.ColumnStatHeaderSuffixes.TryGetValue(index == 0 ? Guid.Empty : ColumnId(index), out var suffix) ? suffix : "";
                return title;
            }
            if (index > 0 && PanelOwner.TableColumns[index - 1].Formula != null) title += " ƒ";
            if (index == 0 && DataHasFormula()) title += " ƒ";
            string groupedMetric = index == 0 ? PanelOwner.PairedSetDHeaderSuffix(statsResult) : "";
            bool numeric = index > 0 && PanelOwner.TableColumns[index - 1].Snapshot?.TypeCounts.Keys.Any(type => type == "Number" || type == "Integer") == true;
            string units = index == 0 ? DataHeaderUnit() : PanelOwner.TableColumns[index - 1].HasGeometry
                ? PanelOwner.TableColumns[index - 1].HeaderUnit(PanelOwner.UnitConversion) : numeric ? PanelUnits.Symbol(PanelOwner.UnitConversion) : "";
            if (groupedMetric.Length > 0) title += groupedMetric;
            else if (index > 0 && PanelOwner.TableColumns[index - 1].HomogeneousMetric)
                title += PanelOwner.TableColumns[index - 1].HeaderSuffix(PanelOwner.UnitConversion);
            else if (units.Length > 0) title += " \u00b7 " + units;
            return title + arrow + (index > 0 && Mismatched(PanelOwner.TableColumns[index - 1]) ? " !" : "");
        }

        private bool DataHasFormula()
        {
            if (PanelOwner.Formula == null || DisplayListLengths) return false;
            // Use the opening rows for the whole edit so a draft cannot change
            // D's heading or width. Applicability is captured by the query pass.
            var result = _formulaOpeningResult ?? PanelOwner.Session.Result;
            return result.HasFormulaValues;
        }

        private string DataHeaderUnit()
        {
            var session = PanelOwner.Session;
            var result = session.Result;
            var options = session.Options;
            if (DisplayListLengths || PanelOwner.UnitConversion == PanelUnitConversion.None) return "";
            int first = ViewItemAtOrAfter(result, _offset);
            int end = Math.Min(result.RowPositions.Count, first + Math.Max(1, (int)(_list.Height / DataRowHeight)));
            for (int index = first; index < end; index++)
            {
                int position = result.RowPositions[index];
                var row = result.Snapshot.Rows[position];
                var geometry = session.GetGeometryDetails(result.Snapshot, position) ?? row.GeometryInfo;
                if (options.DisplaysDataFilterValue)
                {
                    var value = PanelFilterValue.OutputValue(result.Snapshot, row, options.SearchMode, geometry, PanelOwner.DecimalPlaces, PanelOwner.RoundUpFactor, PanelOwner.PresentedFormula);
                    if (value?.Kind == PanelPropertyKind.Number)
                    {
                        string symbol = PanelFilterValue.UnitSymbol(result.Snapshot, row, options.SearchMode, geometry);
                        if (symbol.Length > 0) return symbol;
                    }
                }
                else if (row.IsValid && !row.IsNull && row.NumericValue.HasValue) return PanelUnits.Symbol(PanelOwner.UnitConversion);
            }
            return "";
        }

        // Column titles sit over their values: at the right above numbers, at the left above text.
        private (float Left, float Right, bool Numeric) HeaderInsets(int index)
        {
            var result = DisplayResult;
            if (result.BranchStats != null) return (4, 9, index != 0 || !result.ColumnStats || result.ColumnBranchStats.ContainsKey(Guid.Empty));
            var options = PanelOwner.Session.Options;
            bool plain = result.DisplaySet == null && !DisplayListLengths;
            if (index == 0)
                return plain && (options.DisplaysDataFilterValue ? NumericMetric(options) : PanelTableText.NumericColumn(result.Snapshot))
                    ? (3, ShowDataTypes(result, options) ? TypeColumnWidth + CellGap : 12, true) : (3, 6, false);
            var column = PanelOwner.TableColumns[index - 1];
            return (6, 6, plain && !PanelOwner.ShowsPairedComparison(column) && (column.Numeric || column.HomogeneousMetric));
        }

        private static bool NumericMetric(PanelQueryOptions options) => !PanelProperties.IsProperty(options.SearchMode) ||
            PanelProperties.Kind(options.SearchMode) == PanelPropertyKind.Number;

        private void PrepareTable(Graphics g, PanelQueryResult result, PanelQueryOptions options, Font font, CanvasRowRenderer renderer)
        {
            float gutter = renderer.GutterWidth;
            PanelOwner.ResolveColumnWidths();
            var scale = (_targetClip.Pixel, g.TextRenderingHint);
            if (scale != _tableTextScale) { _tableTextWidths.Clear(); _tableTextScale = scale; }
            using var number = CanvasRowRenderer.MonospaceFont(11);
            using var pathFont = CanvasRowRenderer.MonospaceFont(10);
            using var smallFont = new Font(font.FontFamily, 10, FontStyle.Regular, GraphicsUnit.Pixel);
            float Measure(string value, bool numeric = false) => TableTextWidth(g, PanelOwner.Multiline ? Short(value, 256) : Short(value, 256).Replace('\r', ' ').Replace('\n', ' '), numeric ? number : font);
            float CellWidth(PanelTableColumn column, PanelRow row, string text)
            {
                string lane = column.MetricLane(row);
                return lane.Length > 0 && text.StartsWith(lane + " ", StringComparison.Ordinal)
                    ? MetricLaneWidth + Measure(text.Substring(lane.Length + 1).Split(' ')[0], true) + MetricUnitWidth + 6
                    : Measure(text, column.CellIsNumeric(row)) + column.CellPadding(row);
            }
            float BadgeWidth(string path, int column) => ColumnHeading(path, column) is PanelPairedData.PairHeading heading && heading.Unequal
                ? Measure(PanelTableText.LengthBadge(heading.Total, heading.DataTotal)) + 20 : 0;
            float DataWidth(int position)
            {
                var row = result.Snapshot.Rows[position];
                bool metric = options.DisplaysDataFilterValue || result.DisplaySet != null;
                bool showType = ShowDataTypes(result, options) && (metric || row.GeometryInfo == null || StockTypeLabels.SeparateLabel(row.TypeName));
                bool numeric = result.DisplaySet != null ? result.DisplaySet.Values[position].IsNumeric : metric ? NumericMetric(options) : row.NumericValue.HasValue;
                var statuses = CanvasStatistics.RowSourceStatuses(result, position);
                return Measure(PanelOwner.DisplayValue(result.Snapshot, row, position), numeric) +
                    (PanelOwner.CreateSetTree && result.DisplaySet?.IsPaired != true ? _setCountWidth : 0) + (showType ? TypeColumnWidth + CellGap : 12) + 6 +
                    (statuses.VerifiedInvalid > 0 || statuses.Unverified > 0 ? 12 : 0);
            }
            var widths = new float[PanelOwner.TableColumns.Count + 1];
            int view = result.ColumnStats ? 5 : result.BranchStats != null ? 1 : DisplayListLengths ? 2 : result.DisplaySet != null ? result.DisplaySet.IsPaired ? 4 : 3 :
                options.DisplayFilterValue ? (options.SearchPaired ? 200 : 100) + (int)options.SearchMode : 0;
            Guid? group = result.StatGroups != null || result.DisplaySet != null ? result.GroupColumn : (Guid?)null;
            var key = (result.Snapshot, view, group, result.StatsColumn,
                string.Join("\n", widths.Select((_, index) => PanelOwner.TableHeaderTitle(index))));
            if (_autoWidthKey != key)
            {
                ClearTableWidths();
                _autoWidthKey = key;
                if (view == 0 || view >= 100)
                {
                    foreach (int position in WidthSample(result.Snapshot.Rows.Count)) widths[0] = Math.Max(widths[0], DataWidth(position));
                    for (int index = 1; index < widths.Length; index++)
                    {
                        var column = PanelOwner.TableColumns[index - 1];
                        if (column.Snapshot == null) continue;
                        var mode = PanelOwner.ShowsPairedComparison(column) ? options.SearchMode : (PanelSearchMode?)null;
                        foreach (int item in WidthSample(column.Snapshot.Rows.Count))
                            if (!column.Measuring(item))
                                widths[index] = Math.Max(widths[index], CellWidth(column, column.Snapshot.Rows[item],
                                    column.ItemValue(item, PanelOwner.UnitConversion, PanelOwner.DecimalPlaces, PanelOwner.RoundUpFactor, mode)));
                        foreach (int branch in WidthSample(result.Snapshot.Branches.Count))
                            widths[index] = Math.Max(widths[index], BadgeWidth(result.Snapshot.Branches[branch].Path, index - 1));
                    }
                    // Branch headings share the frozen area with D: the longest path beside a filtered count.
                    if (result.Snapshot.Branches.Count > 0)
                    {
                        string most = System.FormattableString.Invariant($"{result.Snapshot.Branches.Max(branch => branch.ItemCount):N0}");
                        _headingWidth = TableTextWidth(g, new string('0', Math.Min(256, result.Snapshot.Branches.Max(branch => branch.Path.Length))), pathFont) +
                            TableTextWidth(g, most + "/" + most + " items", smallFont) + 24;
                    }
                }
            }
            using var headerFont = new Font(font, FontStyle.Bold);
            for (int index = 0; index < widths.Length; index++)
            {
                // Room for the sort arrow is always there.
                var (left, right, _) = HeaderInsets(index);
                widths[index] = Math.Max(Math.Max(PanelTableText.MinimumColumnWidth, widths[index]), TableTextWidth(g, ColumnTitle(index, ""), headerFont) + left + Math.Max(right, HeaderCanSort(index) ? 21 : 0) + 3);
            }
            if (result.BranchStats != null)
            {
                foreach (string path in result.StatPaths.Skip(_offset / (result.StatRows.Count + 1)).Take(16))
                    foreach (var kind in result.StatRows)
                    {
                        int primary = PanelOwner.StatsIndex(result);
                        widths[primary] = Math.Max(widths[primary], Measure(result.BranchStats[path].Format(kind, result.StatDecimals), true) + (primary == 0 ? 100 : 24));
                        if (result.ColumnBranchStats.TryGetValue(Guid.Empty, out var dataStats))
                            widths[0] = Math.Max(widths[0], Measure(dataStats[path].Format(kind, result.StatDecimals), true) + 100);
                        else if (primary != 0) widths[0] = Math.Max(widths[0], 72);
                        for (int column = 0; column < PanelOwner.TableColumns.Count; column++)
                            if (result.ColumnBranchStats.TryGetValue(PanelOwner.TableColumns[column].Input.InstanceGuid, out var branches))
                                widths[column + 1] = Math.Max(widths[column + 1], Measure(branches[path].Format(kind, result.StatDecimals), true) + 100);
                    }
            }
            else if (DisplayListLengths)
            {
                int end = Math.Min(result.BranchPaths.Count, _offset + (int)(_list.Height / RowHeight));
                for (int offset = _offset; offset < end; offset++)
                {
                    if (!new RectangleF(_list.X, _list.Y + (offset - _offset) * RowHeight, _list.Width, RowHeight).IntersectsWith(_renderVisibleRegion)) continue;
                    string path = result.BranchPaths[offset];
                    bool set = result.DisplaySet?.IsBranchSet == true;
                    string label = set ? result.DisplaySet!.BranchIndices[path] + " · " + path : path;
                    _headingWidth = Math.Max(_headingWidth, TableTextWidth(g, label, pathFont) + (set ? 128 : 88));
                    for (int index = 1; index < widths.Length; index++)
                    {
                        string text = PanelOwner.TableColumns[index - 1].BranchCell(result, path, PanelOwner.UnitConversion, PanelOwner.DecimalPlaces, PanelOwner.RoundUpFactor);
                        if (text != "measuring…") widths[index] = Math.Max(widths[index], Measure(text) + 16);
                    }
                }
            }
            else
            {
                // Measure only a viewport of rows, never offscreen tree values.
                float bottom = _list.Y;
                string? previousPath = null;
                for (int offset = _offset; offset < ViewCount(result); offset++)
                {
                    string path = ViewPath(result, offset);
                    ViewEntry(result, offset, out _, out string? empty, out _);
                    if (path != previousPath)
                    {
                        if (bottom + BranchHeight + (empty == null ? DataRowHeight : 0) > _list.Bottom) break;
                        if (new RectangleF(_list.X, bottom, _list.Width, BranchHeight).IntersectsWith(_renderVisibleRegion))
                            for (int column = 0; column < PanelOwner.TableColumns.Count; column++)
                                widths[column + 1] = Math.Max(widths[column + 1], BadgeWidth(path, column));
                        bottom += BranchHeight; previousPath = path;
                    }
                    if (empty != null) continue;
                    if (bottom + DataRowHeight > _list.Bottom) break;
                    var visibleRow = new RectangleF(_list.X, bottom, _list.Width, DataRowHeight);
                    bottom += DataRowHeight;
                    if (!visibleRow.IntersectsWith(_renderVisibleRegion)) continue;
                    ViewEntry(result, offset, out int item, out _, out int extra);
                    if (item < 0)
                    {
                        if (extra >= 0)
                        {
                            _headingWidth = Math.Max(_headingWidth, TableTextWidth(g, ExtraNote(result, extra), smallFont) + 16);
                            for (int column = 0; column < PanelOwner.TableColumns.Count; column++)
                            {
                                int cell = TableIndex(result).Entries[extra].Cells[column];
                                var source = PanelOwner.TableColumns[column];
                                if (cell >= 0 && source.Snapshot != null && !source.Measuring(cell))
                                    widths[column + 1] = Math.Max(widths[column + 1], CellWidth(source, source.Snapshot.Rows[cell], source.ItemValue(cell, PanelOwner.UnitConversion, PanelOwner.DecimalPlaces, PanelOwner.RoundUpFactor)));
                            }
                        }
                        continue;
                    }
                    int position = result.RowPositions[item];
                    widths[0] = Math.Max(widths[0], DataWidth(position));
                    for (int index = 1; index < widths.Length; index++)
                    {
                        var column = PanelOwner.TableColumns[index - 1];
                        var cell = result.DisplaySet == null ? column.Row(position) : null;
                        string text = ColumnCell(result, position, index - 1);
                        if (text == "measuring…") continue;
                        float badge = result.DisplaySet?.IsPaired == true && column.Input.InstanceGuid == result.GroupColumn ? _setCountWidth : 0;
                        widths[index] = Math.Max(widths[index], badge + (cell == null ? Measure(text) + column.CellPadding(cell) : CellWidth(column, cell, text)));
                    }
                }
            }
            for (int index = 0; index < widths.Length; index++)
            {
                var id = ColumnId(index);
                if (_autoWidths.TryGetValue(id, out float seen)) widths[index] = Math.Max(widths[index], seen);
                _autoWidths[id] = widths[index];
                widths[index] = _resizingColumn == id ? _columnPreviewWidth : PanelOwner.ColumnWidths.TryGetValue(id, out float width) ? width : Math.Min(PanelTableText.AutoColumnWidth, widths[index]);
            }
            bool manualD = _resizingColumn == ColumnId(0) || PanelOwner.ColumnWidths.ContainsKey(ColumnId(0));
            // Sorting widens the row numbers, so an automatic D keeps room for that too.
            _frozenWidth = manualD ? gutter + widths[0] : Math.Max(renderer.SortedGutterWidth + widths[0], _headingWidth);
            float others = widths.Skip(1).Sum();
            _tableWidth = _frozenWidth + others;
            _frozenWidth = Math.Min(_frozenWidth, manualD ? _list.Width - PanelTableText.MinimumColumnWidth : Math.Max(_list.Width * 0.45f, _list.Width - others));
            // Sideways scrolling rests on column edges, so the first scrolled column always shows from its start.
            float overhang = others - (_list.Width - _frozenWidth), edgeAt = 0, rest = 0;
            if (_resizingColumn.HasValue) overhang = Math.Max(overhang, _horizontalOffset); // The dragged border stays under the pointer.
            for (int index = 1; index < widths.Length - 1 && edgeAt < overhang; index++)
            {
                edgeAt += widths[index];
                if (Math.Abs(edgeAt - _horizontalOffset) < Math.Abs(rest - _horizontalOffset)) rest = edgeAt;
            }
            _horizontalMaximum = edgeAt;
            _horizontalOffset = rest;
            bool barReserved = !_horizontalTrack.IsEmpty;
            bool overflow = _horizontalMaximum > 0;
            if (barReserved != overflow)
            {
                _list.Height += overflow ? -8 : 8;
                _track.Height = _trackHit.Height = _list.Height;
            }
            LayoutHorizontalTrack();
            _columnRects.Clear();
            _columnRects.Add(new RectangleF(_list.X + gutter, _tableHeader.Y, _frozenWidth - gutter, RowHeight));
            float x = _list.X + _frozenWidth - _horizontalOffset;
            for (int index = 1; index < widths.Length; index++)
            { _columnRects.Add(new RectangleF(x, _tableHeader.Y, widths[index], RowHeight)); x += widths[index]; }
        }

        private string ColumnCell(PanelQueryResult result, int position, int column) =>
            PanelOwner.ResultColumnCell(PanelOwner.TableColumns[column], result, position);

        private RectangleF ColumnClip(int index, float y, float height) => index == 0 ?
            new RectangleF(_list.X, y, _frozenWidth, height) : new RectangleF(_list.X + _frozenWidth, y, Math.Max(0, _list.Width - _frozenWidth), height);

        // The part of a column that shows. Values end with an ellipsis at the panel's right edge,
        // and a last column with too little room for one stays blank.
        private RectangleF ColumnArea(int index, float y, float height)
        {
            if (index >= _columnRects.Count) return RectangleF.Empty;
            var column = _columnRects[index];
            var area = RectangleF.Intersect(new RectangleF(column.X, y, column.Width, height), ColumnClip(index, y, height));
            return index == 0 || area.Width >= Math.Min(PanelTableText.MinimumColumnWidth, column.Width) - 0.01f ? area : RectangleF.Empty;
        }

        private void PaintColumn(Graphics g, int index, float y, float height, Action<RectangleF> paint)
        {
            var bounds = ColumnArea(index, y, height);
            if (bounds.IsEmpty) return;
            var state = g.Save();
            g.SetClip(bounds, CombineMode.Intersect);
            paint(bounds);
            using (var pen = new Pen(PanelTheme.Rgb(224, 229, 222))) g.DrawLine(pen, bounds.Right - 0.5f, y, bounds.Right - 0.5f, y + height);
            g.Restore(state);
        }

        private void DrawTableHeader(Graphics g, Font font, StringFormat trim, float gutter)
        {
            Fill(g, PanelTheme.Rgb(242, 247, 241), _tableHeader);
            Text(g, "#", font, Muted, new RectangleF(_tableHeader.X + 4, _tableHeader.Y, gutter - 8, RowHeight), trim);
            using var bold = new Font(font, FontStyle.Bold);
            using var numbers = new StringFormat(Tight) { Alignment = StringAlignment.Far };
            var search = PanelOwner.Session.Options;
            for (int index = 0; index < _columnRects.Count; index++)
            {
                int columnIndex = index;
                PaintColumn(g, index, _tableHeader.Y, RowHeight, bounds =>
                {
                    var column = columnIndex == 0 ? null : PanelOwner.TableColumns[columnIndex - 1];
                    if (Mismatched(column)) Fill(g, PanelTheme.Rgb(255, 246, 222), bounds);
                    var (left, right, numeric) = HeaderInsets(columnIndex);
                    if (HeaderCanSort(columnIndex))
                    {
                        right = Math.Max(right, 21);
                        var button = SortButton(bounds);
                        string arrow = SortArrow(columnIndex);
                        float x = button.X + 8, y = button.Y + 8;
                        float direction = arrow == " ▲" ? -1 : 1;
                        g.FillPolygon(CanvasPaint.Brush(arrow.Length == 0 ? Muted : Accent), new[] {
                            new PointF(x - 4, y - 2 * direction), new PointF(x + 4, y - 2 * direction),
                            new PointF(x, y + 3 * direction) });
                    }
                    Text(g, ColumnTitle(columnIndex, ""), bold, column == null ? Accent : Mismatched(column) ? PanelTheme.PairingWarning : Ink,
                        new RectangleF(bounds.X + left, bounds.Y, Math.Max(0, bounds.Width - left - right), bounds.Height), numeric ? numbers : Tight);
                    bool targeted = search.SearchMode == PanelSearchMode.Condition
                        ? search.ConditionUses(column?.Symbol ?? "D")
                        : search.SearchPaired ? column == PanelOwner.SearchTarget && column?.Pair != null : columnIndex == 0;
                    if (targeted && (!string.IsNullOrEmpty(search.Search) || search.DisplayFilterValue))
                        using (var underline = new Pen(Accent, 1.5f))
                            g.DrawLine(underline, bounds.X, bounds.Bottom - 2, bounds.Right, bounds.Bottom - 2);
                });
                var target = HeaderTarget(index, false);
                if (target.Width > 0 && TargetPainted(g, target)) _paintedHeaders[ColumnId(index)] = target;
                var border = HeaderTarget(index, true);
                if (border.Width > 0 && TargetPainted(g, border)) _paintedHeaderBorders[ColumnId(index)] = border;
            }
            using var line = new Pen(PanelTheme.Rgb(193, 205, 191));
            g.DrawLine(line, _tableHeader.X, _tableHeader.Bottom - 1, _tableHeader.Right, _tableHeader.Bottom - 1);
        }

        private void DrawTableCell(Graphics g, CanvasRowRenderer renderer, PanelRow? row, string value, RectangleF bounds, Font font, Font small, bool muted = false, bool showType = false, string note = "", bool numeric = false, string metricLane = "")
        {
            if (note.Length > 0)
            {
                float noteWidth = Math.Min(bounds.Width * 0.65f, TightWidth(g, note, small) + 12);
                DrawTableCell(g, renderer, row, value, new RectangleF(bounds.X, bounds.Y, bounds.Width - noteWidth, bounds.Height), font, small, muted, showType, numeric: numeric);
                renderer.DrawCell(g, note, small, Muted, new RectangleF(bounds.Right - noteWidth, bounds.Y, noteWidth - 6, bounds.Height));
                return;
            }
            showType = showType && row != null;
            float marker = 0;
            if (row?.Validity == PanelValidity.VerifiedInvalid || row?.Validity == PanelValidity.Unverified)
            {
                bool invalid = row.Validity == PanelValidity.VerifiedInvalid;
                float badgeX = numeric && row.GeometryInfo != null
                    ? Math.Max(bounds.X + 10, bounds.Right - 14 - renderer.MeasureNumber(g, value)) : bounds.X + 10;
                DrawStatusBadge(g, new PointF(badgeX, bounds.Y + RowHeight / 2), invalid ? "!" : "?",
                    invalid ? PanelTheme.Warning : PanelTheme.Unverified, small);
                marker = 12;
            }
            if (metricLane.Length > 0 && value.StartsWith(metricLane + " ", StringComparison.Ordinal))
            {
                string metric = value.Substring(metricLane.Length + 1);
                int unitAt = metric.LastIndexOf(' ');
                string number = unitAt < 0 ? metric : metric.Substring(0, unitAt);
                string unit = unitAt < 0 ? "" : metric.Substring(unitAt + 1);
                if (bounds.Width >= MetricLaneWidth + renderer.MeasureNumber(g, number) + MetricUnitWidth + 6 &&
                    renderer.MeasureNumber(g, unit) <= MetricUnitWidth - 6)
                {
                    renderer.DrawCell(g, metricLane, small, Muted, new RectangleF(bounds.X + 6, bounds.Y, Math.Max(0, Math.Min(MetricLaneWidth - 6, bounds.Width - 12)), bounds.Height));
                    renderer.DrawValue(g, number, font, muted ? Muted : Ink,
                        new RectangleF(bounds.X + MetricLaneWidth, bounds.Y, Math.Max(0, bounds.Width - MetricLaneWidth - MetricUnitWidth - 6), bounds.Height), true);
                    renderer.DrawNumber(g, unit, muted ? Muted : Ink,
                        new RectangleF(bounds.Right - MetricUnitWidth, bounds.Y, MetricUnitWidth - 6, bounds.Height), rightAligned: false);
                    return;
                }
            }
            float typeWidth = showType ? Math.Min(44, Math.Max(0, bounds.Width - 12)) : 0;
            renderer.DrawValue(g, PanelValuePresentation.Visualize(value), font, muted ? Muted : Ink,
                new RectangleF(bounds.X + 6 + marker, bounds.Y, Math.Max(0, bounds.Width - typeWidth - 12 - marker), bounds.Height), numeric);
            if (typeWidth > 0) renderer.DrawCell(g, CanvasMenu.ShortTypeName(row!.TypeName), small, Muted,
                new RectangleF(bounds.Right - typeWidth - 4, bounds.Y, typeWidth - 4, bounds.Height), true);
        }

        private void DrawTableCells(Graphics g, CanvasRowRenderer renderer, PanelQueryResult result, int position, int offset, RectangleF bounds, Font font, Font small)
        {
            for (int index = 0; index < PanelOwner.TableColumns.Count; index++)
            {
                int columnIndex = index;
                var column = PanelOwner.TableColumns[index];
                PaintColumn(g, index + 1, bounds.Y, bounds.Height, cell =>
                {
                    var row = column.Row(position);
                    if (result.DisplaySet?.IsPaired == true && column.Input.InstanceGuid == result.GroupColumn)
                    {
                        var key = result.DisplaySet.Values[position];
                        DrawTableCell(g, renderer, null, key.Text, new RectangleF(cell.X, cell.Y, Math.Max(0, cell.Width - _setCountWidth), cell.Height),
                            font, small, numeric: key.IsNumeric, muted: key.Unavailable);
                        DrawSetCount(g, renderer, cell, position, small);
                    }
                    else if (row == null && result.DisplaySet == null)
                    {
                        bool firstMissing = offset == _offset;
                        if (!firstMissing && offset > 0)
                        {
                            ViewEntry(result, offset - 1, out int previous, out _, out _);
                            firstMissing = previous < 0 || result.Snapshot.Rows[result.RowPositions[previous]].Path != result.Snapshot.Rows[position].Path || column.Row(result.RowPositions[previous]) != null;
                        }
                        float typeWidth = !column.HomogeneousMetric && column.ShowCellTypes ? Math.Min(44, Math.Max(0, cell.Width - 12)) : 0;
                        if (column.Pair != null && firstMissing) renderer.DrawCell(g, "—", small, Muted,
                            new RectangleF(cell.X + 6, cell.Y, Math.Max(0, cell.Width - 12 - typeWidth), DataRowHeight), column.Numeric || column.HomogeneousMetric);
                    }
                    else if (row != null && PanelOwner.ShowsPairedComparison(column))
                        DrawTableCell(g, renderer, row, ColumnCell(result, position, columnIndex), cell, font, small);
                    else if (column.Pair != null && column.Snapshot != null) DrawTableCell(g, renderer, result.DisplaySet == null ? row : null, ColumnCell(result, position, columnIndex), cell, font, small,
                        showType: result.DisplaySet == null && column.CellShowsType(row), numeric: result.DisplaySet == null && column.CellIsNumeric(row),
                        metricLane: result.DisplaySet == null ? column.MetricLane(row) : "",
                        muted: result.DisplaySet == null && column.HomogeneousMetric && row?.GeometryInfo == null);
                });
            }
        }

        private string ExtraNote(PanelQueryResult result, int offset)
        {
            var entry = TableIndex(result).Entries[offset];
            var notes = new List<string>();
            for (int index = 0; index < entry.Cells.Count; index++)
            {
                int item = entry.Cells[index];
                var column = PanelOwner.TableColumns[index];
                if (item < 0 || column.Pair == null) continue;
                bool first = offset == 0 || !TableIndex(result).Entries[offset - 1].Extra || TableIndex(result).Entries[offset - 1].Cells[index] < 0 ||
                    !ReferenceEquals(column.Pair.PairAtPaired(item), column.Pair.PairAtPaired(TableIndex(result).Entries[offset - 1].Cells[index]));
                if (first) notes.Add(PanelOwner.TableHeaderTitle(index + 1));
            }
            return notes.Count > 0 ? "only in " + string.Join(", ", notes) : "";
        }

        private void DrawTableExtra(Graphics g, CanvasRowRenderer renderer, PanelQueryResult result, int offset, RectangleF bounds, Font font, Font small)
        {
            var entry = TableIndex(result).Entries[offset];
            for (int index = 0; index < entry.Cells.Count; index++)
            {
                int item = entry.Cells[index];
                var column = PanelOwner.TableColumns[index];
                PaintColumn(g, index + 1, bounds.Y, bounds.Height, cell =>
                {
                    if (item < 0 || column.Snapshot == null || column.Pair == null) return;
                    string value = column.ItemValue(item, PanelOwner.UnitConversion, PanelOwner.DecimalPlaces, PanelOwner.RoundUpFactor);
                    DrawTableCell(g, renderer, column.Snapshot.Rows[item], value, cell, font, small, muted: true, showType: column.CellShowsType(column.Snapshot.Rows[item]), numeric: column.CellIsNumeric(column.Snapshot.Rows[item]), metricLane: column.MetricLane(column.Snapshot.Rows[item]));
                });
            }
            string note = ExtraNote(result, offset);
            var state = g.Save();
            g.SetClip(new RectangleF(bounds.X, bounds.Y, _frozenWidth, bounds.Height), CombineMode.Intersect);
            renderer.DrawCell(g, note, small, Muted, new RectangleF(bounds.X + 6, bounds.Y, Math.Max(0, _frozenWidth - 12), bounds.Height));
            g.Restore(state);
        }

        private PanelPairedData.PairHeading? ColumnHeading(string path, int column) =>
            PanelOwner.TableColumns[column].Pair?.Heading(path, PanelPairedData.EmptyPartnersInScope(PanelOwner.Session.Options));
        private string? ColumnLengthWarning(string path, int column) => ColumnHeading(path, column) is PanelPairedData.PairHeading heading && heading.Unequal
            ? PanelOwner.TableHeaderTitle(column + 1) + " has " + heading.Total + " items; " + PanelOwner.TableHeaderTitle(0) + " has " + heading.DataTotal + "." : null;
        private string[] LengthWarnings(string path) => Enumerable.Range(0, PanelOwner.TableColumns.Count)
            .Select(column => ColumnLengthWarning(path, column)).Where(value => value != null).Cast<string>().ToArray();

        private void DrawTableBadge(Graphics g, string path, RectangleF bounds, Font small, StringFormat trim)
        {
            using var untrimmed = (StringFormat)trim.Clone();
            untrimmed.Trimming = StringTrimming.None;
            for (int column = 0; column < PanelOwner.TableColumns.Count; column++)
            {
                if (!(ColumnHeading(path, column) is PanelPairedData.PairHeading heading) || !heading.Unequal) continue;
                string text = PanelTableText.LengthBadge(heading.Total, heading.DataTotal);
                float width = TightWidth(g, text, small) + 10;
                PaintColumn(g, column + 1, bounds.Y, bounds.Height, cell =>
                {
                    var badge = new RectangleF(cell.X + 6, bounds.Y + 1, width, bounds.Height - 2);
                    g.DrawRectangle(CanvasPaint.Pen(PanelTheme.PairingWarning, 0.75f), badge.X, badge.Y, badge.Width, badge.Height);
                    Text(g, text, small, PanelTheme.PairingWarning, new RectangleF(badge.X + 4, badge.Y, badge.Width - 8, badge.Height), untrimmed);
                });
            }
        }

        private void RenderTableRows(Graphics g, PanelQueryResult result, RectangleF visibleRegion, Font font, Font small, Font mono, StringFormat trim)
        {
            var options = PanelOwner.Session.Options;
            bool sorted = options.SortMode != PanelSortMode.SourceOrder;
            using var renderer = new CanvasRowRenderer(g, result.Snapshot.Rows.Count, sorted);
            if (PanelOwner.CreateSetTree) SizeSetColumn(g, renderer, result);
            PrepareTable(g, result, options, font, renderer);
            DrawTableHeader(g, font, trim, renderer.GutterWidth);
            StartTextLayout(result);
            float y = _list.Y;
            string? previous = null;
            var measurements = new List<int>();
            var extras = new List<int>();
            var clip = g.Save();
            g.SetClip(_list, CombineMode.Intersect);
            for (int offset = _offset; offset < ViewCount(result); offset++)
            {
                ViewEntry(result, offset, out int item, out string? empty, out int extra);
                string path = ViewPath(result, offset);
                var bounds = new RectangleF(_list.X, y, _list.Width, RowHeight);
                if (PanelOwner.Multiline && empty == null)
                {
                    bounds.Height = renderer.MeasureRow(g, _list.Height - BranchHeight, offset == _offset ? _textPage : 0, () =>
                    {
                        if (extra >= 0) DrawTableExtra(g, renderer, result, offset, bounds, font, small);
                        else
                        {
                            int position = result.RowPositions[item];
                            DrawDataCell(g, renderer, result, options, position, new RectangleF(bounds.X, y, _frozenWidth, RowHeight),
                                renderer.GutterWidth, PanelOwner.CreateSetTree && result.DisplaySet?.IsPaired != true ? _setCountWidth : 0,
                                font, small, mono);
                            DrawTableCells(g, renderer, result, position, offset, bounds, font, small);
                        }
                    });
                    if (offset == _offset) _moreText = renderer.HasMore;
                }
                if (path != previous)
                {
                    if (y + BranchHeight + (empty == null ? bounds.Height : 0) > _list.Bottom) break;
                    var heading = new RectangleF(_list.X, y, _list.Width, BranchHeight);
                    Fill(g, PanelTheme.Rgb(236, 241, 235), heading);
                    string count = CanvasStatistics.BranchCount(result, path);
                    float countWidth = TightWidth(g, count, small) + 6;
                    // The whole path comes first; its tooltip still has a count that does not fit.
                    if (TightWidth(g, path, mono) + 4 + countWidth + 12 > _frozenWidth) countWidth = 0;
                    var label = new RectangleF(heading.X + 6, y, Math.Max(0, _frozenWidth - countWidth - 12), BranchHeight);
                    Text(g, path, mono, Accent, label, trim);
                    if (countWidth > 0) Text(g, count, small, Muted, new RectangleF(label.Right, y, countWidth, BranchHeight), trim);
                    DrawBranchExtras(g, result, heading, path, mono, small, trim, labelBounds: label);
                    DrawTableBadge(g, path, heading, small, trim);
                    y += BranchHeight; previous = path;
                }
                if (empty != null) { _shown++; continue; }
                if (y + bounds.Height > _list.Bottom) break;
                bounds.Y = y;
                if (extra >= 0)
                {
                    Fill(g, PanelTheme.Background, bounds);
                    DrawTableExtra(g, renderer, result, offset, bounds, font, small);
                    if (TargetPainted(g, bounds) && !_extraHits.Contains(bounds)) _extraHits.Add(bounds);
                    if (bounds.IntersectsWith(visibleRegion)) extras.Add(offset);
                }
                else
                {
                    int position = result.RowPositions[item];
                    var row = result.Snapshot.Rows[position];
                    bool selected = _selection.Contains(position);
                    Fill(g, selected ? PanelTheme.Rgb(216, 232, 219) : (_shown & 1) == 0 ? PanelTheme.Background : PanelTheme.Rgb(247, 249, 246), bounds);
                    renderer.DrawAddress(g, new RectangleF(bounds.X, y, _frozenWidth, bounds.Height), item + 1, RowAddress(result, position), sorted, selected);
                    if (selected) Fill(g, Accent, new RectangleF(bounds.X, y, 2, bounds.Height));
                    var frozen = new RectangleF(bounds.X, y, _frozenWidth, bounds.Height);
                    var dataClip = g.Save(); g.SetClip(frozen, CombineMode.Intersect);
                    DrawDataCell(g, renderer, result, options, position, frozen, renderer.GutterWidth,
                        PanelOwner.CreateSetTree && result.DisplaySet?.IsPaired != true ? _setCountWidth : 0, font, small, mono);
                    g.Restore(dataClip);
                    g.DrawLine(CanvasPaint.Pen(PanelTheme.Rgb(224, 229, 222)), frozen.Right - 0.5f, y, frozen.Right - 0.5f, y + bounds.Height);
                    DrawTableCells(g, renderer, result, position, offset, bounds, font, small);
                    if (TargetPainted(g, bounds) && !_rowHits.Any(hit => hit.Bounds == bounds && hit.SourcePosition == position)) _rowHits.Add(new RowHit(bounds, position, item + 1));
                    if (bounds.IntersectsWith(visibleRegion))
                    {
                        if (result.DisplaySet?.IsPaired == true) measurements.AddRange(result.DisplaySet.Members[position].Take(4));
                        else measurements.Add(position);
                    }
                    if (_firstShownItem < 0) _firstShownItem = item;
                    _lastShownItem = item;
                }
                _shown++; y += bounds.Height;
            }
            g.Restore(clip);
            DrawFrozenEdge(g, y);
            RequestVisibleTableGeometry(result, measurements, extras, Array.Empty<string>());
            DrawScrollbars(g);
        }

        private void RequestVisibleTableGeometry(PanelQueryResult result, IReadOnlyList<int> data,
            IReadOnlyList<int> extras, IReadOnlyList<string> branches)
        {
            var requests = new List<int[]>();
            for (int index = 0; index < PanelOwner.TableColumns.Count; index++)
            {
                var column = PanelOwner.TableColumns[index];
                if (!ColumnArea(index + 1, _list.Y, _list.Height).IntersectsWith(_renderVisibleRegion)) { requests.Add(Array.Empty<int>()); continue; }
                var items = data.SelectMany(position => column.CellItems(result, position))
                    .Concat(branches.SelectMany(path => column.BranchItems(result, path)))
                    .Concat(extras.Select(offset => TableIndex(result).Entries[offset].Cells[index]).Where(item => item >= 0));
                requests.Add(items.Distinct().ToArray());
            }
            PanelOwner.Session.RequestTableMeasurements(result.Snapshot, data, requests);
        }

        private RectangleF HorizontalThumb()
        {
            float width = Math.Max(20, _horizontalTrack.Width * _horizontalTrack.Width / (_horizontalTrack.Width + _horizontalMaximum));
            return new RectangleF(_horizontalTrack.X + (_horizontalTrack.Width - width) * _horizontalOffset / Math.Max(1, _horizontalMaximum), _horizontalTrack.Y, width, _horizontalTrack.Height);
        }
        private void ScrollHorizontal(GH_Canvas canvas, float value)
        { _horizontalOffset = Math.Max(0, Math.Min(_horizontalMaximum, value)); ClearHover(); InvalidatePaintedHits(); canvas.Invalidate(); }

        private void ScrollColumns(GH_Canvas canvas, int step)
        {
            if (step == 0 || _columnRects.Count < 2) return;
            int first = _columnRects.FindIndex(1, column => column.X - _columnRects[1].X >= _horizontalOffset - 0.5f);
            int next = Math.Max(1, Math.Min(_columnRects.Count - 1, (first < 0 ? 1 : first) + step));
            ScrollHorizontal(canvas, _columnRects[next].X - _columnRects[1].X);
        }

        private void LayoutHorizontalTrack()
        {
            _horizontalTrack = _horizontalTrackHit = RectangleF.Empty;
            if (_horizontalMaximum <= 0 || !TableVisible) return;
            _horizontalTrack = new RectangleF(_list.X + _frozenWidth, _list.Bottom + 2, Math.Max(0, _list.Width - _frozenWidth), 4);
            _horizontalTrackHit = new RectangleF(_horizontalTrack.X, _list.Bottom, _horizontalTrack.Width, 10);
        }
        private void DrawFrozenEdge(Graphics g, float bottom)
        {
            float height = Math.Min(_list.Bottom, bottom) - _list.Y;
            if (height <= 0) return;
            float edge = _list.X + _frozenWidth;
            if (_horizontalOffset > 0)
                using (var shadow = new LinearGradientBrush(new RectangleF(edge, _list.Y, 2, height),
                    PanelTheme.Rgb(60, 80, 90, 75), Color.Transparent, LinearGradientMode.Horizontal))
                    g.FillRectangle(shadow, edge, _list.Y, 2, height);
            using var line = new Pen(PanelTheme.Rgb(193, 205, 191));
            g.DrawLine(line, edge, _list.Y, edge, _list.Y + height);
        }
        private IEnumerable<RectangleF> HeaderHoverRects()
        {
            for (int index = 0; index < _columnRects.Count; index++)
            {
                if (_paintedCanvas == null || !HeaderTargetPainted(_paintedCanvas, index)) continue;
                var rect = ColumnArea(index, _tableHeader.Y, RowHeight);
                rect.X += 4; rect.Width = Math.Max(0, rect.Width - 8);
                yield return rect;
            }
        }
        private int HeaderColumnAt(PointF point, bool border = false)
        {
            if (!TableVisible || !_tableHeader.Contains(point)) return -1;
            if (border)
            {
                int nearest = -1; float distance = 4.01f;
                for (int index = 0; index < _columnRects.Count; index++)
                {
                    var area = ColumnArea(index, _tableHeader.Y, RowHeight);
                    if (area.IsEmpty) continue;
                    float delta = Math.Abs(point.X - area.Right);
                    if (delta <= 4 && delta < distance) { nearest = index; distance = delta; }
                }
                return nearest;
            }
            for (int index = 0; index < _columnRects.Count; index++)
                if (ColumnArea(index, _tableHeader.Y, RowHeight).Contains(point)) return index;
            return -1;
        }
        internal float DColumnWidthLimit => Math.Max(PanelTableText.MinimumColumnWidth,
            (_list.Width > 0 ? _list.Width : PanelOwner.DisplayWidth - 33) - PanelTableText.MinimumColumnWidth -
            (_columnRects.Count > 0 ? _frozenWidth - _columnRects[0].Width : 24));
        private bool HeaderCanSort(int index) => !ShowingStats && (index == 0 || index > 0 && index <= PanelOwner.TableColumns.Count &&
            PanelOwner.TableColumns[index - 1].HasPairedItems);
        private bool HeaderSortEnabled
        {
            get
            {
                int index = _headerSortColumn == Guid.Empty ? 0 : -1;
                if (_headerSortColumn != Guid.Empty)
                    for (int column = 0; column < PanelOwner.TableColumns.Count; column++)
                        if (PanelOwner.TableColumns[column].Input.InstanceGuid == _headerSortColumn) { index = column + 1; break; }
                return _paintedCanvas != null && HeaderTargetPainted(_paintedCanvas, index) && HeaderCanSort(index);
            }
        }

        private string ColumnBranchCell(string path, int column) => PanelOwner.TableColumns[column].BranchCell(PanelOwner.Session.Result, path, PanelOwner.UnitConversion, PanelOwner.DecimalPlaces, PanelOwner.RoundUpFactor);

        // -1 is D, and NoColumn the blank strip beside the last column that shows.
        private const int NoColumn = -2;
        private int CellColumnAt(PointF point)
        {
            if (!TableVisible || point.X < _list.X + _frozenWidth) return -1;
            for (int index = 1; index < _columnRects.Count; index++)
                if (ColumnArea(index, point.Y, 1).Contains(point)) return index - 1;
            return NoColumn;
        }
        private GH_ObjectResponse? ClickTableHeader(GH_Canvas canvas, GH_CanvasMouseEvent e)
        {
            int border = HeaderColumnAt(e.CanvasLocation, true);
            int index = border >= 0 ? border : HeaderColumnAt(e.CanvasLocation);
            if (!HeaderTargetPainted(canvas, index, border >= 0)) return GH_ObjectResponse.Handled;
            if (border >= 0)
            {
                if (e.Clicks > 1) return GH_ObjectResponse.Handled;
                _resizingColumn = ColumnId(index); _columnDragStart = e.CanvasX;
                _columnDragWidth = _columnPreviewWidth = ColumnArea(index, _tableHeader.Y, RowHeight).Width;
                return GH_ObjectResponse.Capture;
            }
            if (!HeaderCanSort(index)) return GH_ObjectResponse.Handled;
            var options = PanelOwner.Session.Options;
            var id = index == 0 ? Guid.Empty : ColumnId(index);
            if (!SortButton(ColumnArea(index, _tableHeader.Y, RowHeight)).Contains(e.CanvasLocation) &&
                (System.Windows.Forms.Control.ModifierKeys & System.Windows.Forms.Keys.Shift) == 0)
            {
                SearchHeader(canvas, id);
                return GH_ObjectResponse.Handled;
            }
            var next = options.SortColumn != id || options.SortMode == PanelSortMode.SourceOrder ? PanelSortMode.ValueAscending :
                options.SortMode == PanelSortMode.ValueAscending ? PanelSortMode.ValueDescending : PanelSortMode.SourceOrder;
            PanelOwner.SetColumnSort(id, next); canvas.Invalidate(); return GH_ObjectResponse.Handled;
        }
        private void SearchHeader(GH_Canvas canvas, Guid id)
        {
            if (id == Guid.Empty)
            {
                SetSearchTarget(canvas, false, Guid.Empty, PanelOwner.Session.Snapshot);
                return;
            }
            var column = PanelOwner.TableColumns.FirstOrDefault(c => c.Input.InstanceGuid == id);
            if (column?.Pair == null) return;
            SetSearchTarget(canvas, true, column == PanelOwner.PairedColumn ? Guid.Empty : id, PanelOwner.ColumnSnapshot(column));
        }

        private bool HeaderContext(GH_Canvas canvas, GH_CanvasMouseEvent e)
        {
            int index = HeaderColumnAt(e.CanvasLocation);
            if (!HeaderTargetPainted(canvas, index)) return false;
            if (!HeaderCanSort(index)) return true;
            _headerSortColumn = index == 0 ? Guid.Empty : ColumnId(index);
            _headerMenuAnchor = ColumnArea(index, _tableHeader.Y, RowHeight);
            OpenMenu(CanvasMenuKind.HeaderSort, canvas);
            return true;
        }
        private void TooltipTableHeader(PointF point, GH_TooltipDisplayEventArgs e)
        {
            int index = HeaderColumnAt(point);
            if (_paintedCanvas == null || !HeaderTargetPainted(_paintedCanvas, index)) return;
            e.Title = ColumnTitle(index); e.Text = "";
            if (ShowingStats) { e.Description = "Stats stay in their fixed order. Sorting is disabled. Drag a border to resize."; return; }
            e.Description = "Click the title to search. Click the triangle or Shift-click to cycle sorting. Right-click for casting, math and sorting. Drag a border to resize or double-click it to auto-fit.";
            var target = PanelOwner.InputType(index == 0 ? Guid.Empty : ColumnId(index));
            if (target != PanelInputType.Automatic) e.Description += "\nCast to " + target;
            if (index > 0)
            {
                var column = PanelOwner.TableColumns[index - 1];
                if (!column.ShowCellTypes && column.Snapshot?.TypeCounts.Count == 1)
                    e.Text = column.Snapshot.TypeCounts.Keys.First();
                if (column.HomogeneousMetric) e.Text = column.MetricTooltip(PanelOwner.UnitConversion);
                if (!column.HasPairedItems) e.Description = column.Tree == null || column.Tree.DataCount == 0 ? PanelOwner.TableHeaderTitle(index) + " has no usable data. Sorting is unavailable." :
                    PanelOwner.TableHeaderTitle(index) + " has " + column.Tree.PathCount + " branches; " + PanelOwner.TableHeaderTitle(0) + " has " + PanelOwner.InputBranchCount + ". Sorting is unavailable.";
            }
            if (PanelOwner.HasHeaderTitle(index))
                e.Description += "\nInput: " + BetterPanelComponent.InputName(index == 0 ? PanelOwner.Params.Input[0] : PanelOwner.TableColumns[index - 1].Input);
        }
        private bool SplitTooltip(PointF point, GH_TooltipDisplayEventArgs e)
        {
            if (PanelOwner.PanelMinimized || !_layout.Split.Contains(point)) return false;
            e.Title = "Table"; e.Text = PanelOwner.PanelSplit ? "On" : "Off";
            e.Description = "Show the wired columns beside D. Hiding them keeps the wires.";
            return true;
        }
    }
}
#pragma warning restore CA1416
