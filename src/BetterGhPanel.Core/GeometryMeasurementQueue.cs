using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;

namespace BetterGhPanel.Core
{
    // The UI can abandon only unclaimed work. Once the worker wins the claim,
    // it alone executes and disposes the resource, including on exception.
    internal sealed class PreparedMeasurement<TResult> : IDisposable where TResult : class
    {
        private Func<TResult?>? _compute;
        private IDisposable? _resource;
        private int _state; // 0 unclaimed, 1 claimed, 2 abandoned/completed

        internal PreparedMeasurement(Func<TResult?> compute, IDisposable? resource)
        {
            _compute = compute ?? throw new ArgumentNullException(nameof(compute));
            _resource = resource;
        }
        internal bool TryRun(out TResult? result)
        {
            result = null;
            if (Interlocked.CompareExchange(ref _state, 1, 0) != 0) return false;
            try { result = _compute!(); }
            finally
            {
                try { _resource?.Dispose(); }
                finally
                {
                    _compute = null; _resource = null;
                    Volatile.Write(ref _state, 2);
                }
            }
            return true;
        }
        internal bool TryAbandon()
        {
            if (Interlocked.CompareExchange(ref _state, 2, 0) != 0) return false;
            try { _resource?.Dispose(); }
            catch (Exception) { /* The resource was still claimed for disposal exactly once. */ }
            finally { _compute = null; _resource = null; }
            return true;
        }
        public void Dispose() => TryAbandon();
    }

    // All state other than the atomic prepared-work claim belongs to the UI.
    // The injected boundaries let production scheduling be exercised without a
    // Rhino host, a real clock, or races against the thread pool.
    internal sealed class GeometryMeasurementQueue<TSnapshot, TResult> : IDisposable
        where TSnapshot : class where TResult : class
    {
        private readonly Action<Action> _postUi;
        private readonly Action<Action> _postCancellation;
        private readonly Action<int, Action> _delayOnUi;
        private readonly Action<Action> _submitWorker;
        private readonly GeometryMeasurementScheduler _scheduler;
        private readonly int _priority;
        private readonly Func<TSnapshot, int, bool> _validPosition;
        private readonly Func<TSnapshot, int, bool> _canMeasure;
        private readonly Func<TSnapshot, int, bool> _needsMeasurement;
        private readonly Func<TSnapshot, int, bool> _sourceCurrent;
        private readonly Func<int, PreparedMeasurement<TResult>?> _prepare;
        private readonly Action _changed;
        private readonly Dictionary<int, Entry> _entries = new Dictionary<int, Entry>();
        private readonly List<int> _visible = new List<int>();
        private readonly List<Batch> _batches = new List<Batch>();
        private TSnapshot? _snapshot;
        private Entry? _running;
        private bool _scheduled, _disposed;
        private int _preparingDepth;
        private CancellationTokenSource? _capacityWait;

        // An O(1), callback-free ownership fence, deliberately not a source proof.
        internal bool IsAttachedTo(TSnapshot snapshot) => !_disposed && ReferenceEquals(snapshot, _snapshot);

        private bool TryGetEntry(int position, out Entry entry)
        {
            return _entries.TryGetValue(position, out entry!);
        }
        private List<KeyValuePair<int, Entry>> CopyEntries() => new List<KeyValuePair<int, Entry>>(_entries);
        private bool SourceCurrent(TSnapshot snapshot, int position) => _sourceCurrent(snapshot, position);

        internal GeometryMeasurementQueue(Action<Action> postUi, Action<Action> postCancellation,
            Action<int, Action> delayOnUi, Action<Action> submitWorker,
            Func<TSnapshot, int, bool> validPosition, Func<TSnapshot, int, bool> canMeasure, Func<TSnapshot, int, bool> needsMeasurement,
            Func<int, PreparedMeasurement<TResult>?> prepare, Action changed, Func<TSnapshot, int, bool> sourceCurrent,
            GeometryMeasurementScheduler scheduler, int priority = 0)
        {
            _scheduler = scheduler; _priority = priority;
            _postUi = postUi; _postCancellation = postCancellation; _delayOnUi = delayOnUi;
            _submitWorker = submitWorker; _validPosition = validPosition; _canMeasure = canMeasure;
            _needsMeasurement = needsMeasurement; _prepare = prepare; _changed = changed; _sourceCurrent = sourceCurrent;
        }

        // A new snapshot never inherits results: every geometry is measured again.
        internal void Attach(TSnapshot snapshot)
        {
            if (_disposed) return;
            if (ReferenceEquals(_snapshot, snapshot)) return;
            _scheduler.Cancel(this);
            StopCapacityWait();
            CancelBatches();
            _visible.Clear();
            _snapshot = snapshot;
            ClearEntries();
            AbandonUndemanded();
            PumpLater();
        }

        internal void Suspend()
        {
            if (_disposed) return;
            _scheduler.Cancel(this);
            StopCapacityWait();
            CancelBatches();
            _visible.Clear();
            _snapshot = null;
            ClearEntries();
            AbandonUndemanded();
        }

        private bool IsCurrentEntry(TSnapshot snapshot, int position, Entry entry) =>
            ReferenceEquals(snapshot, _snapshot) && TryGetEntry(position, out var current) && ReferenceEquals(current, entry) &&
            SourceCurrent(snapshot, position) && ReferenceEquals(snapshot, _snapshot) &&
            TryGetEntry(position, out current) && ReferenceEquals(current, entry);

        internal TResult? Get(TSnapshot snapshot, int position) =>
            ReferenceEquals(snapshot, _snapshot) && TryGetEntry(position, out var entry) && IsCurrentEntry(snapshot, position, entry) ? entry.Value : null;
        internal bool Has(TSnapshot snapshot, int position) =>
            ReferenceEquals(snapshot, _snapshot) && TryGetEntry(position, out var entry) && entry.Complete && IsCurrentEntry(snapshot, position, entry);
        internal bool Pending(TSnapshot snapshot, int position) => ReferenceEquals(snapshot, _snapshot) &&
            ((TryGetEntry(position, out var entry) && !entry.Complete) || _visible.Contains(position) ||
             _batches.Exists(batch => !batch.Token.IsCancellationRequested && batch.Pending.Contains(position)));
        internal IEnumerable<KeyValuePair<int, TResult?>> Completed(TSnapshot snapshot)
        {
            if (!ReferenceEquals(snapshot, _snapshot)) yield break;
            foreach (var pair in CopyEntries())
            {
                if (pair.Value.Complete && IsCurrentEntry(snapshot, pair.Key, pair.Value)) yield return new KeyValuePair<int, TResult?>(pair.Key, pair.Value.Value);
            }
        }

        internal bool SourcesCurrent(TSnapshot snapshot)
        {
            if (!ReferenceEquals(snapshot, _snapshot)) return false;
            foreach (var pair in CopyEntries())
            {
                if (!IsCurrentEntry(snapshot, pair.Key, pair.Value)) return false;
            }
            return ReferenceEquals(snapshot, _snapshot);
        }

        internal void RequestVisible(TSnapshot snapshot, IEnumerable<int> positions)
        {
            if (_disposed || !ReferenceEquals(snapshot, _snapshot)) return;
            _visible.Clear();
            foreach (var position in positions)
                if (CanStart(snapshot, position) && !_visible.Contains(position)) _visible.Add(position);
            AbandonUndemanded();
            PumpLater();
        }

        internal const int DemandChunkSize = 256;

        // Position lists are immutable request inputs; the queue retains them only
        // until registration ends. Whole-column callers use the allocation-free range.
        internal Task<bool> MeasureAllAsync(TSnapshot snapshot, int count, CancellationToken token, bool requiredForQuery = false) =>
            MeasureAsync(snapshot, new SequentialPositions(count), token, requiredForQuery: requiredForQuery);

        internal Task<bool> MeasureAsync(TSnapshot snapshot, IReadOnlyList<int> positions, CancellationToken token,
            bool background = false, bool requiredForQuery = false)
        {
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _postUi(() =>
            {
                if (_disposed || !ReferenceEquals(snapshot, _snapshot) || token.IsCancellationRequested)
                { completion.TrySetResult(false); return; }
                var batch = new Batch(snapshot, positions, token, completion, background, requiredForQuery);
                _batches.Add(batch);
                var registration = token.Register(() => _postCancellation(() =>
                {
                    CompleteBatch(batch, false);
                    AbandonUndemanded();
                    PumpLater();
                }));
                batch.Registration = registration;
                if (!_batches.Contains(batch)) registration.Dispose();
                RegisterDemand(batch);
            });
            return completion.Task;
        }

        private void RegisterDemand(Batch batch)
        {
            bool Current() => !_disposed && !batch.Token.IsCancellationRequested &&
                ReferenceEquals(batch.Snapshot, _snapshot) && _batches.Contains(batch);
            if (!Current()) { CompleteBatch(batch, false); return; }
            int end = Math.Min(batch.Requested!.Count, batch.Next + DemandChunkSize);
            for (; batch.Next < end; batch.Next++)
            {
                if (!Current()) { CompleteBatch(batch, false); return; }
                int position = batch.Requested[batch.Next];
                if (!_validPosition(batch.Snapshot, position)) { CompleteBatch(batch, false); return; }
                if (!_needsMeasurement(batch.Snapshot, position)) continue;
                if (!SourceCurrent(batch.Snapshot, position) || !Current()) { CompleteBatch(batch, false); return; }
                // The source was just fenced; avoid CanStart/Has repeating the same
                // proof for every registered position. Admission checks it again.
                if (_canMeasure(batch.Snapshot, position) &&
                    (!TryGetEntry(position, out var entry) || !entry.Complete) && batch.Pending.Add(position))
                    batch.Positions.Enqueue(position);
            }
            if (!Current()) { CompleteBatch(batch, false); return; }
            if (batch.Next == batch.Requested!.Count) { batch.Requested = null; batch.Registered = true; }
            else _postCancellation(() => RegisterDemand(batch)); // asynchronous UI post, no timer floor
            PumpLater();
        }

        internal Task<IReadOnlyDictionary<int, TResult?>?> CaptureCompletedAsync(TSnapshot snapshot, int count, CancellationToken token) =>
            CaptureCompletedAsync(snapshot, new SequentialPositions(count), token);

        internal Task<IReadOnlyDictionary<int, TResult?>?> CaptureCompletedAsync(TSnapshot snapshot, IReadOnlyList<int> positions, CancellationToken token)
        {
            var completion = new TaskCompletionSource<IReadOnlyDictionary<int, TResult?>?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var values = new Dictionary<int, TResult?>();
            int next = 0;
            void Step()
            {
                bool Current() => !_disposed && !token.IsCancellationRequested && ReferenceEquals(snapshot, _snapshot);
                if (!Current()) { completion.TrySetResult(null); return; }
                int end = Math.Min(positions.Count, next + DemandChunkSize);
                for (; next < end; next++)
                {
                    if (!Current()) { completion.TrySetResult(null); return; }
                    int position = positions[next];
                    if (!TryGetEntry(position, out var entry) || !entry.Complete) continue;
                    if (!IsCurrentEntry(snapshot, position, entry) || !Current()) { completion.TrySetResult(null); return; }
                    values.Add(position, entry.Value);
                }
                if (next < positions.Count) _postCancellation(Step);
                else completion.TrySetResult(new ReadOnlyDictionary<int, TResult?>(values));
            }
            _postUi(Step);
            return completion.Task;
        }

        private bool CanStart(TSnapshot snapshot, int position) =>
            _canMeasure(snapshot, position) && SourceCurrent(snapshot, position) && !Has(snapshot, position);

        private int NextPosition(bool foregroundOnly = false)
        {
            if (_snapshot == null) return -1;
            foreach (var batch in _batches)
                if (!batch.Background && !batch.Token.IsCancellationRequested && batch.Positions.Count > 0) return batch.Positions.Peek();
            foreach (int position in _visible) if (CanStart(_snapshot, position)) return position;
            if (!foregroundOnly)
                foreach (var batch in _batches)
                    if (batch.Background && !batch.Token.IsCancellationRequested && batch.Positions.Count > 0) return batch.Positions.Peek();
            return -1;
        }

        private void FinishBatches()
        {
            for (int i = _batches.Count - 1; i >= 0; i--)
            {
                var batch = _batches[i];
                if (batch.Token.IsCancellationRequested || !ReferenceEquals(batch.Snapshot, _snapshot)) CompleteBatch(batch, false);
                else
                {
                    while (batch.Positions.Count > 0 && Has(batch.Snapshot, batch.Positions.Peek()))
                        batch.Pending.Remove(batch.Positions.Dequeue());
                    if (batch.Positions.Count == 0) { if (batch.Registered) CompleteBatch(batch, true); }
                    else if (!SourceCurrent(batch.Snapshot, batch.Positions.Peek())) CompleteBatch(batch, false);
                }
            }
        }

        private void CompleteBatch(Batch batch, bool success)
        {
            if (!_batches.Remove(batch)) return;
            batch.Registration.Dispose();
            batch.Requested = null; batch.Positions.Clear(); batch.Pending.Clear();
            batch.Completion.TrySetResult(success && !_disposed && !batch.Token.IsCancellationRequested && ReferenceEquals(batch.Snapshot, _snapshot));
        }
        private void CancelBatches()
        {
            while (_batches.Count != 0) CompleteBatch(_batches[_batches.Count - 1], false);
        }

        private void PumpLater(bool continuing = false)
        {
            FinishBatches();
            if (_disposed || NextPosition() < 0) { _scheduler.Cancel(this); StopCapacityWait(); return; }
            if (_running != null || _preparingDepth != 0 || _scheduled || _capacityWait != null) return;
            if (continuing) { RequestAdmission(); return; }
            _scheduled = true;
            int delay = !continuing && _batches.Count == 0 ? 40 : 0;
            try
            {
                _delayOnUi(delay, () => { _scheduled = false; RequestAdmission(); });
            }
            catch (Exception) { _scheduled = false; FailPending(); }
        }

        private void RequestAdmission()
        {
            var snapshot = _snapshot;
            if (snapshot == null || _disposed) { _scheduler.Cancel(this); return; }
            _scheduler.RequestWork(this, snapshot, NextPosition(foregroundOnly: true) >= 0 ? _priority : int.MaxValue,
                () => !_disposed && ReferenceEquals(snapshot, _snapshot) && _running == null &&
                    _preparingDepth == 0 && _capacityWait == null && NextPosition() >= 0,
                admission => Pump(admission));
        }

        // Cancellation callbacks run on the UI and can prune demand immediately,
        // without waiting for the posted registration callback or a running worker.
        internal void PruneDemand()
        {
            AbandonUndemanded();
            PumpLater(true);
        }

        internal void CancelRequests(bool preserveQuery = false)
        {
            for (int i = _batches.Count - 1; i >= 0; i--)
                if (!preserveQuery || !_batches[i].RequiredForQuery) CompleteBatch(_batches[i], false);
            _visible.Clear();
            AbandonUndemanded();
            if (preserveQuery) PumpLater();
            else
            {
                _scheduler.Cancel(this);
                StopCapacityWait();
            }
        }

        private void Pump(GeometryMeasurementScheduler.Lease admission)
        {
            bool submitted = false;
            try
            {
                FinishBatches();
                if (_disposed || _running != null || _preparingDepth != 0 || _snapshot == null || admission.Canceled ||
                    !ReferenceEquals(admission.Owner, this) || !ReferenceEquals(admission.Snapshot, _snapshot)) return;
                var snapshot = _snapshot;
                int position = NextPosition();
                if (position < 0) return;
                var entry = new Entry(position) { Admission = admission };
                _entries[position] = entry;
                // Preparation can call installed plug-in code while duplicating. Hold
                // the worker slot even if that code reenters the host message loop.
                _running = entry;
                try
                {
                    _preparingDepth++;
                    try { entry.Work = _prepare(position); }
                    finally { _preparingDepth--; }
                }
                catch (MeasurementCapacityException capacity)
                {
                    if (ReferenceEquals(_running, entry)) _running = null;
                    RemoveEntry(position, entry);
                    if (ReferenceEquals(_snapshot, snapshot) && IsDemanded(entry)) WaitForCapacity(capacity.Released);
                    else PumpLater(true);
                    return;
                }
                catch (Exception) { entry.Work = null; }
                bool current = ReferenceEquals(_snapshot, snapshot) && TryGetEntry(position, out var existing) &&
                    ReferenceEquals(existing, entry) && IsDemanded(entry) && SourceCurrent(snapshot, position);
                if (!current || !ReferenceEquals(_snapshot, snapshot) || !TryGetEntry(position, out existing) ||
                    !ReferenceEquals(existing, entry) || !IsDemanded(entry))
                {
                    entry.Work?.TryAbandon();
                    if (ReferenceEquals(_running, entry)) _running = null;
                    RemoveEntry(position, entry);
                    PumpLater(true);
                    return;
                }
                if (entry.Work == null)
                {
                    _running = null;
                    entry.Complete = true;
                    _visible.Remove(position);
                    _changed();
                    PumpLater(true);
                    return;
                }
                _changed();
                if (!IsCurrentEntry(snapshot, position, entry) || !IsDemanded(entry))
                {
                    entry.Work.TryAbandon();
                    if (ReferenceEquals(_running, entry)) _running = null;
                    RemoveEntry(position, entry);
                    PumpLater(true);
                    return;
                }
                try
                {
                    submitted = true;
                    _submitWorker(() =>
                    {
                        TResult? value = null;
                        bool claimed = false;
                        try { claimed = entry.Work.TryRun(out value); }
                        catch (Exception) { claimed = true; }
                        _postUi(() => WorkerFinished(entry, claimed, value));
                    });
                }
                catch (Exception)
                {
                    entry.Work.TryAbandon();
                    WorkerFinished(entry, true, null);
                }
            }
            finally { if (!submitted) admission.Dispose(); }
        }

        private void WorkerFinished(Entry entry, bool claimed, TResult? value)
        {
            try
            {
                if (!ReferenceEquals(_running, entry)) return;
                _running = null;
                entry.Work = null;
                if (!_disposed && _snapshot != null && TryGetEntry(entry.Position, out var current) && ReferenceEquals(current, entry))
                {
                    var snapshot = _snapshot;
                    if (!SourceCurrent(snapshot, entry.Position)) RemoveEntry(entry.Position, entry);
                    else if (!ReferenceEquals(snapshot, _snapshot) || !TryGetEntry(entry.Position, out current) || !ReferenceEquals(current, entry)) { }
                    else if (claimed) { entry.Value = value; entry.Complete = true; _visible.Remove(entry.Position); _changed(); }
                    else RemoveEntry(entry.Position, entry);
                }
                PumpLater(true);
            }
            finally { entry.Admission?.Dispose(); entry.Admission = null; }
        }

        private void WaitForCapacity(Task released)
        {
            StopCapacityWait();
            var wait = new CancellationTokenSource();
            _capacityWait = wait;
            _ = ResumeWhenCapacityReleased(released, wait);
        }

        private async Task ResumeWhenCapacityReleased(Task released, CancellationTokenSource wait)
        {
            var canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (wait.Token.Register(() => canceled.TrySetResult(true)))
            {
                if (await Task.WhenAny(released, canceled.Task).ConfigureAwait(false) != released || wait.IsCancellationRequested) return;
                try
                {
                    _postUi(() =>
                    {
                        if (!ReferenceEquals(_capacityWait, wait)) return;
                        _capacityWait = null;
                        wait.Dispose();
                        PumpLater(true);
                    });
                }
                catch (Exception) { /* A disposed host cannot dispatch a retry. */ }
            }
        }

        private void StopCapacityWait()
        {
            var wait = _capacityWait;
            _capacityWait = null;
            if (wait == null) return;
            wait.Cancel();
            wait.Dispose();
        }

        private void AbandonUndemanded()
        {
            var entry = _running;
            if (entry?.Work == null) return;
            if (!IsDemanded(entry) && TryAbandon(entry)) RemoveEntry(entry.Position, entry);
        }

        private bool IsDemanded(Entry entry) => _snapshot != null && (_visible.Contains(entry.Position) ||
            _batches.Exists(batch => ReferenceEquals(batch.Snapshot, _snapshot) && !batch.Token.IsCancellationRequested && batch.Pending.Contains(entry.Position)));

        // Only a successful atomic abandonment proves that no worker claimed
        // this copy. Its accepted callback may arrive much later and is stale.
        private bool TryAbandon(Entry entry)
        {
            if (entry.Work?.TryAbandon() != true) return false;
            if (ReferenceEquals(_running, entry)) _running = null;
            return true;
        }

        private void RemoveEntry(int position, Entry entry)
        {
            if (!TryGetEntry(position, out var current) || !ReferenceEquals(current, entry)) return;
            _entries.Remove(position);
            entry.Value = null;
            TryAbandon(entry);
        }
        private void ClearEntries()
        {
            foreach (var entry in new List<Entry>(_entries.Values)) RemoveEntry(entry.Position, entry);
        }
        private void FailPending()
        {
            while (_batches.Count != 0) CompleteBatch(_batches[_batches.Count - 1], false);
            _visible.Clear();
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _scheduler.Cancel(this);
            StopCapacityWait();
            CancelBatches(); _visible.Clear(); ClearEntries(); _snapshot = null;
        }

        private sealed class Entry
        {
            internal Entry(int position) { Position = position; }
            internal readonly int Position;
            internal PreparedMeasurement<TResult>? Work;
            internal TResult? Value;
            internal bool Complete;
            internal GeometryMeasurementScheduler.Lease? Admission;
        }
        private sealed class Batch
        {
            internal Batch(TSnapshot snapshot, IReadOnlyList<int> positions, CancellationToken token,
                TaskCompletionSource<bool> completion, bool background, bool requiredForQuery)
            { Snapshot = snapshot; Requested = positions; Token = token; Completion = completion; Background = background; RequiredForQuery = requiredForQuery; }
            internal IReadOnlyList<int>? Requested;
            internal int Next;
            internal bool Registered;
            internal readonly bool Background;
            internal readonly bool RequiredForQuery;
            internal readonly TSnapshot Snapshot;
            internal readonly Queue<int> Positions = new Queue<int>();
            internal readonly HashSet<int> Pending = new HashSet<int>();
            internal readonly CancellationToken Token;
            internal readonly TaskCompletionSource<bool> Completion;
            internal CancellationTokenRegistration Registration;
        }
    }
}
