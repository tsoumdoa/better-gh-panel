using System;
using System.Drawing;
using BetterGhPanel.Core;

namespace BetterGhPanel
{
    internal sealed partial class BetterPanelAttributes
    {
        // Fixed-control rectangles. Only ComputePanelLayout assigns them, once per layout.
        private sealed class PanelLayout
        {
            internal RectangleF Panel, Search, Filter, Type, Sort, Branch, Reset, Resize, Footer, Trim, Clean, Simplify, Flatten,
                Reverse, CreateSet, Units, OutLabel, OutItems, OutValues, Display, Preview, Move, BranchStats, SelectAll, Close,
                Restore, SearchClear, BranchClear, Split;
        }

        private PanelLayout _layout = new PanelLayout();
        // Measured at paint: the search mode chip and the Units label widths.
        private float _searchChipWidth = 38, _unitsWidth = 48, _sortChipWidth = 43;

        // Units may widen until the two-line footer status keeps room for a
        // "D: 1 filter ×" chip (59 units; 300-wide panels keep the 48 minimum).
        private float UnitsWidth(float panelWidth) => Math.Max(48, Math.Min(_unitsWidth, panelWidth - 263));

        // Computes the fixed-control layout and, in the original
        // calculation order, updates the list rectangle, _warningsHeight and
        // _singleLineFooter. This helper deliberately includes those layout side effects.
        private PanelLayout ComputePanelLayout()
        {
            if (PanelOwner.PanelMinimized)
            {
                var capsule = new RectangleF(Pivot.X, Pivot.Y, CanvasPanelSize.CapsuleWidth, CanvasPanelSize.CapsuleHeightForInputs(PanelOwner.Params.Input.Count));
                _list = _track = _trackHit = _tableHeader = _horizontalTrack = RectangleF.Empty;
                return new PanelLayout { Panel = capsule,
                    Restore = new RectangleF(capsule.Right - 36, capsule.Y + (capsule.Height - 22) / 2, 22, 22) };
            }
            var l = new PanelLayout();
            l.Panel = new RectangleF(Pivot.X,
                Pivot.Y + (PanelOwner.CanvasDisplay == CanvasPanelDisplay.Half ? PanelOwner.CanvasHeight / 4 : 0),
                PanelOwner.DisplayWidth, PanelOwner.DisplayHeight);
            float x = l.Panel.X + 4;
            // Narrow panels give up type and path width before the search field
            // drops below a readable query such as "Length > 800".
            float squeeze = Math.Max(0, Math.Min(34, 120 - (l.Panel.Width - 212)));
            float typeWidth = 76 - Math.Min(20, squeeze), branchWidth = 64 - Math.Max(0, squeeze - 20);
            l.Search = new RectangleF(x + 2, l.Panel.Y + 25, l.Panel.Width - 212 + squeeze - (_sortChipWidth - 43), 21);
            // The mode chip leads the field beyond the wire-grip strip and leaves
            // room for a short query; long property labels are ellipsized.
            l.Filter = new RectangleF(l.Panel.X + 14, l.Search.Y,
                Math.Min(_searchChipWidth, Math.Max(56, Math.Min(120, l.Search.Right - l.Panel.X - 64))), l.Search.Height);
            l.SearchClear = new RectangleF(l.Search.Right - 18, l.Search.Y, 16, l.Search.Height);
            l.Type = new RectangleF(l.Search.Right + 3, l.Search.Y, typeWidth, 21);
            l.Sort = new RectangleF(l.Type.Right + 3, l.Search.Y, _sortChipWidth, 21);
            l.Branch = new RectangleF(l.Sort.Right + 3, l.Search.Y, branchWidth, 21);
            l.BranchClear = new RectangleF(l.Branch.Right - 30, l.Branch.Y, 16, l.Branch.Height);
            l.Close = new RectangleF(l.Panel.Right - 34, l.Panel.Y + 2, 20, 18);
            l.Display = new RectangleF(l.Close.Left - 22, l.Close.Y, 20, 18);
            // Wide enough for "Preview: Selection" at the default font without trimming.
            l.Preview = new RectangleF(l.Display.Left - 122, l.Close.Y, 118, 18);
            l.Split = PanelOwner.PanelSplit || PanelOwner.TableInputPresent ? new RectangleF(l.Preview.Left - 42, l.Preview.Y, 38, 18) : RectangleF.Empty;
            l.Move = new RectangleF(l.Panel.X + 14, l.Panel.Y + 1, (l.Split.IsEmpty ? l.Preview.Left : l.Split.Left) - l.Panel.X - 18, 23);
            // Reserve the corner for resizing rather than overlaying footer controls.
            // Wide panels fit status, selection, tools and Units on one line.
            _singleLineFooter &= l.Panel.Width >= 500;
            float footerHeight = FormulaFooterHeight(_singleLineFooter ? 20 : 36);
            // The footer starts at the rows' inset so its clickable status stays clear of the grips.
            l.Footer = new RectangleF(l.Panel.X + 14, l.Panel.Bottom - footerHeight - 2, l.Panel.Width - 42, footerHeight);
            // Keep the existing footer controls fixed when the output switch appears.
            // Active Units widens leftward, shifting Reset and the tree tools with it.
            float unitsWidth = UnitsWidth(l.Panel.Width);
            l.Units = new RectangleF(l.Footer.Right - unitsWidth, l.Footer.Bottom - 20, unitsWidth, 20);
            // Reset all sits beside Units, clear of the tree tools.
            l.Reset = new RectangleF(l.Units.Left - 23, l.Units.Y, 20, l.Units.Height);
            float toolWidth = l.Panel.Width < 340 ? 18 : 20;
            l.Clean = new RectangleF(l.Reset.Left - (7 * toolWidth + 20), l.Units.Y, toolWidth, l.Units.Height);
            l.Simplify = new RectangleF(l.Clean.Right + 2, l.Clean.Y, toolWidth, 20);
            l.Trim = new RectangleF(l.Simplify.Right + 2, l.Clean.Y, toolWidth, 20);
            l.Flatten = new RectangleF(l.Trim.Right + 2, l.Trim.Y, toolWidth, 20);
            l.Reverse = new RectangleF(l.Flatten.Right + 2, l.Trim.Y, toolWidth, 20);
            l.CreateSet = new RectangleF(l.Reverse.Right + 2, l.Trim.Y, toolWidth, 20);
            l.BranchStats = new RectangleF(l.CreateSet.Right + 2, l.Trim.Y, toolWidth, 20);
            l.SelectAll = _singleLineFooter ? new RectangleF(l.Clean.Left - 62, l.Units.Y + 2, 58, 16) : new RectangleF(l.Footer.Right - 58, l.Footer.Y, 58, 16);
            if (ShowOutputControl)
            {
                float outputLeft = l.SelectAll.Left - 4 - OutputControlWidth;
                float outputTop = l.SelectAll.Y;
                l.OutLabel = new RectangleF(outputLeft, outputTop, 20, 16);
                l.OutItems = new RectangleF(l.OutLabel.Right, outputTop, 34, 16);
                l.OutValues = new RectangleF(l.OutItems.Right, outputTop, 38, 16);
            }
            _warningsHeight = WarningStripHeight(footerHeight, l.Panel);
            // Keep interactive content beyond native grip picking's 12-unit
            // radius on both edges, including rows and the scroll track.
            _list = new RectangleF(l.Panel.X + 14, l.Panel.Y + 52 + _warningsHeight, l.Panel.Width - 33, Math.Max(RowHeight, l.Panel.Height - 56 - footerHeight - _warningsHeight - (_formulaDraft != null ? 24 : 0)));
            _track = new RectangleF(l.Panel.Right - 18, _list.Y, 4, _list.Height);
            _trackHit = new RectangleF(l.Panel.Right - 21, _list.Y, 8, _list.Height);
            LayoutTable();
            l.Resize = new RectangleF(l.Panel.Right - 24, l.Panel.Bottom - 24, 24, 24);
            return l;
        }
    }
}
