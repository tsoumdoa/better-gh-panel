using System;
using System.Collections.Generic;
using System.Reflection;
using BetterGhPanel.Core;
using Grasshopper.Kernel.Types;
using Grasshopper.Rhinoceros.Model;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace BetterGhPanel.Runtime
{
    // Read the active document only on the capture thread. Attribute and layer edits
    // can leave both runtime serial numbers unchanged, so recheck the values too.
    internal sealed class RhinoReferenceProperties
    {
        private readonly ModelObject? _model;
        // Rhino 8's ModelObject.Id is the optional content ID, often null even
        // for loaded references. Only the SDK's own ModelContent has the link.
        private static readonly PropertyInfo? ModelReference = typeof(ModelObject).Assembly
            .GetType("Grasshopper.Rhinoceros.ModelContent")?.GetProperty("ReferenceID",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);

        private static Guid ReferenceId(ModelObject model) =>
            ((IGH_ReferencedData)model).IsReferencedData && ModelReference?.GetValue(model) is Guid id ? id : Guid.Empty;
        private readonly (uint document, uint serial, Guid id, string name, ObjectType type, ObjectMode mode, int colour) _object;
        private readonly (Guid id, int index, string name, string path, int colour, bool visible, bool locked) _layer;

        private RhinoReferenceProperties(RhinoDoc doc, RhinoObject obj, ModelObject? model)
        {
            _model = model;
            var attributes = obj.Attributes;
            var layer = doc.Layers[attributes.LayerIndex];
            _object = (doc.RuntimeSerialNumber, obj.RuntimeSerialNumber, obj.Id, attributes.Name ?? "",
                obj.ObjectType, attributes.Mode, attributes.DrawColor(doc).ToArgb());
            _layer = (layer.Id, layer.Index, layer.Name, layer.FullPath, layer.Color.ToArgb(), layer.IsVisible, layer.IsLocked);
        }

        internal static RhinoReferenceProperties? Capture(IGH_Goo? item, MeasurementReferenceState reference)
        {
            try
            {
                ModelObject? model = item?.GetType() == typeof(ModelObject) ? (ModelObject)item : null;
                if (model == null && reference.ObjectSerial == 0) return null;
                Guid id = model != null ? ReferenceId(model) : reference.Id;
                if (id == Guid.Empty) return null;
                var doc = RhinoDoc.ActiveDoc;
                var obj = doc?.Objects.FindId(id);
                if (doc == null || obj == null || model == null &&
                    (doc.RuntimeSerialNumber != reference.Document || obj.RuntimeSerialNumber != reference.ObjectSerial)) return null;
                return new RhinoReferenceProperties(doc, obj, model);
            }
            catch (Exception) { return null; }
        }

        internal bool IsCurrent()
        {
            if (_model != null && ReferenceId(_model) != _object.id) return false;
            var doc = RhinoDoc.ActiveDoc;
            if (doc == null || doc.RuntimeSerialNumber != _object.document || doc.Objects.FindId(_object.id) is not RhinoObject obj) return false;
            var current = new RhinoReferenceProperties(doc, obj, _model);
            return _object.Equals(current._object) && _layer.Equals(current._layer);
        }

        internal Guid Id => _object.id;
        internal static Curve? ModelCurve(PanelRow row)
        {
            if (!row.Properties.TryGetValue(PanelSearchMode.ObjectId, out var value) || !Guid.TryParse(value?.Text, out var id)) return null;
            var obj = RhinoDoc.ActiveDoc?.Objects.FindId(id);
            if (obj?.GetType() != typeof(CurveObject) || obj.Geometry is not Curve curve ||
                !SafeGooInspection.IsTrustedGeometry(curve) || !SafeGooInspection.MeasurementSourceCanRead(curve)) return null;
            return curve.IsValid ? curve : null;
        }

        internal string Summary => (_object.name.Length == 0 ? _object.type.ToString() : _object.name) + " · " + _layer.path;
        private static string Hex(int colour) => "#" + (colour & 0xffffff).ToString("X6");

        internal PanelProperties.Frozen Merge(IReadOnlyDictionary<PanelSearchMode, PanelPropertyValue?>? existing)
        {
            var values = new Dictionary<PanelSearchMode, PanelPropertyValue?>();
            if (existing != null) foreach (var entry in existing) values.Add(entry.Key, entry.Value);
            values[PanelSearchMode.ObjectId] = PanelPropertyValue.String(_object.id.ToString("D"));
            values[PanelSearchMode.ObjectName] = PanelPropertyValue.String(_object.name);
            values[PanelSearchMode.ObjectType] = PanelPropertyValue.String(_object.type.ToString());
            values[PanelSearchMode.ObjectState] = PanelPropertyValue.String(_object.mode.ToString());
            values[PanelSearchMode.ObjectHidden] = PanelPropertyValue.Boolean(_object.mode == ObjectMode.Hidden);
            values[PanelSearchMode.ObjectLocked] = PanelPropertyValue.Boolean(_object.mode == ObjectMode.Locked);
            values[PanelSearchMode.ObjectColour] = PanelPropertyValue.String(Hex(_object.colour));
            values[PanelSearchMode.LayerName] = PanelPropertyValue.String(_layer.name);
            values[PanelSearchMode.LayerPath] = PanelPropertyValue.String(_layer.path);
            values[PanelSearchMode.LayerId] = PanelPropertyValue.String(_layer.id.ToString("D"));
            values[PanelSearchMode.LayerIndex] = PanelPropertyValue.Integer(_layer.index);
            values[PanelSearchMode.LayerColour] = PanelPropertyValue.String(Hex(_layer.colour));
            values[PanelSearchMode.LayerVisible] = PanelPropertyValue.Boolean(_layer.visible);
            values[PanelSearchMode.LayerLocked] = PanelPropertyValue.Boolean(_layer.locked);
            return new PanelProperties.Frozen(values);
        }

        internal static string Tooltip(PanelRow row)
        {
            if (!row.Properties.TryGetValue(PanelSearchMode.ObjectState, out var state)) return "";
            string Text(PanelSearchMode key) => row.Properties[key]!.Text;
            string name = Text(PanelSearchMode.ObjectName);
            if (string.IsNullOrWhiteSpace(name)) name = Text(PanelSearchMode.ObjectType);
            return "\nObject: " + name + " (" + state!.Text + ") · " + Text(PanelSearchMode.ObjectColour) +
                "\nLayer: " + Text(PanelSearchMode.LayerPath) + " · " + Text(PanelSearchMode.LayerColour) +
                (row.Properties[PanelSearchMode.LayerVisible]!.Number == 0 ? " · hidden" : "") +
                (row.Properties[PanelSearchMode.LayerLocked]!.Number != 0 ? " · locked" : "");
        }
    }
}
