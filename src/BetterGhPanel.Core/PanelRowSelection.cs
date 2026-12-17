using System;
using System.Collections.Generic;
using System.Linq;

namespace BetterGhPanel.Core
{
    // Source positions identify rows only within the snapshot that supplied them.
    internal sealed class PanelRowSelection
    {
        private HashSet<int> _positions = new HashSet<int>();
        private readonly HashSet<string> _emptyBranches = new HashSet<string>(StringComparer.Ordinal);
        // Built on first read after a change. Each list is a new immutable array, so a
        // list handed to an earlier action never changes.
        private IReadOnlyList<int>? _orderedPositions;
        private IReadOnlyList<string>? _branchPaths;
        private PanelQueryResult? _result;
        private long _version, _singleFrom = -1;
        private int _singlePosition;
        private bool _singleSelected;
        private int _anchor = -1;

        internal int Count => _positions.Count + _emptyBranches.Count;
        internal bool Contains(int position) => _positions.Contains(position);
        internal long Version => _version;
        internal event EventHandler? Changed;

        // A live query may prune its own selection without changing committed
        // membership or notifying the component's output scheduler.
        internal PanelRowSelection CopyForPreview()
        {
            var copy = new PanelRowSelection { _result = _result, _anchor = _anchor };
            copy._positions.UnionWith(_positions);
            copy._emptyBranches.UnionWith(_emptyBranches);
            return copy;
        }

        private void NotifyChanged(int? position = null, bool selected = false)
        {
            _singleFrom = position.HasValue ? _version : -1;
            if (position.HasValue) { _singlePosition = position.Value; _singleSelected = selected; }
            _version++;
            _orderedPositions = null;
            _branchPaths = null;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        internal bool TryGetSingleChange(PanelQueryResult result, long from, out int position, out bool selected)
        {
            position = _singlePosition; selected = _singleSelected;
            return ReferenceEquals(_result, result) && from == _singleFrom && _version == from + 1;
        }

        internal void Clear()
        {
            bool changed = Count > 0;
            _positions.Clear();
            _emptyBranches.Clear();
            _anchor = -1;
            _result = null;
            _orderedPositions = null;
            _branchPaths = null;
            if (changed) NotifyChanged();
        }

        internal static bool SameStructure(PanelSnapshot before, PanelSnapshot after)
        {
            if (before.Rows.Count != after.Rows.Count || before.Branches.Count != after.Branches.Count) return false;
            for (int i = 0; i < before.Branches.Count; i++)
                if (before.Branches[i].Path != after.Branches[i].Path || before.Branches[i].ItemCount != after.Branches[i].ItemCount) return false;
            return true;
        }

        internal void Rebind(PanelRowSelection previous, PanelQueryResult result)
        {
            if (previous._result == null || !SameStructure(previous._result.Snapshot, result.Snapshot)) { Clear(); return; }
            bool hadSelection = Count > 0 || previous.Count > 0;
            _positions.Clear();
            _positions.UnionWith(previous._positions);
            _emptyBranches.Clear();
            _emptyBranches.UnionWith(previous._emptyBranches);
            _anchor = previous._anchor;
            Prune(result);
            if (hadSelection || Count > 0) NotifyChanged();
        }

        internal void Synchronize(PanelQueryResult result)
        {
            if (ReferenceEquals(_result, result)) return;
            int previousCount = Count;
            if (_result == null || !ReferenceEquals(_result.Snapshot, result.Snapshot))
            {
                _positions.Clear();
                _emptyBranches.Clear();
                _anchor = -1;
            }
            Prune(result);
            if (Count != previousCount) NotifyChanged();
        }

        // Test only selected positions; a sparse selection must not scan a newly
        // sorted or filtered result just to discover its order.
        private void Prune(PanelQueryResult result)
        {
            _positions.RemoveWhere(position => !result.TryGetViewIndex(position, out _));
            if (_anchor >= 0 && !result.TryGetViewIndex(_anchor, out _)) _anchor = -1;
            if (result.BranchStats != null)
            {
                _positions.RemoveWhere(position => !result.StatSources.Contains(position));
                if (!result.StatSources.Contains(_anchor)) _anchor = -1;
            }
            if (result.DisplaySet?.IsBranchSet == true)
                _emptyBranches.RemoveWhere(path => !result.ContainsBranchPath(path));
            else _emptyBranches.Clear();
            _result = result;
            // Even unchanged membership may have a different order in a new result.
            _orderedPositions = null;
            _branchPaths = null;
        }

        // Painted hits carry their view index. Verify the pair in constant time so
        // stale or fabricated hits cannot select a different row.
        internal void SelectAt(PanelQueryResult result, int position, int index, bool toggle = false,
            bool range = false, bool preserveSelected = false)
        {
            Synchronize(result);
            if (index < 0 || index >= result.RowPositions.Count || result.RowPositions[index] != position) return;
            SelectAtIndex(result, position, index, toggle, range, preserveSelected);
        }

        private void SelectAtIndex(PanelQueryResult result, int position, int index, bool toggle, bool range, bool preserveSelected)
        {
            if (result.BranchStats != null && !result.StatSources.Contains(position)) return;
            int anchorIndex = -1;
            if (range && _anchor >= 0 && !result.TryGetViewIndex(_anchor, out anchorIndex)) anchorIndex = -1;
            if (range && anchorIndex >= 0)
            {
                if (toggle)
                {
                    bool added = false;
                    for (int i = Math.Min(index, anchorIndex); i <= Math.Max(index, anchorIndex); i++)
                        added |= _positions.Add(result.RowPositions[i]);
                    if (added) NotifyChanged();
                    return;
                }
                var next = new HashSet<int>();
                for (int i = Math.Min(index, anchorIndex); i <= Math.Max(index, anchorIndex); i++)
                    next.Add(result.RowPositions[i]);
                Replace(next, _anchor);
                return;
            }
            bool changed = false;
            bool single = false, nowSelected = false;
            if (toggle)
            {
                nowSelected = !_positions.Remove(position);
                if (nowSelected) _positions.Add(position);
                single = true;
                changed = true;
            }
            else if (!preserveSelected || !_positions.Contains(position))
            {
                changed = _positions.Count != 1 || !_positions.Contains(position);
                single = _positions.Count == 0;
                nowSelected = true;
                _positions.Clear();
                _positions.Add(position);
            }
            _anchor = position;
            if (changed) NotifyChanged(single ? position : (int?)null, nowSelected);
        }

        internal IReadOnlyList<int> OrderedPositions(PanelQueryResult result)
        {
            Synchronize(result);
            if (_orderedPositions != null) return _orderedPositions;
            if (_positions.Count == 0) return _orderedPositions = Array.Empty<int>();
            if (_positions.Count == result.RowPositions.Count) return _orderedPositions = result.RowPositions;
            var indices = new int[_positions.Count];
            int count = 0;
            foreach (int position in _positions)
                if (result.TryGetViewIndex(position, out int index)) indices[count++] = index;
            Array.Sort(indices, 0, count);
            var ordered = new int[count];
            for (int i = 0; i < count; i++) ordered[i] = result.RowPositions[indices[i]];
            return _orderedPositions = Array.AsReadOnly(ordered);
        }

        // The immutable list is trusted only while both its result and membership
        // still match. Old lists continue to be safe to read, but must be validated.
        internal bool IsCurrentOrderedPositions(PanelQueryResult result, IReadOnlyList<int> positions) =>
            ReferenceEquals(_result, result) && ReferenceEquals(_orderedPositions, positions);

        internal IReadOnlyList<string> BranchPaths(PanelQueryResult result)
        {
            Synchronize(result);
            return _branchPaths ??= _positions.Select(position => result.Snapshot.Rows[position].Path).Concat(_emptyBranches).Distinct(StringComparer.Ordinal).ToArray();
        }

        internal int[] Indices(PanelQueryResult result)
        {
            Synchronize(result);
            return _positions.Select(position =>
                {
                    PanelItemOrder.TryGetNumber(result, position, out int number);
                    return number;
                }).Distinct().OrderBy(index => index).ToArray();
        }

        internal void SelectPositions(PanelQueryResult result, IEnumerable<int> positions)
        {
            Synchronize(result);
            var next = new HashSet<int>(positions.Where(position => result.TryGetViewIndex(position, out _)));
            Replace(next, next.Count == 0 ? -1 : next.Min());
        }

        internal void SelectIndices(PanelQueryResult result, IEnumerable<int> indices)
        {
            Synchronize(result);
            var wanted = new HashSet<int>(indices);
            var next = new HashSet<int>();
            int anchor = -1;
            foreach (int position in result.RowPositions)
            {
                PanelItemOrder.TryGetNumber(result, position, out int number);
                if (!wanted.Contains(number)) continue;
                next.Add(position);
                if (anchor < 0) anchor = position;
            }
            Replace(next, anchor);
        }

        // The keyboard cursor continues from the last clicked or moved-to row.
        internal int Anchor => _anchor;

        internal void SelectAll(PanelQueryResult result, string? branchPath = null, bool includeEmptyBranches = false)
        {
            Synchronize(result);
            var next = new HashSet<int>();
            int anchor = -1;
            foreach (int position in result.RowPositions)
            {
                if (branchPath != null && result.Snapshot.Rows[position].Path != branchPath) continue;
                next.Add(position);
                if (anchor < 0) anchor = position;
            }
            var empty = includeEmptyBranches && result.DisplaySet?.IsBranchSet == true
                ? new HashSet<string>(result.BranchPaths.Where(path => (branchPath == null || branchPath == path) && result.Snapshot.BranchItemCounts[path] == 0)) : null;
            Replace(next, anchor, empty);
        }

        private void Replace(HashSet<int> next, int anchor, HashSet<string>? emptyBranches = null)
        {
            if (_result?.BranchStats != null)
            {
                next.RemoveWhere(position => !_result.StatSources.Contains(position));
                if (!_result.StatSources.Contains(anchor)) anchor = -1;
            }
            bool samePositions = _positions.Count == next.Count;
            if (samePositions)
                foreach (int position in next)
                    if (!_positions.Contains(position)) { samePositions = false; break; }
            bool changed = !samePositions || (emptyBranches == null ? _emptyBranches.Count > 0 : !_emptyBranches.SetEquals(emptyBranches));
            if (changed)
            {
                _positions = next;
                _emptyBranches.Clear();
                if (emptyBranches != null) _emptyBranches.UnionWith(emptyBranches);
            }
            _anchor = anchor;
            if (changed) NotifyChanged();
        }
    }
}
