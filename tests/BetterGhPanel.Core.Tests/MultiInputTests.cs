using System;
using System.Collections.Generic;
using System.Linq;
using BetterGhPanel.Core;
using Xunit;

public sealed class MultiInputTests
{
    private static PanelSnapshot Numbers(params double[] values) =>
        new PanelSnapshot(values.Select((value, i) => new PanelRow(i, "{0}", "Number", "", value)).ToArray(),
            new[] { new PanelBranch("{0}", values.Length) });

    private static PanelPairedQuerySource Source(PanelSnapshot values) =>
        new PanelPairedQuerySource(values, i => i < values.Rows.Count ? i : null);

    [Fact]
    public void DecimalEqualityMatchesOrdinarySearchOnBothRuntimes()
    {
        var data = Numbers(6977741.854024, 6977741.854025);
        var query = new PanelQueryOptions { SearchMode = PanelSearchMode.Value, Search = "= 6977741.854024", DecimalPlaces = 6 };
        var ordinary = PanelQueryEngine.Execute(data, query);
        Assert.Equal(new[] { 0 }, ordinary.RowPositions);
        query.SearchMode = PanelSearchMode.Condition;
        query.Search = "D " + query.Search;
        Assert.Equal(ordinary.RowPositions.ToArray(), PanelQueryEngine.Execute(data, query).RowPositions);
    }

    [Theory]
    [InlineData("C1 > F AND D <= 2", "0")]
    [InlineData("c1 > f && d <= 2 || D = 4", "0,3")]
    [InlineData("C1 > F OR D = 2 AND D = 4", "0,2")]
    [InlineData("(C1 > F OR D = 2) AND D < 3", "0,1")]
    [InlineData("C1 != F", "0,2")]
    [InlineData("D >= +2e0 AND C2 = \"red\"", "2")]
    [InlineData("D > 1 AND C2 != \"red\"", "1")]
    [InlineData("C1 = 8 AND C2 = \"red\"", "0")]
    [InlineData("C1 = 8 AND C2 = \"8\"", "")]
    public void ConditionsRespectPrecedenceTypesAndMissingPartners(string predicate, string expected)
    {
        Assert.True(PanelFormula.TryCompile("abs(x)", out var abs, out _));
        var colors = new PanelSnapshot(new[] { "red", "blue", "red" }.Select((text, i) =>
            new PanelRow(i, "{1}", "Text", text, null, stringValue: text)).ToArray(), new[] { new PanelBranch("{1}", 3) });
        var options = new PanelQueryOptions
        {
            SearchMode = PanelSearchMode.Condition, Search = predicate, DecimalPlaces = 0,
            ConditionInputs = new Dictionary<string, PanelCondition.Input>
            {
                ["F"] = new PanelCondition.Input(Source(Numbers(7, 2, 1, 5)), null),
                ["C1"] = new PanelCondition.Input(Source(Numbers(-7.9, 2, 5)), abs),
                ["C2"] = new PanelCondition.Input(Source(colors), null)
            }
        };
        Assert.True(PanelQueryEngine.HasItemFilter(options));
        Assert.True(PanelQueryPolicy.HasOutputFilter(options));
        Assert.Equal(expected, string.Join(",", PanelQueryEngine.Execute(Numbers(1, 2, 3, 4), options).RowPositions));
    }

    [Theory]
    [InlineData("D >")]
    [InlineData("C1 > F OR")]
    [InlineData("C1 > F > C2")]
    [InlineData("C1 === 2")]
    [InlineData("(D = 1")]
    [InlineData("C0 >= 1")]
    [InlineData("C2 > 1e999")]
    [InlineData("D >= NaN")]
    [InlineData("D = 1 trailing")]
    [InlineData("D = \"text")]
    public void InvalidConditionsNeverPreview(string text)
    {
        var options = new PanelQueryOptions { SearchMode = PanelSearchMode.Condition, Search = text };
        Assert.False(PanelQueryEngine.IsValidSearch(options));
        Assert.Throws<ArgumentException>(() => PanelQueryEngine.Execute(Numbers(1), options));
    }

    [Fact]
    public void HiddenColumnStatisticsMeasureDataOnlyWhenUsed()
    {
        var geometry = new PanelGeometryInfo("Curve", canMeasure: true);
        var data = new PanelSnapshot(new[] { new PanelRow(0, "{0}", "Curve", "Curve", null, geometryInfo: geometry) },
            new[] { new PanelBranch("{0}", 1) });
        var options = new PanelQueryOptions
        {
            BranchStats = true, StatsColumn = Guid.NewGuid(), StatsSource = Source(Numbers(1)),
            GroupByPaired = true, GroupColumn = Guid.NewGuid(), PairedSource = Source(Numbers(2)),
            SortMode = PanelSortMode.ValueAscending
        };
        void ExpectMeasurement(bool needed)
        {
            Assert.Equal(needed, PanelQueryEngine.RequiresGeometryMeasurements(options));
            Assert.Equal(needed ? new[] { 0 } : Array.Empty<int>(), PanelQueryEngine.GeometryCandidates(data, options));
        }
        ExpectMeasurement(false);
        options.TableSource = new PanelTableSource(2, null);
        ExpectMeasurement(true);
        options.TableSource = null;
        options.SearchMode = PanelSearchMode.Condition;
        options.Search = "C1 > C2";
        ExpectMeasurement(false);
        options.Search = "D > C2";
        ExpectMeasurement(true);
        options.Search = "";
        options.GroupColumn = Guid.Empty;
        options.GroupByPaired = false;
        ExpectMeasurement(false);
        options.GroupByData = true;
        ExpectMeasurement(true);
        options.GroupByData = false;
        options.StatsColumn = Guid.Empty;
        ExpectMeasurement(true);
    }

    [Fact]
    public void IndependentGroupAndStatsSourcesUseTheirOwnMapsAndFormulas()
    {
        Assert.True(PanelFormula.TryCompile("x*2", out var twice, out _));
        Assert.True(PanelFormula.TryCompile("abs(x)", out var abs, out _));
        var data = Numbers(10, 11, 12, 13);
        var options = new PanelQueryOptions
        {
            BranchStats = true, GroupByPaired = true, GroupColumn = Guid.NewGuid(), StatsColumn = Guid.NewGuid(),
            PairedSource = Source(Numbers(1, 2, -1)), PairedFormula = abs, StatsFormula = twice,
            StatsSource = new PanelPairedQuerySource(Numbers(3, 4, 5), i => new int?[] { 2, null, 0, 1 }[i]),
            StatKinds = PanelBranchStats.All, Search = "> 10", SearchPaired = true, SearchColumn = Guid.NewGuid(),
            ColumnSearchSource = Source(Numbers(20, 10, 30, 40))
        };
        var result = PanelQueryEngine.Execute(data, options);
        Assert.Equal(new[] { "{0;0}", "{0;1}" }, result.StatPaths);
        Assert.Equal(16, result.BranchStats!["{0;0}"].Value(PanelStatKinds.Sum));
        Assert.Equal(2, result.BranchStats["{0;0}"].Source(PanelStatKinds.Min));
        Assert.Equal(8, result.BranchStats["{0;1}"].Value(PanelStatKinds.Sum));
        Assert.True(result.StatGroups!["{0;1}"].Key.Unavailable);
        options.GroupByPaired = false;
        options.GroupColumn = Guid.Empty;
        Assert.Equal(24, PanelQueryEngine.Execute(data, options).BranchStats!["{0}"].Value(PanelStatKinds.Sum));
        options.StatsSource = null;
        Assert.Empty(PanelQueryEngine.Execute(data, options).RowPositions);
    }

    [Fact]
    public void PathAndTypeUseSeparatePartnerRows()
    {
        var paths = new PanelSnapshot(new[] { new PanelRow(0, "{8;2}", "Text", "A", null), new PanelRow(0, "{80}", "Text", "B", null) },
            new[] { new PanelBranch("{8;2}", 1), new PanelBranch("{80}", 1) });
        var options = new PanelQueryOptions
        {
            TypeColumn = Guid.NewGuid(), TypeName = "Number", TypeSource = Source(Numbers(1, 2, 3)),
            PathColumn = Guid.NewGuid(), PathSource = Source(paths), BranchPath = "{8}", BranchPrefix = true
        };
        var data = Numbers(0, 1, 2);
        Assert.Equal(new[] { 0 }, PanelQueryEngine.Execute(data, options).RowPositions);
        options.PathSource = null;
        Assert.Empty(PanelQueryEngine.Execute(data, options).RowPositions);
        options.BranchPath = null;
        options.TypeSource = null;
        Assert.Empty(PanelQueryEngine.Execute(data, options).RowPositions);
    }
}
