using System;
using System.Collections.Generic;
using System.Linq;
using BetterGhPanel.Core;
using BetterGhPanel.Runtime;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;

namespace BetterGhPanel
{
    public sealed partial class BetterPanelComponent
    {
        private readonly PanelRowSelection _committedSelection = new PanelRowSelection();
        private PanelRowSelection? _queryPreviewSelection;
        internal PanelRowSelection CommittedSelection => _committedSelection;
        internal PanelRowSelection RowSelection => _queryPreviewSelection ?? _committedSelection;
        internal static bool CanOutputValuesFor(bool createSet, PanelQueryOptions options) => !options.BranchStats && (createSet || options.DisplaysDataFilterValue);
        internal bool CanOutputValues => !BranchStatsTree && CanOutputValuesFor(CreateSetTree, Session.Options);
        internal bool OutputsValues => CanOutputValues && OutputValues == PanelOutputValues.Values;
        private GH_Structure<IGH_Goo>? _inputTree, _preConversionTree;
        private GH_Structure<IGH_Goo>? _liveInputTree, _itemOutputTree;
        private IReadOnlyList<PanelSourceAddress> _retainedSources = Array.Empty<PanelSourceAddress>();
        private string? _pairedError;
        internal PanelPairedData? PairedData { get; private set; }
        internal string? PairedError => _pairedError;
        internal string? PairedUnavailableReason => PairedData != null ? null :
            !PairedInputPresent() ? "F is not wired." : PairedError is string error
                ? error + " Pairing uses the input branch counts before Clean." : "F is waiting for paired data.";
        internal bool CanSplit => TableColumns.Any(column => column.Pair != null) && Session.HasCurrentResult;
        private long _selectionVersion, _publishedSelectionVersion;
        private PanelOutputScope _publishedScope;
        private PanelOutputValues _publishedValues;
        private PanelQueryResult? _cachedOutputResult;
        private GH_Structure<IGH_Goo>? _filteredData, _filteredPair;
        private GH_Structure<GH_Boolean>? _filteredMask;
        // Recipients of D, and of B + F under Results, hold these published trees
        // while we watch the document for aborted solutions.
        private GH_Structure<IGH_Goo>? _publishedData, _publishedPaired;
        private GH_Structure<GH_Boolean>? _publishedMask;
        private enum KeptOutputs { None, Data, DataMaskAndPair }
        private KeptOutputs _outputsToKeep, _keptOutputs;
        private GH_Document? _keptDocument;

        // Keeping is allowed only while the document's solutions are watched: Esc can
        // end a solution with a recipient Computed but partly or wholly uncollected.
        private void KeepOutputs(bool keep)
        {
            var document = keep ? OnPingDocument() : null;
            if (ReferenceEquals(document, _keptDocument)) return;
            if (_keptDocument != null) _keptDocument.SolutionEnd -= KeptOutputsSolutionEnd;
            _keptDocument = document;
            if (document != null) document.SolutionEnd += KeptOutputsSolutionEnd;
        }

        // AbortRequested is reset when the next solution starts, so a solution nested
        // in another one can hide that the outer one was aborted.
        private void KeptOutputsSolutionEnd(object? sender, GH_SolutionEventArgs args)
        {
            if (!(sender is GH_Document document) || document.AbortRequested || document.SolutionDepth > 1) KeepOutputs(false);
        }

        private static bool KeptOutput(int index, KeptOutputs kept) => index == 0 || index > 1 && kept == KeptOutputs.DataMaskAndPair;

        // Reference identity, as Grasshopper itself assumes goo is not changed in place.
        private static bool SameTree<T>(GH_Structure<T>? left, GH_Structure<T>? right) where T : IGH_Goo =>
            ReferenceEquals(left, right) || (left?.PathCount ?? 0) == 0 && (right?.PathCount ?? 0) == 0;

        // Predicts that PublishOutputs will set the kept outputs from the trees
        // already published. PublishOutputs checks the trees it actually sets.
        private KeptOutputs UnchangedOutputsKept(PanelSession session)
        {
            if (_keptDocument == null || _keptDocument.SolutionDepth > 1 || !ReferenceEquals(_keptDocument, OnPingDocument()) ||
                Locked || !session.HasCurrentResult || _publishedScope != OutputScope || _publishedValues != OutputValues) return KeptOutputs.None;
            // An unfiltered pending query already passed D through, but B and F were empty.
            if (_outputPending && !PanelQueryPolicy.HasOutputFilter(session.Options) && ReferenceEquals(_itemOutputTree ?? _queryTree, _publishedData))
                return KeptOutputs.Data;
            if (!ReferenceEquals(_cachedOutputResult, session.Result) || !ReferenceEquals(_filteredData, _publishedData)) return KeptOutputs.None;
            if (OutputScope == PanelOutputScope.Selected) return KeptOutputs.Data;
            return _filteredMask != null && ReferenceEquals(_filteredMask, _publishedMask) &&
                SameTree(PairedData == null ? null : _filteredPair, _publishedPaired) ? KeptOutputs.DataMaskAndPair : KeptOutputs.None;
        }

        private void ExpireKeptOutputsLater(KeptOutputs kept)
        {
            _keptOutputs = KeptOutputs.None;
            KeepOutputs(false);
            var document = OnPingDocument();
            // Scheduled callbacks run before the next solution solves anything.
            document?.ScheduleSolution(1, _ =>
            {
                if (!ReferenceEquals(document, OnPingDocument())) return;
                for (int i = 0; i < Params.Output.Count; i++)
                {
                    if (!KeptOutput(i, kept)) continue;
                    foreach (var recipient in Params.Output[i].Recipients)
                        if (recipient.Phase != GH_SolutionPhase.Blank) recipient.ExpireSolution(false);
                }
            });
        }

        private void UpdateOutputDescriptions()
        {
            if (Params.Output.Count < 4) return;
            var scope = OutputScope == PanelOutputScope.Filtered ? "Results" : "Selection";
            Params.Output[2].Description = MaskDescription + " B + F follow: " + scope + ".";
            Params.Output[3].Description = PairedDescription + " B + F follow: " + scope + ".";
        }

        private void ClearOutputSources()
        {
            WatchReferences(false);
            (Attributes as BetterPanelAttributes)?.ClearTableWidths();
            _inputTree = _preConversionTree = null;
            _dataCast = null;
            CleanedEmptyBranches = 0;
            _liveInputTree = _itemOutputTree = null;
            _captureGraphs = Array.Empty<CaptureGraphWitness>();
            _captureHasGeometry = false;
            _retainedSources = Array.Empty<PanelSourceAddress>();
            _pairedError = null;
            PairedData = null;
            _tableColumns.Clear();
            if (_outputOptions != null) { _outputOptions.ColumnSortKeys = null; _outputOptions.TableSource = null; }
            _cachedOutputResult = null;
            _filteredData = _filteredPair = null;
            _filteredMask = null;
            // Any outstanding kept outputs still expire their recipients after this solve.
            _publishedData = _publishedPaired = null;
            _publishedMask = null;
            KeepOutputs(false);
        }

        private void RefreshFormulaItems()
        {
            if (_queryTree == null || _preConversionTree == null) return;
            var presented = Formula == null ? _presentedScalars : CapturedScalar.Convert(_scalarInputs, UnitConversion, RoundUpFactor, DecimalPlaces, Formula);
            var items = Formula == null ? _queryTree : PanelUnitOperations.ApplyCaptured(_preConversionTree, UnitConversion,
                _scalarInputs, RoundUpFactor, DecimalPlaces, presented, Formula);
            _itemOutputTree = PanelUnitOperations.OutputItems(items, presented);
            _cachedOutputResult = null;
        }

        private void PublishOutputs(IGH_DataAccess da, Func<bool> solveCurrent)
        {
            var session = Session;
            var items = _itemOutputTree ?? _queryTree;
            _outputOptions = session.Options;
            _outputOptions.ColumnSortKeys = null; _outputOptions.TableSource = null;
            _outputPending = session.IsBusy;
            // Construct from the committed managed result. PublicationCurrent runs
            // the full capture fence below, including every measurement source and
            // the queue's snapshot ownership. Scanning/copying the measurement cache
            // here would repeat only a subset of that fence on every selection.
            bool current = session.HasCurrentResult;
            bool filtering = PanelQueryPolicy.HasOutputFilter(_outputOptions);
            var query = session.Result;
            var set = query.DisplaySet;
            var empty = new GH_Structure<IGH_Goo>();
            if (current && _queryTree != null && _inputTree != null && !ReferenceEquals(_cachedOutputResult, session.Result))
            {
                _cachedOutputResult = session.Result;
                _filteredData = BuildDataOutput(items!, query, query.RowPositions, query.BranchPaths, false);
                _filteredPair = PairedData?.Output(query, query.RowPositions, query.BranchPaths, FlattenTree, PanelPairedData.EmptyPartnersInScope(session.Options));
                _filteredMask = null;
            }
            // Selection-only solutions reuse unchanged query outputs. A large
            // original-shape mask is built once per filtered result, not per click.
            if (current && _inputTree != null && OutputScope == PanelOutputScope.Filtered && _filteredMask == null)
            {
                var members = set?.AllMembers ?? query.RowPositions;
                _filteredMask = PanelOutputOperations.Mask(_inputTree, _retainedSources, members);
            }
            var data = current ? _filteredData ?? empty : !filtering && items != null ? items : empty;
            var selectedPositions = current ? RowSelection.OrderedPositions(session.Result) : Array.Empty<int>();
            var selectedBranches = current ? RowSelection.BranchPaths(query) : Array.Empty<string>();
            var selectedMembers = current && set != null && OutputScope == PanelOutputScope.Selected
                ? set.ExpandMembers(query.Snapshot, selectedPositions, selectedBranches) : selectedPositions;
            var selected = current && _queryTree != null
                ? BuildDataOutput(items!, query, selectedPositions, selectedBranches, true) : empty;
            var mask = !current || _inputTree == null ? new GH_Structure<GH_Boolean>() : OutputScope == PanelOutputScope.Filtered
                ? _filteredMask! : PanelOutputOperations.Mask(_inputTree, _retainedSources, selectedMembers);
            var paired = !current || PairedData == null ? empty : OutputScope == PanelOutputScope.Filtered
                ? _filteredPair ?? empty : PairedData.Output(query, selectedPositions, selectedBranches, FlattenTree, PanelPairedData.EmptyPartnersInScope(session.Options), selected: true);
            // Tree construction above only reads captured structures and managed
            // query data. Run the full freshness fence once, after all of it and
            // immediately before GH receives any output.
            if (!solveCurrent()) return;
            // Every tree is set even if one fails; only a complete publication can be kept.
            bool published = da.SetDataTree(0, data) & da.SetDataTree(1, selected) & da.SetDataTree(2, mask) & da.SetDataTree(3, paired);
            if (published && (_keptOutputs == KeptOutputs.None || SameTree(data, _publishedData) &&
                (_keptOutputs == KeptOutputs.Data || SameTree(mask, _publishedMask) && SameTree(paired, _publishedPaired))))
            {
                _publishedData = data; _publishedMask = mask; _publishedPaired = paired;
                if (_keptOutputs == KeptOutputs.None) KeepOutputs(true);
                _keptOutputs = KeptOutputs.None;
            }
            // Otherwise ComputeData expires the kept outputs' recipients.
            if (_pairedError != null) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, _pairedError);
            _publishedSelectionVersion = _selectionVersion;
            _publishedScope = OutputScope;
            _publishedValues = OutputValues;
        }

        private GH_Structure<IGH_Goo> StatsOutput(PanelQueryResult query, IReadOnlyList<int> positions, bool selected)
        {
            var tree = new GH_Structure<IGH_Goo>();
            var selection = selected ? new HashSet<int>(positions) : null;
            foreach (string path in query.StatPaths)
            {
                var stats = query.BranchStats![path];
                var ghPath = new GH_Path();
                if (!ghPath.FromString(path)) throw new InvalidOperationException("Invalid captured branch path.");
                if (!selected) tree.EnsurePath(ghPath);
                foreach (var stat in stats.Output(query.StatKinds, selection))
                {
                    var kind = stat.Kind;
                    var value = stat.Number;
                    tree.EnsurePath(ghPath).Add(!value.HasValue ? null! : kind == PanelStatKinds.Count ? (IGH_Goo)new GH_Integer((int)value.Value) : new GH_Number(value.Value));
                }
            }
            return tree;
        }

        private GH_Structure<IGH_Goo> BuildDataOutput(GH_Structure<IGH_Goo> source, PanelQueryResult query,
            IReadOnlyList<int> positions, IReadOnlyList<string> branches, bool selected)
        {
            if (selected && positions.Count == 0 && branches.Count == 0) return new GH_Structure<IGH_Goo>();
            if (query.BranchStats != null) return StatsOutput(query, positions, selected);
            if (query.DisplaySet != null) return OutputsValues
                ? PanelOutputOperations.DisplaySet(source, query, positions, branches, FlattenTree)
                : PanelOutputOperations.SetItems(source, query, positions, branches, FlattenTree);
            if (OutputsValues) return PanelOutputOperations.Values(source, query, positions,
                selected ? Array.Empty<string>() : branches);
            return selected ? PanelTreeOperations.Select(source, positions)
                : PanelQueryPolicy.HasOutputFilter(Session.Options) ? PanelTreeOperations.Filter(source, query) : source;
        }
    }
}
