using static PanelTestAdapter;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using BetterGhPanel.Core;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Types;

// One panel fed by one source parameter, solved in its own Grasshopper document.
internal sealed class PanelFixture : IDisposable
{
    internal readonly GH_Document Document = new GH_Document { Enabled = true };
    internal readonly Param_GenericObject Source = new Param_GenericObject { Hidden = true };
    internal readonly GH_Component Component;

    private PanelFixture(Assembly assembly, IGH_Goo[] values)
    {
        GH_Document.EnableSolutions = true;
        Component = NewPanel(assembly);
        Component.Attributes.Pivot = new PointF(40, 40);
        Source.CreateAttributes();
        Source.PersistentData.AppendRange(values, new GH_Path(0));
        Document.AddObject(Source, false); Document.AddObject(Component, false);
        Component.Params.Input[0].AddSource(Source);
    }

    internal static async Task<PanelFixture> Solve(Assembly assembly, params IGH_Goo[] values)
    {
        var fixture = new PanelFixture(assembly, values);
        fixture.Solve();
        await fixture.Ready(() => fixture.Snapshot.Rows.Count == values.Length);
        return fixture;
    }

    internal static GH_Component NewPanel(Assembly assembly)
    {
        var component = (GH_Component)Activator.CreateInstance(assembly.GetType("BetterGhPanel.BetterPanelComponent", true)!)!;
        component.CreateAttributes();
        return component;
    }

    internal object Session => PropertyValue<object>(Component, "Session");
    internal PanelSnapshot Snapshot => PropertyValue<PanelSnapshot>(Session, "Snapshot");
    internal PanelQueryResult Result => PropertyValue<PanelQueryResult>(Session, "Result");
    internal IGH_Goo?[] Sources => FieldValue<IGH_Goo?[]>(Component, "_sourceItems");
    internal IGH_Goo[] Output => Component.Params.Output[0].VolatileData.AllData(false).ToArray();

    internal void Solve() { Source.ExpireSolution(false); Document.NewSolution(false, GH_SolutionMode.Silent); }
    internal void Query(PanelQueryOptions options) => Call(Session, "UpdateQuery", options);
    internal void Units(PanelUnitConversion conversion) => Call(Component, "SetUnits", conversion, -1, null);
    internal void Select(int position)
    {
        if (!Result.TryGetViewIndex(position, out int viewIndex)) throw new InvalidOperationException("Selected row is not in the result");
        Call(PropertyValue<object>(Component, "RowSelection"), "SelectAt", Result, position, viewIndex, false, false, false);
    }

    internal bool Has(PanelSnapshot snapshot, int position) => (bool)Call(Session, "HasGeometryMeasurement", snapshot, position)!;
    internal PanelGeometryInfo? Details(PanelSnapshot snapshot, int position) => (PanelGeometryInfo?)Call(Session, "GetGeometryDetails", snapshot, position);
    internal async Task<bool> Measure(PanelSnapshot snapshot, params int[] positions)
    {
        var task = (Task<bool>)Call(Session, "MeasureGeometryAsync", snapshot, positions, CancellationToken.None)!;
        await Wait(() => task.IsCompleted);
        return await task;
    }

    internal Task Ready(Func<bool> condition) =>
        Wait(() => !PropertyValue<bool>(Session, "IsBusy") && PropertyValue<bool>(Session, "HasCurrentResult") && condition());
    internal Task Replaced(PanelSnapshot snapshot) => Ready(() => !ReferenceEquals(snapshot, Snapshot) && Snapshot.Rows.Count == snapshot.Rows.Count);

    internal static async Task Wait(Func<bool> condition)
    {
        var timer = Stopwatch.StartNew();
        while (!condition())
        {
            if (timer.Elapsed.TotalSeconds > 20) throw new TimeoutException("The fixture did not reach the expected state in 20 s");
            await Task.Delay(10);
        }
    }

    public void Dispose() { Component.DocumentContextChanged(Document, GH_DocumentContext.Close); Document.Dispose(); }
}
