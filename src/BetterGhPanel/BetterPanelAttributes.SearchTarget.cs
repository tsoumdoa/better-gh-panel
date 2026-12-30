using System;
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

        private void SetSearchTarget(GH_Canvas canvas, bool paired, Guid id, PanelSnapshot snapshot)
        {
            var before = PanelOwner.Session.Options;
            _menu.Close();
            if (before.SearchMode == PanelSearchMode.Condition || before.SearchPaired != paired || before.SearchColumn != id)
            {
                var options = before.Clone();
                options.SearchPaired = paired;
                options.SearchColumn = id;
                if (options.SearchMode == PanelSearchMode.Condition)
                {
                    options.SearchMode = PanelSearchMode.Text;
                    options.Search = string.Empty;
                }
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
