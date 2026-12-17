using System.Drawing;
using BetterGhPanel.Core;
using BetterGhPanel.UI;

// Native Grasshopper supplies the drawing contract on Windows and Mac.
#pragma warning disable CA1416
namespace BetterGhPanel
{
    internal sealed partial class BetterPanelAttributes
    {
        private bool HasPairView => TableVisible && PanelOwner.Session.Result.TableIndex != null;
        private PanelTableIndex TableIndex(PanelQueryResult result) => result.TableIndex!;
        private (int Index, bool Sorted) RowAddress(PanelQueryResult result, int sourcePosition)
        {
            int index = result.DisplaySet?.MemberIndices.TryGetValue(sourcePosition, out int k) == true ? k : result.Snapshot.Rows[sourcePosition].OriginalIndex;
            return (index, PanelOwner.Session.Options.SortMode != PanelSortMode.SourceOrder);
        }
        private int ViewCount(PanelQueryResult result) => HasPairView ? TableIndex(result).Entries.Count : result.ViewIndex.Count;
        private void ViewEntry(PanelQueryResult result, int offset, out int item, out string? empty, out int extra)
        {
            extra = -1;
            if (!HasPairView) { result.ViewIndex.TryGet(offset, out item, out empty); return; }
            var entry = TableIndex(result).Entries[offset]; item = entry.Item; empty = entry.Empty; extra = entry.Extra ? offset : -1;
        }
        private int ViewOffset(PanelQueryResult result, int item) => HasPairView ? TableIndex(result).OffsetOfItem(item) : result.ViewIndex.OffsetOfItem(item);
        private int ViewItemAtOrAfter(PanelQueryResult result, int offset) => HasPairView ? TableIndex(result).ItemAtOrAfter(offset) : result.ViewIndex.ItemAtOrAfter(offset);
        private string ViewPath(PanelQueryResult result, int offset)
        {
            if (HasPairView) return TableIndex(result).Entries[offset].Path;
            result.ViewIndex.TryGet(offset, out int item, out string? empty);
            return empty ?? result.Snapshot.Rows[result.RowPositions[item]].Path;
        }
        private void DrawBranchExtras(Graphics graphics, PanelQueryResult result, RectangleF bounds, string path,
            Font mono, Font small, StringFormat trim, string? countText = null,
            string? label = null, RectangleF labelBounds = default)
        {
            float countWidth = countText == null ? 96 : System.Math.Min(bounds.Width / 2, graphics.MeasureString(countText, small).Width + 6);
            if (labelBounds.IsEmpty) labelBounds = new RectangleF(bounds.X + 6, bounds.Y, bounds.Width - countWidth - 36, bounds.Height);
            float labelWidth = graphics.MeasureString(label ?? path, mono, int.MaxValue, trim).Width;
            float x = labelBounds.X + labelWidth + 2;
            var copy = _hoverBounds == bounds && x + 17 <= labelBounds.Right
                ? new RectangleF(x, bounds.Y, 17, bounds.Height) : RectangleF.Empty;
            if (!copy.IsEmpty && TargetPainted(graphics, copy))
            {
                using var pen = new Pen(Accent, 1);
                using var back = TreeToolIcons.PillPath(new RectangleF(x + 5, bounds.Y + 3, 8, 8), 2);
                using var front = TreeToolIcons.PillPath(new RectangleF(x + 2, bounds.Y + 6, 8, 8), 2);
                graphics.DrawPath(pen, back);
                using var brush = new SolidBrush(PanelTheme.Rgb(236, 241, 235));
                graphics.FillPath(brush, front); graphics.DrawPath(pen, front);
            }
            else copy = RectangleF.Empty;
            if (countText != null && result.Warnings.IsOutlier(result.Snapshot, path))
                Text(graphics, countText, small, PanelTheme.Warning, new RectangleF(bounds.Right - countWidth - 6, bounds.Y, countWidth, bounds.Height), trim);
            if (TargetPainted(graphics, bounds)) AddBranchHit(bounds, path, copy);
        }

    }
}
