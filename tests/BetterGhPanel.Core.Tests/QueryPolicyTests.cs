using System;
using System.Linq;
using BetterGhPanel.Core;
using Xunit;

public class QueryPolicyTests
{
    // The policy lists options by hand. A forgotten one would leave a stale view or output.
    public static TheoryData<string> Options()
    {
        var names = new TheoryData<string>();
        foreach (var property in typeof(PanelQueryOptions).GetProperties().Where(property => property.CanWrite)) names.Add(property.Name);
        return names;
    }

    [Theory, MemberData(nameof(Options))]
    public void ChangingAnyOptionUpdatesTheViewAndOnlySortingKeepsTheOutput(string name)
    {
        var original = new PanelQueryOptions();
        var changed = original.Clone();
        Assert.True(PanelQueryPolicy.SameQuery(original, changed) && PanelQueryPolicy.SameOutputFilter(original, changed));
        var property = typeof(PanelQueryOptions).GetProperty(name)!;
        Assert.True(PanelFormula.TryCompile("x+1", out var formula, out _));
        object? value = property.GetValue(original) switch
        {
            bool old => !old,
            int old => old + 1,
            double old => old + 1,
            Guid _ => Guid.NewGuid(),
            Enum old => Enum.ToObject(old.GetType(), Convert.ToInt32(old) + 1),
            _ when property.PropertyType == typeof(PanelFormula) => formula,
            _ when property.PropertyType == typeof(PanelColumnSortKeys) => new PanelColumnSortKeys(_ => null, (_, _) => Array.Empty<PanelRow?>()),
            _ => "{1}"
        };
        property.SetValue(changed, value);
        Assert.False(PanelQueryPolicy.SameQuery(original, changed));
        bool sorting = name is nameof(PanelQueryOptions.SortMode) or nameof(PanelQueryOptions.SortColumn) or nameof(PanelQueryOptions.ColumnSortKeys);
        Assert.Equal(sorting, PanelQueryPolicy.SameOutputFilter(original, changed));
    }
}
