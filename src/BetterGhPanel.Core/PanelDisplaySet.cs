using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;

namespace BetterGhPanel.Core
{
    /// <summary>A frozen displayed value. Numeric values carry the displayed precision.</summary>
    public sealed class PanelDisplayedValue
    {
        internal PanelDisplayedValue(string text, string copyText, double? number, bool numeric, bool unavailable = false,
            double? sortNumber = null)
        { Text = text; CopyText = copyText; Number = number; IsNumeric = numeric; Unavailable = unavailable; SortNumber = sortNumber ?? number; }
        public bool Unavailable { get; }
        public bool IsNumeric { get; }
        public string Text { get; }
        public string CopyText { get; }
        public double? Number { get; }
        internal double? SortNumber { get; }

        internal static PanelDisplayedValue CapturePaired(PanelSnapshot? snapshot, int? item, PanelUnitConversion conversion,
            PanelQueryOptions query, PanelGeometryInfo? measured)
        {
            if (!item.HasValue || snapshot == null)
            {
                return new PanelDisplayedValue("—", "—", null, false, true);
            }
            var row = snapshot.Rows[item.Value];
            if (row.IsValid && !row.IsNull && row.NumericValue is double raw)
            {
                double number = PanelUnits.Transform(raw, conversion, query.RoundUpFactor, query.DecimalPlaces, query.PairedFormula);
                var text = PanelTableText.Value(row, conversion, query.DecimalPlaces, query.RoundUpFactor, query.PairedFormula);
                if (double.IsNaN(number) || double.IsInfinity(number)) return new PanelDisplayedValue(text, text, null, true, true);
                return new PanelDisplayedValue(text, text, query.DecimalPlaces < 0 ? PanelNumber.GeneralValue(number, 12) : number, true);
            }
            if (row.GeometryInfo == null)
            {
                var display = PanelValuePresentation.FormatDisplay(row, conversion, query.DecimalPlaces, measured, query.RoundUpFactor);
                return new PanelDisplayedValue(display, display, null, false, row.IsNull);
            }
            var sample = PanelTableText.ColumnPreviewValue(snapshot, item.Value, measured ?? row.GeometryInfo,
                snapshot.CommonGeometryMetric?.MetricLabel.Length > 0, false, conversion, query.DecimalPlaces,
                query.RoundUpFactor, null, "", query.PairedFormula);
            return new PanelDisplayedValue(sample.ValueText, sample.ValueText, null, false, row.IsNull, sortNumber: sample.Number);
        }

        // The shown text alone decides set membership, so repeats need nothing else.
        internal static string SemanticText(PanelSnapshot snapshot, PanelRow row, PanelQueryOptions query,
            PanelGeometryInfo? measured, out bool unavailable)
        {
            unavailable = false;
            return query.DisplaysDataFilterValue
                ? PanelFilterValue.Format(snapshot, row, query.SearchMode, query.DecimalPlaces, measured, roundUpFactor: query.RoundUpFactor, formula: query.Formula)
                : PanelValuePresentation.DisplayText(row, snapshot.UnitConversion, query.DecimalPlaces, out unavailable, measured, query.RoundUpFactor, query.Formula);
        }

        internal static PanelDisplayedValue Capture(PanelSnapshot snapshot, PanelRow row, PanelQueryOptions query,
            PanelGeometryInfo? measured) =>
            Capture(snapshot, row, query, measured, SemanticText(snapshot, row, query, measured, out bool unavailable), unavailable);

        internal static PanelDisplayedValue Capture(PanelSnapshot snapshot, PanelRow row, PanelQueryOptions query,
            PanelGeometryInfo? measured, string text, bool unavailable)
        {
            string copy;
            bool numeric;
            if (query.DisplaysDataFilterValue)
            {
                copy = PanelFilterValue.Format(snapshot, row, query.SearchMode, query.DecimalPlaces, measured, includeUnits: false, roundUpFactor: query.RoundUpFactor, formula: query.Formula);
                numeric = !PanelProperties.IsProperty(query.SearchMode) || PanelProperties.Kind(query.SearchMode) == PanelPropertyKind.Number;
                numeric &= PanelFilterValue.OutputValue(snapshot, row, query.SearchMode, measured, -1, 0, null)?.Kind == PanelPropertyKind.Number;
            }
            else
            {
                numeric = !row.IsNull && row.IsValid && row.NumericValue.HasValue;
                copy = numeric ? PanelUnits.Format(PanelValuePresentation.PresentedNumber(row, query.DecimalPlaces, query.RoundUpFactor, query.Formula), PanelUnitConversion.None,
                    query.DecimalPlaces) : text;
            }
            var presented = query.DisplaysDataFilterValue
                ? PanelFilterValue.OutputValue(snapshot, row, query.SearchMode, measured, query.DecimalPlaces, query.RoundUpFactor, query.Formula)
                : numeric ? PanelFilterValue.OutputValue(snapshot, row, PanelSearchMode.Value, measured, query.DecimalPlaces, query.RoundUpFactor, query.Formula) : null;
            unavailable |= numeric && presented == null;
            // Automatic deliberately preserves main's compact set grouping/value semantics.
            double? number = presented?.Kind == PanelPropertyKind.Number ? presented.Number : (double?)null;
            if (query.DecimalPlaces < 0 && number.HasValue)
                number = PanelNumber.GeneralValue(number.Value, query.DisplaysDataFilterValue &&
                    query.SearchMode >= PanelSearchMode.Length && query.SearchMode <= PanelSearchMode.Volume ? 6 : 12);
            return new PanelDisplayedValue(text, copy, number, numeric, unavailable);
        }
    }

    public sealed class PanelDisplaySetResult
    {
        internal PanelDisplaySetResult(Dictionary<int, PanelDisplayedValue> values, Dictionary<int, PanelSetOccurrences> occurrences,
            Dictionary<string, IReadOnlyList<string>> branchOccurrences, Dictionary<string, PanelSourceStatusCounts> branchSourceStatuses, bool isBranchSet,
            Dictionary<int, IReadOnlyList<int>> members,
            Dictionary<string, IReadOnlyList<int>> branchMembers, Dictionary<string, int> branchIndices,
            Dictionary<int, int> memberIndices, List<int> allMembers, bool isPaired = false)
        {
            IsBranchSet = isBranchSet;
            IsPaired = isPaired;
            Values = new ReadOnlyDictionary<int, PanelDisplayedValue>(values);
            Occurrences = new ReadOnlyDictionary<int, PanelSetOccurrences>(occurrences);
            BranchOccurrences = new ReadOnlyDictionary<string, IReadOnlyList<string>>(branchOccurrences);
            BranchSourceStatuses = new ReadOnlyDictionary<string, PanelSourceStatusCounts>(branchSourceStatuses);
            Members = new ReadOnlyDictionary<int, IReadOnlyList<int>>(members);
            BranchMembers = new ReadOnlyDictionary<string, IReadOnlyList<int>>(branchMembers);
            BranchIndices = new ReadOnlyDictionary<string, int>(branchIndices);
            MemberIndices = new ReadOnlyDictionary<int, int>(memberIndices);
            AllMembers = allMembers.AsReadOnly();
        }
        public IReadOnlyDictionary<int, PanelDisplayedValue> Values { get; }
        public IReadOnlyDictionary<int, IReadOnlyList<int>> Members { get; }
        public IReadOnlyDictionary<string, IReadOnlyList<int>> BranchMembers { get; }
        public IReadOnlyDictionary<string, int> BranchIndices { get; }
        public IReadOnlyDictionary<int, int> MemberIndices { get; }
        public IReadOnlyList<int> AllMembers { get; }

        public IReadOnlyList<int> ExpandMembers(PanelSnapshot snapshot, IReadOnlyList<int> positions, IReadOnlyList<string>? branches = null)
        {
            var expanded = new List<int>();
            if (IsBranchSet)
            {
                var paths = branches == null ? new HashSet<string>(StringComparer.Ordinal) : new HashSet<string>(branches, StringComparer.Ordinal);
                if (branches == null)
                    foreach (int position in positions)
                        paths.Add(snapshot.Rows[position].Path);
                foreach (string path in paths) expanded.AddRange(BranchMembers[path]);
            }
            else foreach (int position in positions) expanded.AddRange(Members[position]);
            // Preserve selected group order and each group's tree-order members;
            // expansion visits only selected members, without a whole-tree scan.
            return expanded.AsReadOnly();
        }

        public bool IsBranchSet { get; }
        public bool IsPaired { get; }
        public IReadOnlyDictionary<int, PanelSetOccurrences> Occurrences { get; }
        /// <summary>One list-length occurrence per matching branch, including empty branches.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>> BranchOccurrences { get; }
        /// <summary>Source statuses across all filtered equal-length branches, keyed by representative path.</summary>
        public IReadOnlyDictionary<string, PanelSourceStatusCounts> BranchSourceStatuses { get; }
    }

    // Consumes only rows/branches that already passed the current filters.
    internal sealed class PanelDisplaySet
    {
        private readonly PanelSnapshot _snapshot;
        private readonly PanelQueryOptions _query;
        private readonly PanelPairedGroups? _pairedGroups;
        private readonly Dictionary<string, Dictionary<string, int>> _seen = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        private readonly Dictionary<int, PanelDisplayedValue> _values = new Dictionary<int, PanelDisplayedValue>();
        private readonly Dictionary<int, List<PanelSourceAddress>> _locations = new Dictionary<int, List<PanelSourceAddress>>();
        private readonly Dictionary<int, List<int>> _members = new Dictionary<int, List<int>>();
        private readonly Dictionary<int, int> _memberIndices = new Dictionary<int, int>();
        private readonly List<int> _allMembers = new List<int>();
        private readonly Dictionary<string, List<int>> _branchMembers = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _branchIndices = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<int, PanelSourceStatusCounts> _statuses = new Dictionary<int, PanelSourceStatusCounts>();
        private readonly Dictionary<int, string> _lengths = new Dictionary<int, string>();
        private readonly Dictionary<string, string> _branchRepresentatives = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<string>> _branchLocations = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        private readonly Dictionary<string, PanelSourceStatusCounts> _branchStatuses = new Dictionary<string, PanelSourceStatusCounts>(StringComparer.Ordinal);

        internal PanelDisplaySet(PanelSnapshot snapshot, PanelQueryOptions query)
        {
            _snapshot = snapshot; _query = query;
            if (query.GroupByPaired) _pairedGroups = new PanelPairedGroups(snapshot, query);
        }
        internal bool IsBranchSet => _pairedGroups == null && _query.DisplaysDataFilterValue && _query.SearchMode == PanelSearchMode.ListLength;
        internal bool IsPaired => _pairedGroups != null;
        internal IReadOnlyDictionary<int, PanelDisplayedValue> Values => _values;
        internal IReadOnlyList<int> MembersAt(int position) => _members[position];

        internal bool IncludeBranch(string path)
        {
            if (!IsBranchSet) return true;
            if (_branchRepresentatives.TryGetValue(path, out string representative)) return representative == path;
            int count = _snapshot.BranchItemCounts[path];
            if (!_lengths.TryGetValue(count, out representative))
            {
                representative = path;
                _lengths.Add(count, path);
                _branchLocations.Add(path, new List<string>());
                _branchStatuses.Add(path, default);
                _branchMembers.Add(path, new List<int>());
                _branchIndices.Add(path, _branchIndices.Count);
            }
            _branchRepresentatives.Add(path, representative);
            _branchLocations[representative].Add(path);
            return representative == path;
        }

        internal bool IncludeRow(int position, PanelGeometryInfo? measured)
        {
            var row = _snapshot.Rows[position];
            if (IsBranchSet)
            {
                bool included = IncludeBranch(row.Path);
                string representative = _branchRepresentatives[row.Path];
                _branchStatuses[representative] = _branchStatuses[representative].Add(row.Validity);
                _branchMembers[representative].Add(position);
                _memberIndices.Add(position, _branchIndices[representative]);
                _allMembers.Add(position);
                return included;
            }
            var group = _pairedGroups?.Add(position);
            var value = group?.Key;
            int first, index;
            if (group != null) { first = group.Representative; index = group.Index; }
            else
            {
                if (!_seen.TryGetValue(row.Path, out var branch))
                {
                    branch = new Dictionary<string, int>(StringComparer.Ordinal);
                    _seen.Add(row.Path, branch);
                }
                index = branch.Count;
                string text = PanelDisplayedValue.SemanticText(_snapshot, row, _query, measured, out bool unavailable);
                if (!branch.TryGetValue(text, out first))
                {
                    first = position;
                    branch.Add(text, position);
                    value = PanelDisplayedValue.Capture(_snapshot, row, _query, measured, text, unavailable);
                }
            }
            var address = _snapshot.SourceAddressAt(position);
            _allMembers.Add(position);
            if (first != position)
            {
                _locations[first].Add(address);
                _members[first].Add(position);
                _memberIndices.Add(position, _memberIndices[first]);
                _statuses[first] = _statuses[first].Add(row.Validity);
                return false;
            }
            _memberIndices.Add(position, index);
            _values.Add(position, value!);
            _members.Add(position, new List<int> { position });
            _locations.Add(position, new List<PanelSourceAddress> { address });
            _statuses.Add(position, default(PanelSourceStatusCounts).Add(row.Validity));
            return true;
        }

        internal IEnumerable<PanelDisplaySetResult?> Complete(PanelQueryWork work, CancellationToken token)
        {
            var occurrences = new Dictionary<int, PanelSetOccurrences>();
            var members = new Dictionary<int, IReadOnlyList<int>>();
            foreach (var pair in _locations)
            {
                if (work.ShouldYield()) yield return null;
                token.ThrowIfCancellationRequested();
                occurrences.Add(pair.Key, new PanelSetOccurrences(pair.Value, _statuses[pair.Key]));
                members.Add(pair.Key, _members[pair.Key].AsReadOnly());
            }
            var branchOccurrences = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            var branchMembers = new Dictionary<string, IReadOnlyList<int>>(StringComparer.Ordinal);
            foreach (var pair in _branchLocations)
            {
                if (work.ShouldYield()) yield return null;
                token.ThrowIfCancellationRequested();
                branchOccurrences.Add(pair.Key, pair.Value.AsReadOnly());
                branchMembers.Add(pair.Key, _branchMembers[pair.Key].AsReadOnly());
            }
            yield return new PanelDisplaySetResult(_values, occurrences, branchOccurrences, _branchStatuses, IsBranchSet,
                members, branchMembers, _branchIndices, _memberIndices, _allMembers, _pairedGroups != null);
        }
    }
}
