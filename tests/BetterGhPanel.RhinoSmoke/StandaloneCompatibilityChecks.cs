using static SmokeAssertions;
using static PanelTestAdapter;
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BetterGhPanel.Core;
using Grasshopper;
using Grasshopper.GUI;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

// Real Grasshopper solutions through capture, measurement and output.
internal static class StandaloneCompatibilityChecks
{
    internal static async Task Run(Assembly assembly)
    {
        var previous = Instances.DocumentEditor;
        using var owned = previous == null ? new GH_DocumentEditor() : null;
        var editor = previous ?? owned!;
        _ = editor.Handle;
        var setEditor = typeof(Instances).GetMethod("SetDocumentEditor", AnyStatic)!;
        setEditor.Invoke(null, new object?[] { editor });
        try
        {
            await MetricsAndOutput(assembly);
            await GroupedOutput(assembly);
            await MultiInputOutput(assembly);
            await GeometryReplacedWhileMeasuring(assembly);
            await CallbackException(assembly);
            await DocumentUnitsAndTolerance(assembly);
            await ReferencedGeometry(assembly);
            await ReferencePropertiesAndCasts(assembly);
            await SelectReferences(assembly);
        }
        finally { HookedUserData.Hook = null; setEditor.Invoke(null, new object?[] { previous }); }
    }

    private static async Task MultiInputOutput(Assembly assembly)
    {
        using var fixture = await PanelFixture.Solve(assembly, new GH_Number(1), new GH_Number(2), new GH_Number(3), new GH_Number(4));
        var panel = fixture.Component;
        Grasshopper.Kernel.Parameters.Param_GenericObject Add(params IGH_Goo[] items)
        {
            Call(panel, "AddColumn");
            var input = (Grasshopper.Kernel.Parameters.Param_GenericObject)panel.Params.Input.Last();
            input.PersistentData.AppendRange(items, new Grasshopper.Kernel.Data.GH_Path(0));
            input.ExpireSolution(false);
            return input;
        }
        var keys = Add(new GH_String("A"), new GH_String("B"), new GH_String("A"), new GH_String("A"));
        keys.NickName = "Zone";
        var values = Add(new GH_Number(5), new GH_Number(8), new GH_Number(7), new GH_Number(10));
        var limits = Add(new GH_Number(2), new GH_Number(3), new GH_Number(9));
        fixture.Solve();
        await fixture.Ready(() => fixture.Output.Length == 4);
        Call(panel, "SetPanelSplit", false);
        var search = new PanelQueryOptions { SearchPaired = true, SearchColumn = values.InstanceGuid, SearchMode = PanelSearchMode.Value, Search = "> 7" };
        Call(panel, "UpdateSearchTarget", search);
        await fixture.Ready(() => fixture.Output.Length == 2);
        Call(panel, "BeginQueryPreview");
        fixture.Query(new PanelQueryOptions { SearchMode = PanelSearchMode.Condition, Search = "D > 0" });
        await fixture.Ready(() => fixture.Result.RowPositions.Count == 4);
        fixture.Query(search);
        Call(panel, "EndQueryPreview", false);
        await fixture.Ready(() => true);
        Check(fixture.Result.RowPositions.SequenceEqual(new[] { 1, 3 }), "Cancelling a condition preview restores the hidden search column");

        fixture.Query(new PanelQueryOptions { PathColumn = limits.InstanceGuid, BranchPath = "{0}" });
        await fixture.Ready(() => fixture.Output.Length == 3);
        Call(panel.Attributes, "SetBranchFilter", "{0}", true);
        await fixture.Ready(() => true);
        Check(PropertyValue<PanelQueryOptions>(fixture.Session, "Options").PathColumn == Guid.Empty &&
            fixture.Result.RowPositions.Count == 4, "A D branch heading resets the path source even when the path text is unchanged");

        fixture.Query(new PanelQueryOptions { SearchMode = PanelSearchMode.Condition, Search = "C9 > 5 OR D < 2" });
        await fixture.Ready(() => fixture.Output.Length == 1);
        Check(PropertyValue<string?>(fixture.Session, "ConditionWarning")?.Contains("C9") == true &&
            fixture.Result.RowPositions.SequenceEqual(new[] { 0 }), "An unavailable condition input warns without disabling the other OR operand");
        fixture.Query(new PanelQueryOptions { SearchMode = PanelSearchMode.Condition, Search = "C1 = \"A\" AND C2 > C3" });
        await fixture.Ready(() => fixture.Output.Length == 1);
        Check(fixture.Result.RowPositions.SequenceEqual(new[] { 0 }), "A renamed text column keeps its original condition symbol");
        fixture.Query(new PanelQueryOptions { SearchMode = PanelSearchMode.Condition, Search = "C2 > C3 AND D <= 3" });
        await fixture.Ready(() => fixture.Output.Length == 2);
        Check(fixture.Result.RowPositions.SequenceEqual(new[] { 0, 1 }) && PropertyValue<string?>(fixture.Session, "FilterWarning") == null,
            "A short column excludes missing partners without warning that the input is unavailable");
        Call(panel, "SetAnalysis", true, PanelStatKinds.Sum, values.InstanceGuid, keys.InstanceGuid);
        await fixture.Ready(() => fixture.Output.OfType<GH_Number>().Select(n => n.Value).SequenceEqual(new[] { 5d, 8d }));
        Check(((string)Call(panel, "StatsTsv", fixture.Result, false)!).Contains("A\tSum\t5"), "Hidden table groups C2 by C1 after filtering");
        Call(panel, "ClearFilters");
        await fixture.Ready(() => fixture.Output.OfType<GH_Number>().Select(n => n.Value).SequenceEqual(new[] { 22d, 8d }));
        fixture.Query(new PanelQueryOptions { SearchMode = PanelSearchMode.ListLength, DisplayFilterValue = true });
        Call(panel, "SetBranchStats", true, PanelStatKinds.Sum | PanelStatKinds.Median);
        Call(panel, "ClearFilters");
        await fixture.Ready(() => fixture.Output.Length == 4);
        Check(fixture.Output.OfType<GH_Number>().Select(n => n.Value).SequenceEqual(new[] { 22d, 7d, 8d, 8d }),
            "Changing stats during List length preserves the saved grouping key");
        Call(panel, "SetBranchStats", true, PanelStatKinds.Sum);
        await fixture.Ready(() => fixture.Output.Length == 2);
        Call(panel, "SetPanelSplit", true);
        await fixture.Ready(() => PropertyValue<bool>(panel, "TableSummariesCurrent"));
        var table = (string)Call(panel, "StatsTsv", fixture.Result, true)!;
        Check(table.Contains("A\tSum\t22\t8\t11") && table.Contains("Zone"), "Table copy includes the named key and selected stats column");
        Call(panel, "SetTreeTools", 0, false, false, false, true, false, true, keys.InstanceGuid);
        await fixture.Ready(() => fixture.Result.DisplaySet?.Members.Count == 2 && fixture.Output.Length == 4);
        Check(fixture.Result.DisplaySet!.Members[0].SequenceEqual(new[] { 0, 2, 3 }), "Create set by C1 retains D membership");
        fixture.Query(new PanelQueryOptions { TypeColumn = keys.InstanceGuid, TypeName = "Text", PathColumn = limits.InstanceGuid, BranchPath = "{0}" });
        await fixture.Ready(() => fixture.Output.Length == 3);
        Check(fixture.Result.DisplaySet!.Members[0].SequenceEqual(new[] { 0, 2 }), "Type and path filters use independently paired inputs");
        Call(panel, "SetPanelSplit", false);
        Call(panel, "SetTreeTools", 0, false, false, false, false, false, false, Guid.Empty);
        Add(new GH_Boolean(true), new GH_Boolean(false), new GH_Boolean(true), new GH_Boolean(false));
        Add(new GH_Curve(Poly()), new GH_Curve(Poly()), new GH_Curve(Poly()), new GH_Curve(Poly()));
        fixture.Solve();
        fixture.Query(new PanelQueryOptions { SearchMode = PanelSearchMode.Condition, Search = "C4 = true AND C5 > C2" });
        await fixture.Ready(() => fixture.Output.Length == 1);
        Check(fixture.Result.RowPositions.SequenceEqual(new[] { 0 }), "Hidden inputs support Boolean checks and curve measurements");
        Call(panel, "SetAnalysis", true, PanelStatKinds.Sum, values.InstanceGuid, null);
        await fixture.Ready(() => fixture.Output.OfType<GH_Number>().SingleOrDefault()?.Value == 5);
        Check(fixture.Result.BranchStats!.ContainsKey("{0}"), "A paired input can supply stats without a grouping key");
        Call(panel, "SetBranchStats", false, null);
        limits.PersistentData.Append(new GH_Number(3), new Grasshopper.Kernel.Data.GH_Path(1));
        limits.ExpireSolution(false);
        fixture.Solve();
        fixture.Query(new PanelQueryOptions { TypeColumn = limits.InstanceGuid, TypeName = "Number",
            PathColumn = limits.InstanceGuid, BranchPath = "{0}", SearchMode = PanelSearchMode.Condition, Search = "C3 > 0" });
        await fixture.Ready(() => fixture.Output.Length == 0);
        Check(PropertyValue<string?>(fixture.Session, "ConditionWarning")?.Contains("C3") == true &&
            PropertyValue<string?>(fixture.Session, "TypeWarning") != null && PropertyValue<string?>(fixture.Session, "PathWarning") != null,
            "A branch mismatch flags all filters using the unavailable input");
    }

    private static async Task GroupedOutput(Assembly assembly)
    {
        using var fixture = await PanelFixture.Solve(assembly, new GH_String("Wall"), new GH_String("Beam"), new GH_String("Wall"));
        var panel = fixture.Component;
        var partner = (Grasshopper.Kernel.Parameters.Param_GenericObject)panel.Params.Input[1];
        partner.PersistentData.AppendRange(new IGH_Goo[] { new GH_Number(2), new GH_Number(7), new GH_Number(3) },
            new Grasshopper.Kernel.Data.GH_Path(0));
        partner.ExpireSolution(false);
        fixture.Solve();
        await fixture.Ready(() => panel.Params.Output[3].VolatileData.DataCount == 3);
        Call(panel, "SetStatsGrouping", true, PanelStatKinds.Sum, false, true);
        await fixture.Ready(() => fixture.Output.Length == 2);
        Check(fixture.Output.OfType<GH_Number>().Select(n => n.Value).SequenceEqual(new[] { 5d, 7d }) &&
            panel.Params.Output[3].VolatileData.AllData(false).OfType<GH_Number>().Select(n => n.Value).SequenceEqual(new[] { 2d, 3d, 7d }) &&
            panel.Params.Output[0].VolatileData.Paths.Select(path => path.ToString()).SequenceEqual(panel.Params.Output[3].VolatileData.Paths.Select(path => path.ToString())),
            "D sends one sum per member key and F keeps its raw partners on the same paths");
        var text = (string)Call(panel, "StatsTsv", fixture.Result, false)!;
        Check(text.Contains("Wall\tSum\t5") && text.Contains("Beam\tSum\t7"), "copied stats retain the D keys and F totals");
        partner.PersistentData.Append(new GH_Number(100), new Grasshopper.Kernel.Data.GH_Path(0));
        partner.ExpireSolution(false);
        fixture.Solve();
        await fixture.Ready(() => fixture.Output.Length == 2);
        Check(fixture.Output.OfType<GH_Number>().Select(n => n.Value).SequenceEqual(new[] { 5d, 7d }) &&
            !string.IsNullOrEmpty((string?)Call(panel.Attributes, "GroupExtras", fixture.Result, true)),
            "Grouped stats report and exclude surplus numbers from the statistics input");

        Call(panel, "AddColumn");
        var extra = (Grasshopper.Kernel.Parameters.Param_GenericObject)panel.Params.Input[2];
        extra.PersistentData.AppendRange(new IGH_Goo[] { new GH_Number(11), new GH_Number(9), new GH_Number(1) },
            new Grasshopper.Kernel.Data.GH_Path(0));
        extra.ExpireSolution(false);
        fixture.Solve();
        await fixture.Ready(() => fixture.Output.Length == 2);
        Call(panel, "SetPanelSplit", true);
        await fixture.Ready(() => PropertyValue<bool>(panel, "TableSummariesCurrent"));
        var table = (string)Call(panel, "StatsTsv", fixture.Result, true)!;
        Check(table.Contains("Wall\tSum\t5\t12") && table.Contains("Beam\tSum\t7\t9"),
            "table copy uses each added column's own numbers in D key order");
        Call(panel, "SetPanelSplit", false);

        partner.PersistentData.Clear();
        partner.PersistentData.AppendRange(new IGH_Goo[] { new GH_Curve(Poly()), new GH_Curve(Poly()), new GH_Curve(Poly()) },
            new Grasshopper.Kernel.Data.GH_Path(0));
        partner.ExpireSolution(false);
        fixture.Solve();
        await fixture.Ready(() => fixture.Output.OfType<GH_Number>().Select(n => n.Value).SequenceEqual(new[] { 14d, 7d }));
        Check(panel.Params.Output[3].VolatileData.AllData(false).All(item => item is GH_Curve),
            "F curve lengths contribute to grouped sums with the table closed and F still sends curves");

        partner.PersistentData.Clear();
        partner.PersistentData.EnsurePath(new Grasshopper.Kernel.Data.GH_Path(0));
        partner.ExpireSolution(false);
        fixture.Solve();
        Call(panel, "SetStatsGrouping", true, PanelStatKinds.Count | PanelStatKinds.Sum, false, true);
        await fixture.Ready(() => fixture.Result.StatKinds == (PanelStatKinds.Count | PanelStatKinds.Sum));
        Check(fixture.Result.BranchStats?.Count == 2 && fixture.Result.BranchStats.Values.All(stats =>
            stats.Value(PanelStatKinds.Count) == 0 && stats.Value(PanelStatKinds.Sum) == null),
            "empty F preserves D groups with zero counts and unavailable sums");
        Call(panel, "SetStatsGrouping", true, PanelStatKinds.Count, true, false);
        await fixture.Ready(() => fixture.Result.StatKinds == PanelStatKinds.Count);
        Check(fixture.Result.BranchStats?.Count == 1, "empty F still produces a single missing-key group for D stats");
    }

    private static async Task MetricsAndOutput(Assembly assembly)
    {
        var solid = Solid();
        var poly = Poly();
        using var fixture = await PanelFixture.Solve(assembly,
            new GH_Curve(NurbsCurve.Create(false, 2, new[] { Point3d.Origin, new Point3d(5, 5, 0), new Point3d(10, 0, 0) })),
            new GH_Curve(poly),
            new GH_Surface(new PlaneSurface(Plane.WorldXY, new Interval(0, 10), new Interval(0, 10)).ToBrep()),
            new GH_Surface(Triangle()), new GH_Brep(Triangle()), new GH_Brep(solid),
            // Larger than the plugin's own geometry copies allow, so these measure through Rhino.
            new GH_Curve(new PolylineCurve(Enumerable.Range(0, 2049).Select(i => new Point3d(i, i % 2, 0)))),
            new GH_Curve(NurbsCurve.Create(false, 2, Enumerable.Range(0, 1025).Select(i => new Point3d(i, i % 2, 0)))));
        var snapshot = fixture.Snapshot;
        var sources = fixture.Sources;
        var root = ((GH_Brep)sources[5]!).Value;
        var segment = ((PolyCurve)((GH_Curve)sources[1]!).Value).SegmentCurve(0);
        Check(root.UserData.Add(new HookedUserData()) && segment.UserData.Add(new HookedUserData()), "metadata is attached to the captured geometry");
        var rootData = root.UserData.Find(typeof(HookedUserData));
        var segmentData = segment.UserData.Find(typeof(HookedUserData));
        Check(snapshot.Rows.All(row => row.IsValid && row.GeometryInfo?.CanMeasure == true) &&
            await fixture.Measure(snapshot, 0, 1, 2, 3, 4, 5, 6, 7), "ordinary and oversized geometry is measured");
        bool Is(int row, double value, string detail = "") => Near(fixture.Details(snapshot, row)?.Value, value) && fixture.Details(snapshot, row)!.Details.Contains(detail);
        Check(fixture.Details(snapshot, 0)?.Value > 10 && fixture.Details(snapshot, 0)!.Details.Contains("Degree: 2") && Is(1, 7) &&
            Is(2, 100, "Trimming: Untrimmed") && Is(3, 50, "Trimming: Trimmed") && Is(4, 50, "Topology: Open") && Is(5, 24, "Faces: 6") &&
            Is(6, 2048 * Math.Sqrt(2)) && fixture.Details(snapshot, 7)?.Value > 1000, "lengths, areas, volumes and their details are correct");
        Check(fixture.Output.SequenceEqual(sources) && ReferenceEquals(rootData, root.UserData.Find(typeof(HookedUserData))) &&
            ReferenceEquals(segmentData, segment.UserData.Find(typeof(HookedUserData))), "D gives the captured objects with their original metadata");
        fixture.Query(new PanelQueryOptions { SearchMode = PanelSearchMode.Length, Search = "> 1000" });
        await fixture.Ready(() => fixture.Result.RowPositions.SequenceEqual(new[] { 6, 7 }) && fixture.Output.Length == 2);
        Check(fixture.Output.SequenceEqual(new[] { sources[6], sources[7] }), "a length filter uses the measured values and D gives the matching objects");
    }

    private static async Task GeometryReplacedWhileMeasuring(Assembly assembly)
    {
        using var fixture = await PanelFixture.Solve(assembly, new GH_Brep(Triangle()));
        var initial = fixture.Snapshot;
        Check(await fixture.Measure(initial, 0) && Near(fixture.Details(initial, 0)?.Value, 50), "the initial area is measured");
        // Change every copy Grasshopper holds while keeping the same holders.
        foreach (var holder in fixture.Source.PersistentData.AllData(false).Concat(fixture.Source.VolatileData.AllData(false))
            .Concat(fixture.Sources).OfType<GH_Brep>().Distinct())
            holder.Value.Transform(Transform.Scale(Point3d.Origin, 2));
        fixture.Units(PanelUnitConversion.SquareMillimetersToSquareMeters);
        await fixture.Replaced(initial);
        var converted = fixture.Snapshot;
        Check(!fixture.Has(converted, 0) && await fixture.Measure(converted, 0) && !Near(fixture.Details(converted, 0)?.Value, 50),
            "a units change drops the old measurement even when Grasshopper reuses the holder");

        var captured = (GH_Brep)fixture.Sources[0]!;
        Check(captured.Value.UserData.Add(new HookedUserData()), "metadata with a callback is attached");
        fixture.Units(PanelUnitConversion.None);
        await fixture.Replaced(converted);
        var before = fixture.Snapshot;
        captured = (GH_Brep)fixture.Sources[0]!;
        if (captured.Value.UserData.Find(typeof(HookedUserData)) == null) captured.Value.UserData.Add(new HookedUserData());
        HookedUserData.Hooked = 0;
        HookedUserData.Hook = () => captured.Value = Triangle();
        Check(!await fixture.Measure(before, 0) && HookedUserData.Hooked == 1 && !fixture.Has(before, 0) && fixture.Details(before, 0) == null,
            "geometry replaced while it is being copied is not measured or shown");
        await fixture.Replaced(before);
        Check(await fixture.Measure(fixture.Snapshot, 0), "the replacement is measured after it is captured");
    }

    private static async Task CallbackException(Assembly assembly)
    {
        using var fixture = await PanelFixture.Solve(assembly, new GH_Brep(Triangle()));
        var snapshot = fixture.Snapshot;
        var geometry = ((GH_Brep)fixture.Sources[0]!).Value;
        Check(geometry.UserData.Add(new HookedUserData()), "metadata with a throwing callback is attached");
        var original = geometry.UserData.Find(typeof(HookedUserData));
        HookedUserData.Hooked = 0;
        HookedUserData.Hook = () => throw new InvalidOperationException("fixture callback failure");
        await fixture.Measure(snapshot, 0);
        Check(HookedUserData.Hooked == 1 && ReferenceEquals(original, geometry.UserData.Find(typeof(HookedUserData))),
            "a throwing metadata callback leaves the source unchanged");
        fixture.Units(PanelUnitConversion.SquareMillimetersToSquareMeters);
        await fixture.Replaced(snapshot);
        Check(await fixture.Measure(fixture.Snapshot, 0), "measuring still works after a callback failed");
    }

    private static async Task DocumentUnitsAndTolerance(Assembly assembly)
    {
        var doc = Rhino.RhinoDoc.ActiveDoc;
        var units = doc.ModelUnitSystem;
        double tolerance = doc.ModelAbsoluteTolerance;
        using var fixture = await PanelFixture.Solve(assembly, new GH_Brep(Triangle()));
        var snapshot = fixture.Snapshot;
        Check(((GH_Brep)fixture.Sources[0]!).Value.UserData.Add(new HookedUserData()), "metadata with a tolerance callback is attached");
        HookedUserData.Hooked = 0;
        HookedUserData.Hook = () => doc.ModelAbsoluteTolerance = tolerance * 2;
        Check(!await fixture.Measure(snapshot, 0) && HookedUserData.Hooked == 1 && !fixture.Has(snapshot, 0),
            "a tolerance change while measuring rejects the measurement");
        doc.ModelAbsoluteTolerance = tolerance;
        fixture.Solve();
        await fixture.Replaced(snapshot);
        var stable = fixture.Snapshot;
        Check(await fixture.Measure(stable, 0) && fixture.Has(stable, 0), "unchanged document settings measure normally");
        // Queue output while the row is current. Reading a stale measurement
        // can itself invalidate the result before the scheduled solve.
        fixture.Select(0);
        doc.ModelUnitSystem = units == Rhino.UnitSystem.Millimeters ? Rhino.UnitSystem.Meters : Rhino.UnitSystem.Millimeters;
        Check(!fixture.Has(stable, 0) && fixture.Details(stable, 0) == null, "a model units change hides the old measurement at once");
        await fixture.Replaced(stable);
        Check(fixture.Result.TryGetViewIndex(0, out _) && !fixture.Has(stable, 0), "a model units change with output pending captures the row again");
        // Change them again before any new input arrives.
        var changed = fixture.Snapshot;
        Check(await fixture.Measure(changed, 0) && fixture.Has(changed, 0), "the row measures in the new units");
        doc.ModelUnitSystem = units;
        Check(!fixture.Has(changed, 0), "a second model units change hides the measurement again");
        await fixture.Replaced(changed);
        Check(await fixture.Measure(fixture.Snapshot, 0), "a second model units change captures the row again");
    }

    private static async Task ReferencedGeometry(Assembly assembly)
    {
        var doc = Rhino.RhinoDoc.ActiveDoc;
        using var boundary = NurbsCurve.Create(true, 3, new[] { new Point3d(0, 0, 0), new Point3d(2, 0, 0),
            new Point3d(3, 1, 0), new Point3d(2, 3, 0), new Point3d(0, 3, 0), new Point3d(-1, 1, 0) });
        using var extruded = Extrusion.Create(boundary, 4, true).ToBrep();
        int edge = Enumerable.Range(0, extruded.Edges.Count).First(i => extruded.Edges[i].DuplicateCurve() is NurbsCurve { Degree: > 1 } curve && !curve.IsLinear());
        var otherCurve = doc.Objects.AddCurve(Poly());
        var curve = new GH_Curve(doc.Objects.AddCurve(Poly()));
        var surface = new GH_Surface { ReferenceID = doc.Objects.AddBrep(Triangle()) };
        var solid = new GH_Brep { ReferenceID = doc.Objects.AddBrep(Solid()) };
        var edgeCurve = new GH_Curve(doc.Objects.AddBrep(extruded), edge);
        Check(new IGH_GeometricGoo[] { curve, surface, solid, edgeCurve }.All(item => item.LoadGeometry(doc)) && edgeCurve.Value is NurbsCurve,
            "referenced objects load from the Rhino document");
        double edgeLength = edgeCurve.Value.GetLength();

        using var fixture = await PanelFixture.Solve(assembly, curve, surface, solid, edgeCurve);
        var snapshot = fixture.Snapshot;
        Check(await fixture.Measure(snapshot, 0, 1, 2, 3) && Near(fixture.Details(snapshot, 0)?.Value, 7) && Near(fixture.Details(snapshot, 1)?.Value, 50) &&
            Near(fixture.Details(snapshot, 2)?.Value, 24) && Near(fixture.Details(snapshot, 3)?.Value, edgeLength),
            "a referenced curve, trimmed surface, solid and Brep edge are measured");
        var source = (GH_Curve)fixture.Sources[3]!;
        var value = source.Value;
        source.ReferenceEdge = (edge + 1) % extruded.Edges.Count;
        Check(ReferenceEquals(source.Value, value) && !fixture.Has(snapshot, 3) && fixture.Details(snapshot, 3) == null,
            "pointing a reference at another edge hides the old measurement");
        await fixture.Replaced(snapshot);
        var recovered = fixture.Snapshot;
        Check(await fixture.Measure(recovered, 0) && fixture.Has(recovered, 0), "the unchanged reference is measured again");
        source = (GH_Curve)fixture.Sources[0]!;
        value = source.Value;
        source.ReferenceID = otherCurve;
        Check(ReferenceEquals(source.Value, value) && !fixture.Has(recovered, 0) && fixture.Details(recovered, 0) == null,
            "pointing a reference at another object hides the old measurement");
    }

    private static async Task ReferencePropertiesAndCasts(Assembly assembly)
    {
        var doc = Rhino.RhinoDoc.ActiveDoc;
        int layer = doc.Layers.Add("Panel cast test", System.Drawing.Color.Coral);
        using var attributes = new Rhino.DocObjects.ObjectAttributes { Name = "Arch", LayerIndex = layer };
        var arc = new Arc(Plane.WorldXY, 5, Math.PI);
        var id = doc.Objects.AddArc(arc, attributes);
        var curve = new GH_Curve(id);
        Check(curve.LoadGeometry(doc), "a referenced arc loads");
        using var fixture = await PanelFixture.Solve(assembly, curve, new GH_Curve(Poly()),
            new GH_Curve(arc.ToNurbsCurve()), new Grasshopper.Rhinoceros.Model.ModelObject(id));
        var original = fixture.Snapshot;
        var reference = original.Rows[0].Properties;
        Check(reference[PanelSearchMode.ObjectName]!.Text == "Arch" && reference[PanelSearchMode.LayerPath]!.Text == "Panel cast test" &&
            reference[PanelSearchMode.LayerColour]!.Text == "#FF7F50" && reference[PanelSearchMode.LayerVisible]!.Number == 1 &&
            reference[PanelSearchMode.ObjectState]!.Text == "Normal" && !original.Rows[1].Properties.ContainsKey(PanelSearchMode.LayerName),
            "Rhino attributes and layer properties are available only on references");
        Check(original.Rows[3].Properties.TryGetValue(PanelSearchMode.ObjectId, out var objectId) && objectId!.Text == id.ToString(),
            "a referenced Rhino Model Object exposes the same document metadata");
        fixture.Query(new PanelQueryOptions { SearchMode = PanelSearchMode.LayerName, Search = "= Panel cast test" });
        await fixture.Ready(() => fixture.Result.RowPositions.SequenceEqual(new[] { 0, 3 }));
        fixture.Query(new PanelQueryOptions());
        await fixture.Ready(() => fixture.Output.Length == 4);
        Call(fixture.Component, "SetInputType", Guid.Empty, PanelInputType.Arc);
        await fixture.Ready(() => fixture.Output.FirstOrDefault() is GH_Arc);
        Check(fixture.Output[1] == null && fixture.Output[2] is GH_Arc && fixture.Output[3] is GH_Arc && fixture.Snapshot.Rows[1].Validity == PanelValidity.VerifiedInvalid &&
            fixture.Snapshot.Rows[1].InvalidReason.Contains("circular arc") && fixture.Snapshot.Rows[0].Properties[PanelSearchMode.Radius]!.Number == 5 &&
            fixture.Snapshot.Rows[0].Properties[PanelSearchMode.ObjectName]!.Text == "Arch" &&
            fixture.Component.RuntimeMessages(Grasshopper.Kernel.GH_RuntimeMessageLevel.Warning).Any(message => message.Contains("Curve to Arc")),
            "cast checks the curve shape, preserves metadata and reports failures without shifting outputs");
        attributes.Name = "Renamed";
        Check(doc.Objects.ModifyAttributes(id, attributes, true), "the referenced object's attributes change");
        // Windowless Rhino does not raise the attribute and layer events here.
        Call(fixture.Component, "RefreshReferences", doc, id);
        await fixture.Ready(() => fixture.Snapshot.Rows[0].Properties[PanelSearchMode.ObjectName]!.Text == "Renamed");
        var changedLayer = doc.Layers[layer];
        changedLayer.Name = "Arches";
        Check(doc.Layers.Modify(changedLayer, layer, true), "the reference layer changes");
        Call(fixture.Component, "RefreshReferences", doc, null);
        await fixture.Ready(() => fixture.Snapshot.Rows[0].Properties[PanelSearchMode.LayerName]!.Text == "Arches");

        using var unnamed = new Rhino.DocObjects.ObjectAttributes { LayerIndex = layer };
        var pointId = doc.Objects.AddPoint(Point3d.Origin, unnamed);
        using var table = await PanelFixture.Solve(assembly, new GH_Integer(1));
        var paired = (Grasshopper.Kernel.Parameters.Param_GenericObject)table.Component.Params.Input[1];
        paired.PersistentData.Append(new Grasshopper.Rhinoceros.Model.ModelObject(pointId), new Grasshopper.Kernel.Data.GH_Path(0));
        paired.ExpireSolution(false);
        table.Solve();
        await table.Ready(() => table.Component.Params.Output[3].VolatileData.DataCount == 1);
        Call(table.Component, "SetPanelSplit", true);
        await table.Ready(() => PropertyValue<bool>(table.Component, "TableSummariesCurrent"));
        var column = PropertyValue<System.Collections.IList>(table.Component, "TableColumns")[0]!;
        var tooltip = (string)Call(column, "ItemTooltip", 0, PanelUnitConversion.None, -1, 0d)!;
        Check(PropertyValue<bool>(column, "HasTooltipDetails") && tooltip.Contains("Object: Point (Normal)") && tooltip.Contains("Layer: Arches"),
            "a paired Model Object without a name or measurement has object and layer tooltip details");

        static GH_Curve Collinear(params double[] x) => new GH_Curve(new PolylineCurve(x.Select(t => new Point3d(t, 0, 0))));
        using var shapes = await PanelFixture.Solve(assembly, Collinear(0, 10, 0), Collinear(0, 10, 2), Collinear(0, 8, 2, 10),
            new GH_Arc(arc), new GH_Arc(new Arc(new Circle(5), 2 * Math.PI)),
            new GH_Curve(Collinear(0, 8, 2, 10).Value.ToNurbsCurve()), Collinear(0, 2, 10));
        Call(shapes.Component, "SetInputType", Guid.Empty, PanelInputType.Line);
        await shapes.Ready(() => shapes.Output.LastOrDefault() is GH_Line);
        Check(shapes.Output.Take(3).All(value => value == null) &&
            shapes.Snapshot.Rows.Take(3).All(row => row.Validity == PanelValidity.VerifiedInvalid) &&
            shapes.Output[5] == null && shapes.Output[6] is GH_Line straight && Near(straight.Value.Length, 10),
            "line casts reject closed and backtracking paths while accepting straight polylines");
        Call(shapes.Component, "SetInputType", Guid.Empty, PanelInputType.Circle);
        await shapes.Ready(() => shapes.Output[4] is GH_Circle);
        Check(shapes.Output[3] == null && shapes.Snapshot.Rows[3].InvalidReason.Contains("full circle"),
            "circle casts explain why a partial arc fails");

        using var numbers = await PanelFixture.Solve(assembly, new GH_String(" 1.25e3 "), new GH_String("1,25"), new GH_String("NaN"), new GH_Integer(3));
        Call(numbers.Component, "SetInputType", Guid.Empty, PanelInputType.Number);
        numbers.Units(PanelUnitConversion.MillimetersToMeters);
        await numbers.Ready(() => numbers.Output.FirstOrDefault() is GH_Number value && Near(value.Value, 1.25));
        Check(numbers.Output[1] == null && numbers.Output[2] == null && numbers.Output[3] is GH_Number last && Near(last.Value, 0.003),
            "number casts use invariant syntax before unit conversion and reject malformed or nonfinite input");
        Call(numbers.Component, "ResetAll");
        await numbers.Ready(() => numbers.Output.FirstOrDefault() is GH_String && numbers.Output[3] is GH_Integer);
        var partner = (Grasshopper.Kernel.Parameters.Param_GenericObject)numbers.Component.Params.Input[1];
        partner.PersistentData.AppendRange(new IGH_Goo[] { new GH_String("2"), new GH_String("x"), new GH_String("8"), new GH_String("1") },
            new Grasshopper.Kernel.Data.GH_Path(0));
        partner.ExpireSolution(false);
        Call(numbers.Component, "SetInputType", partner.InstanceGuid, PanelInputType.Number);
        numbers.Query(new PanelQueryOptions { SearchMode = PanelSearchMode.Value, SearchPaired = true, Search = "> 5" });
        await numbers.Ready(() => numbers.Result.RowPositions.SequenceEqual(new[] { 2 }) && numbers.Output.Length == 1);
        Check(numbers.Component.Params.Output[3].VolatileData.AllData(false).Single() is GH_String { Value: "8" },
            "F compares cast numbers and still sends original text");

        var bent = new GH_Curve(doc.Objects.AddCurve(Poly(), attributes));
        Check(bent.LoadGeometry(doc), "the non-arc reference loads");
        using var failures = await PanelFixture.Solve(assembly, bent, null!);
        Call(failures.Component, "SetInputType", Guid.Empty, PanelInputType.Arc);
        await failures.Ready(() => failures.Snapshot.Rows[0].Validity == PanelValidity.VerifiedInvalid);
        Check(failures.Snapshot.Rows[1].IsNull && failures.Output.All(item => item == null) &&
            failures.Component.RuntimeMessages(Grasshopper.Kernel.GH_RuntimeMessageLevel.Warning).Any(message => message.Contains("1 failed cast.")),
            "null items remain null and do not contribute to cast warnings");
        failures.Query(new PanelQueryOptions { OnlyInvalid = true, SearchMode = PanelSearchMode.LayerName, Search = "= Arches" });
        await failures.Ready(() => failures.Result.RowPositions.SequenceEqual(new[] { 0 }));
        var plan = Call(failures.Component, "PrepareReferenceSelection", failures.Snapshot, new[] { 0 }, null)!;
        Call(plan, "Apply", Enum.Parse(assembly.GetType("BetterGhPanel.Runtime.ReferenceChanges", true)!, "None"));
        Check(doc.Objects.FindId(bent.ReferenceID).IsSelected(false) > 0, "failed casts can be filtered by layer and selected in Rhino");
    }

    private static async Task SelectReferences(Assembly assembly)
    {
        var doc = Rhino.RhinoDoc.ActiveDoc;
        var parent = doc.Layers.Add("Selection parent", System.Drawing.Color.Blue);
        using var child = new Rhino.DocObjects.Layer { Name = "Selection child", ParentLayerId = doc.Layers[parent].Id };
        int layer = doc.Layers.Add(child);
        int line = doc.Linetypes.Add("Panel test dashed", new[] { 2.0, -1.0 });
        using var section = new Rhino.DocObjects.SectionStyle { HatchScale = 12.5, HatchIndex = 0 };
        var materials = new System.Collections.Generic.Dictionary<int, int>();
        foreach (int index in new[] { parent, layer })
        {
            var styled = doc.Layers[index];
            styled.LinetypeIndex = line;
            styled.RenderMaterialIndex = doc.Materials.Add();
            styled.SetCustomSectionStyle(section);
            doc.Layers.Modify(styled, index, true);
            materials[index] = doc.Layers[index].RenderMaterialIndex;
        }
        bool StylesIntact() => new[] { parent, layer }.All(index =>
        {
            var current = doc.Layers[index];
            using var style = current.GetCustomSectionStyle();
            return current.LinetypeIndex == line && current.RenderMaterialIndex == materials[index] &&
                style?.HatchScale == section.HatchScale && style.HatchIndex == section.HatchIndex;
        });
        Check(line >= 0 && materials.Values.All(value => value >= 0) && StylesIntact(), "both layers have custom linetype and material assignments");
        using var attributes = new Rhino.DocObjects.ObjectAttributes { LayerIndex = layer };
        var existing = doc.Objects.AddPoint(Point3d.Origin);
        var ordinary = doc.Objects.AddCurve(Poly());
        var hidden = doc.Objects.AddCurve(Poly());
        var locked = doc.Objects.AddCurve(Poly());
        var nested = doc.Objects.AddCurve(Poly(), attributes);
        var values = new[] { ordinary, ordinary, hidden, locked, nested }.Select(id => new GH_Curve(id)).ToArray();
        Check(values.All(c => c.LoadGeometry(doc)) && doc.Objects.Hide(hidden, true) && doc.Objects.Lock(locked, true) &&
            doc.Objects.Select(existing), "selectable, hidden and locked fixtures created");
        doc.Layers[layer].SetUserString("Panel fixture", "Keep");
        doc.Layers[layer].IsVisible = false;
        doc.Layers[layer].SetPersistentVisibility(false);
        var top = doc.Layers[parent];
        top.IsVisible = false;
        top.IsLocked = true;
        Check(doc.Layers.Modify(top, parent, true), "a parent layer is hidden and locked");
        using var fixture = await PanelFixture.Solve(assembly, values);
        var flags = assembly.GetType("BetterGhPanel.Runtime.ReferenceChanges", true)!;
        object Options(string names) => Enum.Parse(flags, names);
        object Plan() => Call(fixture.Component, "PrepareReferenceSelection", fixture.Snapshot, new[] { 0, 1, 2, 3, 4 }, null)
            ?? throw new InvalidOperationException("References unavailable");
        bool Selected(Guid id) => doc.Objects.FindId(id).IsSelected(false) > 0;
        var plan = Plan();
        Check(PropertyValue<int>(plan, "Count") == 4 && (int)Call(plan, "Ready", Options("None"))! == 1,
            "the menu counts distinct references and blocked objects");
        var result = (string)Call(plan, "Apply", Options("None"))!;
        Check(Selected(existing) && Selected(ordinary) && !Selected(hidden) && !Selected(locked) && !Selected(nested) &&
            doc.Objects.FindId(hidden).IsHidden && doc.Objects.FindId(locked).IsLocked && !doc.Layers[parent].IsVisible,
            "default adds to selection without editing objects or layers · " + result);
        var reveal = Options("Unhide, Unlock, ShowLayers, UnlockLayers");
        var stale = Plan();
        doc.Layers[layer].Name = "Updated child";
        Check(((string)Call(stale, "Apply", reveal)!).Contains("changed") && !doc.Layers[layer].IsVisible,
            "changed references cancel the open menu without edits");
        await fixture.Ready(() => fixture.Snapshot.Rows[4].Properties[PanelSearchMode.LayerName]!.Text == "Updated child");
        var snapshot = fixture.Snapshot;
        plan = Plan();
        Check((int)Call(plan, "Ready", Options("ShowLayers"))! == 1, "showing alone leaves the locked parent blocked");
        result = (string)Call(plan, "Apply", reveal)!;
        Check(Selected(existing) && Selected(ordinary) && Selected(hidden) && Selected(locked) && Selected(nested) &&
            doc.Layers[parent].IsVisible && !doc.Layers[parent].IsLocked,
            "explicit changes reveal and select referenced objects across nested layers · " + result);
        await fixture.Replaced(snapshot);
        Check(StylesIntact(), "revealing layers preserves linetype and material assignments");
        Check(doc.Layers[layer].GetUserString("Panel fixture") == "Keep" && doc.Layers[layer].ParentLayerId == doc.Layers[parent].Id,
            "showing a child preserves metadata and hierarchy");
        var undone = doc.Undo();
        Check(StylesIntact(), "undoing the reveal preserves linetype and material assignments");
        Check(undone && doc.Objects.FindId(hidden).IsHidden && doc.Objects.FindId(locked).IsLocked &&
            !doc.Layers[parent].IsVisible && doc.Layers[parent].IsLocked, "one Rhino undo restores object and layer edits");
    }

    private static PolyCurve Poly()
    {
        var poly = new PolyCurve();
        poly.Append(new Line(Point3d.Origin, new Point3d(3, 0, 0)));
        poly.Append(new Line(new Point3d(3, 0, 0), new Point3d(3, 4, 0)));
        return poly;
    }
    private static Brep Solid() => new Box(new BoundingBox(Point3d.Origin, new Point3d(2, 3, 4))).ToBrep();
    private static Brep Triangle() => Brep.CreatePlanarBreps(new PolylineCurve(new[] { Point3d.Origin, new Point3d(10, 0, 0),
        new Point3d(0, 10, 0), Point3d.Origin }), 1e-8).Single();
    private static bool Near(double? actual, double expected) => actual.HasValue && Math.Abs(actual.Value - expected) < Math.Max(1e-7, Math.Abs(expected) * 1e-7);
}
