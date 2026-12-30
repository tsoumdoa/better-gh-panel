using BetterGhPanel.Core;
using Xunit;

public class CanvasRowActionsTests
{
    [Fact]
    public void OptionsPageMovesOnlyEnoughToFitTheViewport()
    {
        Assert.Equal(140f, CanvasRowActions.MenuTop(300, 160, 0, 400));
        Assert.Equal(140f, CanvasRowActions.MenuTop(140, 170, 0, 400, replacePage: true));
        Assert.Equal(226f, CanvasRowActions.MenuTop(235, 170, 0, 400, replacePage: true));
        Assert.Equal(4f, CanvasRowActions.MenuTop(20, 170, 0, 150, replacePage: true));
    }

    [Fact]
    public void InformationIsReadOnlyWithoutAnUnavailableReason()
    {
        var row = new CanvasRowAction(PanelRowAction.Information, "2 ready", "Each Rhino object counts once.");
        Assert.False(row.Enabled);
        Assert.Null(row.DisabledReason);
    }
}
