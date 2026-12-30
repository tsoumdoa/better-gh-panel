using System;
using System.Collections.Generic;
using System.Linq;
using Rhino;
using Rhino.DocObjects;

namespace BetterGhPanel.Runtime
{
    [Flags]
    internal enum ReferenceChanges { None = 0, Unhide = 1, Unlock = 2, ShowLayers = 4, UnlockLayers = 8 }

    // A one-shot plan for the open menu. Never keep Rhino objects or layers alive
    // between clicks. A reference to a subobject selects its owning Rhino object.
    internal sealed class PanelReferenceSelection
    {
        private sealed class Target
        {
            internal readonly Guid Id;
            internal readonly uint Serial;
            internal readonly List<Guid> Layers = new List<Guid>();
            internal readonly ReferenceChanges Required;
            internal Target(RhinoDoc doc, RhinoObject obj)
            {
                Id = obj.Id;
                Serial = obj.RuntimeSerialNumber;
                var attributes = obj.Attributes;
                if (attributes.Mode == ObjectMode.Hidden) Required |= ReferenceChanges.Unhide;
                if (attributes.Mode == ObjectMode.Locked) Required |= ReferenceChanges.Unlock;
                var layer = doc.Layers[attributes.LayerIndex];
                while (layer != null && !layer.IsDeleted && !Layers.Contains(layer.Id))
                {
                    Layers.Add(layer.Id);
                    if (!layer.IsVisible) Required |= ReferenceChanges.ShowLayers;
                    if (layer.IsLocked) Required |= ReferenceChanges.UnlockLayers;
                    if (layer.ParentLayerId == Guid.Empty) return;
                    layer = doc.Layers.FindId(layer.ParentLayerId);
                }
                throw new InvalidOperationException("Layer hierarchy unavailable.");
            }

            internal bool Matches(RhinoDoc doc)
            {
                var obj = doc.Objects.FindId(Id);
                if (obj == null || obj.RuntimeSerialNumber != Serial || doc.Layers[obj.Attributes.LayerIndex].Id != Layers[0]) return false;
                for (int i = 0; i < Layers.Count; i++)
                {
                    var layer = doc.Layers.FindId(Layers[i]);
                    if (layer == null || layer.IsDeleted || layer.ParentLayerId != (i + 1 < Layers.Count ? Layers[i + 1] : Guid.Empty)) return false;
                }
                return true;
            }
        }

        private readonly List<Target> _targets = new List<Target>();
        private readonly uint _document;
        private readonly Func<bool> _current;
        private readonly Func<bool> _validate;
        private readonly Action _refresh;
        private bool _used;
        internal int Count => _targets.Count;
        internal int Ready(ReferenceChanges changes) => _targets.Count(t => (t.Required & ~changes) == 0);

        internal PanelReferenceSelection(RhinoDoc doc, IEnumerable<Guid> ids, Func<bool> current, Func<bool> validate, Action refresh)
        {
            _document = doc.RuntimeSerialNumber;
            _current = current;
            _validate = validate;
            _refresh = refresh;
            foreach (var id in ids.Distinct())
            {
                var obj = doc.Objects.FindId(id) ?? throw new InvalidOperationException("Object unavailable.");
                _targets.Add(new Target(doc, obj));
            }
        }

        private bool Current() => _current() && RhinoDoc.ActiveDoc?.RuntimeSerialNumber == _document;

        internal string Apply(ReferenceChanges changes)
        {
            const string stale = "References changed · select rows again";
            var doc = RhinoDoc.ActiveDoc;
            if (_used || doc == null || !Current()) return stale;
            _used = true;
            uint undo = 0;
            int added = 0, existing = 0;
            bool edited = false, undoUnavailable = false;
            try
            {
                if (!_validate() || !Current()) return stale;
                foreach (var target in _targets)
                {
                    if (!Current()) break;
                    if ((target.Required & ~changes) != 0 || !target.Matches(doc)) continue;
                    if (doc.Objects.FindId(target.Id).IsSelected(false) != 0) { existing++; continue; }
                    if (target.Required != ReferenceChanges.None)
                    {
                        if (undo == 0 && !undoUnavailable) undo = doc.BeginUndoRecord("Panel+ reveal referenced objects");
                        if (undo == 0) { undoUnavailable = true; continue; }
                        if (!Reveal(doc, target, ref edited)) continue;
                    }
                    if (Current() && target.Matches(doc) && doc.Objects.Select(target.Id, true, true, true, false, false, false)) added++;
                }
                int skipped = Count - added - existing;
                return $"Rhino · {added} added" + (existing > 0 ? $" · {existing} already selected" : "") +
                    (skipped > 0 ? $" · {skipped} skipped" : "") +
                    (undoUnavailable ? " · Rhino Undo unavailable" : edited ? " · Undo edits in Rhino" : "");
            }
            catch (Exception) { return edited ? "Selection interrupted · Undo edits in Rhino" : "Rhino selection interrupted"; }
            finally
            {
                if (undo != 0) doc.EndUndoRecord(undo);
                if (edited) _refresh();
                if (added > 0 || edited) doc.Views.Redraw();
            }
        }

        private bool Reveal(RhinoDoc doc, Target target, ref bool edited)
        {
            // Work from root to leaf. Restoring a parent can restore a child too.
            for (int i = target.Layers.Count - 1; i >= 0; i--)
            {
                if (!Current() || !target.Matches(doc)) return false;
                var layer = doc.Layers.FindId(target.Layers[i]);
                if (layer.IsVisible && !layer.IsLocked) continue;
                if (!layer.IsVisible && !target.Required.HasFlag(ReferenceChanges.ShowLayers) ||
                    layer.IsLocked && !target.Required.HasFlag(ReferenceChanges.UnlockLayers)) return false;
                // Layer setters on a document-backed wrapper commit immediately.
                // Edit a detached copy so Rhino records one modification per layer.
                using var staging = new Rhino.FileIO.File3dm();
                for (int parent = target.Layers.Count - 1; parent > i; parent--)
                    staging.AllLayers.Add(doc.Layers.FindId(target.Layers[parent]));
                staging.AllLayers.Add(layer);
                var copy = staging.AllLayers.FindId(layer.Id);
                if (copy == null || copy.ParentLayerId != layer.ParentLayerId || copy.Name != layer.Name) return false;
                // File3dm remaps document table indices when the target tables
                // are empty. Restore the original assignments before committing.
                copy.LinetypeIndex = layer.LinetypeIndex;
                copy.RenderMaterialIndex = layer.RenderMaterialIndex;
                using var style = layer.GetCustomSectionStyle();
                if (style != null) copy.SetCustomSectionStyle(style);
                if (copy.LinetypeIndex != layer.LinetypeIndex || copy.RenderMaterialIndex != layer.RenderMaterialIndex) return false;
                if (!copy.IsVisible) copy.IsVisible = true;
                if (copy.IsLocked) copy.IsLocked = false;
                if (!Current() || !target.Matches(doc) || !doc.Layers.Modify(copy, target.Layers[i], true)) return false;
                edited = true;
            }
            if (!Current() || !target.Matches(doc)) return false;
            var mode = doc.Objects.FindId(target.Id).Attributes.Mode;
            if (mode == ObjectMode.Normal) return true;
            if (mode == ObjectMode.Hidden && target.Required.HasFlag(ReferenceChanges.Unhide) && doc.Objects.Show(target.Id, false) ||
                mode == ObjectMode.Locked && target.Required.HasFlag(ReferenceChanges.Unlock) && doc.Objects.Unlock(target.Id, false))
            { edited = true; return true; }
            return false;
        }
    }
}
