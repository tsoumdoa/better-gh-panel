using System;
using System.Linq;
using System.Collections.Generic;
using BetterGhPanel.Core;
using BetterGhPanel.Runtime;
using BetterGhPanel.UI;
using GH_IO.Serialization;
using Grasshopper;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using Grasshopper.Kernel.Undo;

namespace BetterGhPanel
{
    public sealed partial class BetterPanelComponent
    {
        private PanelQueryOptions _savedOptions = new PanelQueryOptions();
        private bool _restoringView;
        // Tree tools and Reset change what each address holds; their recompute
        // starts at the top instead of keeping the scroll position.
        private bool _discardViewRestore;
        // A live query edit previews the view only. Wire outputs, document
        // modification and downstream solutions wait for Enter.
        internal bool QueryPreviewActive { get; private set; }
        private PanelQueryOptions? _queryPreviewOptions;
        internal int PreviewSize => CanvasPanelSize.PresetIndex(CanvasWidth, CanvasHeight);
        internal float CanvasWidth { get; private set; } = CanvasPanelSize.DefaultWidth;
        internal float CanvasHeight { get; private set; } = CanvasPanelSize.DefaultHeight;
        internal CanvasPanelDisplay CanvasDisplay { get; private set; }
        internal bool PanelMinimized { get; private set; }
        internal PanelPreviewMode PreviewMode { get; private set; }
        internal PanelNoMatchStyle NoMatchStyle { get; private set; } = PanelNoMatchStyle.Grey;
        internal bool ShowItemOrder { get; private set; }
        internal bool ShowValues => LabelSource != PanelLabelSource.Off;
        internal bool ShowAllDots { get; private set; }
        internal PanelLabelSource LabelSource { get; private set; }
        internal bool ColourByPaired { get; private set; }
        internal PanelDotPlacement DotPlacement { get; private set; }
        internal PanelValuePalette ValuePalette { get; private set; }
        private bool? _pairedCategoriesEnabled;
        private bool PairedCategoriesEnabled => _pairedCategoriesEnabled ?? (ValuePalette != PanelValuePalette.Off);
        internal PanelValuePalette ActiveValuePalette => PairedColourIsCategorical
            ? PairedCategoriesEnabled ? PanelValuePalette.Viridis : PanelValuePalette.Off
            : ValuePalette;
        internal PanelDotSize DotSize { get; private set; } = PanelDotSize.Medium;
        internal bool HideOccludedDots { get; private set; } = true;
        internal int PreviewLimit { get; private set; } = 5000;
        internal bool ReversePalette { get; private set; }

        internal void SetDotSize(PanelDotSize value)
        { if (Enum.IsDefined(typeof(PanelDotSize), value)) SetPreviewSetting("dot size", DotSize, value, (c, v) => { c.DotSize = v; c.PushDotDisplay(); }); }
        internal void SetShowAllDots(bool value) => SetPreviewSetting("show all dots", ShowAllDots, value, (c, v) => { c.ShowAllDots = v; c.PushDotDisplay(); });
        internal void SetHideOccludedDots(bool value) => SetPreviewSetting("hide dots behind objects", HideOccludedDots, value, (c, v) => { c.HideOccludedDots = v; c.PushDotDisplay(); });
        // Dot display settings reach the viewport at once, even while a query is still running.
        private void PushDotDisplay()
        {
            _highlight.DotSize = DotSize; _highlight.HideOccludedDots = HideOccludedDots; _highlight.ShowAllDots = ShowAllDots;
            Rhino.RhinoDoc.ActiveDoc?.Views.Redraw();
        }
        internal void SetPreviewLimit(int value)
        { if (PanelDotSettings.ValidLimit(value)) SetPreviewSetting("preview limit", PreviewLimit, value, (c, v) => c.PreviewLimit = v); }
        internal void SetNoMatchStyle(PanelNoMatchStyle style)
        {
            SetPreviewSetting("match preview", (Mode: PreviewMode, Style: NoMatchStyle), (Mode: PanelPreviewMode.PassFail, Style: style),
                (component, choice) =>
                {
                    bool modeChanged = component.PreviewMode != choice.Mode;
                    component.PreviewMode = choice.Mode;
                    component.NoMatchStyle = choice.Style;
                    component._highlight.SetNoMatchStyle(choice.Style);
                    if (modeChanged) (component.Attributes as BetterPanelAttributes)?.OnQueryCompleted();
                    else Rhino.RhinoDoc.ActiveDoc?.Views.Redraw();
                }, refreshPreview: false);
        }
        internal void SetShowValues(bool value) => SetLabelSource(value ? PanelLabelSource.Data : PanelLabelSource.Off);
        internal void SetLabelSource(PanelLabelSource value) => SetPreviewSetting("values", LabelSource, value, (c, v) => { c.LabelSource = v; c.RefreshPairedPreviewSource(); });
        internal void SetColourByPaired(bool value)
        {
            if (value && PairedColumn is { Snapshot: null, Pair: not null } column)
            {
                column.Capture(_geometryUnits);
                ConfigureColumnGeometry();
            }
            bool? categories = value && PairedValuesAreCategorical ? true : _pairedCategoriesEnabled;
            SetPreviewSetting("colour source", (Paired: ColourByPaired, Categories: _pairedCategoriesEnabled),
                (Paired: value, Categories: categories), (component, choice) =>
                {
                    component.ColourByPaired = choice.Paired;
                    component._pairedCategoriesEnabled = choice.Categories;
                    component.RefreshPairedPreviewSource();
                });
        }
        internal void SetDotPlacement(PanelDotPlacement value)
        { if (Enum.IsDefined(typeof(PanelDotPlacement), value)) SetPreviewSetting("dot placement", DotPlacement, value, (c, v) => c.DotPlacement = v); }
        internal void SetValuePalette(PanelValuePalette value)
        { if (Enum.IsDefined(typeof(PanelValuePalette), value)) SetPreviewSetting("colour by value", ValuePalette, value, (c, v) => { c.ValuePalette = v; c.RefreshPairedPreviewSource(); }); }
        internal void SetPairedCategoriesEnabled(bool enabled)
        {
            if (enabled != PairedCategoriesEnabled)
                SetPreviewSetting<bool?>("colour categories", _pairedCategoriesEnabled, enabled, (c, v) => c._pairedCategoriesEnabled = v);
        }
        internal void SetReversePalette(bool value) => SetPreviewSetting("reverse palette", ReversePalette, value, (c, v) => c.ReversePalette = v);
        private void SetPreviewSetting<T>(string name, T before, T after, Action<BetterPanelComponent, T> apply, bool refreshPreview = true) =>
            ChangeSetting(name, before, after, (component, value) =>
            {
                apply(component, value);
                if (refreshPreview) (component.Attributes as BetterPanelAttributes)?.OnQueryCompleted();
                component.OnPingDocument()?.Modified();
                Instances.ActiveCanvas?.Invalidate();
            });

        // A setting change with its own undo record: undo and redo re-apply it
        // without reloading the component or discarding its selection.
        private void ChangeSetting<T>(string name, T before, T after, Action<BetterPanelComponent, T> apply)
        {
            if (EqualityComparer<T>.Default.Equals(before, after)) return;
            RecordUndoEvent("Panel+ " + name, new PanelUndo<T>(InstanceGuid, before, after, apply));
            apply(this, after);
        }

        private void LayoutChanged()
        {
            Attributes.ExpireLayout();
            OnPingDocument()?.Modified();
            Instances.ActiveCanvas?.Invalidate();
        }
        internal string PreviewStatus => PreviewHiddenReason?.Message ?? _highlight.Status;
        internal (string Message, string Help)? PreviewHiddenReason
        {
            get
            {
                if (PreviewMode == PanelPreviewMode.Off || !_highlight.HasVisiblePreview) return null;
                var document = OnPingDocument();
                if (document?.PreviewMode == GH_PreviewMode.Disabled)
                    return ("GH preview off", "Grasshopper preview is off. Choose Wireframe or Shaded in Grasshopper.");
                if (Hidden) return ("Panel preview off", "This panel's preview is off. Enable Preview in its context menu.");
                if (document?.PreviewFilter == GH_PreviewFilter.Selected && !Attributes.Selected)
                    return ("GH: selected only", "Grasshopper previews selected components only. Select a row or this component, or turn that setting off.");
                return null;
            }
        }
        internal float EffectiveCanvasHeight => CanvasPanelSize.FullHeightForInputs(CanvasHeight, Params.Input.Count);
        internal float DisplayHeight => CanvasDisplay == CanvasPanelDisplay.Half ? EffectiveCanvasHeight / 2 : EffectiveCanvasHeight;
        internal float TableWidthScale { get; private set; } = 2;
        internal float DisplayWidth => CanvasWidth * (PanelSplit ? TableWidthScale : 1);
        private bool _tableOn;
        // Table shows columns, so with nothing wired beside D the plain panel shows whatever the setting.
        internal bool PanelSplit => _tableOn && TableInputPresent;
        // The Table's width follows its columns until the user chooses a width.
        private bool _autoTableWidth = true;
        // Wiring changed or the Table opened since the last fit. A panel read from a file starts without it and keeps its saved width.
        private bool _tableFitPending;
        internal bool TableFitPending => _autoTableWidth && _tableFitPending;
        internal void FitTableWidth(float desired)
        {
            _tableFitPending = false;
            TableWidthScale = Math.Max(1, Math.Min(2, desired / CanvasWidth));
            Attributes.ExpireLayout();
            OnPingDocument()?.Modified();
        }
        internal int TrimDepth { get; private set; }
        internal bool FlattenTree { get; private set; }
        internal bool ReverseTree { get; private set; }
        internal bool SimplifyTree { get; private set; }
        internal bool CleanTree { get; private set; }
        internal int CleanedEmptyBranches { get; private set; }
        internal bool CreateSetTree { get; private set; }
        internal bool BranchStatsTree { get; private set; }
        internal bool GroupByPaired { get; private set; }
        internal bool GroupByData { get; private set; }
        internal Guid GroupColumn { get; private set; }
        internal Guid StatsColumn { get; private set; }
        internal bool PairedStatsByData => GroupByData && StatsColumn != Guid.Empty;
        // Grasshopper can replace IDs after Read when pasting. Keep the actual parameter
        // identities so deleting an input cannot silently redirect a saved filter to its neighbour.
        private readonly Dictionary<Guid, IGH_Param> _loadedInputs = new Dictionary<Guid, IGH_Param>();
        private Guid CurrentInputId(Guid id) => id != Guid.Empty && _loadedInputs.TryGetValue(id, out var input)
            ? input.InstanceGuid : id;

        private bool RebindInputs(PanelQueryOptions options)
        {
            if (_loadedInputs.Count == 0) return false;
            Guid search = CurrentInputId(options.SearchColumn), type = CurrentInputId(options.TypeColumn), path = CurrentInputId(options.PathColumn);
            Guid group = CurrentInputId(GroupColumn), stats = CurrentInputId(StatsColumn);
            bool changed = search != options.SearchColumn || type != options.TypeColumn || path != options.PathColumn ||
                group != GroupColumn || stats != StatsColumn;
            options.SearchColumn = search;
            options.TypeColumn = type;
            options.PathColumn = path;
            GroupColumn = group;
            StatsColumn = stats;
            foreach (var pair in _loadedInputs)
                if (pair.Value.InstanceGuid != pair.Key && _columnFormulas.TryGetValue(pair.Key, out var formula))
                {
                    _columnFormulas.Remove(pair.Key);
                    _columnFormulas[pair.Value.InstanceGuid] = formula;
                }
            return changed;
        }

        private void ApplyAnalysisInputs(PanelQueryOptions options)
        {
            RebindInputs(options);
            options.BranchStats = BranchStatsTree;
            options.StatKinds = StatKinds;
            options.PairedStatsByData = PairedStatsByData;
            options.CreateSet = CreateSetTree;
            options.GroupByPaired = GroupByPaired && !options.ShowsDataListLength;
            options.GroupColumn = options.GroupByPaired ? GroupColumn : Guid.Empty;
            options.StatsColumn = BranchStatsTree ? StatsColumn : Guid.Empty;
            options.GroupByData = BranchStatsTree && GroupByData;
            options.Flattened = FlattenTree;
        }
        internal PanelStatKinds StatKinds { get; private set; } = PanelBranchStats.Default;
        internal bool HasTreeOperations => BranchStatsTree || TrimDepth > 0 || FlattenTree || ReverseTree || CleanTree || SimplifyTree || CreateSetTree;
        internal PanelUnitConversion UnitConversion { get; private set; }
        internal int DecimalPlaces { get; private set; } = PanelUnits.AutomaticDecimals;
        internal double RoundUpFactor { get; private set; }
        internal PanelFormula? Formula { get; private set; }
        internal bool FormulaEditing { get; private set; }
        private PanelFormula? _formulaPreview;
        internal PanelFormula? PresentedFormula => FormulaEditing ? _formulaPreview : Formula;

        private readonly Dictionary<Guid, PanelFormula> _columnFormulas = new Dictionary<Guid, PanelFormula>();
        // Grasshopper regenerates parameter IDs after reading a pasted component.
        private readonly Dictionary<IGH_Param, PanelInputType> _inputTypes = new Dictionary<IGH_Param, PanelInputType>(ReferenceComparer.Instance);

        private IGH_Param? CastInput(Guid id) => id == Guid.Empty ? Params.Input.FirstOrDefault() :
            Params.Input.FirstOrDefault(input => input.InstanceGuid == id && IsTableDataInput(input));

        private PanelInputType InputTypeFor(IGH_Param? input) =>
            input != null && _inputTypes.TryGetValue(input, out var type) ? type : PanelInputType.Automatic;

        internal PanelInputType InputType(Guid id) => InputTypeFor(CastInput(id));

        internal void SetInputType(Guid id, PanelInputType target)
        {
            var input = CastInput(id);
            if (input == null || !Enum.IsDefined(typeof(PanelInputType), target) || InputTypeFor(input) == target) return;
            RecordUndoEvent("Panel+ input type");
            if (target == PanelInputType.Automatic) _inputTypes.Remove(input);
            else _inputTypes[input] = target;
            CancelPendingCopy();
            _tableFitPending = true;
            OnPingDocument()?.Modified();
            ExpireSolution(true);
        }

        internal void SetColumnFormula(Guid id, PanelFormula? formula)
        {
            formula = PanelFormula.NormalizeSetting(formula);
            if (id == Guid.Empty)
            {
                BeginFormulaEdit();
                EndFormulaEdit(formula, true);
                return;
            }
            if (!Params.Input.Any(input => input.InstanceGuid == id)) return;
            _columnFormulas.TryGetValue(id, out var previous);
            if (previous?.Text == formula?.Text) return;
            RecordUndoEvent("Panel+ column formula");
            if (formula == null) _columnFormulas.Remove(id);
            else _columnFormulas[id] = formula;
            CancelPendingCopy();
            _tableFitPending = true;
            ExpireSolution(true);
        }

        internal void BeginFormulaEdit()
        {
            _formulaPreview = Formula;
            FormulaEditing = true;
            BeginQueryPreview();
        }

        internal void PreviewFormula(PanelFormula formula)
        {
            if (!FormulaEditing) return;
            _formulaPreview = PanelFormula.NormalizeSetting(formula);
            Session.UpdateQuery(Session.Options);
        }

        internal void EndFormulaEdit(PanelFormula? accepted, bool commit)
        {
            if (!FormulaEditing) return;
            var original = _queryPreviewOptions!;
            accepted = PanelFormula.NormalizeSetting(accepted);
            bool changed = commit && Formula?.Text != accepted?.Text;
            if (changed) RecordUndoEvent("Panel+ formula");
            FormulaEditing = false;
            _formulaPreview = null;
            if (changed)
            {
                Formula = accepted;
                CancelPendingCopy();
                RefreshFormulaItems();
                Session.UpdateQuery(Session.Options);
            }
            else Session.UpdateQuery(original);
            // Keep the guard through query restoration/update, then publish a
            // changed setting once, through the same path as a search commit.
            EndQueryPreview(committed: changed);
            Attributes.ExpireLayout();
        }

        internal void ClearFormula()
        {
            if (Formula == null) return;
            RecordUndoEvent("Panel+ formula");
            Formula = null;
            CancelPendingCopy();
            RefreshFormulaItems();
            _restoringView = true;
            try { Session.UpdateQuery(Session.Options); }
            finally { _restoringView = false; }
            OnPingDocument()?.Modified();
            if (!Session.IsBusy) ScheduleOutput();
        }

        internal static bool HasFilters(PanelQueryOptions options) =>
            !string.IsNullOrEmpty(options.Search) || options.SearchMode != PanelSearchMode.Text || options.DisplayFilterValue || options.SearchPaired ||
            options.TypeColumn != Guid.Empty || options.PathColumn != Guid.Empty || options.TypeName != null || options.BranchPath != null || options.BranchPrefix || options.OnlyInvalid ||
            options.SortMode != PanelSortMode.SourceOrder;

        internal void ClearFilters()
        {
            CanvasTextInput.CloseActive(this);
            CanvasTextInput.CompletePending();
            if (HasFilters(Session.Options)) RecordUndoEvent("Panel+ clear filters");
            ClearFiltersCore();
        }

        private void ClearFiltersCore()
        {
            CancelPendingCopy();
            CanvasTextInput.CloseActive(this);
            (Attributes as BetterPanelAttributes)?.ResetViewState();
            RowSelection.Clear();
            var previousResult = Session.Result;
            var options = new PanelQueryOptions();
            if (!CanOutputValuesFor(CreateSetTree, options)) OutputValues = PanelOutputValues.Items;
            Session.UpdateQuery(WithCurrentColumnSort(options));
            if (ReferenceEquals(previousResult, Session.Result)) (Attributes as BetterPanelAttributes)?.OnQueryCompleted();
        }

        internal void SetPreviewMode(PanelPreviewMode mode)
        {
            if (Enum.IsDefined(typeof(PanelPreviewMode), mode))
                SetPreviewSetting("preview mode", PreviewMode, mode, (c, value) => c.PreviewMode = value);
        }

        internal void SetShowItemOrder(bool show) => SetPreviewSetting("item order", ShowItemOrder, show, (c, v) => c.ShowItemOrder = v);

        private sealed class PanelUndo<T> : GH_UndoAction
        {
            private readonly Guid _component;
            private readonly T _before, _after;
            private readonly Action<BetterPanelComponent, T> _apply;
            internal PanelUndo(Guid component, T before, T after, Action<BetterPanelComponent, T> apply)
            { _component = component; _before = before; _after = after; _apply = apply; }
            public override bool ExpiresSolution => false;
            public override bool ExpiresDisplay => false;
            protected override void Internal_Undo(GH_Document doc) => Apply(doc, _before);
            protected override void Internal_Redo(GH_Document doc) => Apply(doc, _after);
            private void Apply(GH_Document doc, T value)
            {
                if (doc.FindObject(_component, false) is BetterPanelComponent component) _apply(component, value);
            }
        }

        internal void BeginQueryPreview()
        {
            _queryPreviewOptions = Session.Options;
            _queryPreviewSelection = _committedSelection.CopyForPreview();
            QueryPreviewActive = true;
            (Attributes as BetterPanelAttributes)?.UseRowSelection(RowSelection);
        }

        internal void RecordQueryUndo(string name, PanelQueryOptions before, PanelQueryOptions after)
        {
            if (!PanelQueryPolicy.SameQuery(before, after))
            {
                var beforeValues = OutputValues;
                var afterValues = CanOutputValuesFor(CreateSetTree, after) ? beforeValues : PanelOutputValues.Items;
                var beforeSettings = before.Clone(); beforeSettings.ColumnSortKeys = null; beforeSettings.TableSource = null;
                var afterSettings = after.Clone(); afterSettings.ColumnSortKeys = null; afterSettings.TableSource = null;
                RecordUndoEvent(name, new PanelUndo<Tuple<PanelQueryOptions, PanelOutputValues>>(InstanceGuid,
                    Tuple.Create(beforeSettings, beforeValues), Tuple.Create(afterSettings, afterValues),
                    (component, state) => { CanvasTextInput.CloseActive(component); (component.Attributes as BetterPanelAttributes)?.CancelQueryEditor(); component.OutputValues = state.Item2; component.Session.UpdateQuery(component.WithCurrentColumnSort(state.Item1)); component.ScheduleOutput(); }));
            }
        }

        // Ends a live edit. A committed edit publishes like any other query change;
        // an abandoned one restores the original query without marking the document.
        // Either can publish an output that was already pending before the preview.
        internal void EndQueryPreview(bool committed)
        {
            if (!QueryPreviewActive) return;
            _queryPreviewSelection = null;
            _queryPreviewOptions = null;
            QueryPreviewActive = false;
            if (committed && !CanOutputValues) OutputValues = PanelOutputValues.Items;
            (Attributes as BetterPanelAttributes)?.UseRowSelection(RowSelection);
            (Attributes as BetterPanelAttributes)?.OnQueryCompleted();
            if (committed) OnPingDocument()?.Modified();
            if (!Session.IsBusy) ScheduleOutput();
        }

        internal bool ResetAll()
        {
            CanvasTextInput.CloseActive(this);
            CanvasTextInput.CompletePending();
            _discardViewRestore = true;
            var options = Session.Options;
            bool outputChanged = _inputTypes.Count > 0 || _columnFormulas.Count > 0 || HasTreeOperations || UnitConversion != PanelUnitConversion.None || RoundUpFactor > 0 || Formula != null || DecimalPlaces >= 0;
            bool settingsChanged = outputChanged || OutputScope != PanelOutputScope.Filtered || OutputValues != PanelOutputValues.Items || DecimalPlaces != PanelUnits.AutomaticDecimals ||
                !string.IsNullOrEmpty(options.Search) || options.SearchMode != PanelSearchMode.Text || options.SearchPaired || options.TypeColumn != Guid.Empty || options.PathColumn != Guid.Empty || options.TypeName != null || options.BranchPath != null ||
                options.BranchPrefix || options.OnlyInvalid || options.SortMode != PanelSortMode.SourceOrder;
            if (settingsChanged) RecordUndoEvent("Panel+ reset all");
            TrimDepth = 0;
            FlattenTree = ReverseTree = CleanTree = SimplifyTree = CreateSetTree = BranchStatsTree = false;
            GroupByPaired = GroupByData = false;
            GroupColumn = StatsColumn = Guid.Empty;
            UnitConversion = PanelUnitConversion.None;
            RoundUpFactor = 0;
            Formula = null;
            _columnFormulas.Clear();
            _inputTypes.Clear();
            DecimalPlaces = PanelUnits.AutomaticDecimals;
            OutputScope = PanelOutputScope.Filtered;
            UpdateOutputDescriptions();
            OutputValues = PanelOutputValues.Items;
            ClearFiltersCore();
            if (settingsChanged) OnPingDocument()?.Modified();
            try
            {
                if (outputChanged)
                {
                    if (!_completingInClearData) ExpireSolution(true);
                }
                else ScheduleOutput();
            }
            finally { _discardViewRestore = false; }
            Instances.ActiveCanvas?.Invalidate();
            return settingsChanged;
        }

        internal (float Width, float Height, bool AutoTable) CanvasSize => (CanvasWidth, CanvasHeight, _autoTableWidth);

        // A width chosen while the Table shows ends its automatic fit.
        internal (float Width, float Height, bool AutoTable) ChosenSize((float Width, float Height, bool AutoTable) before, float width, float height)
        {
            bool sameWidth = Math.Abs(width - before.Width) < 0.5f;
            return (sameWidth ? before.Width : CanvasPanelSize.Width(width), CanvasPanelSize.Height(height), before.AutoTable && (sameWidth || !PanelSplit));
        }

        internal void ChangeCanvasSize(string name, (float Width, float Height, bool AutoTable) before, (float Width, float Height, bool AutoTable) after) =>
            ChangeSetting(name, before, after, (component, size) => component.SetCanvasSize(size));

        internal void SetCanvasSize((float Width, float Height, bool AutoTable) size)
        {
            (Attributes as BetterPanelAttributes)?.InvalidatePaintedHits();
            (CanvasWidth, CanvasHeight, _autoTableWidth) = size;
            LayoutChanged();
        }

        internal void SetTreeTools(int trimDepth, bool flatten, bool reverse, bool simplify, bool createSet, bool clean, bool? byPaired = null, Guid? groupColumn = null)
        {
            trimDepth = Math.Max(0, trimDepth);
            bool groupByPaired = byPaired ?? (createSet ? CreateSetTree : BranchStatsTree) && GroupByPaired;
            var key = !groupByPaired ? Guid.Empty : groupColumn ?? (byPaired == true ? Params.Input[1].InstanceGuid : GroupColumn);
            if (key == GroupColumn && TrimDepth == trimDepth && FlattenTree == flatten && ReverseTree == reverse && SimplifyTree == simplify && CreateSetTree == createSet && CleanTree == clean && GroupByPaired == groupByPaired) return;
            bool pathsChanged = TrimDepth != trimDepth || FlattenTree != flatten || SimplifyTree != simplify || CleanTree != clean;
            bool recapture = pathsChanged || ReverseTree != reverse;
            RecordUndoEvent("Panel+ tree tools");
            TrimDepth = trimDepth;
            FlattenTree = flatten;
            ReverseTree = reverse;
            SimplifyTree = simplify;
            CleanTree = clean;
            CreateSetTree = createSet;
            GroupByPaired = groupByPaired;
            GroupColumn = key;
            if (createSet)
            {
                BranchStatsTree = GroupByData = false;
                StatsColumn = Guid.Empty;
            }
            if (!CanOutputValues) OutputValues = PanelOutputValues.Items;
            if (!recapture)
            {
                // Changing the grouping key only requeries the captured input.
                CancelPendingCopy();
                (Attributes as BetterPanelAttributes)?.ResetViewState();
                RowSelection.Clear();
                Session.UpdateQuery(WithCurrentColumnSort(Session.Options));
                OnPingDocument()?.Modified();
                if (!Session.IsBusy) ScheduleOutput();
                Instances.ActiveCanvas?.Invalidate();
                return;
            }
            // The recapture queries the replacement snapshot; skip the old one.
            Session.InvalidateInput(suspended: Locked);
            if (pathsChanged)
            {
                // Reverse and Create set preserve paths, so branch selection stays valid.
                var options = Session.Options;
                options.BranchPath = null;
                options.BranchPrefix = false;
                Session.UpdateQuery(options);
            }
            else Session.UpdateQuery(Session.Options);
            OnPingDocument()?.Modified();
            _discardViewRestore = true;
            try { if (!_completingInClearData) ExpireSolution(true); }
            finally { _discardViewRestore = false; }
            Instances.ActiveCanvas?.Invalidate();
        }

        internal void SetBranchStats(bool enabled, PanelStatKinds? picks = null) =>
            SetAnalysis(enabled, picks, BranchStatsTree ? StatsColumn : Guid.Empty,
                BranchStatsTree && (GroupByData || GroupByPaired) ? GroupColumn : (Guid?)null);

        internal void SetStatsGrouping(bool enabled, PanelStatKinds? picks, bool byPaired, bool pairedStatsByData = false) =>
            SetAnalysis(enabled, picks, pairedStatsByData ? Params.Input[1].InstanceGuid : Guid.Empty,
                byPaired ? Params.Input[1].InstanceGuid : pairedStatsByData ? Guid.Empty : (Guid?)null);

        // Empty identifies D. A null key means one summary per branch.
        internal void SetAnalysis(bool enabled, PanelStatKinds? picks, Guid values, Guid? key)
        {
            if (!enabled && !BranchStatsTree) return;
            var kinds = PanelBranchStats.Normalize(picks ?? StatKinds);
            if (!enabled) { values = Guid.Empty; key = null; }
            if (enabled == BranchStatsTree && kinds == StatKinds && values == StatsColumn &&
                key.HasValue == (GroupByData || GroupByPaired) && key.GetValueOrDefault() == GroupColumn) return;
            RecordUndoEvent("Panel+ branch stats");
            BranchStatsTree = enabled;
            GroupColumn = key.GetValueOrDefault();
            StatsColumn = values;
            GroupByPaired = GroupColumn != Guid.Empty;
            GroupByData = key == Guid.Empty;
            StatKinds = kinds;
            if (enabled) CreateSetTree = false;
            RowSelection.Clear();
            Session.UpdateQuery(WithCurrentColumnSort(Session.Options));
            OnPingDocument()?.Modified();
            if (!Session.IsBusy) ScheduleOutput();
            Instances.ActiveCanvas?.Invalidate();
        }

        internal void SetCanvasDisplay(CanvasPanelDisplay display)
        {
            if (!Enum.IsDefined(typeof(CanvasPanelDisplay), display)) return;
            ChangeSetting("full/half", CanvasDisplay, display, (component, value) =>
            {
                CanvasTextInput.CloseActive(component);
                (component.Attributes as BetterPanelAttributes)?.ClosePresentationControls();
                component.CanvasDisplay = value;
                component.LayoutChanged();
            });
        }

        internal void SetPanelMinimized(bool minimized)
        {
            // A generic component undo reloads the data and clears transient row
            // state. This action changes presentation only, including on undo.
            ChangeSetting(minimized ? "minimize" : "restore", PanelMinimized, minimized, (component, value) => component.ApplyPanelMinimized(value));
        }

        internal readonly System.Collections.Generic.Dictionary<Guid, float> ColumnWidths = new System.Collections.Generic.Dictionary<Guid, float>();
        internal void AddColumn()
        {
            RecordUndoEvent("Panel+ Add column");
            int index = HeaderInput is { } header ? Params.Input.IndexOf(header) : Params.Input.Count;
            Params.RegisterInputParam(CreateParameter(GH_ParameterSide.Input, index), index);
            InputsChanged(); // Nothing to show or send until it is wired.
        }
        internal void RemoveColumn(IGH_Param input)
        {
            if (Params.Input.IndexOf(input) < 2 || IsHeaderInput(input)) return;
            RecordUndoEvent("Panel+ Remove column");
            bool present = InputPresent(input);
            bool sorted = Session.Options.SortColumn == input.InstanceGuid;
            _columnFormulas.Remove(input.InstanceGuid);
            _inputTypes.Remove(input);
            ColumnWidths.Remove(input.InstanceGuid); _columnInputIndices.Clear();
            if (sorted)
            {
                _sortInputIndex = -1;
                var options = Session.Options; options.SortColumn = Guid.Empty; options.SortMode = PanelSortMode.SourceOrder; options.ColumnSortKeys = null;
                Session.PrepareColumnSort(Guid.Empty, null); Session.UpdateQuery(options);
            }
            else if (_sortInputIndex > Params.Input.IndexOf(input)) _sortInputIndex--;
            foreach (var id in _loadedInputs.Where(pair => pair.Value == input).Select(pair => pair.Key).ToArray())
                _loadedInputs.Remove(id);
            Params.UnregisterInputParameter(input, true);
            InputsChanged();
            if (!present) return;
            _tableFitPending = true;
            ExpireSolution(true);
        }
        private readonly Dictionary<Guid, int> _columnInputIndices = new Dictionary<Guid, int>();
        private int _sortInputIndex = -1;
        internal float ColumnWidthLimit(Guid id) => id == Params.Input[0].InstanceGuid
            ? (Attributes as BetterPanelAttributes)?.DColumnWidthLimit ?? Math.Max(PanelTableText.MinimumColumnWidth, DisplayWidth - 33 - PanelTableText.MinimumColumnWidth - 24)
            : PanelTableText.MaximumColumnWidth;
        internal void ResolveColumnWidths()
        {
            foreach (var entry in ColumnWidths.ToArray())
            {
                if (Params.Input.Any(input => input.InstanceGuid == entry.Key && IsTableDataInput(input))) continue;
                ColumnWidths.Remove(entry.Key);
                if (HeaderInput?.InstanceGuid != entry.Key && _columnInputIndices.TryGetValue(entry.Key, out int index) &&
                    index >= 0 && index < Params.Input.Count && IsTableDataInput(Params.Input[index]))
                { var id = Params.Input[index].InstanceGuid; ColumnWidths[id] = entry.Value; _columnInputIndices[id] = index; }
            }
        }
        private void ResolveSortInput(PanelQueryOptions options)
        {
            if (options.SortColumn == Guid.Empty) return;
            options.SortColumn = HeaderInput?.InstanceGuid == options.SortColumn ? Guid.Empty :
                PanelTableInputIdentity.Resolve(options.SortColumn, Params.Input.Select(input => IsHeaderInput(input) ? Guid.Empty : input.InstanceGuid).ToArray(),
                    _sortInputIndex >= 1 ? _sortInputIndex : -1);
            if (options.SortColumn == Guid.Empty) { options.SortMode = PanelSortMode.SourceOrder; options.ColumnSortKeys = null; }
        }

        private float RequestedColumnWidth(Guid id, float width) => Math.Max(PanelTableText.MinimumColumnWidth,
            id == Params.Input[0].InstanceGuid ? width : Math.Min(PanelTableText.MaximumColumnWidth, width));

        internal void SetColumnWidth(Guid id, float? width)
        {
            if (HeaderInput?.InstanceGuid == id) return;
            var before = ColumnWidths.TryGetValue(id, out float value) ? (float?)value : null;
            ChangeSetting("Column width", before, width, (component, next) => component.ApplyColumnWidth(id, next));
        }
        private void ApplyColumnWidth(Guid id, float? width)
        {
            (Attributes as BetterPanelAttributes)?.ClearHover();
            (Attributes as BetterPanelAttributes)?.InvalidatePaintedHits();
            if (width.HasValue) { ColumnWidths[id] = RequestedColumnWidth(id, width.Value);
                _columnInputIndices[id] = Params.Input.FindIndex(input => input.InstanceGuid == id); }
            else ColumnWidths.Remove(id);
            OnPingDocument()?.Modified();
            Instances.ActiveCanvas?.Invalidate();
        }
        internal void SetColumnSort(Guid id, PanelSortMode mode)
        {
            if (HeaderInput?.InstanceGuid == id) return;
            var before = Session.Options;
            if (id == Params.Input[0].InstanceGuid || mode == PanelSortMode.SourceOrder) id = Guid.Empty;
            if (before.SortColumn == id && before.SortMode == mode) return;
            var options = before.Clone();
            options.SortColumn = id; options.SortMode = mode;
            _sortInputIndex = id == Guid.Empty ? -1 : Params.Input.FindIndex(input => input.InstanceGuid == id);
            options = WithCurrentColumnSort(options);
            RecordQueryUndo("Panel+ Sort", before, options);
            Session.UpdateQuery(options);
        }

        internal bool Multiline { get; private set; }
        internal void SetMultiline(bool wrap) =>
            ChangeSetting("Wrap text", Multiline, wrap, (component, value) =>
            {
                component.Multiline = value;
                component.LayoutChanged();
            });

        internal void SetPanelSplit(bool split)
        {
            if (split && !CanSplit) return;
            ChangeSetting("Table view", _tableOn, split, (component, value) => component.ApplyPanelSplit(value));
        }

        private void ApplyPanelSplit(bool split)
        {
            CanvasTextInput.CloseActive(this);
            (Attributes as BetterPanelAttributes)?.ClosePresentationControls();
            _tableOn = split;
            if (split)
            {
                _tableFitPending = true;
                if (_autoTableWidth) TableWidthScale = 1; // The plain width until there is a result to fit.
            }
            else (Attributes as BetterPanelAttributes)?.ClearTableWidths();
            foreach (var column in _tableColumns)
            {
                if (column.Target != PanelInputType.Automatic || split || UsesAnalysisInput(column, Session.Options) || Session.Options.SearchColumn == column.Input.InstanceGuid || Session.Options.SortColumn == column.Input.InstanceGuid || column == PairedColumn && KeepPairedPresentation(Session.Options)) column.Capture(_geometryUnits);
                else column.ReleasePresentation();
            }
            if (ContextFenced && !GeometryContextCurrent(_geometryContext) && _session != null)
            {
                _captureRetries = 0;
                InvalidateStaleCapture(_session, OnPingDocument(), _solveGeneration);
            }
            ConfigureColumnGeometry();
            RefreshTableSource();
            LayoutChanged();
        }

        private static bool HasGeometry(PanelSnapshot snapshot) =>
            snapshot.Rows.Any(row => row.GeometryInfo != null || row.Components != null);

        private void ApplyPanelMinimized(bool minimized)
        {
            CanvasTextInput.CloseActive(this);
            (Attributes as BetterPanelAttributes)?.ClosePresentationControls();
            (Attributes as BetterPanelAttributes)?.LeavePanel();
            PanelMinimized = minimized;
            if (PanelSplit) RefreshTableSource();
            LayoutChanged();
        }

        internal void SetUnits(PanelUnitConversion conversion, int decimals, double? roundUpFactor = null)
        {
            if (!Enum.IsDefined(typeof(PanelUnitConversion), conversion)) conversion = PanelUnitConversion.None;
            decimals = Math.Max(PanelUnits.AutomaticDecimals, Math.Min(PanelUnits.MaximumDecimals, decimals));
            double factor = roundUpFactor ?? RoundUpFactor;
            if (!PanelUnits.IsRoundingFactor(factor)) factor = 0;
            if (UnitConversion == conversion && RoundUpFactor == factor && DecimalPlaces == decimals) return;
            CancelPendingCopy();
            RecordUndoEvent("Panel+ units, rounding and decimals");
            UnitConversion = conversion;
            RoundUpFactor = factor;
            DecimalPlaces = decimals;
            OnPingDocument()?.Modified();
            if (!_completingInClearData) ExpireSolution(true);
            Instances.ActiveCanvas?.Invalidate();
        }

        public override bool Write(GH_IWriter writer)
        {
            var options = _queryPreviewOptions ?? _session?.Options ?? _savedOptions;
            RebindInputs(options);
            writer.SetString("PanelSearch", options.Search ?? "");
            writer.SetInt32("PanelSearchMode", (int)options.SearchMode);
            if (options.SearchPaired && options.SearchColumn != Guid.Empty) writer.SetGuid("PanelSearchColumn", options.SearchColumn);
            if (options.SearchPaired) writer.SetBoolean("PanelSearchPaired", true);
            writer.SetBoolean("PanelDisplayFilterValue", options.DisplayFilterValue);
            writer.SetString("PanelType", options.TypeName ?? "");
            writer.SetString("PanelBranch", options.BranchPath ?? "");
            writer.SetBoolean("PanelPrefix", options.BranchPrefix);
            writer.SetBoolean("PanelInvalid", options.OnlyInvalid);
            ResolveColumnWidths(); ResolveSortInput(options);
            writer.SetInt32("PanelSort", (int)options.SortMode);
            if (options.SortColumn != Guid.Empty)
            {
                writer.SetGuid("PanelSortColumn", options.SortColumn);
                writer.SetInt32("PanelSortInputIndex", Params.Input.FindIndex(input => input.InstanceGuid == options.SortColumn));
            }
            var savedWidths = ColumnWidths.Where(entry => Params.Input.Any(input => input.InstanceGuid == entry.Key && IsTableDataInput(input))).ToArray();
            if (savedWidths.Length > 0)
            {
                var widths = writer.CreateChunk("PanelColumnWidths");
                foreach (var entry in savedWidths)
                {
                    float width = RequestedColumnWidth(entry.Key, entry.Value);
                    widths.SetSingle(entry.Key.ToString("D"), width);
                    widths.SetSingle("InputIndex" + Params.Input.FindIndex(input => input.InstanceGuid == entry.Key), width);
                }
            }
            // Retain the legacy key for older plug-in versions; dimensions take precedence.
            writer.SetInt32("PanelSize", PreviewSize < 0 ? 1 : PreviewSize);
            writer.SetSingle("PanelWidth", CanvasWidth);
            if (Multiline) writer.SetBoolean("PanelMultiline", true);
            if (TableWidthScale != 2) writer.SetSingle("PanelTableWidthScale", TableWidthScale);
            // Older files have no flag: a Table that was on, or already had a width, keeps it.
            if (_autoTableWidth != UnsizedTable) writer.SetBoolean("PanelTableAutoWidth", _autoTableWidth);
            writer.SetSingle("PanelHeight", CanvasHeight);
            writer.SetInt32("PanelDisplay", (int)CanvasDisplay);
            writer.SetBoolean("PanelMinimized", PanelMinimized);
            writer.SetBoolean("PanelSplit", _tableOn);
            writer.SetInt32("PanelPreviewMode", (int)PreviewMode);
            writer.SetInt32("PanelNoMatchStyle", (int)NoMatchStyle);
            writer.SetBoolean("PanelShowItemOrder", ShowItemOrder);
            writer.SetBoolean("PanelShowValues", ShowValues);
            if (LabelSource >= PanelLabelSource.Paired) writer.SetInt32("PanelLabelSource", (int)LabelSource);
            if (ColourByPaired) writer.SetBoolean("PanelColourByPaired", true);
            if (_pairedCategoriesEnabled.HasValue) writer.SetBoolean("PanelPairedCategoriesEnabled", _pairedCategoriesEnabled.Value);
            writer.SetBoolean("PanelShowAllDots", ShowAllDots);
            writer.SetInt32("PanelDotPlacement", (int)DotPlacement);
            writer.SetInt32("PanelDotSize", (int)DotSize);
            writer.SetBoolean("PanelHideOccludedDots", HideOccludedDots);
            writer.SetInt32("PanelPreviewLimit", PreviewLimit);
            writer.SetInt32("PanelValuePalette", (int)ValuePalette);
            writer.SetBoolean("PanelReversePalette", ReversePalette);
            writer.SetInt32("PanelTrimDepth", TrimDepth);
            writer.SetBoolean("PanelFlatten", FlattenTree);
            writer.SetBoolean("PanelReverse", ReverseTree);
            writer.SetBoolean("PanelSimplify", SimplifyTree);
            if (CleanTree) writer.SetBoolean("PanelClean", true);
            writer.SetBoolean("PanelCreateSet", CreateSetTree);
            writer.SetBoolean("PanelBranchStats", BranchStatsTree);
            if (GroupByData) writer.SetBoolean("PanelGroupByData", true);
            void WriteInput(string name, Guid id)
            {
                if (id == Guid.Empty) return;
                writer.SetGuid(name, id);
                writer.SetInt32(name + "Index", Params.Input.FindIndex(input => input.InstanceGuid == id));
            }
            WriteInput("PanelGroupColumn", GroupColumn);
            WriteInput("PanelStatsColumn", StatsColumn);
            WriteInput("PanelTypeColumn", options.TypeColumn);
            WriteInput("PanelPathColumn", options.PathColumn);
            if (PairedStatsByData) writer.SetBoolean("PanelPairedStatsByData", true);
            if (GroupByPaired) writer.SetBoolean("PanelGroupByPaired", true);
            writer.SetInt32("PanelStatKinds", (int)StatKinds);
            writer.SetInt32("PanelUnitConversion", (int)UnitConversion);
            writer.SetInt32("PanelDecimalPlaces", DecimalPlaces);
            writer.SetDouble("PanelRoundUpFactor", RoundUpFactor);
            writer.SetString("PanelFormula", Formula?.Text ?? "");
            for (int index = 0; index < Params.Input.Count; index++)
            {
                var input = Params.Input[index];
                if (_inputTypes.TryGetValue(input, out var target)) writer.SetInt32("PanelInputType" + index, (int)target);
                if (index == 0) continue;
                var id = input.InstanceGuid;
                if (_columnFormulas.TryGetValue(id, out var setting))
                    writer.SetString("PanelColumnFormula" + index, setting.Text);
                if (options.SearchColumn == id) writer.SetInt32("PanelSearchInputIndex", index);
            }
            writer.SetInt32("PanelOutputScope", (int)OutputScope);
            writer.SetInt32("PanelOutputValues", (int)OutputValues);
            writer.SetInt32("PanelOutputSchema", 1);
            WriteHeaderInput(writer);
            bool success = base.Write(writer);
            // 0.2.8 and earlier have a fixed parameter server. Keep its base-port
            // chunks alongside GH's variable archive so it can ignore added columns.
            for (int i = 0; i < Math.Min(2, Params.Input.Count); i++)
                success &= Params.Input[i].Write(writer.CreateChunk("param_input", i));
            for (int i = 0; i < Math.Min(4, Params.Output.Count); i++)
                success &= Params.Output[i].Write(writer.CreateChunk("param_output", i));
            return success;
        }

        private bool UnsizedTable => !_tableOn && TableWidthScale == 2;

        private static bool ReadBool(GH_IReader reader, string key, bool value = false)
        {
            reader.TryGetBoolean(key, ref value);
            return value;
        }

        // A missing key reads as `value`; an undefined number falls back.
        private static T ReadEnum<T>(GH_IReader reader, string key, T fallback, int value = 0) where T : struct, Enum
        {
            reader.TryGetInt32(key, ref value);
            return Enum.IsDefined(typeof(T), value) ? (T)Enum.ToObject(typeof(T), value) : fallback;
        }

        public override bool Read(GH_IReader reader)
        {
            ReadHeaderInput(reader);
            ++_solveGeneration;
            ++_outputRequest;
            _queryTree = null;
            _scalarInputs = _presentedScalars = Array.Empty<CapturedScalar>();
            _reuseQuery = false;
            ClearOutputSources();
            _sourceItems = Array.Empty<IGH_Goo?>();
            _measurementSources = Array.Empty<CapturedMeasurementSource?>();
            _measurementSnapshot = null;
            _staleMeasurementSnapshot = null;
            _session?.InvalidateInput(suspended: Locked);
            CancelPendingCopy();
            ClearHighlight();
            (Attributes as BetterPanelAttributes)?.ResetViewState();
            RowSelection.Clear();
            var search = ""; var type = ""; var branch = "";
            var size = 1;
            reader.TryGetString("PanelSearch", ref search);
            var searchMode = ReadEnum(reader, "PanelSearchMode", PanelSearchMode.Text);
            reader.TryGetString("PanelType", ref type);
            reader.TryGetString("PanelBranch", ref branch);
            Guid sortColumn = Guid.Empty;
            Guid searchColumn = Guid.Empty;
            reader.TryGetGuid("PanelSearchColumn", ref searchColumn);
            reader.TryGetGuid("PanelSortColumn", ref sortColumn);
            _sortInputIndex = -1;
            reader.TryGetInt32("PanelSortInputIndex", ref _sortInputIndex);
            bool hasLegacySize = reader.TryGetInt32("PanelSize", ref size);
            _savedOptions = new PanelQueryOptions
            {
                Search = search,
                SortColumn = sortColumn,
                TypeName = string.IsNullOrEmpty(type) ? null : type,
                DisplayFilterValue = ReadBool(reader, "PanelDisplayFilterValue") && searchMode >= PanelSearchMode.Value,
                SearchMode = searchMode,
                SearchColumn = searchColumn,
                SearchPaired = ReadBool(reader, "PanelSearchPaired"),
                BranchPath = string.IsNullOrEmpty(branch) ? null : branch,
                BranchPrefix = ReadBool(reader, "PanelPrefix"),
                OnlyInvalid = ReadBool(reader, "PanelInvalid"),
                SortMode = ReadEnum(reader, "PanelSort", PanelSortMode.SourceOrder)
            };
            size = Math.Max(0, Math.Min(CanvasPanelSize.PresetNames.Length - 1, size));
            float width = hasLegacySize ? CanvasPanelSize.PresetWidth(size) : CanvasPanelSize.DefaultWidth;
            float height = hasLegacySize ? CanvasPanelSize.PresetHeight(size) : CanvasPanelSize.DefaultHeight;
            reader.TryGetSingle("PanelWidth", ref width);
            reader.TryGetSingle("PanelHeight", ref height);
            CanvasWidth = CanvasPanelSize.Width(width);
            CanvasHeight = CanvasPanelSize.Height(height);
            float tableScale = 2;
            reader.TryGetSingle("PanelTableWidthScale", ref tableScale);
            TableWidthScale = float.IsNaN(tableScale) || float.IsInfinity(tableScale) ? 2 : Math.Max(1, Math.Min(2, tableScale));
            CanvasDisplay = ReadEnum(reader, "PanelDisplay", CanvasPanelDisplay.Full);
            PanelMinimized = ReadBool(reader, "PanelMinimized");
            Multiline = ReadBool(reader, "PanelMultiline");
            _tableOn = ReadBool(reader, "PanelSplit");
            _autoTableWidth = ReadBool(reader, "PanelTableAutoWidth", UnsizedTable);
            PreviewMode = ReadEnum(reader, "PanelPreviewMode", PanelPreviewMode.Selected);
            int noMatchStyle = 0;
            NoMatchStyle = PanelPreviewValues.RestoreNoMatchStyle(reader.TryGetInt32("PanelNoMatchStyle", ref noMatchStyle) ? (int?)noMatchStyle : null);
            _highlight.SetNoMatchStyle(NoMatchStyle);
            ShowItemOrder = ReadBool(reader, "PanelShowItemOrder");
            ShowAllDots = ReadBool(reader, "PanelShowAllDots");
            int previewLimit = 5000;
            reader.TryGetInt32("PanelPreviewLimit", ref previewLimit);
            DotSize = ReadEnum(reader, "PanelDotSize", PanelDotSize.Medium, (int)PanelDotSize.Medium);
            HideOccludedDots = ReadBool(reader, "PanelHideOccludedDots", true);
            PreviewLimit = PanelDotSettings.ValidLimit(previewLimit) ? previewLimit : 5000;
            // Without PanelLabelSource, the older PanelShowValues Boolean decides.
            LabelSource = ReadEnum(reader, "PanelLabelSource", PanelLabelSource.Off,
                ReadBool(reader, "PanelShowValues") ? (int)PanelLabelSource.Data : (int)PanelLabelSource.Off);
            ColourByPaired = ReadBool(reader, "PanelColourByPaired");
            bool categoriesEnabled = false;
            _pairedCategoriesEnabled = reader.TryGetBoolean("PanelPairedCategoriesEnabled", ref categoriesEnabled) ? (bool?)categoriesEnabled : null;
            ReversePalette = ReadBool(reader, "PanelReversePalette");
            DotPlacement = ReadEnum(reader, "PanelDotPlacement", PanelDotPlacement.Centre);
            ValuePalette = ReadEnum(reader, "PanelValuePalette", PanelValuePalette.Off);
            int trimDepth = 0, statKinds = (int)PanelBranchStats.Default;
            reader.TryGetInt32("PanelTrimDepth", ref trimDepth);
            reader.TryGetInt32("PanelStatKinds", ref statKinds);
            bool createSet = ReadBool(reader, "PanelCreateSet");
            BranchStatsTree = ReadBool(reader, "PanelBranchStats"); StatKinds = PanelBranchStats.Normalize((PanelStatKinds)statKinds);
            TrimDepth = Math.Max(0, trimDepth);
            FlattenTree = ReadBool(reader, "PanelFlatten");
            ReverseTree = ReadBool(reader, "PanelReverse");
            SimplifyTree = ReadBool(reader, "PanelSimplify");
            CleanTree = ReadBool(reader, "PanelClean");
            CreateSetTree = createSet && !BranchStatsTree;
            GroupByPaired = ReadBool(reader, "PanelGroupByPaired") && (CreateSetTree || BranchStatsTree);
            bool legacyStats = ReadBool(reader, "PanelPairedStatsByData");
            GroupByData = BranchStatsTree && !GroupByPaired && (legacyStats || ReadBool(reader, "PanelGroupByData"));
            // Without PanelOutputValues, a saved set sends values.
            OutputValues = ReadEnum(reader, "PanelOutputValues", PanelOutputValues.Items,
                createSet ? (int)PanelOutputValues.Values : (int)PanelOutputValues.Items);
            int decimals = PanelUnits.AutomaticDecimals;
            reader.TryGetInt32("PanelDecimalPlaces", ref decimals);
            UnitConversion = ReadEnum(reader, "PanelUnitConversion", PanelUnitConversion.None);
            DecimalPlaces = Math.Max(PanelUnits.AutomaticDecimals, Math.Min(PanelUnits.MaximumDecimals, decimals));
            double roundUpFactor = 0;
            reader.TryGetDouble("PanelRoundUpFactor", ref roundUpFactor);
            RoundUpFactor = PanelUnits.IsRoundingFactor(roundUpFactor) ? roundUpFactor : 0;
            string formulaText = "";
            reader.TryGetString("PanelFormula", ref formulaText);
            PanelFormula.TryCompile(formulaText, out var formula, out _);
            Formula = PanelFormula.NormalizeSetting(formula);
            FormulaEditing = false;
            _formulaPreview = null;
            OutputScope = ReadEnum(reader, "PanelOutputScope", PanelOutputScope.Filtered);
            if (!CanOutputValuesFor(CreateSetTree, _savedOptions)) OutputValues = PanelOutputValues.Items;
            var parameters = UpgradeLegacyOutputParameters(reader);
            if (!parameters.ChunkExists("ParameterData") && !parameters.ChunkExists("ParamTypeData"))
            {
                // Fixed-port files predate IGH_VariableParameterComponent. Adapt their
                // chunks to GH's variable archive without losing parameter/wire GUIDs.
                for (int i = 0; i < 2; i++)
                    if (!parameters.ChunkExists("param_input", i))
                    { reader.AddMessage("Input parameter chunk is missing. Archive is corrupt.", GH_Message_Type.error); return false; }
                for (int i = 0; i < 4; i++)
                    if (!parameters.ChunkExists("param_output", i))
                    { reader.AddMessage("Output parameter chunk is missing. Archive is corrupt.", GH_Message_Type.error); return false; }
                parameters = UpgradeFixedParameterArchive(parameters);
            }
            // Reading reconnects the wires, which is no reason to fit a saved width.
            bool fitPending = _tableFitPending;
            var success = base.Read(parameters);
            _tableFitPending = fitPending;
            VariableParameterMaintenance();
            ColumnWidths.Clear(); _columnInputIndices.Clear();
            _columnFormulas.Clear();
            _inputTypes.Clear();
            _loadedInputs.Clear();
            foreach (var port in Params.Input.Skip(1))
                if (IsTableDataInput(port)) _loadedInputs[port.InstanceGuid] = port;
            Guid ReadInput(string name, bool fallbackToF = false)
            {
                int index = -1;
                if (reader.TryGetInt32(name + "Index", ref index) && index > 0 && index < Params.Input.Count && !IsHeaderInput(Params.Input[index]))
                    return Params.Input[index].InstanceGuid;
                Guid id = Guid.Empty;
                return reader.TryGetGuid(name, ref id) ? id : fallbackToF ? Params.Input[1].InstanceGuid : Guid.Empty;
            }
            GroupColumn = ReadInput("PanelGroupColumn", GroupByPaired);
            StatsColumn = ReadInput("PanelStatsColumn", legacyStats);
            _savedOptions.TypeColumn = ReadInput("PanelTypeColumn");
            _savedOptions.PathColumn = ReadInput("PanelPathColumn");
            int searchIndex = -1;
            if (reader.TryGetInt32("PanelSearchInputIndex", ref searchIndex) && searchIndex >= 2 &&
                searchIndex < Params.Input.Count && !IsHeaderInput(Params.Input[searchIndex]))
                _savedOptions.SearchColumn = Params.Input[searchIndex].InstanceGuid;
            var widths = reader.FindChunk("PanelColumnWidths");
            for (int index = 0; index < Params.Input.Count; index++)
            {
                var input = Params.Input[index];
                if (IsHeaderInput(input)) continue;
                var target = ReadEnum(reader, "PanelInputType" + index, PanelInputType.Automatic);
                if (target != PanelInputType.Automatic) _inputTypes[input] = target;
                string expression = "";
                if (index > 0 && reader.TryGetString("PanelColumnFormula" + index, ref expression) &&
                    PanelFormula.TryCompile(expression, out var parsed, out _) && PanelFormula.NormalizeSetting(parsed) is PanelFormula setting)
                    _columnFormulas[input.InstanceGuid] = setting;
                float value = 0;
                if (widths != null && (widths.TryGetSingle(input.InstanceGuid.ToString("D"), ref value) || widths.TryGetSingle("InputIndex" + index, ref value)) &&
                    !float.IsNaN(value) && !float.IsInfinity(value))
                {
                    ColumnWidths[input.InstanceGuid] = RequestedColumnWidth(input.InstanceGuid, value);
                    _columnInputIndices[input.InstanceGuid] = index;
                }
            }
            ResolveSortInput(_savedOptions);
            _restoringView = true;
            try { _session?.UpdateQuery(_savedOptions); }
            finally { _restoringView = false; }
            UpdateOutputDescriptions();
            (Attributes as BetterPanelAttributes)?.OnQueryCompleted();
            Attributes?.ExpireLayout();
            return success;
        }
        private static GH_IReader UpgradeFixedParameterArchive(GH_IReader reader)
        {
            if (reader is not GH_Chunk original) return reader;
            var upgraded = GH_Chunk.InstantiateRoot(original.Archive ?? new GH_Archive());
            upgraded.CopyValuesFromChunk(original);
            var parameters = upgraded.CreateChunk("ParameterData");
            parameters.SetInt32("InputCount", 2);
            parameters.SetInt32("OutputCount", 4);
            var defaults = new BetterPanelComponent();
            for (int i = 0; i < 2; i++)
            {
                parameters.SetGuid("InputId", i, defaults.Params.Input[i].ComponentGuid);
                ((GH_Chunk)parameters.CreateChunk("InputParam", i)).CopyValuesFromChunk((GH_Chunk)reader.FindChunk("param_input", i));
            }
            for (int i = 0; i < 4; i++)
            {
                parameters.SetGuid("OutputId", i, defaults.Params.Output[i].ComponentGuid);
                ((GH_Chunk)parameters.CreateChunk("OutputParam", i)).CopyValuesFromChunk((GH_Chunk)reader.FindChunk("param_output", i));
            }
            return upgraded;
        }

        private static GH_IReader UpgradeLegacyOutputParameters(GH_IReader reader)
        {
            // Recognize only the known one-input/one-output schema. Missing
            // chunks in a modern or partial archive must still report corruption.
            if (reader.ItemExists("PanelOutputSchema") || reader.ItemExists("PanelOutputScope") ||
                !reader.ChunkExists("param_input", 0) || !reader.ChunkExists("param_output", 0) ||
                reader.ChunkExists("param_input", 1) || reader.ChunkExists("param_output", 1) ||
                reader.ChunkExists("param_output", 2) || reader.ChunkExists("param_output", 3) || reader is not GH_Chunk original)
                return reader;

            // A detached copy preserves D chunks and their wire identities without
            // editing the source archive. Preserve the owner for relative paths
            // and genuine archive diagnostics; loose undo chunks have no owner.
            var upgraded = GH_Chunk.InstantiateRoot(original.Archive ?? new GH_Archive());
            upgraded.CopyValuesFromChunk(original);
            var defaults = new BetterPanelComponent();
            defaults.Params.Input[1].Write(upgraded.CreateChunk("param_input", 1));
            for (int i = 1; i < defaults.Params.Output.Count; i++)
                defaults.Params.Output[i].Write(upgraded.CreateChunk("param_output", i));
            return upgraded;
        }
        internal PanelOutputScope OutputScope { get; private set; }
        internal PanelOutputValues OutputValues { get; private set; }
        internal void SetOutputValues(PanelOutputValues values)
        {
            if (Enum.IsDefined(typeof(PanelOutputValues), values))
                ChangeSetting("output items/values", OutputValues, values, (component, value) => component.ApplyOutputValues(value));
        }

        private void ApplyOutputValues(PanelOutputValues values)
        {
            OutputValues = values;
            _cachedOutputResult = null;
            Session.UpdateQuery(Session.Options);
            Attributes.ExpireLayout();
            OnPingDocument()?.Modified();
            ScheduleOutput();
            Instances.ActiveCanvas?.Invalidate();
        }

        internal void SetOutputScope(PanelOutputScope scope)
        {
            // Scope changes must not reload the component and discard its selection.
            if (Enum.IsDefined(typeof(PanelOutputScope), scope))
                ChangeSetting("B + F follow", OutputScope, scope, (component, value) => component.ApplyOutputScope(value));
        }

        private void ApplyOutputScope(PanelOutputScope scope)
        {
            OutputScope = scope;
            UpdateOutputDescriptions();
            Attributes.ExpireLayout();
            OnPingDocument()?.Modified();
            ScheduleOutput();
            Instances.ActiveCanvas?.Invalidate();
        }

    }
}
