using System;
using System.Linq;
using BetterGhPanel.Core;
using Xunit;

public sealed class PairingTests
{
    [Theory]
    [InlineData(false, "{4;0}", "{4;1}")]
    [InlineData(true, "{0}", "{1}")]
    public void PairedStatsUseFilteredDataKeysAndKeepDataSelectionPositions(bool flatten, string a, string b)
    {
        var keys = new PanelSnapshot(new[] { "A", "B", "A", "Z" }.Select((key, i) =>
            new PanelRow(i, "{4}", "Text", key, null)).ToArray(), new[] { new PanelBranch("{4}", 4) });
        var numbers = new PanelSnapshot(new[] { 3, 2, 99 }.Select((n, i) =>
            new PanelRow(i, "{7}", "Number", n.ToString(), n)).ToArray(), new[] { new PanelBranch("{7}", 3) });
        Assert.True(PanelFormula.TryCompile("x*2", out var formula, out _));
        var options = new PanelQueryOptions
        {
            BranchStats = true, PairedStatsByData = true, StatKinds = PanelBranchStats.All,
            PairedSource = new PanelPairedQuerySource(numbers, i => new int?[] { 1, null, 0, 2 }[i], flatten),
            PairedFormula = formula, SearchMode = PanelSearchMode.Regex, Search = "^[AB]$"
        };
        var result = PanelQueryEngine.Execute(keys, options);
        Assert.Equal(new[] { a, b }, result.StatPaths);
        Assert.Equal("A", result.StatGroups![a].Key.Text);
        Assert.Equal(2, result.StatGroups[a].Count);
        Assert.Equal(10, result.BranchStats![a].Value(PanelStatKinds.Sum));
        Assert.Equal(5, result.BranchStats[a].Value(PanelStatKinds.Median));
        Assert.Equal(0, result.BranchStats[a].Source(PanelStatKinds.Min));
        Assert.Equal(2, result.BranchStats[a].Source(PanelStatKinds.Max));
        Assert.Equal(0, result.BranchStats[b].Value(PanelStatKinds.Count));
        Assert.Null(result.BranchStats[b].Value(PanelStatKinds.Sum));
        Assert.Equal(1, result.BranchStats[b].Skipped);
        Assert.Equal(a, result.StatPathAt(2));
        options.PairedSource = null;
        Assert.Empty(PanelQueryEngine.Execute(keys, options).StatPaths);
    }

    [Fact]
    public void BlocksOnlyBranchCountMismatch()
    {
        var data = new[] { new PanelBranch("{0}", 12), new PanelBranch("{1}", 0) };
        Assert.Null(PanelPairing.Diagnose(data, new[] { new PanelBranch("{4}", 1), new PanelBranch("{5}", 20) }));
        Assert.Null(PanelPairing.Diagnose(Array.Empty<PanelBranch>(), Array.Empty<PanelBranch>()));
        Assert.Equal("F has 1 branch, D has 2.", PanelPairing.Diagnose(data, new[] { data[0] }));
        Assert.Equal("F has 2 branches, D has 1.", PanelPairing.Diagnose(new[] { data[0] }, data));
        Assert.Throws<ArgumentException>(() => PanelPairing.Match(data, Array.Empty<PanelBranch>()));
    }

    [Fact]
    public void ReservesAllExactMatchesBeforeFallbackAndPairsOnlyExistingIndices()
    {
        var data = new[] { new PanelBranch("{0}", 12), new PanelBranch("{1}", 2), new PanelBranch("{2}", 0) };
        var paired = new[] { new PanelBranch("{1}", 2), new PanelBranch("{4}", 1), new PanelBranch("{5}", 3) };
        var pairs = PanelPairing.Match(data, paired);
        Assert.Equal(new[] { "{4}", "{1}", "{5}" }, pairs.Select(pair => pair.Paired.Path));
        Assert.True(pairs[0].Unequal);
        Assert.False(pairs[1].Unequal);
        Assert.Equal(2, pairs[0].ItemPosition(0));
        Assert.Null(pairs[0].ItemPosition(1));
        Assert.Equal(3, pairs[2].PairedOffset);
    }
}
