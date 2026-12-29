using static SmokeAssertions;
using static PanelTestAdapter;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BetterGhPanel.Core;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Rhino;
using Rhino.Display;
using Rhino.FileIO;
using Rhino.Geometry;
using Forms = System.Windows.Forms;

// Preview keeps its own bounded copies: later changes to the source cannot reach
// it, hostile values are never called, and native memory is limited and released.
internal static class PreviewSafetyChecks
{
    private static readonly Func<bool> Always = () => true;

    internal static async Task Run(Assembly assembly)
    {
        var clipboard = Forms.Clipboard.GetDataObject();
        try
        {
            object highlight = NewHighlight(assembly);
            VerifySourceChanges(assembly, highlight);
            await VerifyLimits(highlight);
            VerifyReplacementWhileCopying(highlight);
            VerifyResources(highlight);
            VerifyFrame(assembly);
            VerifyCopy(assembly, highlight);
            await VerifyDrawing(assembly);
            VerifyWrappedText(assembly);
            await VerifyColumnSearch(assembly);
            await VerifyGroupPathCopy(assembly);
        }
        finally { if (clipboard == null) Forms.Clipboard.Clear(); else Forms.Clipboard.SetDataObject(clipboard, true); }
    }

    private static void VerifyWrappedText(Assembly assembly)
    {
        using var bitmap = new Bitmap(160, 160);
        using var graphics = Graphics.FromImage(bitmap);
        using var font = new Font("Arial", 11, GraphicsUnit.Pixel);
        using var renderer = (IDisposable)Activator.CreateInstance(assembly.GetType("BetterGhPanel.UI.CanvasRowRenderer", true)!,
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { graphics, 1, false }, null)!;
        string value = "one\ntwo\nthree\nfour\nfive\nsix";
        void Draw() => Call(renderer, "DrawValue", graphics, value, font, Color.Black, new RectangleF(0, 0, 120, 150), false);
        float Height(float available, int page) => (float)Call(renderer, "MeasureRow", graphics, available, page, (Action)Draw)!;
        Check(Height(150, 0) > 60 && !PropertyValue<bool>(renderer, "HasMore"), "Six lines fit in a tall wrapped row");
        Draw();
        Check(Enumerable.Range(60, 40).Any(y => Enumerable.Range(0, 80).Any(x => bitmap.GetPixel(x, y).A > 0)),
            "Wrapped text paints below the old three-line limit");
        Check(Height(48, 0) == 48 && PropertyValue<bool>(renderer, "HasMore"), "A short panel has a continuation");
        Height(48, 1);
        Check(!PropertyValue<bool>(renderer, "HasMore"), "The continuation reaches the end");
        value = string.Join(" ", Enumerable.Repeat("long text", 12));
        Check(Height(150, 0) > 46, "Continuous prose wraps without explicit newlines");
    }

    private static void VerifySourceChanges(Assembly assembly, object highlight)
    {
        bool Unavailable(IGH_Goo value)
        {
            Set(highlight, value);
            return Count(highlight) == 0 && Partial(highlight) && !Bounds(assembly, value).IsValid;
        }

        var point = new GH_Point(new Point3d(1, 2, 3));
        var group = new GH_GeometryGroup(); group.Objects.Add(point);
        var wrapper = new GH_GeometricGooWrapper(group);
        Set(highlight, wrapper);
        point.Value = new Point3d(100, 0, 0);
        group.Objects.Clear(); group.Objects.Add(group);
        Check(Count(highlight) == 1 && Box(highlight).Contains(new Point3d(1, 2, 3)) && !Box(highlight).Contains(new Point3d(100, 0, 0)),
            "moving a point and making its group cyclic leaves the existing preview unchanged");
        Check(Unavailable(wrapper), "a cyclic group is skipped by the next preview and by Frame");
        group.Objects.Clear(); group.Objects.Add(new GH_Point(new Point3d(25, 0, 0)));
        Set(highlight, wrapper);
        Check(Box(highlight).Contains(new Point3d(25, 0, 0)), "the group previews again once it is no longer cyclic");

        var objectSelf = new GH_ObjectWrapper(); objectSelf.Value = objectSelf;
        var self = new GH_GeometricGooWrapper();
        typeof(GH_GeometricGooWrapper).GetField("m_goo", AnyInstance)!.SetValue(self, self);
        var deep = new GH_GeometryGroup(); var current = deep;
        for (int i = 0; i < 80; i++) { var child = new GH_GeometryGroup(); current.Objects.Add(child); current = child; }
        current.Objects.Add(new GH_Point(Point3d.Origin));
        HostileCurve.Calls = 0;
        Check(Unavailable(objectSelf) && Unavailable(self) && Unavailable(deep) && Unavailable(new HostileCurve()) && HostileCurve.Calls == 0,
            "self-wrapped, very deep and hostile values are skipped uncalled");

        var holder = new GH_Curve { Value = new LineCurve(Point3d.Origin, new Point3d(3, 0, 0)) };
        var curveGroup = new GH_GeometryGroup(); curveGroup.Objects.Add(holder);
        foreach (var source in new IGH_Goo[] { holder, curveGroup })
        {
            Set(highlight, source);
            double before = Box(highlight).Max.X;
            holder.Value.SetEndPoint(new Point3d(before * 10, 0, 0));
            bool unchanged = Box(highlight).Max.X == before;
            Set(highlight, source);
            Check(unchanged && Box(highlight).Max.X == before * 10, "editing a curve in place changes only the next preview: " + source.GetType().Name);
        }
        holder.Value = new HostileLineCurve();
        HostileLineCurve.Calls = 0;
        Check(Unavailable(holder) && HostileLineCurve.Calls == 0, "a hostile curve in a stock holder is skipped uncalled");
    }

    private static async Task VerifyLimits(object highlight)
    {
        const int limit = 1000, total = 1100;
        Call(highlight, "SetPreviewLimit", limit);
        var values = Enumerable.Range(0, total).Select(i => (IGH_Goo?)new GH_Point(new Point3d(i, 0, 0))).ToArray();
        var result = Rows(total);
        foreach (bool labels in new[] { false, true })
        {
            Call(highlight, "Clear");
            Call(highlight, "SetOrderResult", labels ? result : null);
            Scope(highlight, values, result);
            Check(Count(highlight) == limit && Partial(highlight), "a preview stops at its limit and says so, labels=" + labels);
            Check(Enumerable.Range(limit, total - limit).All(i =>
            {
                Scope(highlight, values, result, i);
                return Box(highlight).Contains(new Point3d(i, 0, 0));
            }), "selecting a row past the limit shows it, labels=" + labels);
        }
        Call(highlight, "Clear");
        // Display resources are released on Rhino's idle event.
        await PanelFixture.Wait(() => Retained(highlight) == 0);

        var many = new GH_GeometryGroup();
        for (int i = 0; i < 300_000; i++) many.Objects.Add(new GH_Point(new Point3d(i, 0, 0)));
        Set(highlight, many);
        Check(Count(highlight) == 0 && Partial(highlight), "a group over the size limit is skipped whole");
        var shared = new GH_GeometryGroup();
        for (int i = 0; i < 300; i++) shared.Objects.Add(new GH_Point(new Point3d(i, 0, 0)));
        Set(highlight, Enumerable.Repeat<IGH_Goo>(shared, limit).ToArray());
        Check(Count(highlight) is > 0 and < limit && Partial(highlight), "many groups share one work limit");
        Set(highlight, new GH_Curve { Value = new PolylineCurve(Enumerable.Range(0, 2049).Select(i => new Point3d(i, i % 2, 0))) });
        Check(Count(highlight) == 1 && Box(highlight).Max.X == 2048, "a long polyline previews through Rhino's own copy");
        Set(highlight, new GH_Curve { Value = new PolylineCurve(Enumerable.Range(0, 1_048_577).Select(i => new Point3d(i, i % 2, 0))) });
        Check(Count(highlight) == 0 && Partial(highlight) && Retained(highlight) == 0, "a curve over the native size limit is not copied");

        // Leave one free byte of the memory budget, as other previews and unfinished copies can.
        var reserved = highlight.GetType().GetField("_stagedBytes", AnyInstance)!;
        reserved.SetValue(highlight, (long)highlight.GetType().GetField("MaxRetainedBytes", AnyStatic)!.GetRawConstantValue()! - 1);
        Set(highlight, new GH_Point(Point3d.Origin), new GH_Curve { Value = new LineCurve(Point3d.Origin, new Point3d(1, 0, 0)) });
        Check(Count(highlight) == 0 && Partial(highlight), "nothing is previewed when it would exceed the memory budget");
        reserved.SetValue(highlight, 0L);
        Set(highlight, new GH_Point(Point3d.Origin));
        Check(Count(highlight) == 1, "previews return when memory is free again");
        Call(highlight, "Clear");
        Call(highlight, "SetPreviewLimit", 5000);
    }

    private static void VerifyReplacementWhileCopying(object highlight)
    {
        var replacement = new GH_Point(new Point3d(50, 0, 0));
        Set(highlight, replacement);
        long expected = Retained(highlight);
        var group = new GH_GeometryGroup();
        for (int i = 0; i < 2; i++)
        {
            var brep = new GH_Brep { Value = Solid() };
            Check(brep.Value.UserData.Add(new HookedUserData()), "metadata with a callback is attached to a Brep");
            group.Objects.Add(brep);
        }
        // Replace the preview while the second Brep is copied, when the first copy already exists.
        int before = HookedUserData.Live;
        bool held = false;
        void Copying()
        {
            held = HookedUserData.Live == before + 2;
            if (held) Set(highlight, replacement); else HookedUserData.Hook = Copying;
        }
        HookedUserData.Hook = Copying;
        Set(highlight, group);
        Check(held && Count(highlight) == 1 && Box(highlight).Min.X == 50 && Retained(highlight) == expected,
            "a preview replaced while it is being copied gives way to the new one");
        Check(HookedUserData.Live == before, "the native copies made for the replaced preview are deleted");
        Call(highlight, "Clear");
    }

    private static void VerifyResources(object highlight)
    {
        var mesh = new GH_Mesh(Mesh.CreateFromBox(new BoundingBox(Point3d.Origin, new Point3d(1, 1, 1)), 1, 1, 1));
        mesh.Value.VertexColors.CreateMonotoneMesh(Color.Aqua);
        Set(highlight, new GH_Curve(new PolylineCurve(new[] { Point3d.Origin, new Point3d(1, 0, 0), new Point3d(1, 1, 0) })), mesh,
            new GH_Box(new Box(new BoundingBox(Point3d.Origin, new Point3d(2, 2, 2)))));
        var resources = new List<GeometryBase>();
        foreach (object pair in FieldValue<IEnumerable>(highlight, "_entries"))
            foreach (object leaf in FieldValue<IEnumerable>(PropertyValue<object>(pair, "Value"), "Leaves"))
                foreach (string field in new[] { "_owned", "_boxMesh" })
                    if (FieldValue<object?>(leaf, field) is GeometryBase owned) resources.Add(owned);
        Check(resources.Count == 3 && resources.All(value => !value.Disposed), "the curve, mesh and box previews own native copies");
        Check(resources.OfType<Mesh>().Single(value => value.VertexColors.Count > 0).VertexColors.SequenceEqual(mesh.Value.VertexColors),
            "a mesh preview keeps its vertex colours");
        Call(highlight, "Clear");
        Check(resources.All(value => value.Disposed) && Retained(highlight) == 0 && !Box(highlight).IsValid, "clearing the preview disposes every native copy");
    }

    private static void VerifyFrame(Assembly assembly)
    {
        object Frame(params IGH_Goo?[] values) => CallStatic(assembly, "PanelGeometryActions", "FrameWithSnapshot", values, Always, Always, null)!;
        var cycle = new GH_GeometryGroup(); cycle.Objects.Add(cycle);
        object framed = Frame(new GH_Point(new Point3d(1, 2, 3)), cycle);
        Check(PropertyValue<bool>(framed, "Success") && PropertyValue<int>(framed, "Skipped") == 1, "Frame reports the value it skipped");
        framed = Frame(Points(2200));
        Check(PropertyValue<bool>(framed, "Success") && PropertyValue<bool>(framed, "Exhausted"), "Frame reports reaching its row limit");

        var custom = new CustomPreview();
        Check(Bounds(assembly, custom).Contains(new Point3d(7, 0, 0)) && PropertyValue<bool>(Frame(custom), "Success"), "a custom preview type can be framed on its own");
        custom.Calls = 0;
        var group = new GH_GeometryGroup(); group.Objects.Add(custom);
        Check(!Bounds(assembly, group).IsValid && !Bounds(assembly, new GH_GeometricGooWrapper(custom)).IsValid && custom.Calls == 0,
            "a custom preview type inside a group or wrapper is never called");
    }

    private static void VerifyCopy(Assembly assembly, object highlight)
    {
        object Copy(params IGH_Goo?[] values) => CallStatic(assembly, "PanelGeometryActions", "CopyGeometryWithSnapshot", values,
            RhinoDoc.ActiveDoc.ModelUnitSystem, RhinoDoc.ActiveDoc.ModelAbsoluteTolerance, Always, Always, null, false)!;
        object limited = Copy(Points(2200));
        Check(PropertyValue<bool>(limited, "Success") && PropertyValue<bool>(limited, "Exhausted"), "Copy reports reaching its row limit");

        var curve = new GH_Curve(new LineCurve(Point3d.Origin, new Point3d(3, 0, 0)));
        curve.Value.UserDictionary.Set("panel-test", "preserve");
        Set(highlight, curve);
        Call(highlight, "Clear");
        var poly = new PolyCurve();
        poly.Append(new Line(Point3d.Origin, new Point3d(1, 0, 0)));
        poly.Append(new Line(new Point3d(1, 0, 0), new Point3d(2, 1, 0)));
        Check(poly.UserData.Add(new HookedUserData()) && poly.SegmentCurve(0).UserData.Add(new HookedUserData()), "custom metadata is attached to a polycurve and its segment");
        object copied = Copy(new GH_Point(new Point3d(5, 0, 0)), curve, new GH_Curve { Value = poly });
        var data = Forms.Clipboard.GetData("Rhino 8 3DM Geometry");
        if (data is Stream stream) { using var bytes = new MemoryStream(); stream.Position = 0; stream.CopyTo(bytes); data = bytes.ToArray(); }
        using var archive = File3dm.FromByteArray((byte[])data!);
        // Rhino's object table returns null by index, which LINQ would use.
        var geometry = new List<GeometryBase>();
        foreach (var item in archive.Objects) geometry.Add(item.Geometry);
        var pasted = geometry.OfType<PolyCurve>().Single();
        Check(PropertyValue<bool>(copied, "Success") && PropertyValue<int>(copied, "Count") == 3 && PropertyValue<int>(copied, "Skipped") == 0 &&
            geometry.OfType<LineCurve>().Single().UserDictionary.GetString("panel-test") == "preserve" &&
            pasted.UserData.Find(typeof(HookedUserData)) != null && pasted.SegmentCurve(0).UserData.Find(typeof(HookedUserData)) != null,
            "Copy puts the geometry and its metadata, including nested custom metadata, on the Rhino clipboard");
        Check(curve.Value.UserDictionary.GetString("panel-test") == "preserve" && poly.UserData.Count == 1 && poly.SegmentCurve(0).UserData.Count == 1,
            "Copy leaves the source metadata unchanged");
    }

    private static async Task VerifyDrawing(Assembly assembly)
    {
        var rhino = RhinoDoc.ActiveDoc;
        var view = rhino.Views.Add("Preview fixture", DefinedViewportProjection.Top, new Rectangle(0, 0, 640, 480), false);
        rhino.Views.ActiveView = view;
        view.ActiveViewport.ConstructionGridVisible = view.ActiveViewport.ConstructionAxesVisible = view.ActiveViewport.WorldAxesVisible = false;
        // ZoomBoundingBox and DisplayPipeline.DrawToBitmap both need a Rhino window.
        view.ActiveViewport.SetCameraTarget(new Point3d(20, 0, 0), true);
        using var fixture = await PanelFixture.Solve(assembly, new GH_Point(new Point3d(-20, 0, 0)),
            new GH_Line(new Line(new Point3d(20, -5, 0), new Point3d(20, 5, 0))), new GH_Number(42));
        var document = fixture.Document;
        document.Properties.KeepOpen = true;
        document.PreviewColourSelected = Color.FromArgb(255, 0, 230, 40);
        var snapshot = fixture.Snapshot;
        void Highlight(params int[] rows) => Call(fixture.Component, "HighlightRows", snapshot, rows);
        BoundingBox Rebuilt() { Call(document, "CreatePreviewCaches"); return document.PreviewBoundingBox; }

        var before = fixture.Output;
        string framed = (string)Call(fixture.Component, "FrameRowsWithCompletion", snapshot, new[] { 0, 2 }, null)!;
        object?[] copy = { snapshot, new[] { 0, 2 }, null, null, false };
        Check(framed.Contains("1 skipped") && (bool)Call(fixture.Component, "TryCopyGeometryWithCompletion", copy)! && ((string)copy[3]!).Contains("1 skipped") &&
            before.SequenceEqual(fixture.Output), "Frame and Copy on panel rows report what they skipped and leave D unchanged");
        var existing = rhino.Objects.Select(obj => obj.Id).ToHashSet();
        object?[] bake = { snapshot, new[] { 0, 2 }, null, null, true };
        Check((bool)Call(fixture.Component, "TryCopyGeometryWithCompletion", bake)! && ((string)bake[3]!).Contains("1 skipped"),
            "Bake reports skipped non-geometry");
        var baked = rhino.Objects.Where(obj => !existing.Contains(obj.Id)).ToArray();
        Check(baked.Length == 1 && baked[0].Attributes.LayerIndex == rhino.Layers.CurrentLayerIndex &&
            before.SequenceEqual(fixture.Output), "Bake adds only the selected geometry to the current layer and leaves D unchanged");
        foreach (var obj in baked) rhino.Objects.Delete(obj.Id, true);
        view.ActiveViewport.SetCameraTarget(new Point3d(20, 0, 0), true);

        Highlight(0);
        Check(Rebuilt().Contains(new Point3d(-20, 0, 0)), "selecting a row updates Grasshopper's preview bounds");
        document.IsModified = false;
        Highlight(1);
        // A redraw may already have rebuilt the cache.
        Check(!(bool)Call(document, "HasPreviewCaches")! || document.PreviewBoundingBox.Contains(new Point3d(20, 5, 0)),
            "selecting another row drops Grasshopper's cached preview");
        var bounds = Rebuilt();
        Check(!document.IsModified && bounds.Contains(new Point3d(20, 5, 0)) && !bounds.Contains(new Point3d(-20, 0, 0)),
            "selecting another row replaces the preview bounds without a new solution or an unsaved change");
        Check(GreenPixels(view) > 25, "the selected line is drawn in the viewport");
        document.PreviewFilter = GH_PreviewFilter.Selected;
        Call(fixture.Component.Attributes, "SelectForRowPreview");
        Check(fixture.Component.Attributes.Selected && GreenPixels(view) > 25, "Row click selects Panel+ in selected-only mode");
        fixture.Component.Attributes.Selected = false;
        Check(GreenPixels(view) == 0, "Deselecting Panel+ hides row highlights");
        fixture.Component.Attributes.Selected = true;
        Check(GreenPixels(view) > 25, "Reselecting Panel+ restores row highlights");
        Highlight();
        Check(GreenPixels(view) == 0, "clearing the selection removes it from the viewport");
        document.Properties.KeepOpen = false;
    }

    private static async Task VerifyGroupPathCopy(Assembly assembly)
    {
        using var fixture = await PanelFixture.Solve(assembly, new GH_String("A"));
        var panel = fixture.Component;
        var partner = (Grasshopper.Kernel.Parameters.Param_GenericObject)panel.Params.Input[1];
        partner.PersistentData.Append(new GH_Number(4), new Grasshopper.Kernel.Data.GH_Path(0));
        partner.ExpireSolution(false);
        fixture.Solve();
        Call(panel, "SetStatsGrouping", true, PanelStatKinds.Sum, false, true);
        await fixture.Ready(() => fixture.Result.BranchStats?.ContainsKey("{0;0}") == true);
        var action = Enum.Parse(typeof(PanelQueryOptions).Assembly.GetType("BetterGhPanel.Core.PanelRowAction", true)!, "CopyPath");
        var copy = (Task<string>)Call(panel, "CopyAddressesAsync", fixture.Snapshot, Array.Empty<int>(), action, "{0;0}")!;
        await PanelFixture.Wait(() => copy.IsCompleted);
        Check(Forms.Clipboard.GetText() == "{0;0}", "Copy path accepts a generated statistics path outside the source tree: " + await copy);
    }

    private static async Task VerifyColumnSearch(Assembly assembly)
    {
        using var fixture = await PanelFixture.Solve(assembly, new GH_Number(10), new GH_Number(20));
        Call(fixture.Component, "AddColumn");
        var column = (Grasshopper.Kernel.Parameters.Param_GenericObject)fixture.Component.Params.Input[2];
        column.PersistentData.AppendRange(new IGH_Goo[] { new GH_Number(-6), new GH_Number(1) }, new Grasshopper.Kernel.Data.GH_Path(0));
        column.ExpireSolution(false);
        fixture.Solve();
        PanelFormula.TryCompile("abs(x)", out var abs, out _);
        Call(fixture.Component, "SetColumnFormula", column.InstanceGuid, abs);
        var options = new PanelQueryOptions { SearchPaired = true, SearchColumn = column.InstanceGuid,
            SearchMode = PanelSearchMode.Value, Search = "> 5" };
        Call(fixture.Component, "UpdateSearchTarget", options);
        await fixture.Ready(() => fixture.Result.RowPositions.SequenceEqual(new[] { 0 }));
        Check(fixture.Result.Snapshot.Rows[0].NumericValue == 10, "Added column formula filters D without transforming D");
        Call(fixture.Component, "SetMultiline", true);
        Call(fixture.Component, "SetCanvasSize", (1600f, 360f, false));
        Call(fixture.Component, "SetColumnWidth", column.InstanceGuid, 720f);
        var archive = new GH_IO.Serialization.GH_Archive();
        Check(archive.AppendObject(fixture.Component, "Panel"), "Write column settings");
        var restored = PanelFixture.NewPanel(assembly);
        Check(archive.ExtractObject(restored, "Panel"), "Read column settings");
        var saved = PropertyValue<PanelQueryOptions>(PropertyValue<object>(restored, "Session"), "Options");
        Check(saved.SearchColumn == restored.Params.Input[2].InstanceGuid &&
            FieldValue<Dictionary<Guid, PanelFormula>>(restored, "_columnFormulas")[saved.SearchColumn].Text == "abs(x)",
            "Search target and formula survive a save and reload");
        Check(PropertyValue<bool>(restored, "Multiline") && PropertyValue<float>(restored, "CanvasWidth") == 1600 &&
            FieldValue<Dictionary<Guid, float>>(restored, "ColumnWidths")[saved.SearchColumn] == 720,
            "Wrapped rows, wide panel and wide column survive a save and reload");
    }

    private static int GreenPixels(RhinoView view)
    {
        using var bitmap = ViewCapture.CaptureToBitmap(new ViewCaptureSettings(view, new Size(640, 480), 96));
        int green = 0;
        for (int y = 0; y < bitmap.Height; y++) for (int x = 0; x < bitmap.Width; x++)
        { var c = bitmap.GetPixel(x, y); if (c.G > c.R + 40 && c.G > c.B + 40) green++; }
        return green;
    }

    private static object NewHighlight(Assembly assembly) =>
        Activator.CreateInstance(assembly.GetType("BetterGhPanel.Runtime.PanelGeometryHighlight", true)!, true)!;
    private static IGH_Goo[] Points(int count) => Enumerable.Range(0, count).Select(i => (IGH_Goo)new GH_Point(new Point3d(i, 0, 0))).ToArray();
    private static Brep Solid() => new Box(new BoundingBox(Point3d.Origin, new Point3d(2, 3, 4))).ToBrep();
    private static PanelQueryResult Rows(int count) => PanelQueryEngine.Execute(new PanelSnapshot(
        Enumerable.Range(0, count).Select(i => new PanelRow(i, "{0}", "Point", "", null)).ToArray(), new[] { new PanelBranch("{0}", count) }), new PanelQueryOptions());
    // Previews every row. A new query result makes each call a new preview, as a new solution does.
    private static void Set(object highlight, params IGH_Goo?[] values) => Scope(highlight, values, Rows(values.Length));
    private static void Scope(object highlight, IGH_Goo?[] values, PanelQueryResult result, params int[] selected) =>
        Call(highlight, "SetScopeChecked", values, result, true, selected, Always, null, false);
    private static BoundingBox Box(object highlight) => PropertyValue<BoundingBox>(highlight, "ClippingBox");
    private static int Count(object highlight) => PropertyValue<int>(highlight, "PreviewCount");
    private static long Retained(object highlight) => PropertyValue<long>(highlight, "RetainedBytes");
    private static bool Partial(object highlight) => PropertyValue<string>(highlight, "Status").Contains("partial");
    // Frame's own bounds step, without moving the camera.
    private static BoundingBox Bounds(Assembly assembly, IGH_Goo value)
    {
        object budget = Activator.CreateInstance(assembly.GetType("BetterGhPanel.Runtime.PanelGeometrySources+OperationBudget", true)!, true)!;
        try
        {
            object inspected = CallStatic(assembly, "PanelGeometrySources", "Inspect", value, budget, true, null, null)!;
            return (BoundingBox)CallStatic(assembly, "PanelGeometryActions", "Bounds", inspected, budget, Always)!;
        }
        catch (TargetInvocationException) { return BoundingBox.Empty; }
    }

    private sealed class CustomPreview : GH_Point, IGH_PreviewData
    {
        internal int Calls;
        BoundingBox IGH_PreviewData.ClippingBox { get { Calls++; return new BoundingBox(new Point3d(7, 0, 0), new Point3d(7, 0, 0)); } }
        void IGH_PreviewData.DrawViewportWires(GH_PreviewWireArgs args) { }
        void IGH_PreviewData.DrawViewportMeshes(GH_PreviewMeshArgs args) { }
    }
}
