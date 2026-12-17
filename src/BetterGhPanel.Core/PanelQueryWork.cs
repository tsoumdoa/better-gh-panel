using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace BetterGhPanel.Core
{
    /// <summary>A query that can yield between operations and resume on another thread.
    /// Callers must never advance the same work concurrently.</summary>
    public sealed class PanelQueryWork : IDisposable
    {
        private const int ClockStride = 32;
        private IEnumerator<PanelQueryResult?>? _steps;
        private Func<bool, bool>? _shouldYield;
        private bool _timed;

        internal PanelQueryWork(Func<PanelQueryWork, IEnumerator<PanelQueryResult?>> createSteps) => _steps = createSteps(this);

        public PanelQueryResult? Result { get; private set; }

        /// <summary>Uses a monotonic, cooperative time budget. An individual operation
        /// already in progress finishes before yielding; no partial result is published.</summary>
        public bool TryComplete(TimeSpan budget)
        {
            if (budget < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(budget));
            var clock = Stopwatch.StartNew();
            int calls = 0;
            bool expired = false;
            // Reading the clock costs more than a typical row step, so sample it every
            // ClockStride steps and before every slow one; once expired, every later check yields.
            return TryAdvance(slow => expired || (slow || calls++ % ClockStride == 0) && (expired = clock.Elapsed >= budget), timed: true);
        }

        // A deterministic yield policy lets tests exercise handoff at every phase
        // without depending on machine speed or sleeping to exhaust a wall-clock budget.
        internal bool TryComplete(Func<bool> shouldYield) => TryAdvance(_ => shouldYield(), timed: false);

        private bool TryAdvance(Func<bool, bool> shouldYield, bool timed)
        {
            if (Result != null) return true;
            if (_steps == null) throw new ObjectDisposedException(nameof(PanelQueryWork));
            if (shouldYield(false)) return false;
            _shouldYield = shouldYield;
            _timed = timed;
            try { return Advance(); }
            finally { _shouldYield = null; }
        }

        // Background completion bypasses clocks and iterator handoffs, retaining
        // the throughput of the ordinary scan and merge loops.
        internal bool ShouldYield(bool beforeSlowStep = false) => _shouldYield != null && _shouldYield(beforeSlowStep);

        // A step that cannot pause and can outlast any UI budget always leaves a timed
        // slice for the background. Deterministic test policies still decide for themselves.
        internal bool ShouldYieldBeforeLongStep() => _shouldYield != null && (_timed || _shouldYield(true));

        public PanelQueryResult Complete()
        {
            while (Result == null) Advance();
            return Result;
        }

        private bool Advance()
        {
            var steps = _steps ?? throw new ObjectDisposedException(nameof(PanelQueryWork));
            if (!steps.MoveNext()) throw new InvalidOperationException("Query ended without a result.");
            Result = steps.Current;
            if (Result == null) return false;
            Dispose();
            return true;
        }

        public void Dispose()
        {
            _steps?.Dispose();
            _steps = null;
        }
    }
}
