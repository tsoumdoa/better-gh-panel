using System;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using BetterGhPanel.Core;
using BetterGhPanel.UI;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;

// Grasshopper's canvas drawing and input contract is supplied by Rhino on Windows and Mac.
#pragma warning disable CA1416
namespace BetterGhPanel
{
    // Keyboard focus, wheel scrolling, hover feedback, transient notices and the
    // view restored after an upstream recompute. Focus is explicit: clicking into
    // the panel takes it and draws a focus ring; Esc, a click elsewhere, minimizing
    // or zooming out releases it. Without focus every key and wheel event belongs
    // to Grasshopper, exactly as for any other component.
    internal sealed partial class BetterPanelAttributes : IPanelInputTarget
    {
        private const int WheelUnitsPerRow = 40, WheelUnitsPerColumn = 120; // 120 per notch → three rows or one column.
        private const string KeyboardHint = "Click into the panel to focus it (green ring). While focused: ↑/↓ move the selection (Shift extends). " +
            "PgUp/PgDn/Home/End scroll. ←/→ or Shift+wheel move one Table column. Ctrl/Cmd+C copies selected values. Ctrl/Cmd+A selects all. Ctrl/Cmd+F or / searches. Ctrl/Cmd+G jumps to a row. " +
            "The wheel scrolls rows (hold any modifier to zoom). Esc clears the selection, then releases focus. Delete works only when Panel+ is selected.";
        private RectangleF _hoverBounds;
        private bool _hoverIsControl, _panelHovered;
        private GH_Canvas? _hoverCanvas;
        private int _wheelRemainder;
        private int _keyboardCursor = -1;
        private ViewRestore? _viewRestore;

        private bool KeyboardFocused => PanelCanvasInput.IsFocused(this);

        private void FocusPanel(GH_Canvas canvas)
        {
            if (PanelOwner.PanelMinimized || PanelOwner.Locked || KeyboardFocused) return;
            PanelCanvasInput.Focus(this, canvas);
            canvas.Invalidate();
        }

        internal void ReleaseKeyboardFocus() => PanelCanvasInput.Release(this);

        void IPanelInputTarget.FocusReleased()
        {
            _keyboardCursor = -1;
            _wheelRemainder = 0;
            if (_menu.Kind == CanvasMenuKind.Branch && _menu.BranchFilter.Length > 0) _menu.SetBranchFilter(string.Empty);
            Grasshopper.Instances.ActiveCanvas?.Invalidate();
        }

        bool IPanelInputTarget.OwnsCanvas(GH_Canvas canvas) => canvas.Document != null &&
            ReferenceEquals(canvas.Document, Owner.OnPingDocument()) && !PanelOwner.PanelMinimized && !PanelOwner.Locked &&
            canvas.Viewport.Zoom >= 0.5f;

        // A forwarded menu click keeps focus only while its router is still visible,
        // so a stale flag cannot claim an unrelated later click.
        bool IPanelInputTarget.ContainsCanvasPoint(PointF point) => _menuClickForwarded && _menuRouter?.Visible == true ||
            _layout.Panel.Contains(point) || MenuContains(point);

        // Open menus may extend beyond the panel rectangle.
        private bool MenuContains(PointF point) => _menu.Kind != CanvasMenuKind.None && _menu.Bounds.Contains(point) ||
            _rowMenuResult != null && _rowMenuBounds.Contains(point);

        bool IPanelInputTarget.HandleWheel(GH_Canvas canvas, PointF point, int delta)
        {
            if (System.Windows.Forms.Control.ModifierKeys != Keys.None)
            {
                if (TableVisible && System.Windows.Forms.Control.ModifierKeys == Keys.Shift && _horizontalMaximum > 0 &&
                    (_list.Contains(point) || _horizontalTrackHit.Contains(point)))
                { ScrollColumns(canvas, -WheelSteps(delta, WheelUnitsPerColumn)); return true; }
                return false;
            }
            if (_menu.Kind != CanvasMenuKind.None && _menu.Bounds.Contains(point))
            {
                if (_menu.Scroll(-WheelSteps(delta))) canvas.Invalidate();
                return true;
            }
            if (_rowMenuResult != null && _rowMenuBounds.Contains(point))
            {
                // A row menu taller than the viewport moves under the wheel, so every action stays reachable.
                var viewport = canvas.Viewport.VisibleRegion;
                float top = CanvasRowActions.ScrollMenu(_rowMenuBounds.Y, WheelSteps(delta) * CanvasRowActions.RowHeight,
                    _rowMenuBounds.Height, viewport.Top, viewport.Bottom);
                if (top != _rowMenuBounds.Y)
                {
                    InvalidatePaintedHits(closeRowMenu: false);
                    _rowMenuPainted = false;
                    _rowMenuBounds.Y = top;
                    canvas.Invalidate();
                }
                return true;
            }
            if (!_layout.Panel.Contains(point)) return false;
            bool paged = PanelOwner.Multiline && !ShowingStats && !DisplayListLengths &&
                _pageResult == DisplayResult && _pageOffset == _offset && (_moreText || _textPage > 0);
            // A list without overflow lets the wheel zoom the canvas as usual.
            if (!_list.Contains(point) && !_trackHit.Contains(point) || !paged && (_offset == 0 && _shown >= Count || MaximumOffset == 0))
            {
                _wheelRemainder = 0;
                return false;
            }
            int rows = WheelSteps(delta);
            if (paged && (rows < 0 && _moreText || rows > 0 && _textPage > 0))
            {
                _textPage -= Math.Sign(rows);
                InvalidatePaintedHits();
                canvas.Invalidate();
            }
            else if (rows != 0) SetPaneOffset(canvas, _offset - (PanelOwner.Multiline ? Math.Sign(rows) : rows));
            return true;
        }

        private int WheelSteps(int delta, int unitsPerStep = WheelUnitsPerRow)
        {
            _wheelRemainder += delta;
            int steps = _wheelRemainder / unitsPerStep;
            _wheelRemainder -= steps * unitsPerStep;
            return steps;
        }

        bool IPanelInputTarget.HandleKey(GH_Canvas canvas, Keys keyData)
        {
            if (keyData == Keys.Delete) return !Selected;
            var key = keyData & Keys.KeyCode;
            var modifiers = keyData & Keys.Modifiers;
            bool none = modifiers == Keys.None, shift = modifiers == Keys.Shift, control = modifiers == Keys.Control;
            if (_rowMenuResult != null)
            {
                if (key != Keys.Escape || !none) return false;
                CloseRowMenu();
                InvalidatePaintedHits();
                canvas.Invalidate();
                return true;
            }
            if (_menu.Kind != CanvasMenuKind.None) return HandleMenuKey(canvas, key, none);
            var result = PanelOwner.Session.Result;
            bool current = ResultIsCurrent(result);
            switch (key)
            {
                case Keys.Escape when none:
                    if (_selection.Count > 0) ClearRowSelection(canvas);
                    else ReleaseKeyboardFocus();
                    return true;
                case Keys.Up when none || shift:
                case Keys.Down when none || shift:
                    if (current) MoveKeyboardCursor(canvas, result, key == Keys.Up ? -1 : 1, shift);
                    return true;
                case Keys.Left when none && TableVisible:
                case Keys.Right when none && TableVisible:
                    ScrollColumns(canvas, key == Keys.Left ? -1 : 1);
                    return true;
                case Keys.PageUp when none:
                case Keys.PageDown when none:
                    SetPaneOffset(canvas, _offset + (key == Keys.PageUp ? -1 : 1) *
                        Math.Max(1, _shown - 1));
                    return true;
                case Keys.Home when none || control:
                    SetPaneOffset(canvas, 0);
                    return true;
                case Keys.End when none || control:
                    SetPaneOffset(canvas, MaximumOffset);
                    return true;
                case Keys.C when modifiers == (Keys.Control | Keys.Shift):
                    if (!current || _selection.Count == 0) return false;
                    CopySelectedValues(result, canvas, PanelRowAction.CopyPaths);
                    return true;
                case Keys.C when control:
                    // With no rows selected, Ctrl+C keeps copying Grasshopper objects.
                    if (!current || _selection.Count == 0 && result.BranchStats == null) return false;
                    // A visible table copies all its columns with their titles.
                    CopySelectedValues(result, canvas, action: EffectiveTableVisible ? PanelRowAction.CopyTable : PanelRowAction.CopyValues);
                    return true;
                case Keys.A when control:
                    if (current) SelectAllRows(canvas, result);
                    return true;
                case Keys.G when control:
                    // Nothing to jump in: leave Ctrl/Cmd+G to Grasshopper's Group.
                    if (current) ShowJumpEditor(canvas);
                    return current;
                case Keys.F when control:
                case Keys.OemQuestion when none:
                case Keys.Divide when none:
                    EditSearch(canvas);
                    return true;
            }
            return false;
        }

        private bool HandleMenuKey(GH_Canvas canvas, Keys key, bool none)
        {
            if (!none) return false;
            RefreshMenuRows();
            switch (key)
            {
                case Keys.Escape:
                    _menu.Close();
                    InvalidatePaintedHits();
                    canvas.Invalidate();
                    return true;
                case Keys.Up:
                case Keys.Down:
                    _menu.MoveHover(key == Keys.Up ? -1 : 1);
                    canvas.Invalidate();
                    return true;
                case Keys.Home when _menu.IsPreviewPage:
                case Keys.End when _menu.IsPreviewPage:
                    _menu.MoveHover(key == Keys.Home ? 1 : -1, fromEdge: true);
                    canvas.Invalidate();
                    return true;
                case Keys.PageUp:
                case Keys.PageDown:
                    _menu.Scroll((key == Keys.PageUp ? -1 : 1) * Math.Max(1, _menu.Visible));
                    canvas.Invalidate();
                    return true;
                case Keys.Enter:
                    if (_menu.HoveredIndex >= 0 && _menu.IsCurrent(PanelOwner.Session.Snapshot))
                    {
                        ChooseMenu(_menu.HoveredIndex, canvas);
                        if (_menu.Kind == CanvasMenuKind.None) InvalidatePaintedHits();
                    }
                    canvas.Invalidate();
                    return true;
            }
            if (_menu.Kind != CanvasMenuKind.Branch) return false;
            string filter = _menu.BranchFilter;
            if (key == Keys.Back)
            {
                if (filter.Length > 0) _menu.SetBranchFilter(filter.Substring(0, filter.Length - 1));
                canvas.Invalidate();
                return true;
            }
            char? character = key >= Keys.D0 && key <= Keys.D9 ? (char)('0' + (key - Keys.D0)) :
                key >= Keys.NumPad0 && key <= Keys.NumPad9 ? (char)('0' + (key - Keys.NumPad0)) :
                key == Keys.OemSemicolon ? ';' : (char?)null;
            if (!character.HasValue) return false;
            _menu.SetBranchFilter(filter + character.Value);
            canvas.Invalidate();
            return true;
        }

        private void MoveKeyboardCursor(GH_Canvas canvas, PanelQueryResult result, int step, bool extend)
        {
            if (DisplayListLengths || ShowingStats) { SetPaneOffset(canvas, _offset + step); return; }
            int count = result.RowPositions.Count;
            if (count == 0) return;
            int index;
            if (_keyboardCursor >= 0 && result.TryGetViewIndex(_keyboardCursor, out int cursor)) index = cursor + step;
            else if (_selection.Anchor >= 0 && result.TryGetViewIndex(_selection.Anchor, out int anchor)) index = anchor + step;
            else index = _firstShownItem >= 0 ? _firstShownItem : ViewItemAtOrAfter(result, _offset);
            index = Math.Max(0, Math.Min(count - 1, index));
            int position = result.RowPositions[index];
            InvalidateCopyStatus();
            _selection.SelectAt(result, position, index, range: extend);
            _keyboardCursor = position;
            SelectForRowPreview();
            PanelOwner.HighlightRows(result.Snapshot, _selection.OrderedPositions(result));
            TrackSelectionCanvas(canvas);
            int offset = ViewOffset(result, index);
            if (_firstShownItem < 0 || index < _firstShownItem) SetPaneOffset(canvas, offset);
            else if (index > _lastShownItem) SetPaneOffset(canvas, offset - Math.Max(0, _shown - 3));
            else canvas.Invalidate();
        }

        private void SelectAllRows(GH_Canvas canvas, PanelQueryResult result)
        {
            InvalidateCopyStatus();
            if (result.BranchStats != null) _selection.SelectPositions(result, result.StatSources);
            else _selection.SelectAll(result, includeEmptyBranches: DisplayListLengths);
            SelectForRowPreview();
            PanelOwner.HighlightRows(result.Snapshot, _selection.OrderedPositions(result));
            TrackSelectionCanvas(canvas);
            canvas.Invalidate();
        }

        private void ShowNotice(GH_Canvas canvas, string text)
        {
            InvalidateCopyStatus();
            _actionStatus = text;
            _copiedUntil = DateTime.UtcNow.AddSeconds(6);
            canvas.Invalidate();
        }

        // Hover feedback: a translucent fill on the control or row under the pointer.
        private IEnumerable<RectangleF> HoverControls()
        {
            foreach (var entry in ControlHits.Where(entry => entry.HoverStep == ControlStep.Header))
                if (entry.Visible(ControlPath.Hover)) yield return entry.Rect(_layout);
            if (!_layout.Split.IsEmpty) yield return _layout.Split;
            foreach (var entry in ControlHits.Where(entry => entry.HoverStep == ControlStep.Main))
            {
                if (!entry.Visible(ControlPath.Hover)) continue;
                if (entry.HoverRects != null)
                    foreach (var bounds in entry.HoverRects()) yield return bounds;
                else yield return entry.Rect(_layout);
            }
        }

        private RectangleF HoverTargetAt(PointF point, out bool control)
        {
            control = true;
            if (PanelOwner.PanelMinimized) return ControlAt(ControlPath.Hover, point, ControlStep.Capsule)?.Rect(_layout) ?? RectangleF.Empty;
            control = false;
            if (_menu.Kind != CanvasMenuKind.None || _rowMenuResult != null || _resizing || _scrolling) return RectangleF.Empty;
            if (HeaderColumnAt(point, true) >= 0) return RectangleF.Empty;
            foreach (var bounds in HoverControls())
                if (!bounds.IsEmpty && bounds.Contains(point)) { control = true; return bounds; }
            if (!RowsAreCurrent(PanelOwner.Session.Result)) return RectangleF.Empty;
            foreach (var hit in _branchHits) if (hit.Bounds.Contains(point)) return hit.Bounds;
            foreach (var hit in _rowHits) if (hit.Bounds.Contains(point)) return hit.Bounds;
            return RectangleF.Empty;
        }

        // Returns true while the pointer is over a clickable control.
        private bool UpdateHover(GH_Canvas canvas, PointF point)
        {
            if (_copiedUntil != default && DateTime.UtcNow >= _copiedUntil)
            {
                _copiedUntil = default;
                canvas.Invalidate();
            }
            TrackHoverCanvas(canvas);
            if (!_panelHovered) { _panelHovered = true; InvalidateHover(canvas, AddBounds); }
            var bounds = HoverTargetAt(point, out bool control);
            if (bounds != _hoverBounds)
            {
                InvalidateHover(canvas, _hoverBounds);
                _hoverBounds = bounds;
                InvalidateHover(canvas, bounds);
            }
            _hoverIsControl = control && !bounds.IsEmpty;
            return _hoverIsControl;
        }

        // Panel+ has no variable-parameter +/- buttons to repaint on every move at high zoom.
        public override bool InvalidateCanvas(GH_Canvas canvas, GH_CanvasMouseEvent e) => false;

        private static void InvalidateHover(GH_Canvas canvas, RectangleF bounds)
        {
            if (bounds.IsEmpty) return;
            var pixels = Rectangle.Round(canvas.Viewport.ProjectRectangle(bounds));
            pixels.Inflate(3, 3);
            canvas.Invalidate(pixels);
        }

        private void RenderHover(Graphics g)
        {
            if (_hoverBounds.IsEmpty || _hoverBounds == AddBounds || _menu.Kind != CanvasMenuKind.None || _rowMenuResult != null) return;
            if (!_hoverIsControl && !RowsAreCurrent(PanelOwner.Session.Result)) return;
            Fill(g, PanelTheme.Hover, _hoverBounds);
        }

        private void TrackHoverCanvas(GH_Canvas canvas)
        {
            if (ReferenceEquals(_hoverCanvas, canvas)) return;
            DetachHoverCanvas();
            _hoverCanvas = canvas;
            canvas.MouseMove += HoverCanvasMouseMove;
            canvas.MouseLeave += HoverCanvasMouseLeave;
        }

        private void DetachHoverCanvas()
        {
            if (_hoverCanvas == null) return;
            _hoverCanvas.MouseMove -= HoverCanvasMouseMove;
            _hoverCanvas.MouseLeave -= HoverCanvasMouseLeave;
            _hoverCanvas = null;
        }

        // The host stops reporting moves once the pointer leaves this component.
        private void HoverCanvasMouseMove(object? sender, MouseEventArgs e)
        {
            if (sender is not GH_Canvas canvas) return;
            var point = canvas.Viewport.UnprojectPoint(e.Location);
            if (!Bounds.Contains(point)) LeavePanel();
            else if (!_hoverBounds.Contains(point)) ClearHover();
        }

        private void HoverCanvasMouseLeave(object? sender, EventArgs e) => LeavePanel();

        internal void LeavePanel()
        {
            ClearHover();
            if (_hoverCanvas != null) InvalidateHover(_hoverCanvas, AddBounds);
            _panelHovered = false;
            DetachHoverCanvas();
        }

        internal void ClearHover()
        {
            if (_hoverCanvas != null) InvalidateHover(_hoverCanvas, _hoverBounds);
            _hoverBounds = RectangleF.Empty;
            _hoverIsControl = false;
        }

        // Upstream recomputes keep the scroll position when the new tree has the
        // same paths and branch lengths; otherwise the view starts at the top.
        // Selection is re-bound explicitly only after the same structure check.
        private ViewRestore? _selectionRestore;
        private PanelRowSelection? _savedSelection;
        private (PanelSortMode Mode, Guid Column) _lastSort;
        private const int RevealContextRows = 2;

        // After a sort the last-clicked row (or else the first selected one) stays in view.
        private void RevealSelection(PanelQueryResult result)
        {
            if (DisplayListLengths) return;
            var ordered = _selection.OrderedPositions(result);
            int position = _selection.Contains(_selection.Anchor) ? _selection.Anchor : ordered.Count > 0 ? ordered[0] : -1;
            if (position >= 0 && result.TryGetViewIndex(position, out int index))
                _offset = Math.Max(0, Math.Min(MaximumOffset, ViewOffset(result, index) - RevealContextRows));
        }

        internal void PreserveTableScroll()
        {
            if (PanelOwner.Session.HasCurrentResult)
                _viewRestore = new ViewRestore(PanelOwner.Session.Snapshot, _offset, DisplayListLengths);
        }

        internal void StashViewForRestore()
        {
            EndQueryPreview(_previewOwner);
            var result = _lastResult;
            // A second expiry before the next result keeps the original stash.
            if (result == null) return;
            _selectionRestore = new ViewRestore(result.Snapshot, _offset, DisplayListLengths);
            // A copy holds the old result, so keep one only for selected rows or a Shift-click anchor.
            var committed = PanelOwner.CommittedSelection;
            _savedSelection = PanelOwner.CreateSetTree || committed.Count == 0 && committed.Anchor < 0 ? null : committed.CopyForPreview();
            _viewRestore = _offset == 0 ? null : _selectionRestore;
        }

        private void RestoreView(PanelQueryResult result)
        {
            // A cancelled live edit can republish the stashed (old) snapshot; only the
            // replacement input may consume an upstream-recompute stash.
            if (_selectionRestore != null && _selectionRestore.Is(result.Snapshot)) return;
            bool? sameStructure = null;
            if (_selectionRestore != null)
            {
                sameStructure = _selectionRestore.SameStructure(result.Snapshot);
                if (sameStructure == true && _savedSelection != null && !PanelOwner.CreateSetTree)
                    _selection.Rebind(_savedSelection, result);
                _selectionRestore = null;
                _savedSelection = null;
            }
            var restore = _viewRestore;
            if (restore == null) return;
            _viewRestore = null;
            if (restore.ListLengths != DisplayListLengths ||
                !(sameStructure ?? restore.SameStructure(result.Snapshot))) return;
            _offset = Math.Max(0, Math.Min(MaximumOffset, restore.Offset));
        }

        // Keeps the branch structure, not the snapshot, so a stash never keeps old rows alive.
        private sealed class ViewRestore
        {
            private readonly WeakReference<PanelSnapshot> _snapshot;
            private readonly int _rowCount;
            private readonly IReadOnlyList<PanelBranch> _branches;
            internal ViewRestore(PanelSnapshot snapshot, int offset, bool listLengths)
            {
                _snapshot = new WeakReference<PanelSnapshot>(snapshot); _rowCount = snapshot.Rows.Count; _branches = snapshot.Branches;
                Offset = offset; ListLengths = listLengths;
            }
            internal bool Is(PanelSnapshot snapshot) => _snapshot.TryGetTarget(out var stashed) && ReferenceEquals(stashed, snapshot);
            // Same test as PanelRowSelection.SameStructure.
            internal bool SameStructure(PanelSnapshot after)
            {
                if (_rowCount != after.Rows.Count || _branches.Count != after.Branches.Count) return false;
                for (int i = 0; i < _branches.Count; i++)
                    if (_branches[i].Path != after.Branches[i].Path || _branches[i].ItemCount != after.Branches[i].ItemCount) return false;
                return true;
            }
            internal int Offset { get; }
            internal bool ListLengths { get; }
        }
    }
}
#pragma warning restore CA1416
