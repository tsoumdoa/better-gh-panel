using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using BetterGhPanel.Core;
using BetterGhPanel.UI;
using Grasshopper.GUI;

#pragma warning disable CA1416
namespace BetterGhPanel
{
    internal sealed partial class BetterPanelAttributes
    {
        private float _setCountWidth = 30;
        private PanelQueryResult? _setCountResult;
        // Painted count badges; they only carry a tooltip. A click selects the row.
        private readonly List<(RectangleF Bounds, int SourcePosition)> _setHits = new List<(RectangleF, int)>();

        private void SizeSetColumn(Graphics graphics, CanvasRowRenderer renderer, PanelQueryResult result)
        {
            if (ReferenceEquals(_setCountResult, result)) return;
            _setCountResult = result;
            int largest = 1;
            foreach (int position in result.RowPositions)
                if (result.SetOccurrencesAt(position) is PanelSetOccurrences occurrences && occurrences.Count > largest) largest = occurrences.Count;
            // Measure each completed result once, never the scrolling viewport.
            _setCountWidth = System.Math.Max(30, renderer.MeasureNumber(graphics, System.FormattableString.Invariant($"{largest:N0}")) + 22);
        }

        private void DrawSetCount(Graphics g, CanvasRowRenderer renderer, RectangleF bounds,
            int sourcePosition, Font small)
        {
            var occurrences = PanelOwner.Session.Result.SetOccurrencesAt(sourcePosition);
            if (occurrences == null) return;
            var countBounds = new RectangleF(bounds.Right - _setCountWidth, bounds.Y, _setCountWidth, bounds.Height);
            bool repeated = occurrences.Count > 1;
            DrawSetBadge(g, new RectangleF(countBounds.X + 2, bounds.Y + 1.5f, countBounds.Width - 4, bounds.Height - 3), repeated);
            renderer.DrawValue(g, System.FormattableString.Invariant($"{occurrences.Count:N0}"), small, repeated ? Accent : PanelTheme.Rgb(139, 148, 132),
                new RectangleF(countBounds.X + 6, bounds.Y, countBounds.Width - 22, bounds.Height), true);
            renderer.DrawCell(g, "×", small, repeated ? PanelTheme.Rgb(130, 149, 117) : PanelTheme.Rgb(161, 171, 153),
                new RectangleF(countBounds.Right - 14, bounds.Y, 8, bounds.Height));
            if (TargetPainted(g, countBounds) && !_setHits.Any(hit => hit.Bounds == countBounds && hit.SourcePosition == sourcePosition))
                _setHits.Add((countBounds, sourcePosition));
        }

        private static void DrawSetBadge(Graphics g, RectangleF bounds, bool repeated)
        {
            using var shape = TreeToolIcons.PillPath(bounds, 6);
            using var fill = new SolidBrush(repeated ? PanelTheme.Rgb(237, 243, 232) : PanelTheme.Rgb(250, 251, 249));
            using var border = new Pen(repeated ? PanelTheme.Rgb(210, 223, 203) : PanelTheme.Rgb(228, 233, 223));
            var state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(fill, shape);
                g.DrawPath(border, shape);
            }
            finally { g.Restore(state); }
        }

        private bool SetCountTooltip(PointF point, GH_TooltipDisplayEventArgs e)
        {
            // SetupTooltip has already returned for stale rows, and painted badges lie inside the list.
            foreach (var hit in _setHits)
            {
                if (!hit.Bounds.Contains(point)) continue;
                var occurrences = PanelOwner.Session.Result.SetOccurrencesAt(hit.SourcePosition)!;
                e.Title = "Occurrences of this value";
                e.Text = System.FormattableString.Invariant($"{occurrences.Count:N0} ") + (occurrences.Count == 1 ? "occurrence" : "occurrences") +
                    System.FormattableString.Invariant($" · {occurrences.BranchCount:N0} input ") + (occurrences.BranchCount == 1 ? "branch" : "branches") +
                    System.FormattableString.Invariant($". {occurrences.DuplicatesRemoved:N0} ") + (occurrences.DuplicatesRemoved == 1 ? "duplicate removed." : "duplicates removed.");
                e.Description = "Source occurrences after filters: " + CanvasStatistics.SourceStatuses(occurrences.SourceStatuses) +
                    ". Counts use displayed values after filters, units and decimals.";
                return true;
            }
            return false;
        }
    }
}
#pragma warning restore CA1416
