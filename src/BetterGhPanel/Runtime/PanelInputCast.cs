using System;
using System.Collections.Generic;
using System.Globalization;
using BetterGhPanel.Core;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;
using Rhino;
using Rhino.Geometry;

namespace BetterGhPanel.Runtime
{
    // A cast replaces holders before units, queries and preview. Retain the original
    // capture as well, so a source edit cannot be hidden by the replacement.
    internal sealed class PanelInputCast
    {
        private readonly PanelSnapshot _original;
        private readonly IGH_Goo?[] _sources;
        private readonly CapturedMeasurementSource?[] _measurements;
        private readonly CaptureGraphWitness[] _graphs;
        internal CaptureGraphWitness[] SourceGraphs => _graphs;
        private readonly Dictionary<int, string> _errors = new Dictionary<int, string>();
        internal GH_Structure<IGH_Goo> Tree { get; }
        internal string? Warning { get; }
        internal PanelInputType Target { get; }

        internal PanelInputCast(GH_Structure<IGH_Goo> input, PanelInputType target)
        {
            Target = target;
            _original = SnapshotCapture.CaptureForMeasurements(input, out _sources, out _measurements, out _graphs,
                PanelUnitConversion.None, "units", null, null, null);
            Tree = new GH_Structure<IGH_Goo>();
            int position = 0;
            string? first = null;
            for (int b = 0; b < input.PathCount; b++)
            {
                var branch = Tree.EnsurePath(new GH_Path(input.Paths[b]));
                for (int i = 0; i < input.Branches[b].Count; i++, position++)
                {
                    var row = _original.Rows[position];
                    if (row.IsNull) { branch.Add(null!); continue; }
                    IGH_Goo? result = null;
                    string? reason;
                    try
                    {
                        if (!row.IsValid) reason = row.InvalidReason;
                        else result = ConvertItem(position, row, out reason);
                    }
                    catch (Exception) { reason = "The source could not be read safely."; }
                    if (result == null)
                    {
                        string message = $"Cannot cast {row.TypeName} to {target}. " + (reason ?? "Unsupported input type.");
                        if (row.StringValue is string text)
                            message += " Input: “" + (text.Length <= 64 ? text : text.Substring(0, 64) + "…") + "”";
                        _errors.Add(position, message);
                        first ??= $"{row.Path}[{i}] {message}";
                    }
                    branch.Add(result!);
                }
            }
            if (first != null) Warning = $"{_errors.Count} failed cast{(_errors.Count == 1 ? "" : "s")}. {first}";
        }

        internal bool Current() => SnapshotCapture.ManagedRowsCurrent(_original, _sources) &&
            SnapshotCapture.MeasurementSourcesCurrent(_sources, _measurements) && SnapshotCapture.GraphSourcesCurrent(_graphs);

        internal PanelRow Present(int position, PanelRow row)
        {
            var source = _original.Rows[position];
            if (_errors.TryGetValue(position, out string? reason))
                row = new PanelRow(row.OriginalIndex, row.Path, source.TypeName, $"Cast failed · {source.TypeName} → {Target}",
                    null, PanelValidity.VerifiedInvalid, invalidReason: reason);
            if (!source.Properties.ContainsKey(PanelSearchMode.ObjectId)) return row;
            var properties = new Dictionary<PanelSearchMode, PanelPropertyValue?>();
            foreach (var pair in row.Properties) properties.Add(pair.Key, pair.Value);
            foreach (var pair in source.Properties)
                if (PanelProperties.IsReference(pair.Key)) properties[pair.Key] = pair.Value;
            return new PanelRow(row.OriginalIndex, row.Path, row.TypeName, row.DisplayValue, row.NumericValue, row.Validity,
                row.TypeIdentityAvailable, row.SearchCapabilities, row.IsNull, row.GeometryInfo, row.InvalidReason, row.StringValue,
                row.GroupSummary, row.Components, properties, row.RawNumericValue, row.NumericSummary);
        }

        private IGH_Goo? ConvertItem(int position, PanelRow row, out string? reason)
        {
            reason = null;
            var item = _sources[position]!;
            Type type = item.GetType();
            bool number = type == typeof(GH_Number) || type == typeof(GH_Integer);
            bool boolean = type == typeof(GH_Boolean);
            bool text = type == typeof(GH_String);
            if (Target == PanelInputType.Text)
            {
                if (text) return item;
                if (number) return new GH_String(row.NumericValue!.Value.ToString("R", CultureInfo.InvariantCulture));
                if (boolean || type == typeof(GH_Guid) || type == typeof(GH_Time)) return new GH_String(row.DisplayValue);
                return null;
            }
            if (Target == PanelInputType.Number || Target == PanelInputType.Integer || Target == PanelInputType.Boolean)
            {
                double value;
                if (number) value = row.NumericValue!.Value;
                else if (boolean) value = row.DisplayValue == "True" ? 1 : 0;
                else if (text)
                {
                    string literal = row.StringValue!.Trim();
                    if (Target == PanelInputType.Boolean && bool.TryParse(literal, out bool flag)) return new GH_Boolean(flag);
                    if (literal.IndexOf('\0') >= 0 || !double.TryParse(literal, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                        !RhinoMath.IsValidDouble(value))
                    {
                        reason = Target == PanelInputType.Boolean ? "Expected True, False, 0 or 1." : "Expected a finite number using a decimal point.";
                        return null;
                    }
                }
                else return null;
                if (Target == PanelInputType.Number) return new GH_Number(value);
                if (Target == PanelInputType.Boolean)
                {
                    if (value == 0 || value == 1) return new GH_Boolean(value == 1);
                    reason = "Expected True, False, 0 or 1.";
                    return null;
                }
                if (value >= int.MinValue && value <= int.MaxValue && value == Math.Truncate(value)) return new GH_Integer((int)value);
                reason = "Expected a whole number within the 32-bit integer range.";
                return null;
            }

            if (Target == PanelInputType.Arc && type == typeof(GH_Arc) ||
                Target == PanelInputType.Circle && type == typeof(GH_Circle) ||
                Target == PanelInputType.Line && type == typeof(GH_Line)) return item;
            if (Target == PanelInputType.Arc && type == typeof(GH_Circle)) return new GH_Arc(new Arc(((GH_Circle)item).Value, Math.PI * 2));
            if (Target == PanelInputType.Circle && type == typeof(GH_Arc))
            {
                var source = ((GH_Arc)item).Value;
                if (source.IsCircle) return new GH_Circle(new Circle(source));
                reason = "The arc is not a full circle.";
                return null;
            }
            Curve? curve = type == typeof(GH_Curve) ? _measurements[position]?.Geometry as Curve :
                type == typeof(Grasshopper.Rhinoceros.Model.ModelObject) ? RhinoReferenceProperties.ModelCurve(row) : null;
            if (curve == null || !SafeGooInspection.MeasurementSourceCanRead(curve)) return null;
            if (Target == PanelInputType.Arc && curve.TryGetArc(out var arc) && arc.IsValid) return new GH_Arc(arc);
            if (Target == PanelInputType.Circle && curve.TryGetCircle(out var circle) && circle.IsValid) return new GH_Circle(circle);
            if (Target == PanelInputType.Line && curve.IsLinear())
            {
                var line = new Line(curve.PointAtStart, curve.PointAtEnd);
                if (line.IsValid) return new GH_Line(line);
            }
            string shape = Target == PanelInputType.Arc ? "a circular arc" : Target == PanelInputType.Circle ? "a full circle" : "a straight line";
            reason = $"The curve does not match {shape} within Rhino's zero tolerance.";
            return null;
        }
    }
}
