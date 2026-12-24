using System;
using System.Drawing;
using BetterGhPanel.Core;
using BetterGhPanel.UI;
using Grasshopper.GUI.Canvas;

#pragma warning disable CA1416
namespace BetterGhPanel
{
    internal sealed partial class BetterPanelAttributes
    {
        private string SearchLabel => PanelOwner.Session.Options.SearchColumn == Guid.Empty ? "F" :
            PanelOwner.SearchTarget is { } column ? PanelOwner.HeaderTitleForInput(column.Input) : "?";

        private string SearchChip(PanelQueryOptions options) =>
            (options.SearchPaired ? SearchLabel + " · " : "") + CanvasMenu.SearchModeChip(options.SearchMode);

        private RectangleF SearchTargetButton(RectangleF row, bool paired)
        {
            float width = Math.Max(0, (row.Width - 68) / 2);
            return new RectangleF(row.X + 62 + (paired ? width + 2 : 0), row.Y + 2, width, row.Height - 4);
        }

        private void DrawSearchTarget(Graphics g, RectangleF row, Font font, StringFormat trim, bool searchPaired)
        {
            Text(g, "Search in", font, Muted, new RectangleF(row.X + 6, row.Y, 54, row.Height), trim);
            for (int i = 0; i <= 1; i++)
            {
                bool paired = i == 1, enabled = !paired || PanelOwner.PairedUnavailableReason == null;
                var button = SearchTargetButton(row, paired);
                var title = PanelOwner.HeaderTitleForInput(PanelOwner.Params.Input[i]);
                string port = paired ? "F" : "D";
                string label = title == port ? port : port + " · " + title;
                if (enabled && paired == searchPaired && PanelOwner.Session.Options.SearchColumn == Guid.Empty) Control(g, button, label, font, trim, active: true);
                else Text(g, label, font, enabled ? Muted : PanelTheme.Disabled,
                    new RectangleF(button.X + 3, button.Y, Math.Max(0, button.Width - 6), button.Height), trim);
            }
        }

        private void ChooseSearchTarget(PointF point, GH_Canvas canvas)
        {
            var row = new RectangleF(_menu.Bounds.X + 1, _menu.Bounds.Y - _menu.Offset * 20, _menu.Bounds.Width - 2, 20);
            bool paired = SearchTargetButton(row, paired: true).Contains(point);
            if (paired ? PanelOwner.PairedUnavailableReason != null : !SearchTargetButton(row, paired: false).Contains(point)) return;
            SetSearchTarget(canvas, paired, Guid.Empty, PanelOwner.SearchSnapshotForPort(paired));
        }

        private void SetSearchTarget(GH_Canvas canvas, bool paired, Guid id, PanelSnapshot snapshot)
        {
            var before = PanelOwner.Session.Options;
            _menu.Close();
            if (before.SearchPaired != paired || before.SearchColumn != id)
            {
                var options = before.Clone();
                options.SearchPaired = paired;
                options.SearchColumn = id;
                if (!snapshot.SupportsSearchMode(options.SearchMode))
                {
                    options.SearchMode = PanelSearchMode.Text;
                    options.DisplayFilterValue = false;
                }
                PanelOwner.RecordQueryUndo("Panel+ search input", before, options);
                _offset = 0;
                PanelOwner.UpdateSearchTarget(options);
                PanelOwner.OnPingDocument()?.Modified();
            }
            // Picking a column means "search it": open the search box so typing goes
            // straight in, instead of leaving keys to Grasshopper behind a closed menu.
            EditSearch(canvas);
            canvas.Invalidate();
        }
    }
}
