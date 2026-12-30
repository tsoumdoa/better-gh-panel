using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using BetterGhPanel.Core;
using BetterGhPanel.Runtime;
using BetterGhPanel.UI;
using Grasshopper.GUI;
using Grasshopper.GUI.Canvas;

#pragma warning disable CA1416
namespace BetterGhPanel
{
    internal sealed partial class BetterPanelAttributes
    {
        private PanelQueryResult? _rowMenuResult;
        private RectangleF _rowMenuBounds;
        private int _rowMenuHovered = -1;
        private CanvasRowAction[] _rowMenuActions = Array.Empty<CanvasRowAction>();
        private CanvasRowAction[] _rowMenuPendingActions = Array.Empty<CanvasRowAction>();
        private string? _rowMenuPath;
        private string? _rowMenuColumnPath;
        private DateTime _copiedUntil;
        private DateTime _rowActionDismissedUntil;
        // The row and pane of the latest single click, which a double-click's second click repeats.
        private int _clickedPosition = -1;
        private string _actionStatus = string.Empty;
        private bool _copyPending;
        private long _actionGeneration;
        private bool _rowMenuPainted;
        private PanelReferenceSelection? _referencePlan;
        private ReferenceChanges _referenceChanges;
        // Revealing references schedules a new solve, which clears ordinary copy notices.
        private string? _referenceStatus;
        private DateTime _referenceStatusUntil;

        private void CloseRowMenu()
        {
            bool coveredRows = _rowMenuResult != null && _rowMenuPainted;
            if (coveredRows) _staleRowMenu = _rowMenuBounds;
            _rowMenuResult = null;
            _referencePlan = null;
            _rowMenuHovered = -1;
            _rowMenuActions = Array.Empty<CanvasRowAction>();
            _rowMenuPendingActions = Array.Empty<CanvasRowAction>();
            _rowMenuPainted = false;
            if (coveredRows) InvalidatePaintedHits(closeRowMenu: false);
        }

        private void SuppressTrailingDoubleClick() =>
            _rowActionDismissedUntil = DateTime.UtcNow.AddMilliseconds(SystemInformation.DoubleClickTime);

        private void RenderRowMenu(Graphics g, Font font, StringFormat trim)
        {
            if (_rowMenuResult == null || !ResultIsCurrent(_rowMenuResult)) return;
            Fill(g, PanelTheme.Shadow, new RectangleF(_rowMenuBounds.X + 1, _rowMenuBounds.Y + 2, _rowMenuBounds.Width, _rowMenuBounds.Height));
            Fill(g, PanelTheme.Background, _rowMenuBounds);
            var actions = _rowMenuPendingActions;
            if (!_preservePaintedTargets)
                _rowMenuActions = Enumerable.Repeat(new CanvasRowAction(PanelRowAction.Unpainted, "", ""), actions.Length).ToArray();
            float top = _rowMenuBounds.Y;
            for (int i = 0; i < actions.Length; i++)
            {
                var bounds = new RectangleF(_rowMenuBounds.X + 1, top,
                    _rowMenuBounds.Width - 2, actions[i].Action == PanelRowAction.Separator ? 5 : CanvasRowActions.RowHeight);
                top += bounds.Height;
                if (actions[i].Action == PanelRowAction.Separator)
                {
                    g.DrawLine(CanvasPaint.Pen(PanelTheme.Rgb(224, 229, 222)), bounds.Left + 8, bounds.Y + bounds.Height / 2, bounds.Right - 8, bounds.Y + bounds.Height / 2);
                    continue;
                }
                if (actions[i].Enabled && (i == _rowMenuHovered || actions[i].Action == PanelRowAction.AddReferences))
                    Fill(g, PanelTheme.Rgb(226, 236, 226), bounds);
                string label = actions[i].Label;
                int pathStart = actions[i].Action == PanelRowAction.CopyPath ? label.IndexOf("  {", StringComparison.Ordinal) : -1;
                if (pathStart >= 0)
                {
                    var mono = CanvasPaint.Font(FontFamily.GenericMonospace, font.Size, font.Style, font.Unit);
                    using var right = (StringFormat)trim.Clone();
                    right.Alignment = StringAlignment.Far;
                    Text(g, label.Substring(pathStart + 2), mono, Muted, new RectangleF(bounds.X + 80, bounds.Y, bounds.Width - 88, bounds.Height), right);
                    label = label.Substring(0, pathStart);
                }
                Text(g, label, font, actions[i].Action == PanelRowAction.Information ? Muted : actions[i].Enabled ? Ink : PanelTheme.Disabled,
                    new RectangleF(bounds.X + 8, bounds.Y, pathStart >= 0 ? 72 : bounds.Width - 16, bounds.Height), trim);
                // Partial invalidations must not activate a row that has not
                // actually been painted at its new position.
                var target = new RectangleF(_rowMenuBounds.X, bounds.Y, _rowMenuBounds.Width, bounds.Height);
                if (TargetPainted(g, target)) _rowMenuActions[i] = actions[i];
            }
            using (var pen = new Pen(PanelTheme.Rgb(194, 205, 194)))
                g.DrawRectangle(pen, _rowMenuBounds.X, _rowMenuBounds.Y, _rowMenuBounds.Width, _rowMenuBounds.Height);
            _rowMenuPainted = _rowMenuActions.Any(action => action.Action != PanelRowAction.Unpainted);
        }

        private int RowMenuIndex(PointF point)
        {
            float top = _rowMenuBounds.Y;
            for (int i = 0; i < _rowMenuPendingActions.Length; i++)
            {
                float height = _rowMenuPendingActions[i].Action == PanelRowAction.Separator ? 5 : CanvasRowActions.RowHeight;
                if (point.Y >= top && point.Y < top + height) return _rowMenuPendingActions[i].Action == PanelRowAction.Separator ? -1 : i;
                top += height;
            }
            return -1;
        }

        private bool RowMenuTargetPainted(PointF point)
        {
            int index = RowMenuIndex(point);
            return _rowMenuPainted && _rowMenuBounds.Contains(point) && index >= 0 && index < _rowMenuActions.Length &&
                _rowMenuActions[index].Action != PanelRowAction.Unpainted;
        }

        // Per paint pass: one device pixel in canvas units, and whether the host's
        // clip is a single unrotated rectangle. Panel code narrows it only with rectangles
        // (list, frozen column, table cells), so the clip then stays one rectangle.
        private (SizeF Pixel, bool Rectangle) _targetClip;

        private static (SizeF Pixel, bool Rectangle) MeasureTargetClip(Graphics graphics)
        {
            var pixel = new[] { PointF.Empty, new PointF(1, 1) };
            graphics.TransformPoints(CoordinateSpace.World, CoordinateSpace.Device, pixel);
            using var clip = graphics.Clip;
            using var identity = new Matrix();
            using var transform = graphics.Transform;
            var elements = transform.Elements;
            bool rectangle = elements[1] == 0 && elements[2] == 0 &&
                (clip.IsInfinite(graphics) || clip.GetRegionScans(identity).Length <= 1);
            return (new SizeF(Math.Abs(pixel[1].X - pixel[0].X), Math.Abs(pixel[1].Y - pixel[0].Y)), rectangle);
        }

        private bool FullyVisible(Graphics graphics, RectangleF bounds)
        {
            var (pixel, rectangle) = _targetClip;
            var visible = rectangle ? graphics.VisibleClipBounds : RectangleF.Empty;
            if (rectangle ? !visible.Contains(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2)
                : !graphics.IsVisible(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2)) return false;
            // Canvas projection is scale/translation. GDI+ can round a clip edge
            // inward when converting it back to canvas units at fractional zoom.
            // Test the interior with one device pixel of tolerance, so real
            // partial paints (including clip holes) stay inert.
            // Tiny viewport slivers must retain their full coverage requirement.
            bounds.Inflate(bounds.Width > 2 * pixel.Width ? -pixel.Width : 0, bounds.Height > 2 * pixel.Height ? -pixel.Height : 0);
            if (rectangle) return visible.Contains(bounds);
            using (var unpainted = new Region(bounds))
            using (var clip = graphics.Clip)
            {
                clip.Intersect(graphics.VisibleClipBounds);
                unpainted.Exclude(clip);
                return unpainted.IsEmpty(graphics);
            }
        }

        private GH_ObjectResponse RespondToRowContextMenu(GH_Canvas canvas, GH_CanvasMouseEvent e)
        {
            var result = PanelOwner.Session.Result;
            _rowMenuColumnPath = null;
            foreach (var heading in _branchHits)
            {
                if (!heading.Bounds.Contains(e.CanvasLocation)) continue;
                if (DisplayListLengths && EffectiveTableVisible && _activeTableColumn >= 0)
                {
                    InvalidateCopyStatus();
                    _selection.SelectAll(result, heading.Path, includeEmptyBranches: true);
                    SelectForRowPreview();
                    PanelOwner.HighlightRows(result.Snapshot, _selection.OrderedPositions(result));
                    TrackSelectionCanvas(canvas);
                    _rowMenuPath = null;
                    _rowMenuColumnPath = heading.Path;
                    ShowRowMenu(canvas, result, new[] {
                        new CanvasRowAction(PanelRowAction.CopyValues, "Copy value · " + PanelOwner.TableHeaderTitle(_activeTableColumn + 1), "Copy this cell's summary."),
                    }, e.CanvasLocation);
                    canvas.Invalidate();
                    return GH_ObjectResponse.Handled;
                }
                _rowMenuPath = heading.Path;
                string copyPath = heading.Path;
                var choices = new System.Collections.Generic.List<CanvasRowAction>
                {
                    new CanvasRowAction(PanelRowAction.CopyPath, "Copy path  " + copyPath, "Copy the branch path."),
                    new CanvasRowAction(PanelRowAction.CopyPathBare, "Copy path as " + copyPath.Trim('{', '}'), "Copy without braces.")
                };
                if (_selection.Count > 0) choices.Add(new CanvasRowAction(PanelRowAction.CopyPaths, "Copy paths of selected rows", "Unique paths in tree order, one per line."));
                if (result.StatGroups == null)
                {
                    choices.Add(new CanvasRowAction(PanelRowAction.Separator, "", ""));
                    choices.Add(new CanvasRowAction(PanelRowAction.ShowBranch, "Show only this branch", "Filter Paths to this branch."));
                }
                ShowRowMenu(canvas, result, choices.ToArray(), e.CanvasLocation);
                canvas.Invalidate();
                return GH_ObjectResponse.Handled;
            }
            foreach (var hit in _rowHits)
            {
                if (!hit.Bounds.Contains(e.CanvasLocation)) continue;
                InvalidateCopyStatus();
                _selection.SelectAt(result, hit.SourcePosition, hit.ViewNumber - 1, preserveSelected: true);
                SelectForRowPreview();
                PanelOwner.HighlightRows(result.Snapshot, _selection.OrderedPositions(result));
                TrackSelectionCanvas(canvas);
                var options = PanelOwner.Session.Options;
                bool filtered = options.Search.Length > 0 || options.TypeName != null || options.OnlyInvalid || options.BranchPath != null;
                _rowMenuPath = null;
                var actions = CanvasRowActions.Create(_selection.Count, _selection.Indices(result), filtered,
                    PanelOwner.SelectionHasGeometry(_selection.OrderedPositions(result)), !Rhino.Runtime.HostUtils.RunningOnOSX,
                    result.DisplaySet != null && !result.DisplaySet.IsBranchSet && PanelOwner.OutputValues == PanelOutputValues.Items,
                    EffectiveTableVisible && _activeTableColumn != NoColumn ? PanelOwner.TableHeaderTitle(_activeTableColumn + 1) : null);
                if (_activeTableColumn == NoColumn) actions = actions.Where(action => action.Action != PanelRowAction.CopyValues).ToArray();
                else if (result.BranchStats == null && PanelOwner.ReferenceIds(_selection.OrderedPositions(result), ReferenceColumn).Any())
                {
                    var choices = actions.ToList();
                    choices.Insert(1, new CanvasRowAction(PanelRowAction.ReferenceOptions, "Add to Rhino selection…",
                        "Select existing referenced objects from this column. Choose whether to reveal or unlock them first."));
                    actions = choices.ToArray();
                }
                ShowRowMenu(canvas, result, actions, e.CanvasLocation);
                canvas.Invalidate();
                return GH_ObjectResponse.Handled;
            }
            if (!MenusOpen) return base.RespondToMouseUp(canvas, e);
            _menu.Close();
            InvalidatePaintedHits();
            canvas.Invalidate();
            return GH_ObjectResponse.Handled;
        }

        private void ShowRowMenu(GH_Canvas canvas, PanelQueryResult result, CanvasRowAction[] actions, PointF anchor, bool replacePage = false)
        {
            _menu.Close();
            CloseRowMenu();
            _rowMenuResult = result;
            _rowMenuPainted = false;
            _rowMenuHovered = -1;
            _rowMenuPendingActions = actions;
            _rowMenuActions = Enumerable.Repeat(new CanvasRowAction(PanelRowAction.Unpainted, "", ""), actions.Length).ToArray();
            float width = Math.Min(300, _layout.Panel.Width - 28);
            float height = actions.Sum(action => action.Action == PanelRowAction.Separator ? 5 : CanvasRowActions.RowHeight);
            var viewport = canvas.Viewport.VisibleRegion;
            _rowMenuBounds = new RectangleF(Math.Max(_layout.Panel.Left + 14, Math.Min(anchor.X, _layout.Panel.Right - width - 14)),
                CanvasRowActions.MenuTop(anchor.Y, height, viewport.Top, viewport.Bottom, replacePage), width, height);
            RouteMenuInput(canvas);
        }

        private PanelTableColumn? ReferenceColumn => _activeTableColumn < 0 ? null : PanelOwner.TableColumns[_activeTableColumn];

        private static ReferenceChanges ReferenceToggle(PanelRowAction action) => action switch
        {
            PanelRowAction.UnhideObjects => ReferenceChanges.Unhide,
            PanelRowAction.UnlockObjects => ReferenceChanges.Unlock,
            PanelRowAction.ShowLayers => ReferenceChanges.ShowLayers,
            PanelRowAction.UnlockLayers => ReferenceChanges.UnlockLayers,
            _ => ReferenceChanges.None
        };

        private CanvasRowAction[] ReferenceRows(PanelReferenceSelection plan)
        {
            int ready = plan.Ready(_referenceChanges);
            const string layers = "Layer edits affect other objects too.";
            CanvasRowAction Toggle(PanelRowAction action, string label, string hint) =>
                new CanvasRowAction(action, ((_referenceChanges & ReferenceToggle(action)) == 0 ? "☐  " : "☑  ") + label, hint);
            return new[]
            {
                new CanvasRowAction(PanelRowAction.Information, $"{plan.Count} referenced object{(plan.Count == 1 ? "" : "s")} · {ready} ready", "Each Rhino object counts once."),
                new CanvasRowAction(PanelRowAction.Separator, "", ""),
                Toggle(PanelRowAction.UnhideObjects, "Unhide objects", "Show hidden referenced objects before selecting them."),
                Toggle(PanelRowAction.UnlockObjects, "Unlock objects", "Unlock locked referenced objects before selecting them."),
                Toggle(PanelRowAction.ShowLayers, "Show layers and parents", layers),
                Toggle(PanelRowAction.UnlockLayers, "Unlock layers and parents", layers),
                new CanvasRowAction(PanelRowAction.Information, layers, "Rhino Undo restores layer and object edits."),
                new CanvasRowAction(PanelRowAction.Separator, "", ""),
                new CanvasRowAction(PanelRowAction.AddReferences, "Add to Rhino selection", "Keep the existing selection. Skip blocked objects. Undo edits in Rhino.",
                    ready == 0 ? "Choose how to reveal or unlock the blocked objects." : null),
                new CanvasRowAction(PanelRowAction.Cancel, "Cancel", "Leave Rhino unchanged.")
            };
        }

        private bool HandleReferenceAction(PanelRowAction action, PanelQueryResult result, GH_Canvas canvas)
        {
            if (action == PanelRowAction.ReferenceOptions)
            {
                var plan = PanelOwner.PrepareReferenceSelection(result.Snapshot, _selection.OrderedPositions(result), ReferenceColumn);
                if (plan == null || plan.Count == 0)
                {
                    CloseRowMenu();
                    ShowNotice(canvas, "References unavailable · select rows again");
                    return true;
                }
                _referenceChanges = ReferenceChanges.None;
                ShowRowMenu(canvas, result, ReferenceRows(plan), _rowMenuBounds.Location, replacePage: true);
                _referencePlan = plan;
                return true;
            }
            if (_referencePlan == null) return false;
            var toggle = ReferenceToggle(action);
            if (toggle != ReferenceChanges.None)
            {
                _referenceChanges ^= toggle;
                _rowMenuPendingActions = ReferenceRows(_referencePlan);
                // Checkbox targets stay in place. Require a fresh paint before committing changes.
                for (int i = 0; i < _rowMenuActions.Length; i++)
                    if (_rowMenuActions[i].Action == PanelRowAction.AddReferences)
                        _rowMenuActions[i] = new CanvasRowAction(PanelRowAction.Unpainted, "", "");
                return true;
            }
            var active = _referencePlan;
            CloseRowMenu();
            if (action == PanelRowAction.AddReferences)
            {
                _referenceStatus = active.Apply(_referenceChanges);
                _referenceStatusUntil = DateTime.UtcNow.AddSeconds(6);
                ShowNotice(canvas, _referenceStatus);
            }
            return true;
        }

        private void ChooseRowAction(PanelRowAction action, PanelQueryResult result, GH_Canvas canvas)
        {
            var positions = _selection.OrderedPositions(result);
            if (action == PanelRowAction.ShowBranch && _rowMenuPath != null)
            {
                SetBranchFilter(_rowMenuPath, dataHeading: true);
                canvas.Invalidate();
                return;
            }
            if (action == PanelRowAction.CopyPath || action == PanelRowAction.CopyPathBare || action == PanelRowAction.CopyPaths ||
                action == PanelRowAction.CopyAddresses || action == PanelRowAction.CopyTable)
            { CopySelectedValues(result, canvas, action, action == PanelRowAction.CopyPath || action == PanelRowAction.CopyPathBare ? _rowMenuPath : null); return; }
            if (_rowMenuColumnPath != null)
            {
                if (action == PanelRowAction.CopyValues) CopySelectedValues(result, canvas, columnBranch: _rowMenuColumnPath);
                return;
            }
            if (positions.Count == 0) return;
            if (action == PanelRowAction.FrameSelection)
            {
                InvalidateCopyStatus();
                long before = PanelGeometryActions.FrameGeneration;
                long actionGeneration = _actionGeneration;
                void Completed(string value)
                {
                    if (actionGeneration != _actionGeneration || PanelGeometryActions.FrameGeneration != before + 1 || !ResultIsCurrent(result)) return;
                    _actionStatus = value; _copiedUntil = DateTime.UtcNow.AddSeconds(5); canvas.Invalidate();
                }
                string? status = PanelOwner.FrameRowsWithCompletion(result.Snapshot, positions, Completed);
                if (PanelGeometryActions.FrameGeneration <= before + 1)
                { _actionStatus = status ?? "Selection framed"; _copiedUntil = DateTime.UtcNow.AddSeconds(5); }
            }
            else if (action == PanelRowAction.CopyValues) CopySelectedValues(result, canvas);
            else if (action == PanelRowAction.CopyGeometry || action == PanelRowAction.BakeGeometry)
            {
                InvalidateCopyStatus();
                long before = ClipboardGeneration.Current;
                long actionGeneration = _actionGeneration;
                void Completed(string value)
                {
                    if (actionGeneration != _actionGeneration || ClipboardGeneration.Current != before + 1 || !ResultIsCurrent(result)) return;
                    _actionStatus = value; _copiedUntil = DateTime.UtcNow.AddSeconds(5); canvas.Invalidate();
                }
                PanelOwner.TryCopyGeometryWithCompletion(result.Snapshot, positions, Completed, out var status, action == PanelRowAction.BakeGeometry);
                if (ClipboardGeneration.Current <= before + 1)
                { _actionStatus = status; _copiedUntil = DateTime.UtcNow.AddSeconds(5); }
            }
            else if (action == PanelRowAction.SelectIndices) SelectAcrossBranches(result, _selection.Indices(result), canvas);
        }

        // Opened from the row menu; the row must be selected.
        // A column cell without an item has no value to show.
        private void SelectAcrossBranches(PanelQueryResult result, int[] indices, GH_Canvas canvas)
        {
            InvalidateCopyStatus();
            _selection.SelectIndices(result, indices);
            var positions = _selection.OrderedPositions(result);
            SelectForRowPreview();
            PanelOwner.HighlightRows(result.Snapshot, positions);
            TrackSelectionCanvas(canvas);
            int branches = positions.Select(position => result.Snapshot.Rows[position].Path).Distinct().Count();
            _actionStatus = System.FormattableString.Invariant($"{CanvasRowActions.IndexLabel(indices)} · {_selection.Count:N0} selected · {branches:N0} branches");
            _copiedUntil = DateTime.UtcNow.AddSeconds(5);
        }

        private void InvalidateCopyStatus()
        {
            _actionGeneration++;
            PanelOwner.CancelPendingCopy();
            _copyPending = false;
            _copiedUntil = default;
            _actionStatus = string.Empty;
        }

        private async void CopySelectedValues(PanelQueryResult result, GH_Canvas canvas, PanelRowAction action = PanelRowAction.CopyValues, string? path = null, string? columnBranch = null)
        {
            var positions = _selection.OrderedPositions(result);
            long selectionVersion = _selection.Version;
            if (result.BranchStats == null && positions.Count == 0 && path == null && action != PanelRowAction.CopyPaths &&
                !((DisplayListLengths || result.DisplaySet?.IsBranchSet == true) && _selection.BranchPaths(result).Count > 0)) return;
            InvalidateCopyStatus();
            long generation = _actionGeneration;
            _copyPending = true;
            _actionStatus = "Copying values…";
            canvas.Invalidate();
            long before = ClipboardGeneration.Current;
            string status;
            try { status = await (EffectiveTableVisible && _activeTableColumn >= 0 && action == PanelRowAction.CopyValues ? PanelOwner.CopyColumnValuesAsync(result.Snapshot, positions, _activeTableColumn, columnBranch) : action != PanelRowAction.CopyValues ? PanelOwner.CopyAddressesAsync(result.Snapshot, positions, action, path) : PanelOwner.CopyValuesAsync(result.Snapshot, positions)); }
            catch (Exception) { status = "Could not copy values. Try again."; }
            Rhino.RhinoApp.InvokeOnUiThread((Action)(() =>
            {
                if (generation != _actionGeneration || canvas.IsDisposed || !ResultIsCurrent(result) ||
                    selectionVersion != _selection.Version || !positions.SequenceEqual(_selection.OrderedPositions(result))) return;
                _copyPending = false;
                if (ClipboardGeneration.Current > before + 1) { _actionStatus = string.Empty; canvas.Invalidate(); return; }
                _actionStatus = status;
                _copiedUntil = DateTime.UtcNow.AddSeconds(5);
                canvas.Invalidate();
            }));
        }

        private void RowActionTooltip(PointF point, GH_TooltipDisplayEventArgs e)
        {
            if (_rowMenuResult == null || !_rowMenuPainted || !_rowMenuBounds.Contains(point)) return;
            int index = RowMenuIndex(point);
            if (RowsAreCurrent(_rowMenuResult) && index >= 0 && index < _rowMenuActions.Length &&
                _rowMenuActions[index].Action != PanelRowAction.Unpainted)
            {
                var action = _rowMenuActions[index];
                e.Title = action.Label;
                e.Text = System.FormattableString.Invariant($"{_selection.Count:N0} selected");
                e.Description = PanelTextPreview.ForTooltip(action.DisabledReason == null ? action.Description : "Unavailable: " + action.DisabledReason);
            }
        }
    }
}
#pragma warning restore CA1416
