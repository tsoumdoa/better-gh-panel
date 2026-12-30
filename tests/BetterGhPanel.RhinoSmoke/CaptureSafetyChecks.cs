using static SmokeAssertions;
using static PanelTestAdapter;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BetterGhPanel.Core;
using GH_IO.Serialization;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

// Capture must describe hostile, cyclic and unsupported values without running their code.
internal static class CaptureSafetyChecks
{
    // Needs Grasshopper's assemblies but no running Rhino.
    internal static void VerifyManaged(Assembly assembly)
    {
        VerifyHostileAndCyclicValues(assembly);
        VerifyText(assembly);
        VerifyBudgets(assembly);
        VerifyStockTypeNames(assembly);
    }

    internal static void VerifyNative(Assembly assembly)
    {
        VerifyValidity(assembly);
        VerifyNestedUserData(assembly);
        VerifySavedSettings(assembly);
    }

    private static PanelSnapshot Capture(Assembly assembly, GH_Structure<IGH_Goo> tree, out IGH_Goo?[] items)
    {
        var args = new object?[] { tree, null, PanelUnitConversion.None, "mm" };
        var snapshot = (PanelSnapshot)CallStatic(assembly, "SnapshotCapture", "Capture", args)!;
        items = (IGH_Goo?[])args[1]!;
        return snapshot;
    }
    private static PanelSnapshot Capture(Assembly assembly, params IGH_Goo[] values) => Capture(assembly, Tree(values), out _);
    private static GH_Structure<IGH_Goo> Tree(params IGH_Goo[] values)
    {
        var tree = new GH_Structure<IGH_Goo>();
        tree.AppendRange(values, new GH_Path(0));
        return tree;
    }
    private static GH_GeometryGroup Group(string name, params IGH_GeometricGoo?[] children)
    {
        var group = new GH_GeometryGroup { Name = name };
        foreach (var child in children) group.Objects.Add(child!);
        return group;
    }
    private static GH_GeometryGroup Slots(string name, int count) => Group(name, new IGH_GeometricGoo?[count]);

    private static void VerifyHostileAndCyclicValues(Assembly assembly)
    {
        var curve = new HostileCurve();
        var number = new HostileNumber();
        var pair = Slots("Facade A", 2);
        var single = Slots("Facade A", 1);
        var unnamed = Slots("", 0);
        var blank = Slots("  ", 0);
        var objectWrapper = new GH_ObjectWrapper(pair);
        var wrapper = new GH_GeometricGooWrapper(pair);
        var nested = new GH_GeometricGooWrapper(wrapper);
        var wrappedNumber = new GH_ObjectWrapper(number);
        var wrappedCurve = new GH_GeometricGooWrapper(curve);
        var unknown = Group("Unknown", curve);
        var wrappedUnknown = new GH_GeometricGooWrapper(unknown);
        var mixed = Group("Mixed", curve, new GH_Curve());
        // Do not hand cycles to the stock panel, a persistent parameter or the solver:
        // Grasshopper may recurse before the plugin is called.
        var cycleA = Group("Cycle A"); var cycleB = Group("Cycle B", cycleA); cycleA.Objects.Add(cycleB);
        var invalidA = Group("A"); var invalidB = Group("B", invalidA); invalidA.Objects.Add(invalidB); invalidA.Objects.Add(new GH_Curve());
        var self = new GH_GeometricGooWrapper();
        typeof(GH_GeometricGooWrapper).GetField("m_goo", AnyInstance)!.SetValue(self, self);
        var objectSelf = new GH_ObjectWrapper(); objectSelf.Value = objectSelf;

        var tree = Tree(pair, single, unnamed, blank, objectWrapper, wrapper, nested, curve, number, wrappedNumber, wrappedCurve,
            unknown, wrappedUnknown, mixed, cycleA, cycleB, invalidA, invalidB, self, objectSelf);
        HostileNumber.Calls = HostileCurve.Calls = 0;
        var snapshot = Capture(assembly, tree, out var items);
        PanelRow Row(IGH_Goo value) => snapshot.Rows[Array.FindIndex(items, item => ReferenceEquals(item, value))];
        bool All(PanelValidity validity, params IGH_Goo[] values) => values.All(value => Row(value).Validity == validity);

        Check(items.SequenceEqual(tree.Branches[0]) && HostileNumber.Calls == 0 && HostileCurve.Calls == 0,
            "Capture keeps the source objects and never calls a hostile getter");
        Check(Row(pair).DisplayValue == "Group (Facade A) with 2 objects" && Row(single).DisplayValue == "Group (Facade A) with 1 object" &&
            Row(objectWrapper).DisplayValue == Row(pair).DisplayValue && Row(unnamed).DisplayValue == "Empty Group" &&
            Row(blank).DisplayValue == "Empty Group (  )" && Row(cycleA).DisplayValue == "Group (Cycle A) with 1 object",
            "Groups, including cyclic ones, keep Grasshopper's summary text");
        Check(Row(pair).TypeName == "Group" && Row(objectWrapper).TypeName == "Goo" && Row(wrapper).TypeName == "{Group}" &&
            Row(nested).TypeName == "{{Group}}" && Row(wrappedUnknown).TypeName == "{Group}" && Row(wrappedNumber).TypeName == "Goo" &&
            new IGH_Goo[] { curve, number, wrappedCurve }.All(value => !Row(value).TypeIdentityAvailable),
            "Wrappers keep the type names saved filters use; hostile types are reported as unavailable");
        Check(All(PanelValidity.Unverified, curve, number, wrappedCurve, unknown, wrappedUnknown, cycleA, cycleB, self, objectSelf) &&
            All(PanelValidity.VerifiedInvalid, mixed, invalidA, invalidB),
            "Cycles and unknown values stay unverified; a known invalid member makes its group invalid");

        var filter = PanelQueryEngine.Execute(snapshot, new PanelQueryOptions { TypeName = "{Group}", Search = "Facade A" });
        int position = Array.IndexOf(items, wrapper);
        var addresses = snapshot.Rows.Select((_, i) => snapshot.SourceAddressAt(i)).ToArray();
        var paired = Tree(items.Select((_, i) => (IGH_Goo)new GH_String("F" + i)).ToArray());
        var data = (GH_Structure<IGH_Goo>)CallStatic(assembly, "PanelTreeOperations", "Filter", tree, filter)!;
        var selected = (GH_Structure<IGH_Goo>)CallStatic(assembly, "PanelTreeOperations", "Select", tree, filter.RowPositions)!;
        var mask = (GH_Structure<GH_Boolean>)CallStatic(assembly, "PanelOutputOperations", "Mask", tree, addresses, filter.RowPositions)!;
        var pairing = CallStatic(assembly, "PanelOutputOperations", "Pair", tree, paired, addresses, 0, false, false, false, null, false)!;
        var values = (GH_Structure<IGH_Goo>)Call(pairing, "Output", filter, filter.RowPositions, filter.BranchPaths, false, false, false)!;
        Check(filter.RowPositions.SequenceEqual(new[] { position }) && ReferenceEquals(data.AllData(false).Single(), wrapper) &&
            ReferenceEquals(selected.AllData(false).Single(), wrapper) && ((GH_String)values.AllData(false).Single()).Value == "F" + position &&
            mask.Branches[0].Select(flag => flag.Value).SequenceEqual(items.Select((_, i) => i == position)),
            "A type filter gives the same row on D, S, B and F, with the original object on D and S");

        var unset = new GH_Number(Rhino.RhinoMath.UnsetValue);
        var converted = (GH_Structure<IGH_Goo>)CallStatic(assembly, "PanelUnitOperations", "Apply",
            Tree(number, unset, new GH_Number(2000)), PanelUnitConversion.MillimetersToMeters)!;
        Check(ReferenceEquals(converted.Branches[0][0], number) && ReferenceEquals(converted.Branches[0][1], unset) &&
            ((GH_Number)converted.Branches[0][2]).Value == 2 && CallStatic(assembly, "GeometryHints", "DescribeCaptured", curve, null, "mm") == null &&
            HostileNumber.Calls == 0 && HostileCurve.Calls == 0,
            "Unit conversion and geometry descriptions pass hostile and unset values through uncalled");
    }

    private static void VerifyText(Assembly assembly)
    {
        // Names and alpha follow Grasshopper's own text, which panels and saved searches show.
        var colours = new[] { Color.FromArgb(255, 12, 34, 56), Color.FromArgb(128, 12, 34, 56), Color.FromArgb(0, 12, 34, 56), Color.Red, Color.Transparent };
        var stock = colours.Select(colour => { var text = new GH_String(); return text.CastFrom(new GH_Colour(colour)) ? text.Value : null; });
        Check(Capture(assembly, colours.Select(colour => (IGH_Goo)new GH_Colour(colour)).ToArray()).Rows.Select(row => row.DisplayValue).SequenceEqual(stock),
            "Colour text matches Grasshopper's conversion");
        var rows = Capture(assembly, new GH_String(""), null!, new GH_Interval(new Interval(-2.5, 5.75)),
            new GH_Interval2D(new UVInterval(new Interval(1, 2), new Interval(3, 4))),
            new GH_Guid(Guid.Parse("7d55d72e-8547-43c4-a231-cb78e82900cc")), new GH_Time(new DateTime(2026, 10, 27, 15, 16, 17))).Rows;
        Check(rows[0].StringValue == "" && rows[0].DisplayValue == "" && rows[1].IsNull && rows[1].DisplayValue == "<null>" &&
            rows[2].DisplayValue == "-2.5 To 5.75" && rows[3].DisplayValue == "u:{1 To 2} v:{3 To 4}" &&
            rows[4].DisplayValue == "7d55d72e-8547-43c4-a231-cb78e82900cc" &&
            rows[5].DisplayValue.Contains("2026-10-27") && rows[5].DisplayValue.Contains("15:16:17"),
            "Empty text, null, domains, GUIDs and times keep their values");
    }

    private static void VerifyBudgets(Assembly assembly)
    {
        var deep = Slots("deep", 0); var next = deep;
        for (int i = 0; i < 100; i++) { var child = Slots("nested", 0); next.Objects.Add(child); next = child; }
        // Together the groups exceed the work limit for one capture.
        var groups = Enumerable.Range(0, 1100).Select(i => Slots("group " + i, 120));
        var rows = Capture(assembly, new IGH_Goo[] { deep }.Concat(groups).Append(new GH_Number(3)).ToArray()).Rows;
        Check(rows[0].Validity == PanelValidity.Unverified && rows[1100].Validity == PanelValidity.Unverified &&
            rows[1100].TypeIdentityAvailable && rows[1100].DisplayValue == "Group (group 1099) with 120 objects" &&
            rows[1101].Validity == PanelValidity.VerifiedValid,
            "Deep and numerous groups stop at the work limit but keep their summaries, and later plain rows still verify");
    }

    // Type names are saved in filters, so the plugin's table must match the installed Grasshopper.
    private static void VerifyStockTypeNames(Assembly assembly)
    {
        const string TypeNameAttribute = "Grasshopper.Kernel.Types.TypeNameAttribute";
        var mismatches = new List<string>();
        int kernel = 0, model = 0;
        foreach (var type in typeof(IGH_Goo).Assembly.GetTypes().Where(type => typeof(IGH_Goo).IsAssignableFrom(type) &&
            !type.IsInterface && !type.IsAbstract && !type.ContainsGenericParameters && type != typeof(GH_ObjectWrapper) && type != typeof(GH_GeometricGooWrapper)))
        {
            bool isKernel = type.Namespace == "Grasshopper.Kernel.Types";
            if (!isKernel && type.Namespace?.StartsWith("Grasshopper.Rhinoceros", StringComparison.Ordinal) != true) continue;
            var map = type.GetInterfaceMap(typeof(IGH_Goo));
            var getter = map.TargetMethods[Array.FindIndex(map.InterfaceMethods, member => member.Name == "get_TypeName")];
            // Read the name without calling the getter: a constant it returns, or the model types' attribute.
            byte[]? il = getter.GetMethodBody()?.GetILAsByteArray();
            string? name = il?.Length == 6 && il[0] == 0x72 && il[5] == 0x2a ? getter.Module.ResolveString(BitConverter.ToInt32(il, 1)) :
                getter.DeclaringType?.FullName is "Grasshopper.Rhinoceros.ModelData" or "Grasshopper.Rhinoceros.ModelValue"
                    ? type.GetCustomAttributesData().SingleOrDefault(item => item.AttributeType.FullName == TypeNameAttribute)?.ConstructorArguments[0].Value as string : null;
            if (name == null) continue;
            if (isKernel) kernel++; else model++;
            if ((string?)CallStatic(assembly, "SafeGooInspection", "TrustedTypeName", type) != name) mismatches.Add(type.FullName + " should be " + name);
        }
        Check(mismatches.Count == 0 && kernel >= 46 && model >= 27,
            $"{kernel} kernel and {model} model type names match the installed Grasshopper {string.Join("; ", mismatches)}");

        // Uninitialized values have no native data behind them.
        var values = new[] { typeof(GH_Transform), typeof(GH_MeshFace), typeof(GH_ComplexNumber), typeof(GH_SubD), typeof(GH_Extrusion) }
            .Select(type => (IGH_Goo)RuntimeHelpers.GetUninitializedObject(type)).ToArray();
        var wrapped = new GH_GeometricGooWrapper((GH_SubD)values[3]);
        var rows = Capture(assembly, values.Concat(new IGH_Goo[] { wrapped, new GH_GeometricGooWrapper(wrapped) }).ToArray()).Rows;
        Check(rows.Select(row => row.TypeName).SequenceEqual(new[] { "Transform", "Meshface", "Complex", "SubD", "Extrusion", "{SubD}", "{{SubD}}" }) &&
            rows.Select(row => row.Validity).SequenceEqual(new[] { PanelValidity.Unverified, PanelValidity.VerifiedInvalid, PanelValidity.VerifiedValid,
                PanelValidity.VerifiedInvalid, PanelValidity.VerifiedInvalid, PanelValidity.VerifiedInvalid, PanelValidity.VerifiedInvalid }),
            "Missing native values keep their type name and are not reported as valid");
    }

    private static void VerifyValidity(Assembly assembly)
    {
        var arc = new GH_Arc(Arc.Unset);
        Check(Capture(assembly, new GH_Number(Rhino.RhinoMath.UnsetValue), new GH_Number(double.NaN), new GH_Line(), new GH_Circle(), new GH_Curve(),
            new GH_Rectangle(), new GH_Surface(), new GH_Box(), new GH_Brep()).Rows.All(row => row.Validity == PanelValidity.VerifiedInvalid) &&
            Capture(assembly, arc).Rows[0].IsValid == arc.IsValid, "Unset numbers and empty geometry are invalid, as in Grasshopper");
        using var hostile = new HostileLineCurve();
        var holder = new GH_Curve { Value = hostile };
        HostileLineCurve.Calls = 0;
        var untrusted = Capture(assembly, holder, Group("hostile inner", holder));
        Check(HostileLineCurve.Calls == 0 && untrusted.Rows.All(row => row.Validity == PanelValidity.Unverified) &&
            !untrusted.SupportsSearchMode(PanelSearchMode.Length), "A stock holder with a hostile curve inside stays unverified and uncalled");
    }

    private static void VerifyNestedUserData(Assembly assembly)
    {
        using var poly = new PolyCurve();
        poly.Append(new Line(Point3d.Origin, new Point3d(1, 0, 0)));
        poly.Append(new Line(new Point3d(1, 0, 0), new Point3d(2, 1, 0)));
        using var brep = new Box(new BoundingBox(Point3d.Origin, new Point3d(2, 3, 4))).ToBrep();
        var owners = new GeometryBase[] { poly.SegmentCurve(0), brep.Curves3D[0], brep.Surfaces[0] };
        Check(owners.All(owner => owner.UserData.Add(new HostileUserData())), "Metadata is attached inside a polycurve and a Brep");
        HostileUserData.Calls = 0;
        var snapshot = Capture(assembly, new GH_Curve { Value = poly }, new GH_Brep { Value = brep });
        Check(HostileUserData.Calls == 0 && owners.All(owner => owner.UserData.Count == 1) && poly.UserData.Count == 0 && brep.UserData.Count == 0 &&
            snapshot.Rows.All(row => row.GeometryInfo?.CanMeasure == true),
            "Capture leaves nested metadata uncalled and unchanged, and leaves measuring for later");
    }

    private static void VerifySavedSettings(Assembly assembly)
    {
        var panel = PanelFixture.NewPanel(assembly);
        var restored = PanelFixture.NewPanel(assembly);
        var query = new PanelQueryOptions { Search = "^a", SearchMode = PanelSearchMode.Regex, TypeName = "{SubD}", BranchPath = "{0}",
            BranchPrefix = true, OnlyInvalid = true, SortMode = PanelSortMode.ValueDescending };
        Call(PropertyValue<object>(panel, "Session"), "UpdateQuery", query);
        Call(panel, "SetUnits", PanelUnitConversion.MillimetersToMeters, 3, null);
        string Save(GH_Component component)
        {
            var archive = new GH_Archive();
            if (!archive.AppendObject(component, "Panel")) throw new InvalidOperationException("The panel was not saved");
            return archive.Serialize_Xml();
        }
        Call(panel, "SetStatsGrouping", true, PanelStatKinds.Sum | PanelStatKinds.Max, false, true);
        Call(panel, "AddColumn");
        Call(panel, "SetInputType", Guid.Empty, PanelInputType.Arc);
        Call(panel, "SetInputType", panel.Params.Input[1].InstanceGuid, PanelInputType.Number);
        Call(panel, "SetInputType", panel.Params.Input[2].InstanceGuid, PanelInputType.Line);
        string saved = Save(panel);
        var loaded = new GH_Archive();
        Check(loaded.Deserialize_Xml(saved) && loaded.ExtractObject(restored, "Panel"), "A saved panel loads");
        Check((PanelInputType)Call(restored, "InputType", Guid.Empty)! == PanelInputType.Arc &&
            (PanelInputType)Call(restored, "InputType", restored.Params.Input[1].InstanceGuid)! == PanelInputType.Number,
            "D and F retain independent casts across an archive round trip");
        var options = PropertyValue<PanelQueryOptions>(PropertyValue<object>(restored, "Session"), "Options");
        Check(options.PairedStatsByData && options.BranchStats && !options.GroupByPaired && options.StatKinds == (PanelStatKinds.Sum | PanelStatKinds.Max) &&
            options.Search == query.Search && options.SearchMode == query.SearchMode && options.TypeName == query.TypeName &&
            options.BranchPath == query.BranchPath && options.BranchPrefix && options.OnlyInvalid && options.SortMode == query.SortMode &&
            options.DecimalPlaces == 3 && PropertyValue<PanelUnitConversion>(restored, "UnitConversion") == PanelUnitConversion.MillimetersToMeters &&
            Save(restored) == saved, "A loaded panel has the same filters and units and saves the same file again");
        var analysis = new PanelQueryOptions
        {
            SearchMode = PanelSearchMode.Condition, Search = "C1 > F AND D <= 20",
            PathColumn = panel.Params.Input[1].InstanceGuid, TypeColumn = panel.Params.Input[2].InstanceGuid
        };
        Call(panel, "UpdateSearchTarget", analysis);
        Call(panel, "SetAnalysis", true, PanelStatKinds.Sum, panel.Params.Input[2].InstanceGuid, panel.Params.Input[1].InstanceGuid);
        loaded = new GH_Archive();
        Check(loaded.Deserialize_Xml(Save(panel)) && loaded.ExtractObject(restored, "Panel"), "Multi-input analysis loads");
        var current = PropertyValue<object>(restored, "Session");
        var settings = PropertyValue<PanelQueryOptions>(current, "Options");
        Check(settings.SearchMode == PanelSearchMode.Condition && settings.Search == analysis.Search &&
            settings.StatsColumn == restored.Params.Input[2].InstanceGuid && settings.GroupColumn == restored.Params.Input[1].InstanceGuid,
            "Condition and grouping choices survive an archive round trip");
        // Pasting a component gives its parameters fresh IDs after deserialization.
        foreach (var input in restored.Params.Input) input.NewInstanceGuid();
        Call(current, "UpdateQuery", settings);
        settings = PropertyValue<PanelQueryOptions>(current, "Options");
        Check(settings.StatsColumn == restored.Params.Input[2].InstanceGuid && settings.GroupColumn == restored.Params.Input[1].InstanceGuid &&
            settings.TypeColumn == settings.StatsColumn && settings.PathColumn == settings.GroupColumn,
            "Pasted filters and statistics follow their parameters when IDs change");
        Check((PanelInputType)Call(restored, "InputType", Guid.Empty)! == PanelInputType.Arc &&
            (PanelInputType)Call(restored, "InputType", restored.Params.Input[1].InstanceGuid)! == PanelInputType.Number &&
            (PanelInputType)Call(restored, "InputType", restored.Params.Input[2].InstanceGuid)! == PanelInputType.Line,
            "D, F and C keep their casts when pasted with new parameter IDs");
    }
}
