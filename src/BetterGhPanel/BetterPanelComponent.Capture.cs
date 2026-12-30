using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BetterGhPanel.Core;
using BetterGhPanel.Runtime;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Parameters;
using Grasshopper.Kernel.Types;

namespace BetterGhPanel
{
    public sealed partial class BetterPanelComponent
    {
        private PanelInputCast? _dataCast;
        private bool _watchingReferences;
        private ILookup<Guid, CaptureGraphWitness>? _referenceIndex;

        private void WatchReferences(bool watch)
        {
            _referenceIndex = null;
            if (watch == _watchingReferences) return;
            _watchingReferences = watch;
            if (watch)
            {
                Rhino.RhinoDoc.ModifyObjectAttributes += ReferenceAttributesChanged;
                Rhino.RhinoDoc.LayerTableEvent += ReferenceLayerChanged;
            }
            else
            {
                Rhino.RhinoDoc.ModifyObjectAttributes -= ReferenceAttributesChanged;
                Rhino.RhinoDoc.LayerTableEvent -= ReferenceLayerChanged;
            }
        }

        private void ReferenceAttributesChanged(object? sender, Rhino.DocObjects.RhinoModifyObjectAttributesEventArgs args) =>
            RefreshReferences(args.Document, args.RhinoObject.Id);

        private void ReferenceLayerChanged(object? sender, Rhino.DocObjects.Tables.LayerTableEventArgs args) =>
            RefreshReferences(args.Document, null);

        private void RefreshReferences(Rhino.RhinoDoc doc, Guid? id)
        {
            var snapshot = _measurementSnapshot;
            var document = OnPingDocument();
            if (snapshot == null || document == null || Locked || doc.RuntimeSerialNumber != _geometryContext.Document) return;
            // Parent-layer edits can change many paths at once. Check the captured
            // values after Rhino finishes its edit, outside the document callback.
            var index = _referenceIndex ??= (_dataCast?.SourceGraphs ?? _captureGraphs).Concat(_tableColumns.SelectMany(c => c.SourceGraphs))
                .Where(g => g.ReferenceProperties != null).ToLookup(g => g.ReferenceProperties!.Id);
            if (id.HasValue && !index.Contains(id.Value)) return;
            var references = id.HasValue ? index[id.Value] : index.SelectMany(group => group);
            document.ScheduleSolution(1, _ =>
            {
                if (ReferenceEquals(snapshot, _measurementSnapshot) && ReferenceEquals(document, OnPingDocument()) &&
                    !Locked && references.Any(g => !g.IsCurrent())) ExpireSolution(false);
            });
        }

        private PreparedMeasurement<PanelGeometryInfo>? PrepareCapturedGeometry(int position)
        {
            var snapshot = _measurementSnapshot;
            if (snapshot == null || !ReferenceEquals(_session?.Snapshot, snapshot) || !MeasurementSourceCurrent(snapshot, position)) return null;
            return PrepareGeometrySource(_sourceItems[position], _measurementSources[position],
                () => MeasurementSourceCurrent(snapshot, position));
        }

        private PreparedMeasurement<PanelGeometryInfo>? PrepareGeometrySource(IGH_Goo? holder,
            CapturedMeasurementSource? capture, Func<bool> current)
        {
            if (capture == null || capture.Geometry == null || !capture.Leaf.Trusted || !capture.Leaf.HasReference ||
                !Rhino.RhinoMath.IsValidDouble(_geometryTolerance)) return null;
            var source = capture.Geometry;
            try
            {
                var prepared = GeometryHints.PrepareStandaloneMeasurement(holder!, source, capture.Reference, _geometryUnits);
                if (current()) return prepared;
                prepared?.Dispose();
                return null;
            }
            finally { GC.KeepAlive(source); }
        }

        private bool MeasurementSourceCurrent(PanelSnapshot snapshot, int position)
        {
            if (!ReferenceEquals(snapshot, _measurementSnapshot) || position < 0 || position >= _measurementSources.Length ||
                position >= _sourceItems.Length) return false;
            var context = _geometryContext;
            if (ContextFenced && !GeometryContextCurrent(context))
            {
                RecaptureStaleMeasurementSource(snapshot);
                return false;
            }
            var capture = _measurementSources[position];
            if (capture == null) return true;
            var source = capture.Geometry;
            var holder = _sourceItems[position];
            try
            {
                if (SafeGooInspection.IsCurrentCapturedGeometry(holder, capture.Leaf) &&
                    (!ContextFenced || (context.Equals(_geometryContext) && GeometryContextCurrent(context))) &&
                    ReferenceEquals(snapshot, _measurementSnapshot) && ReferenceEquals(snapshot, _session?.Snapshot) &&
                    position < _measurementSources.Length && position < _sourceItems.Length &&
                    ReferenceEquals(capture, _measurementSources[position]) && ReferenceEquals(holder, _sourceItems[position])) return true;
            }
            catch (Exception) { /* The captured holder is no longer usable. */ }
            finally { GC.KeepAlive(source); }
            RecaptureStaleMeasurementSource(snapshot);
            return false;
        }

        private void RecaptureStaleMeasurementSource(PanelSnapshot snapshot)
        {
            if (ReferenceEquals(_staleMeasurementSnapshot, snapshot)) return;
            _staleMeasurementSnapshot = snapshot;
            long generation = _solveGeneration;
            // Avoid invalidating the queue reentrantly from its preparation or read.
            _ = Task.Run(() => Rhino.RhinoApp.InvokeOnUiThread((Action)(() =>
            {
                if (generation != _solveGeneration || !ReferenceEquals(_measurementSnapshot, snapshot) ||
                    !ReferenceEquals(_session?.Snapshot, snapshot) || _session == null) return;
                InvalidateStaleCapture(_session, OnPingDocument(), generation);
            })));
        }

        internal bool CapturedSnapshotCurrent(PanelSnapshot snapshot)
        {
            long generation = _solveGeneration;
            var session = _session;
            var tree = _queryTree;
            var context = _geometryContext;
            if (session == null || session.IsDisposed || Locked || !ReferenceEquals(snapshot, _measurementSnapshot) ||
                !ReferenceEquals(snapshot, session.Snapshot) || !session.GeometrySnapshotAttached(snapshot) || tree == null) return false;
            bool current = (!ContextFenced || GeometryContextCurrent(context)) &&
                (_dataCast == null || _dataCast.Current()) && SnapshotCapture.MeasurementSourcesCurrent(_sourceItems, _measurementSources) &&
                SnapshotCapture.GraphSourcesCurrent(_captureGraphs) && SnapshotCapture.ManagedRowsCurrent(snapshot, _sourceItems) &&
                PanelUnitOperations.InputsStillMatch(_preConversionTree, tree, snapshot.UnitConversion, RoundUpFactor, DecimalPlaces, _scalarInputs, _presentedScalars) &&
                PanelTreeOperations.StructureStillMatches(_liveInputTree, _inputTree) && ColumnsCurrent(_tableColumns) &&
                (!ContextFenced || (context.Equals(_geometryContext) && GeometryContextCurrent(context)));
            if (!current && generation == _solveGeneration && ReferenceEquals(snapshot, _measurementSnapshot))
                RecaptureStaleMeasurementSource(snapshot);
            return current && generation == _solveGeneration && ReferenceEquals(session, _session) && !session.IsDisposed &&
                !Locked && ReferenceEquals(snapshot, _measurementSnapshot) && ReferenceEquals(snapshot, session.Snapshot) &&
                session.GeometrySnapshotAttached(snapshot) && ReferenceEquals(tree, _queryTree);
        }

        private static MeasurementContextStamp ReadGeometryContext(out Rhino.UnitSystem unitSystem, out double tolerance, out string units)
        {
            var document = Rhino.RhinoDoc.ActiveDoc;
            unitSystem = document?.ModelUnitSystem ?? Rhino.UnitSystem.None;
            tolerance = document?.ModelAbsoluteTolerance ?? 0.001;
            units = document == null || unitSystem == Rhino.UnitSystem.None ? "units" : document.GetUnitSystemName(true, false, false, true);
            if (string.IsNullOrWhiteSpace(units)) units = "units";
            return new MeasurementContextStamp(document?.RuntimeSerialNumber ?? 0, (int)unitSystem, tolerance, units);
        }

        private static bool GeometryContextCurrent(MeasurementContextStamp captured)
        {
            try { return captured.Equals(ReadGeometryContext(out _, out _, out _)); }
            catch (Exception) { return false; }
        }

        private void CaptureAndPublishInput(IGH_DataAccess da)
        {
            long generation = ++_solveGeneration;
            var document = OnPingDocument();
            bool previouslySolving = _solving;
            bool rescheduleOutput = false;
            _solving = true;
            try
            {
                if (Locked || !da.GetDataTree(0, out GH_Structure<IGH_Goo> tree)) tree = new GH_Structure<IGH_Goo>();
                if (Locked || generation != _solveGeneration || !ReferenceEquals(document, OnPingDocument())) return;
                RefreshHeaderTitles();
                var session = Session;
                bool Current() => generation == _solveGeneration && !Locked && ReferenceEquals(document, OnPingDocument()) &&
                    ReferenceEquals(session, _session) && !session.IsDisposed;
                if (!Current()) return;
                // GH may duplicate input goo during collection even when sources
                // are unchanged. A publication solve reuses the committed snapshot.
                bool reuse = _reuseQuery && _queryTree != null;
                _reuseQuery = false;
                if (!reuse)
                {
                    CancelPendingCopy();
                    ClearHighlightCore(keepValues: true);
                    var options = session.Options;
                    if (RebindInputs(options) || options.GroupColumn != (options.GroupByPaired ? GroupColumn : Guid.Empty) || options.StatsColumn != StatsColumn ||
                        options.DecimalPlaces != DecimalPlaces || options.RoundUpFactor != RoundUpFactor || options.Formula != Formula)
                    {
                        options.DecimalPlaces = DecimalPlaces;
                        options.RoundUpFactor = RoundUpFactor;
                        options.Formula = Formula;
                        session.UpdateQuery(options);
                    }
                    if (!Current()) return;
                    var liveInputTree = tree;
                    var inputTree = PanelTreeOperations.CopyStructure(liveInputTree);
                    tree = PanelTreeOperations.ApplyWithSources(tree, TrimDepth, SimplifyTree, FlattenTree, ReverseTree, out var retainedSources, CleanTree);
                    var target = InputType(Guid.Empty);
                    var cast = target == PanelInputType.Automatic ? null : new PanelInputCast(tree, target);
                    if (!Current()) return;
                    var preConversionTree = cast?.Tree ?? tree;
                    var conversion = UnitConversion;
                    var roundUpFactor = RoundUpFactor;
                    var scalarInputs = CapturedScalar.Capture(preConversionTree);
                    var queryScalars = CapturedScalar.Convert(scalarInputs, conversion, roundUpFactor, DecimalPlaces);
                    // ApplyCaptured returns its own new tree, or the input when nothing changes.
                    var appliedTree = PanelUnitOperations.ApplyCaptured(preConversionTree, conversion, scalarInputs, roundUpFactor, DecimalPlaces, queryScalars);
                    var queryTree = ReferenceEquals(appliedTree, preConversionTree) ? PanelTreeOperations.CopyStructure(appliedTree) : appliedTree;
                    var inputSeed = SnapshotCapture.PrepareInputs(queryTree);
                    CapturePairedInput(da, inputTree, retainedSources, out var pairedTree, out var pairedError,
                        out var livePairedTree, out var capturedPairedTree, out bool pairedPresent);
                    var context = ReadGeometryContext(out var unitSystem, out double tolerance, out string units);
                    if (!Current()) return;
                    var snapshot = SnapshotCapture.CaptureForMeasurements(queryTree, out var sources, out var measurementSources, out var graphs,
                        conversion, units, retainedSources, queryScalars, inputSeed, cast);
                    var tableColumns = CaptureTableColumns(da, inputTree, retainedSources, pairedTree, capturedPairedTree, livePairedTree, pairedError, pairedPresent, units);
                    if (!Current()) return;
                    bool hasGeometry = HasGeometry(snapshot) || tableColumns.Exists(column => column.HasGeometry);
                    if (cast?.Current() == false || !SnapshotCapture.MeasurementSourcesCurrent(sources, measurementSources) || !SnapshotCapture.GraphSourcesCurrent(graphs) ||
                        !SnapshotCapture.ManagedRowsCurrent(snapshot, sources) || !PanelUnitOperations.InputsStillMatch(preConversionTree, queryTree, conversion, roundUpFactor, DecimalPlaces, scalarInputs, queryScalars) ||
                        !ColumnsCurrent(tableColumns) ||
                        !PanelTreeOperations.StructureStillMatches(liveInputTree, inputTree) ||
                        (hasGeometry && !GeometryContextCurrent(context)))
                    {
                        if (Current()) InvalidateStaleCapture(session, document, generation);
                        return;
                    }
                    if (!Current()) return;
                    // All callback-bearing inspection has completed. Commit these
                    // locals together only while this solve still owns the component.
                    _dataCast = cast;
                    _scalarInputs = scalarInputs; _presentedScalars = queryScalars;
                    _inputTree = inputTree; _preConversionTree = preConversionTree; _queryTree = queryTree;
                    CleanedEmptyBranches = CleanTree ? inputTree.Branches.Count(branch => branch.Count == 0) : 0;
                    RefreshFormulaItems();
                    _retainedSources = retainedSources;
                    _liveInputTree = liveInputTree;
                    _pairedError = pairedError;
                    PairedData = pairedTree;
                    _tableColumns.Clear(); _tableColumns.AddRange(tableColumns);
                    _addedInputWired = AddedInputWires > 0;
                    _geometryUnitSystem = unitSystem; _geometryTolerance = tolerance; _geometryUnits = units;
                    _geometryContext = context; _captureHasGeometry = HasGeometry(snapshot);
                    _sourceItems = sources; _measurementSources = measurementSources; _captureGraphs = graphs;
                    _measurementSnapshot = snapshot;
                    _staleMeasurementSnapshot = null;
                    RefreshColumnSort();
                    session.AttachSnapshot(snapshot);
                    if (!Current() || !ReferenceEquals(session.Snapshot, snapshot) || !ReferenceEquals(_queryTree, queryTree)) return;
                }
                var committedTree = _queryTree;
                var committedSnapshot = session.Snapshot;
                var committedResult = session.Result;
                var committedScope = OutputScope;
                var committedValues = OutputValues;
                var committedSelection = _selectionVersion;
                bool committedResultCurrent = session.HasCurrentResult;
                bool PublicationOwnerCurrent() => Current() && ReferenceEquals(committedTree, _queryTree) &&
                    ReferenceEquals(committedSnapshot, session.Snapshot) && ReferenceEquals(committedResult, session.Result) &&
                    committedScope == OutputScope && committedValues == OutputValues && committedSelection == _selectionVersion &&
                    committedResultCurrent == session.HasCurrentResult;
                bool PublicationCurrent()
                {
                    if (!PublicationOwnerCurrent())
                    {
                        if (Current() && _queryTree != null) rescheduleOutput = true;
                        return false;
                    }
                    bool inputsCurrent = CapturedSnapshotCurrent(committedSnapshot);
                    bool ownerCurrent = PublicationOwnerCurrent();
                    if (!ownerCurrent && Current() && _queryTree != null) rescheduleOutput = true;
                    if (!inputsCurrent && ownerCurrent)
                        InvalidateStaleCapture(session, document, generation);
                    return inputsCurrent && ownerCurrent;
                }
                // Pending/failed filters expose no stale or unfiltered items. The
                // completed query schedules another solution using this same tree.
                if (!PublicationOwnerCurrent()) return;
                PublishOutputs(da, PublicationCurrent);
                if (PublicationOwnerCurrent())
                {
                    if (session.Error != null) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Filter: " + session.Error);
                    if (_dataCast?.Warning is string warning) AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "D · " + warning);
                    foreach (var column in _tableColumns)
                        if (column.CastWarning is string message)
                            AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, HeaderTitleForInput(column.Input) + " · " + message);
                }
            }
            finally
            {
                _solving = previouslySolving;
                if (rescheduleOutput && !previouslySolving) ScheduleOutput();
            }
        }

        private void InvalidateStaleCapture(PanelSession session, GH_Document? document, long generation)
        {
            if (generation != _solveGeneration || !ReferenceEquals(session, _session)) return;
            // New model units or tolerance after a finished capture are not input that keeps changing.
            if (_measurementSnapshot != null && ContextFenced && !GeometryContextCurrent(_geometryContext)) _captureRetries = 0;
            long invalidated = ++_solveGeneration;
            _queryTree = null;
            _scalarInputs = _presentedScalars = Array.Empty<CapturedScalar>();
            ClearOutputSources();
            _measurementSnapshot = null;
            _measurementSources = Array.Empty<CapturedMeasurementSource?>();
            _sourceItems = Array.Empty<IGH_Goo?>();
            bool retry = _captureRetries++ == 0 && document != null && !Locked;
            session.InvalidateInput(suspended: !retry);
            if (invalidated != _solveGeneration || !ReferenceEquals(session, _session)) return;
            if (!retry)
            {
                ClearHighlight();
                if (!Locked && document != null && _captureRetries > 1)
                    AddRuntimeMessage(GH_RuntimeMessageLevel.Warning, "Input kept changing during capture; expire the source to retry.");
                return;
            }
            document!.ScheduleSolution(1, _ =>
            {
                if (invalidated != _solveGeneration || !ReferenceEquals(document, OnPingDocument()) || Locked) return;
                _issuingCaptureRetry = true;
                try { ExpireSolution(false); }
                finally { _issuingCaptureRetry = false; }
            });
        }


        private void CapturePairedInput(IGH_DataAccess da, GH_Structure<IGH_Goo> inputTree,
            IReadOnlyList<PanelSourceAddress> retainedSources, out PanelPairedData? pairedTree, out string? error,
            out GH_Structure<IGH_Goo>? livePairedTree, out GH_Structure<IGH_Goo>? capturedPairedTree, out bool present)
        {
            pairedTree = null;
            error = null;
            livePairedTree = capturedPairedTree = null;
            present = PairedInputPresent();
            if (!present) return;
            if (!da.GetDataTree(1, out GH_Structure<IGH_Goo> paired)) paired = new GH_Structure<IGH_Goo>();
            livePairedTree = paired;
            capturedPairedTree = PanelTreeOperations.CopyStructure(paired);
            pairedTree = PanelOutputOperations.Pair(inputTree, capturedPairedTree, retainedSources,
                TrimDepth, SimplifyTree, FlattenTree, ReverseTree, out error, CleanTree);
        }

        internal bool PairedInputPresent() => Params.Input[1].SourceCount != 0 ||
            !(Params.Input[1] is Param_GenericObject input) || input.PersistentData.PathCount != 0;
    }
}
