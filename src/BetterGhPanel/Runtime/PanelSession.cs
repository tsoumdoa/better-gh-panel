using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using BetterGhPanel.Core;
using Rhino;

namespace BetterGhPanel.Runtime
{
    /// <summary>Owns one component's view, background queries and lazy geometry measurements.</summary>
    public sealed partial class PanelSession : IDisposable
    {
        // Allow queries 120 ms to finish on the UI thread before handing off.
        // This is a soft deadline checked between operations.
        private static readonly TimeSpan ImmediateQueryBudget = TimeSpan.FromMilliseconds(120);
        private static readonly PanelQueryResult EmptyResult =
            PanelQueryEngine.Execute(PanelSnapshot.Empty, new PanelQueryOptions(), CancellationToken.None);
        private readonly Action _invalidate;
        private CancellationTokenSource? _queryCancellation;
        private PanelQueryOptions _options = new PanelQueryOptions();
        // The owning component's settings and capture fences, fixed at construction.
        private readonly Action<PanelQueryOptions> _applyAnalysisInputs;
        private readonly Func<int> _decimalPlaces;
        private readonly Func<double> _roundUpFactor;
        private readonly Func<PanelFormula?> _formula;
        private readonly Func<bool> _outputValues;
        private readonly Func<int, PreparedMeasurement<PanelGeometryInfo>?> _prepareGeometry;
        private readonly Func<PanelSnapshot, int, bool> _geometrySourceCurrent;
        private readonly Func<PanelSnapshot, bool> _captureCurrent;
        private readonly GeometryMeasurementQueue<PanelSnapshot, PanelGeometryInfo> _geometry;
        private readonly GeometryMeasurementScheduler _geometryScheduler;
        private bool _awaitingSnapshot, _inputSuspended, _measurementNotifyScheduled;
        private long _request;
        private bool _disposed;

        internal PanelSession(Action invalidate, Func<int> decimalPlaces, Func<double> roundUpFactor, Func<PanelFormula?> formula,
            Func<bool> outputValues,
            Func<int, PreparedMeasurement<PanelGeometryInfo>?> prepareGeometry, Func<PanelSnapshot, int, bool> geometrySourceCurrent,
            Func<PanelSnapshot, bool> captureCurrent, Action<PanelQueryOptions> applyAnalysisInputs)
        {
            _applyAnalysisInputs = applyAnalysisInputs;
            _invalidate = invalidate;
            _decimalPlaces = decimalPlaces; _roundUpFactor = roundUpFactor; _formula = formula;
            _outputValues = outputValues; _prepareGeometry = prepareGeometry;
            _geometrySourceCurrent = geometrySourceCurrent; _captureCurrent = captureCurrent;
            _geometryScheduler = new GeometryMeasurementScheduler(action => RhinoApp.InvokeOnUiThread(action));
            _geometry = CreateGeometryQueue(PrepareGeometry, (snapshot, position) => _geometrySourceCurrent(snapshot, position));
            _options.ColumnSortKeys = null;
            _options.TableSource = null; _tableSource = null;
            Snapshot = PanelSnapshot.Empty;
            Result = EmptyResult;
        }

        private GeometryMeasurementQueue<PanelSnapshot, PanelGeometryInfo> CreateGeometryQueue(
            Func<int, PreparedMeasurement<PanelGeometryInfo>?> prepare, Func<PanelSnapshot, int, bool> current, int priority = 0) =>
            new GeometryMeasurementQueue<PanelSnapshot, PanelGeometryInfo>(
                action => RhinoApp.InvokeOnUiThread(action),
                action => { _ = Task.Run(() => RhinoApp.InvokeOnUiThread(action)); },
                (delay, action) => { _ = Task.Run(async () =>
                {
                    await Task.Delay(delay).ConfigureAwait(false);
                    RhinoApp.InvokeOnUiThread(action);
                }); }, action => { _ = Task.Run(action); },
                (snapshot, position) => position >= 0 && position < snapshot.Rows.Count,
                (snapshot, position) => position >= 0 && position < snapshot.Rows.Count &&
                    snapshot.Rows[position].IsValid && snapshot.Rows[position].GeometryInfo?.CanMeasure == true,
                (snapshot, position) => position >= 0 && position < snapshot.Rows.Count && snapshot.Rows[position].GeometryInfo?.Value == null,
                prepare, NotifyMeasurement, current, _geometryScheduler, priority);

        public PanelSnapshot Snapshot { get; private set; }
        public PanelQueryResult Result { get; private set; }
        public PanelQueryOptions Options => _options.Clone();
        public bool IsBusy { get; private set; }
        internal bool IsDisposed => _disposed;
        public bool HasCurrentResult => !_disposed && !_awaitingSnapshot && !IsBusy && Error == null && ReferenceEquals(Result.Snapshot, Snapshot);
        public string? Error { get; private set; }
        internal string? ConditionWarning { get; private set; }
        internal string? TypeWarning { get; private set; }
        internal string? PathWarning { get; private set; }
        internal string? FilterWarning => ConditionWarning ?? TypeWarning ?? PathWarning;
        public event EventHandler? QueryChanged;
        public event EventHandler? ResultChanged;
        internal event EventHandler? PreviewMeasurementsChanged;
        private CancellationTokenSource? _previewMeasurements;
        private PanelQueryResult? _previewMeasurementResult;
        private HashSet<int>? _previewMeasurementPositions, _previewPairedPositions;
        private bool _previewMeasureData, _previewMeasurePaired;
        internal void RequestPreviewMeasurements(PanelQueryResult? result, IReadOnlyList<int>? positions, bool data = true, bool paired = false,
            Func<int, bool>? previewAdmits = null)
        {
            var column = paired ? _pairedColumn : null;
            var pairedSnapshot = column?.Snapshot;
            var partners = positions != null && pairedSnapshot != null && column?.Pair is PanelPairedData map
                ? positions.Where(position => previewAdmits?.Invoke(position) == true)
                    .Select(map.ItemAt).Where(item => item.HasValue).Select(item => item!.Value).ToArray()
                : Array.Empty<int>();
            if (ReferenceEquals(result, _previewMeasurementResult) &&
                _previewMeasureData == data && _previewMeasurePaired == paired &&
                (positions == null ? _previewMeasurementPositions == null : _previewMeasurementPositions?.SetEquals(positions) == true) &&
                (_previewPairedPositions?.SetEquals(partners) ?? partners.Length == 0)) return;
            var old = _previewMeasurements; _previewMeasurements = null;
            var pending = positions == null ? null : new HashSet<int>(positions);
            _previewMeasurementResult = result; _previewMeasurementPositions = pending;
            _previewPairedPositions = partners.Length > 0 ? new HashSet<int>(partners) : null;
            _previewMeasureData = data; _previewMeasurePaired = paired;
            old?.Cancel(); old?.Dispose();
            if (result == null || positions == null || positions.Count == 0 || !HasCurrentResult ||
                !ReferenceEquals(result, Result) || !ReferenceEquals(_previewMeasurementPositions, pending)) return;
            var cancellation = _previewMeasurements = new CancellationTokenSource();
            if (data) _ = _geometry.MeasureAsync(result.Snapshot, positions, cancellation.Token, background: true);
            if (partners.Length > 0)
                _ = column?.Geometry?.MeasureAsync(pairedSnapshot!, partners, cancellation.Token, background: true);
        }

        // Capture stages these immutable providers immediately before attaching their
        // D snapshot. Never query the previous snapshot with a replacement pairing map.
        internal void PrepareColumnSort(Guid column, PanelColumnSortKeys? keys)
        {
            _options = _options.Clone();
            _options.SortColumn = column;
            _options.ColumnSortKeys = keys;
        }

        private PanelTableSource? _tableSource;
        internal void SetTableSource(PanelTableSource? source, bool requery)
        {
            _tableSource = source;
            if (requery) UpdateQuery(_options);
            else _options.TableSource = source;
        }

        private PanelTableColumn? SearchTarget => _options.SearchColumn == Guid.Empty ? _pairedColumn :
            _columns.Find(column => column.Input.InstanceGuid == _options.SearchColumn);

        public void AttachSnapshot(PanelSnapshot snapshot)
        {
            if (_disposed) return;
            Snapshot = snapshot ?? PanelSnapshot.Empty;
            _awaitingSnapshot = false;
            _inputSuspended = false;
            _geometry.Attach(Snapshot);
            if (_disposed || _awaitingSnapshot || !ReferenceEquals(Snapshot, snapshot)) return;
            // A query that reads every row's text gets it here, before its inline budget starts.
            // Searches on F format its numbers themselves.
            bool pairedText = _options.SearchPaired && !_options.CreateSet;
            if (_options.CreateSet || PanelQueryEngine.UsesDisplayedText(_options))
                foreach (var row in (pairedText ? SearchTarget?.Snapshot : Snapshot)?.Rows ?? Array.Empty<PanelRow>())
                    if (row.GeometryInfo == null && !(pairedText && row.NumericValue.HasValue)) _ = row.DisplayValue;
            QueueQuery();
        }

        internal void InvalidateInput(bool suspended = false)
        {
            if (_disposed) return;
            RequestPreviewMeasurements(null, null);
            ++_request;
            _queryCancellation?.Cancel();
            ClearColumnGeometry();
            _geometry.Suspend();
            _options.ColumnSortKeys = null;
            _options.TableSource = null; _tableSource = null;
            Snapshot = PanelSnapshot.Empty;
            Result = EmptyResult;
            _awaitingSnapshot = true;
            _inputSuspended = suspended;
            IsBusy = !suspended;
            Error = null;
            ConditionWarning = TypeWarning = PathWarning = null;
            Notify();
        }

        private PreparedMeasurement<PanelGeometryInfo>? PrepareGeometry(int position)
        {
            PreparedMeasurement<PanelGeometryInfo>? prepared;
            try { prepared = _prepareGeometry(position); }
            catch (MeasurementCapacityException) { throw; }
            catch (Exception) { prepared = null; }
            if (prepared != null) return prepared;
            var summary = position >= 0 && position < Snapshot.Rows.Count ? Snapshot.Rows[position].GeometryInfo : null;
            if (summary == null) return null;
            var unavailable = new PanelGeometryInfo(summary.Description, power: summary.Power, units: summary.Units,
                metricName: summary.MetricName, metricLabel: summary.MetricLabel,
                details: summary.Details + "\nMeasurement unavailable: geometry could not be prepared.",
                canMeasure: summary.CanMeasure, measurementUnavailable: true, hasArea: summary.HasArea);
            return new PreparedMeasurement<PanelGeometryInfo>(() => unavailable, null);
        }

        internal PanelGeometryInfo? GetGeometryDetails(PanelSnapshot snapshot, int sourcePosition) => _geometry.Get(snapshot, sourcePosition);
        internal bool HasGeometryMeasurement(PanelSnapshot snapshot, int sourcePosition) => _geometry.Has(snapshot, sourcePosition);
        internal bool IsGeometryPending(PanelSnapshot snapshot, int sourcePosition) => _geometry.Pending(snapshot, sourcePosition);
        internal bool GeometrySourcesCurrent(PanelSnapshot snapshot) => _geometry.SourcesCurrent(snapshot);
        // Ownership only: source freshness is established by the component's full
        // capture fence. Do not use this alone to accept a measurement or action.
        internal bool GeometrySnapshotAttached(PanelSnapshot snapshot) => _geometry.IsAttachedTo(snapshot);
        internal void RequestGeometryMeasurements(PanelSnapshot snapshot, IEnumerable<int> visiblePositions) =>
            RequestListGeometryMeasurements(snapshot, visiblePositions, null);

        internal void RequestListGeometryMeasurements(PanelSnapshot snapshot, IEnumerable<int> visiblePositions,
            IReadOnlyList<int>? visiblePairedRows)
        {
            CancelVisibleColumnMeasurements();
            // The ordinary D renderer also signals hidden/offscreen/compact tables.
            // Explicit copy demand must not keep an inactive column measuring.
            foreach (var column in _columns.ToArray())
                if (visiblePairedRows != null && column == SearchTarget) continue;
                else if ((_options.SortMode == PanelSortMode.SourceOrder || column.Input.InstanceGuid != _options.SortColumn) &&
                    (!_previewMeasurePaired || column != _pairedColumn))
                    column.Geometry?.CancelRequests(preserveQuery: true);
            if (SearchTarget is PanelTableColumn target && target.Snapshot is PanelSnapshot pairedSnapshot && target.Pair is PanelPairedData pair)
                target.Geometry?.RequestVisible(pairedSnapshot, visiblePairedRows != null && ReferenceEquals(snapshot, Snapshot)
                    ? visiblePairedRows.Select(pair.ItemAt).Where(item => item.HasValue).Select(item => item!.Value)
                    : Array.Empty<int>());
            _geometry.RequestVisible(snapshot, visiblePositions);
        }
        internal Task<bool> MeasureGeometryAsync(PanelSnapshot snapshot, IReadOnlyList<int> positions, CancellationToken cancellationToken) =>
            _geometry.MeasureAsync(snapshot, positions, cancellationToken);

        private void NotifyMeasurement()
        {
            // Fast rows share a repaint instead of streaming two redraws per row.
            // Slow native calls still yield and expose their pending status.
            if (_measurementNotifyScheduled || _disposed) return;
            _measurementNotifyScheduled = true;
            Task.Run(async () =>
            {
                await Task.Delay(60).ConfigureAwait(false);
                RhinoApp.InvokeOnUiThread((Action)(() =>
                {
                    _measurementNotifyScheduled = false;
                    if (!_disposed && !IsBusy) { PreviewMeasurementsChanged?.Invoke(this, EventArgs.Empty); Notify(); }
                }));
            });
        }

        public void UpdateQuery(PanelQueryOptions options)
        {
            if (_disposed) return;
            var next = (options ?? new PanelQueryOptions()).Clone();
            next.TableSource = _tableSource;
            if (next.SearchMode < PanelSearchMode.Value) next.DisplayFilterValue = false;
            if (next.DisplayFilterValue) next.Search = string.Empty;
            // A component owns its formatting setting. Direct query updates and
            // Resetting the view cannot silently revert the filter's presentation precision.
            next.DecimalPlaces = _decimalPlaces();
            next.RoundUpFactor = _roundUpFactor();
            next.Formula = _formula();
            if (next.SearchMode == PanelSearchMode.Condition)
            {
                next.SearchColumn = Guid.Empty;
                next.SearchPaired = false;
            }
            _applyAnalysisInputs(next);
            next.OutputValues = _outputValues() && (next.DisplaysDataFilterValue || next.CreateSet);
            next.DecimalPlaces = Math.Max(PanelUnits.AutomaticDecimals, Math.Min(PanelUnits.MaximumDecimals, next.DecimalPlaces));
            // Canonical paths keep direct input, saved options and menu checkmarks
            // consistent. Malformed input stays in the query so it reports the same
            // error state as any other invalid filter, without throwing from UI edits.
            try { next.BranchPath = PanelQueryEngine.NormalizeBranchPath(next.BranchPath); }
            catch (ArgumentException) { }
            var changed = !PanelQueryPolicy.SameQuery(_options, next);
            _options = next;
            if (changed)
            {
                QueryChanged?.Invoke(this, EventArgs.Empty);
                QueueQuery();
            }
            else Notify(); // View resets can clear transient state even when options are unchanged.
        }

        private const int MeasurementRetryLimit = 3;

        private void QueueQuery(int retriesRemaining = MeasurementRetryLimit)
        {
            _queryCancellation?.Cancel();
            _queryCancellation?.Dispose();
            var cancellation = new CancellationTokenSource();
            _queryCancellation = cancellation;
            var token = cancellation.Token;
            var snapshot = Snapshot;
            var options = _options.Clone();
            // Resolve each role against D independently, sharing one snapshot and measurement pass per input.
            var sources = new Dictionary<PanelTableColumn, PanelPairedQuerySource>();
            var presentation = new HashSet<PanelTableColumn>();
            PanelTableColumn? Column(Guid id) => _columns.Find(c => c.Input.InstanceGuid == id);
            PanelPairedQuerySource? Source(PanelTableColumn? column, bool measure = false)
            {
                if (column?.Snapshot is not PanelSnapshot values || column.Pair is not PanelPairedData map || column.Error != null) return null;
                if (measure) presentation.Add(column);
                if (!sources.TryGetValue(column, out var source))
                    sources[column] = source = new PanelPairedQuerySource(values, map.ItemAt, map.Flattened);
                return source;
            }
            var searchColumn = options.SearchPaired ? SearchTarget : null;
            options.SearchFormula = searchColumn?.Formula;
            options.ColumnSearchSource = Source(searchColumn);
            options.TypeSource = Source(Column(options.TypeColumn));
            options.PathSource = Source(Column(options.PathColumn));
            var key = Column(options.GroupColumn);
            var stats = Column(options.StatsColumn);
            options.StatsSource = Source(stats, true);
            options.StatsFormula = stats?.Formula;
            options.PairedSource = Source(key, true);
            options.PairedFormula = key?.Formula;
            options.SortPairedKey = options.CreateSet && options.GroupByPaired && options.GroupColumn == options.SortColumn;
            TypeWarning = options.TypeColumn != Guid.Empty && options.TypeSource == null
                ? "Type filter input is missing or cannot pair with D." : null;
            PathWarning = options.PathColumn != Guid.Empty && options.PathSource == null
                ? "Path filter input is missing or cannot pair with D." : null;
            ConditionWarning = null;
            if (options.ValidCondition is PanelCondition condition)
            {
                var inputs = new Dictionary<string, PanelCondition.Input>();
                foreach (var column in _columns)
                    if (condition.Symbols.Contains(column.Symbol) && Source(column, true) is PanelPairedQuerySource source)
                        inputs[column.Symbol] = new PanelCondition.Input(source, column.Formula);
                options.ConditionInputs = inputs;
                // An absent input affects every comparison that names it. A short branch only affects individual rows.
                var missing = condition.Symbols.Where(symbol => symbol != "D" && !inputs.ContainsKey(symbol)).ToArray();
                if (missing.Length > 0)
                    ConditionWarning = string.Join(", ", missing) + (missing.Length == 1 ? " is" : " are") +
                        " missing or cannot pair with D. Affected comparisons are false.";
            }
            var measurementsNeeded = sources.Where(entry => !options.MissingAnalysisInput && entry.Value.Snapshot.HasMeasurableGeometry &&
                entry.Key.Geometry != null && (presentation.Contains(entry.Key) || entry.Key == searchColumn && !options.DisplayFilterValue &&
                    !string.IsNullOrEmpty(options.Search)))
                .Select(entry => (Column: entry.Key, Source: entry.Value, Queue: entry.Key.Geometry!, Presentation: presentation.Contains(entry.Key))).ToArray();
            bool measureGeometry = !options.MissingAnalysisInput && snapshot.HasMeasurableGeometry && PanelQueryEngine.RequiresGeometryMeasurements(options);
            var sortColumn = options.BranchStats || options.SortPairedKey || options.SortMode == PanelSortMode.SourceOrder ? null :
                _columns.Find(column => column.Input.InstanceGuid == options.SortColumn && column.Snapshot?.HasMeasurableGeometry == true);
            var sortSnapshot = sortColumn?.Snapshot;
            var sortQueue = sortColumn?.Geometry;
            CancelVisibleColumnMeasurements();
            var request = ++_request;
            IsBusy = !_inputSuspended;
            Error = null;
            _geometry.RequestVisible(snapshot, Array.Empty<int>());
            if (_awaitingSnapshot) { Notify(); return; }
            PanelQueryWork? work = null;
            // Managed queries can yield between rows, regex before every match.
            if (!measureGeometry && measurementsNeeded.Length == 0 && sortColumn == null)
            {
                try
                {
                    work = PanelQueryEngine.Start(snapshot, options, token);
                    if (work.TryComplete(ImmediateQueryBudget))
                    {
                        if (CanPublish(snapshot, request, token)) PublishQuery(work.Result, null);
                        return;
                    }
                }
                catch (Exception ex)
                {
                    work?.Dispose();
                    if (CanPublish(snapshot, request, token)) PublishQuery(null, ex.Message);
                    return;
                }
            }
            Notify();
            // Only plain immutable managed snapshot values cross this boundary.
            Task.Run(async () =>
            {
                PanelQueryResult? result = null;
                string? error = null;
                try
                {
                    IReadOnlyDictionary<int, PanelGeometryInfo>? measurements = null;
                    if (measureGeometry)
                    {
                        // Validate and narrow by branch/type before preparing any native
                        // geometry. Filters include offscreen rows through the same bounded
                        // worker used by visible rows and explicit copy requests.
                        var candidates = PanelQueryEngine.GeometryCandidates(snapshot, options, token);
                        if (!await _geometry.MeasureAsync(snapshot, candidates, token, requiredForQuery: true).ConfigureAwait(false)) return;
                        measurements = await CaptureGeometryMeasurements(snapshot, request, token).ConfigureAwait(false);
                        if (measurements == null) return;
                    }
                    if (sortColumn != null && sortSnapshot != null && sortQueue != null)
                    {
                        // Validate before native work, as D's candidate preparation does.
                        _ = new PanelQueryScope(snapshot, options, new PanelSearchFilter(options));
                        if (!await sortQueue.MeasureAllAsync(sortSnapshot, sortSnapshot.Rows.Count, token, requiredForQuery: true).ConfigureAwait(false)) return;
                        var sortMeasurements = await sortQueue.CaptureCompletedAsync(sortSnapshot, sortSnapshot.Rows.Count, token).ConfigureAwait(false);
                        if (sortMeasurements == null) return;
                        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                        RhinoApp.InvokeOnUiThread((Action)(() =>
                        {
                            try
                            {
                                if (!CanPublish(snapshot, request, token) || !ReferenceEquals(sortColumn.Snapshot, sortSnapshot) ||
                                    !sortQueue.SourcesCurrent(sortSnapshot)) { completion.TrySetResult(false); return; }
                                options.ColumnSortKeys = sortColumn.SortKeys(snapshot.UnitConversion, options.DecimalPlaces, options.RoundUpFactor, sortMeasurements);
                                completion.TrySetResult(CanPublish(snapshot, request, token));
                            }
                            catch (Exception ex) { completion.TrySetException(ex); }
                        }));
                        if (!await completion.Task.ConfigureAwait(false)) return;
                    }
                    foreach (var demand in measurementsNeeded)
                    {
                        var source = demand.Source;
                        var candidates = PanelQueryEngine.PairedGeometryCandidates(snapshot, options, source, token, demand.Presentation).ToArray();
                        if (candidates.Length == 0) continue;
                        if (!await demand.Queue.MeasureAsync(source.Snapshot, candidates, token, requiredForQuery: true).ConfigureAwait(false)) return;
                        source.Measurements = await demand.Queue.CaptureCompletedAsync(source.Snapshot, candidates, token).ConfigureAwait(false);
                        if (source.Measurements == null) return;
                    }
                    // Resume the same scan, statistics and sort state. Work already
                    // performed within the UI budget is never restarted.
                    result = work?.Complete() ?? PanelQueryEngine.Execute(snapshot, options, token, measurements);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { error = ex.Message; }
                finally
                {
                    work?.Dispose();
                    if (retriesRemaining > 0 && result == null && error == null && !token.IsCancellationRequested)
                        await Task.Delay(60).ConfigureAwait(false);
                    RhinoApp.InvokeOnUiThread((Action)(() =>
                    {
                        if (!CanPublish(snapshot, request, token)) return;
                        if (result != null &&
                            (measureGeometry && !_geometry.SourcesCurrent(snapshot) ||
                             measurementsNeeded.Any(m => !ReferenceEquals(m.Column.Snapshot, m.Source.Snapshot) || !m.Queue.SourcesCurrent(m.Source.Snapshot)) ||
                             sortColumn != null && (sortSnapshot == null || sortQueue == null ||
                                 !ReferenceEquals(sortColumn.Snapshot, sortSnapshot) || !sortQueue.SourcesCurrent(sortSnapshot))))
                            result = null;
                        if (!CanPublish(snapshot, request, token)) return;
                        // The same capture can retry an interrupted measurement. A newer
                        // query or a source recapture takes over through CanPublish.
                        if (result == null && error == null && retriesRemaining > 0)
                            QueueQuery(retriesRemaining - 1);
                        else if (result == null && error == null)
                            PublishQuery(null, "Measurements were interrupted. Edit the query to try again.");
                        else PublishQuery(result, error);
                    }));
                }
            });
        }

        private bool CanPublish(PanelSnapshot snapshot, long request, CancellationToken token)
        {
            if (_disposed || request != _request || token.IsCancellationRequested || !ReferenceEquals(snapshot, Snapshot)) return false;
            if (!_captureCurrent(snapshot)) return false;
            return !_disposed && request == _request && !token.IsCancellationRequested && ReferenceEquals(snapshot, Snapshot);
        }

        private void PublishQuery(PanelQueryResult? result, string? error)
        {
            if (result != null) Result = result;
            Error = error;
            IsBusy = false;
            ResultChanged?.Invoke(this, EventArgs.Empty);
            Notify();
            if (result?.BranchStats != null && ReferenceEquals(Result, result) && HasCurrentResult && _queryCancellation != null)
                StartBranchStatColumns(result, _request, _queryCancellation.Token);
        }

        private Task<IReadOnlyDictionary<int, PanelGeometryInfo>?> CaptureGeometryMeasurements(
            PanelSnapshot snapshot, long request, CancellationToken token)
        {
            var completion = new TaskCompletionSource<IReadOnlyDictionary<int, PanelGeometryInfo>?>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            RhinoApp.InvokeOnUiThread((Action)(() =>
            {
                if (!CanPublish(snapshot, request, token))
                {
                    completion.TrySetResult(null);
                    return;
                }
                // Cache entries change only on the UI thread. The worker receives its
                // own immutable projection, never the live cache or live Rhino objects.
                var values = new Dictionary<int, PanelGeometryInfo>();
                foreach (var entry in _geometry.Completed(snapshot))
                {
                    var geometry = entry.Value ?? snapshot.Rows[entry.Key].GeometryInfo?.WithUnavailableMeasurement();
                    if (geometry != null) values.Add(entry.Key, geometry);
                }
                if (!CanPublish(snapshot, request, token)) { completion.TrySetResult(null); return; }
                completion.TrySetResult(new ReadOnlyDictionary<int, PanelGeometryInfo>(values));
            }));
            return completion.Task;
        }

        private void Notify()
        {
            RhinoApp.InvokeOnUiThread((Action)(() =>
            {
                if (_disposed) return;
                _invalidate();
            }));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ClearColumnGeometry();
            RequestPreviewMeasurements(null, null);
            _geometry.Dispose();
            _geometryScheduler.Dispose();
            ++_request;
            _queryCancellation?.Cancel();
            _queryCancellation?.Dispose();
            _queryCancellation = null;
            QueryChanged = null;
            ResultChanged = null;
            PreviewMeasurementsChanged = null;
            _options.ColumnSortKeys = null;
            _options.TableSource = null; _tableSource = null;
            Snapshot = PanelSnapshot.Empty;
            Result = EmptyResult;
        }
    }
}
