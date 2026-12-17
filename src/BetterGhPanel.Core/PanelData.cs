using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace BetterGhPanel.Core
{
    /// <summary>Whether capture could establish validity without invoking untrusted code.</summary>
    public enum PanelValidity { VerifiedValid, VerifiedInvalid, Unverified }

    /// <summary>Input-derived optional search modes. Text, regex and list length are always available.</summary>
    [Flags]
    public enum PanelSearchCapabilities { None = 0, Value = 1, Length = 2, Area = 4, Volume = 8, Components = 16 }

    /// <summary>Captured point/vector components; contains no live geometry.</summary>
    public sealed class PanelComponents
    {
        public PanelComponents(double x, double y, double z, string units)
        { X = x; Y = y; Z = z; Units = units; }
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public string Units { get; }
    }

    /// <summary>Captured group name and direct count, with optional bounded formatted-text retention.</summary>
    public sealed class PanelGroupSummary
    {
        private readonly string _name;
        private readonly int _count;
        private readonly string _prefix, _suffix;
        private readonly string? _retainedText;
        private WeakReference<string>? _transientText, _transientInvalidText;
        private int _hash, _invalidHash;
        private int _hashComputations;
        private volatile bool _hasHash, _hasInvalidHash;

        public PanelGroupSummary(string? name, int count, bool retainFormattedText)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            _name = name ?? string.Empty;
            _count = count;
            _prefix = count == 0 ? "Empty Group" : "Group";
            _suffix = count == 0 ? "" : " with " + count.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                (count == 1 ? " object" : " objects");
            if (retainFormattedText) _retainedText = FormatCore();
        }

        public string Name => _name;
        public int Count => _count;
        public string Format() => Format(false);
        internal string Format(bool invalid)
        {
            if (!invalid && _retainedText != null) return _retainedText;
            var weak = invalid ? _transientInvalidText : _transientText;
            if (weak != null && weak.TryGetTarget(out string? cached)) return cached;
            string text = FormatCore(invalid);
            // Weak references allow immediate repeated display/copy to reuse one
            // allocation without adding to the capture's retained-text budget.
            if (invalid) _transientInvalidText = new WeakReference<string>(text);
            else _transientText = new WeakReference<string>(text);
            return text;
        }
        private string FormatCore(bool invalid = false) => string.Concat(invalid ? "Invalid · " : "", _prefix,
            _name.Length == 0 ? "" : " (", _name, _name.Length == 0 ? "" : ")", _suffix);

        internal string Part(int index, bool invalid) => index switch
        {
            0 => invalid ? "Invalid · " : "",
            1 => _prefix,
            2 => _name.Length == 0 ? "" : " (",
            3 => _name,
            4 => _name.Length == 0 ? "" : ")",
            5 => _suffix,
            _ => ""
        };

        internal int Hash(bool invalid)
        {
            if (invalid ? _hasInvalidHash : _hasHash) return invalid ? _invalidHash : _hash;
            int hash = PanelText.HashParts(new PanelText(this, invalid));
            System.Threading.Interlocked.Increment(ref _hashComputations);
            if (invalid) { _invalidHash = hash; _hasInvalidHash = true; }
            else { _hash = hash; _hasHash = true; }
            return hash;
        }
        internal int HashComputationCount => _hashComputations;
        internal PanelGroupKey Key(bool invalid) => new PanelGroupKey(_name, _count, invalid);
    }

    /// <summary>A lightweight presentation record. It never contains a live Rhino object.</summary>
    public sealed class PanelRow
    {
        public PanelRow(int originalIndex, string path, string typeName,
            string displayValue, double? numericValue, bool isNull = false, bool isValid = true,
            PanelGeometryInfo? geometryInfo = null, string invalidReason = "", string? stringValue = null,
            PanelSetOccurrences? setOccurrences = null)
            : this(originalIndex, path, typeName, displayValue, numericValue,
                isValid ? PanelValidity.VerifiedValid : PanelValidity.VerifiedInvalid,
                isNull: isNull, geometryInfo: geometryInfo, invalidReason: invalidReason,
                stringValue: stringValue, setOccurrences: setOccurrences) { }

        public PanelRow(int originalIndex, string path, string typeName, string displayValue, double? numericValue,
            PanelValidity validity, bool typeIdentityAvailable = true, PanelSearchCapabilities? searchCapabilities = null,
            bool isNull = false, PanelGeometryInfo? geometryInfo = null, string invalidReason = "", string? stringValue = null,
            PanelSetOccurrences? setOccurrences = null, PanelGroupSummary? groupSummary = null, PanelComponents? components = null,
            IReadOnlyDictionary<PanelSearchMode, PanelPropertyValue?>? properties = null, double? rawNumericValue = null, PanelNumericSummary? numericSummary = null)
        {
            OriginalIndex = originalIndex;
            Path = path ?? string.Empty;
            TypeName = typeName ?? string.Empty;
            _displayValue = displayValue ?? string.Empty;
            _groupSummary = groupSummary;
            NumericValue = numericValue;
            RawNumericValue = rawNumericValue ?? numericValue;
            Components = components;
            NumericSummary = numericSummary;
            Properties = PanelProperties.Freeze(properties);
            IsNull = isNull;
            Validity = validity;
            GeometryInfo = geometryInfo;
            InvalidReason = invalidReason;
            StringValue = stringValue;
            SetOccurrences = setOccurrences;
            TypeIdentityAvailable = typeIdentityAvailable;
            SearchCapabilities = searchCapabilities ?? (InferCapabilities(numericValue, geometryInfo) |
                (components == null ? PanelSearchCapabilities.None : PanelSearchCapabilities.Components));
        }

        public int OriginalIndex { get; }
        public string Path { get; }
        public string TypeName { get; }
        private readonly string _displayValue;
        private readonly PanelGroupSummary? _groupSummary;
        internal PanelGroupSummary? GroupSummary => _groupSummary;
        public string DisplayValue => _groupSummary?.Format() ?? _displayValue;
        public double? NumericValue { get; }
        public double? RawNumericValue { get; }
        public PanelComponents? Components { get; }
        public PanelNumericSummary? NumericSummary { get; }
        public IReadOnlyDictionary<PanelSearchMode, PanelPropertyValue?> Properties { get; }
        public bool IsNull { get; }
        /// <summary>True only when validity was verified. Use Validity to distinguish invalid from unverified.</summary>
        public bool IsValid => Validity == PanelValidity.VerifiedValid;
        public PanelValidity Validity { get; }
        /// <summary>False if the original filter identity could not be determined without delegated metadata.</summary>
        public bool TypeIdentityAvailable { get; }
        public PanelSearchCapabilities SearchCapabilities { get; }
        public PanelGeometryInfo? GeometryInfo { get; }
        public string InvalidReason { get; }
        /// <summary>The exact captured string scalar, not an arbitrary goo's display summary.</summary>
        public string? StringValue { get; }
        public PanelSetOccurrences? SetOccurrences { get; }

        private static PanelSearchCapabilities InferCapabilities(double? numeric, PanelGeometryInfo? geometry)
        {
            var result = numeric.HasValue ? PanelSearchCapabilities.Value : PanelSearchCapabilities.None;
            if (geometry != null)
            {
                if (PanelFilterValue.MatchesGeometry(PanelSearchMode.Length, geometry)) result |= PanelSearchCapabilities.Length;
                if (PanelFilterValue.MatchesGeometry(PanelSearchMode.Area, geometry)) result |= PanelSearchCapabilities.Area;
                if (PanelFilterValue.MatchesGeometry(PanelSearchMode.Volume, geometry)) result |= PanelSearchCapabilities.Volume;
            }
            return result;
        }
    }

    public sealed class PanelBranch
    {
        public PanelBranch(string path, int itemCount)
        {
            if (itemCount < 0) throw new ArgumentOutOfRangeException(nameof(itemCount));
            Path = path ?? string.Empty;
            ItemCount = itemCount;
        }

        public string Path { get; }
        public int ItemCount { get; }
    }

    /// <summary>Owns immutable copies so a query cannot observe changes to the input lists.</summary>
    public sealed class PanelSnapshot
    {
        private readonly IReadOnlyList<PanelSourceAddress>? _sourceAddresses;
        private readonly HashSet<PanelSearchMode> _properties = new HashSet<PanelSearchMode>();
        public static PanelSnapshot Empty { get; } =
            new PanelSnapshot(Array.Empty<PanelRow>(), Array.Empty<PanelBranch>());

        public PanelSnapshot(IReadOnlyList<PanelRow> rows, IReadOnlyList<PanelBranch> branches,
            PanelUnitConversion unitConversion = PanelUnitConversion.None, IReadOnlyList<PanelSourceAddress>? sourceAddresses = null)
            : this(rows, branches, unitConversion, sourceAddresses, 0) { }

        public PanelSnapshot(IReadOnlyList<PanelRow> rows, IReadOnlyList<PanelBranch> branches,
            PanelUnitConversion unitConversion, IReadOnlyList<PanelSourceAddress>? sourceAddresses, int inspectionVisitCount)
            : this(rows, branches, unitConversion, sourceAddresses, inspectionVisitCount, 0, 0) { }

        public PanelSnapshot(IReadOnlyList<PanelRow> rows, IReadOnlyList<PanelBranch> branches,
            PanelUnitConversion unitConversion, IReadOnlyList<PanelSourceAddress>? sourceAddresses, int inspectionVisitCount,
            int retainedGroupSummaryBytes, int cachedGroupSummaryCount)
        {
            if (rows == null) throw new ArgumentNullException(nameof(rows));
            if (branches == null) throw new ArgumentNullException(nameof(branches));
            if (sourceAddresses != null)
            {
                if (sourceAddresses.Count != rows.Count) throw new ArgumentException("Source addresses must match the rows.", nameof(sourceAddresses));
                var addresses = new PanelSourceAddress[sourceAddresses.Count];
                for (int i = 0; i < addresses.Length; i++) addresses[i] = sourceAddresses[i];
                _sourceAddresses = Array.AsReadOnly(addresses);
            }
            var rowCopy = new PanelRow[rows.Count];
            var typeCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            bool hasMeasurableGeometry = false, hasGeometryMetrics = false;
            PanelGeometryInfo? commonMetric = null;
            bool mixedMetrics = false;
            var capabilities = PanelSearchCapabilities.None;
            int unverifiedCount = 0, unavailableTypeIdentityCount = 0;
            for (var i = 0; i < rowCopy.Length; i++)
            {
                var row = rows[i] ?? throw new ArgumentException("Rows must not contain null records.", nameof(rows));
                rowCopy[i] = row;
                typeCounts.TryGetValue(row.TypeName, out var count);
                typeCounts[row.TypeName] = count + 1;
                if (row.IsValid && !row.IsNull && row.GeometryInfo?.CanMeasure == true) hasMeasurableGeometry = true;
                hasGeometryMetrics |= PanelTableText.HasGeometryMetric(row.GeometryInfo);
                if (!mixedMetrics && row.IsValid && !row.IsNull && row.GeometryInfo is PanelGeometryInfo metric &&
                    (metric.CanMeasure || metric.Value.HasValue))
                {
                    if (commonMetric == null) commonMetric = metric;
                    else mixedMetrics = !PanelTableText.SameGeometryMetric(commonMetric, metric);
                }
                capabilities |= row.SearchCapabilities;
                foreach (var mode in row.Properties.Keys) _properties.Add(mode);
                if (row.GeometryInfo != null) foreach (var mode in row.GeometryInfo.Properties.Keys) _properties.Add(mode);
                if (row.Validity == PanelValidity.Unverified) unverifiedCount++;
                if (!row.TypeIdentityAvailable) unavailableTypeIdentityCount++;
            }
            var branchCopy = new PanelBranch[branches.Count];
            var branchCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < branchCopy.Length; i++)
            {
                var branch = branches[i] ?? throw new ArgumentException("Branches must not contain null records.", nameof(branches));
                branchCopy[i] = branch;
                branchCounts[branch.Path] = branch.ItemCount;
            }
            UnitConversion = unitConversion;
            InspectionVisitCount = inspectionVisitCount;
            RetainedGroupSummaryBytes = retainedGroupSummaryBytes;
            CachedGroupSummaryCount = cachedGroupSummaryCount;
            HasMeasurableGeometry = hasMeasurableGeometry;
            HasGeometryMetrics = hasGeometryMetrics;
            CommonGeometryMetric = mixedMetrics ? null : commonMetric;
            SearchCapabilities = capabilities;
            UnverifiedCount = unverifiedCount;
            UnavailableTypeIdentityCount = unavailableTypeIdentityCount;
            Rows = Array.AsReadOnly(rowCopy);
            Branches = Array.AsReadOnly(branchCopy);
            TypeCounts = new ReadOnlyDictionary<string, int>(typeCounts);
            BranchItemCounts = new ReadOnlyDictionary<string, int>(branchCounts);
        }

        public PanelUnitConversion UnitConversion { get; }
        /// <summary>Whether any valid captured row can require a deferred geometry measurement.</summary>
        public bool HasMeasurableGeometry { get; }
        internal bool HasGeometryMetrics { get; }
        internal PanelGeometryInfo? CommonGeometryMetric { get; }
        /// <summary>Union captured from transformed, unfiltered primary D; it does not change the saved query.</summary>
        public PanelSearchCapabilities SearchCapabilities { get; }
        /// <summary>Input-level diagnostics before any query filter or set projection.</summary>
        public int UnverifiedCount { get; }
        public int UnavailableTypeIdentityCount { get; }
        /// <summary>Bounded capture graph visits, for diagnostics and performance verification.</summary>
        public int InspectionVisitCount { get; }
        /// <summary>Estimated retained formatted group-text bytes and identity-cache entries for this capture.</summary>
        public int RetainedGroupSummaryBytes { get; }
        public int CachedGroupSummaryCount { get; }
        /// <summary>Reports choices for this input only. A caller must retain an already saved unavailable mode.</summary>
        public bool SupportsSearchMode(PanelSearchMode mode) => mode switch
        {
            PanelSearchMode.Text or PanelSearchMode.Regex or PanelSearchMode.ListLength => true,
            PanelSearchMode.Value => (SearchCapabilities & PanelSearchCapabilities.Value) != 0,
            PanelSearchMode.Length => (SearchCapabilities & PanelSearchCapabilities.Length) != 0,
            PanelSearchMode.Area => (SearchCapabilities & PanelSearchCapabilities.Area) != 0,
            PanelSearchMode.Volume => (SearchCapabilities & PanelSearchCapabilities.Volume) != 0,
            PanelSearchMode.X or PanelSearchMode.Y or PanelSearchMode.Z => (SearchCapabilities & PanelSearchCapabilities.Components) != 0,
            _ => PanelProperties.IsMetadata(mode) || _properties.Contains(mode)
        };
        public IReadOnlyList<PanelRow> Rows { get; }
        public IReadOnlyList<PanelBranch> Branches { get; }
        /// <summary>Source type counts for populating filters without another full-tree scan.</summary>
        public IReadOnlyDictionary<string, int> TypeCounts { get; }
        public IReadOnlyDictionary<string, int> BranchItemCounts { get; }
        public PanelSourceAddress SourceAddressAt(int position) => _sourceAddresses?[position] ??
            new PanelSourceAddress(Rows[position].Path, Rows[position].OriginalIndex);
    }

    public enum PanelSortMode
    {
        SourceOrder,
        ValueAscending,
        ValueDescending
    }

    public enum PanelSearchMode
    {
        Text,
        Regex,
        Value,
        Length,
        Area,
        Volume,
        // Append modes so saved definitions retain their existing values.
        ListLength,
        X,
        Y,
        Z,
        Radius,
        Degree,
        Closed,
        Solid,
        Planar,
        Shape,
        VertexCount,
        EdgeCount,
        FaceCount,
        SegmentCount,
        Trimmed,
        DegreeU,
        DegreeV,
        GroupName,
        ObjectCount,
        Red,
        Green,
        Blue,
        Alpha,
        ColourName,
        DomainStart,
        DomainEnd,
        UStart,
        UEnd,
        VStart,
        VEnd,
        BooleanValue,
        DateTime,
        Year,
        Month,
        Day,
        Hour,
        Minute,
        Second,
        Magnitude,
        Width,
        Height,
        Depth,
        Perimeter,
        Angle,
        OriginX,
        OriginY,
        OriginZ,
        AxisXX,
        AxisXY,
        AxisXZ,
        AxisYX,
        AxisYY,
        AxisYZ,
        AxisZX,
        AxisZY,
        AxisZZ,
        TextValue,
        CharacterCount,
        GuidValue,
        Real,
        Imaginary,
        Phase,
        Determinant,
        ProfileCount,
        PointCount,
        DataType,
        Validity,
        BranchPath,
        ItemIndex,
        M00,
        M01,
        M02,
        M03,
        M10,
        M11,
        M12,
        M13,
        M20,
        M21,
        M22,
        M23,
        M30,
        M31,
        M32,
        M33,
        DotFontSize, FontFace,
        Latitude, Longitude, CultureName, EnglishName, RowCount, ColumnCount, PathDepth,
        PatternIndex, PatternScale, PatternRotation,
        DefinitionId, Projection, ProjectionLocked, PageToModelRatio, DimensionAngle
    }

    public sealed class PanelQueryOptions
    {
        public string Search { get; set; } = string.Empty;
        public PanelSearchMode SearchMode { get; set; } = PanelSearchMode.Text;
        public bool SearchPaired { get; set; }
        internal bool DisplaysDataFilterValue => DisplayFilterValue && !SearchPaired;
        internal bool ShowsDataListLength => DisplaysDataFilterValue && SearchMode == PanelSearchMode.ListLength;
        internal PanelPairedQuerySource? PairedSource { get; set; }
        /// <summary>Inspect the selected numeric metric without applying a search predicate.</summary>
        public bool DisplayFilterValue { get; set; }
        /// <summary>Create a set of the current formatted values after filtering.</summary>
        public bool CreateSet { get; set; }
        public bool BranchStats { get; set; }
        public bool GroupByPaired { get; set; }
        internal bool PairedGroupingUnavailable { get; set; }
        public PanelStatKinds StatKinds { get; set; } = PanelBranchStats.Default;
        /// <summary>Prepare typed displayed values for D/S, including offscreen measurements.</summary>
        public bool OutputValues { get; set; }
        /// <summary>Geometry/property rounding; captured scalars already carry this transform.</summary>
        public double RoundUpFactor { get; set; }
        public PanelFormula? Formula { get; set; }
        /// <summary>Explicit presented precision for output, filtering and statistics; Automatic preserves the number.</summary>
        public int DecimalPlaces { get; set; } = PanelUnits.AutomaticDecimals;
        public string? TypeName { get; set; }
        public string? BranchPath { get; set; }
        public bool BranchPrefix { get; set; }
        public bool OnlyInvalid { get; set; }
        /// <summary>Value modes sort within each branch while preserving the snapshot's branch order.</summary>
        public PanelSortMode SortMode { get; set; } = PanelSortMode.SourceOrder;
        /// <summary>Input identity of the presentation sort; empty means D.</summary>
        public Guid SortColumn { get; set; }
        internal bool SortPairedKey { get; set; }
        /// <summary>Immutable captured column keys, indexed by D snapshot position.</summary>
        public PanelColumnSortKeys? ColumnSortKeys { get; set; }
        internal PanelTableSource? TableSource { get; set; }

        public PanelQueryOptions Clone() => new PanelQueryOptions
        {
            Search = Search,
            SearchMode = SearchMode,
            SearchPaired = SearchPaired,
            PairedSource = PairedSource,
            DisplayFilterValue = DisplayFilterValue,
            CreateSet = CreateSet,
            BranchStats = BranchStats, StatKinds = StatKinds, GroupByPaired = GroupByPaired,
            PairedGroupingUnavailable = PairedGroupingUnavailable,
            OutputValues = OutputValues,
            DecimalPlaces = DecimalPlaces,
            RoundUpFactor = RoundUpFactor,
            Formula = Formula,
            TypeName = TypeName,
            BranchPath = BranchPath,
            BranchPrefix = BranchPrefix,
            OnlyInvalid = OnlyInvalid,
            SortMode = SortMode,
            SortColumn = SortColumn,
            SortPairedKey = SortPairedKey,
            ColumnSortKeys = ColumnSortKeys,
            TableSource = TableSource
        };
    }

    public sealed class PanelStatistics
    {
        internal PanelStatistics(int itemCount, int branchCount, int nullCount,
            int invalidCount,
            IReadOnlyDictionary<string, int> typeCounts, IReadOnlyDictionary<string, int> branchItemCounts,
            int unverifiedCount,
            PanelSourceStatusCounts filteredSourceStatuses)
        {
            ItemCount = itemCount;
            BranchCount = branchCount;
            NullCount = nullCount;
            InvalidCount = invalidCount;
            UnverifiedCount = unverifiedCount;
            FilteredSourceStatuses = filteredSourceStatuses;
            TypeCounts = typeCounts;
            BranchItemCounts = branchItemCounts;
        }

        public int ItemCount { get; }
        public int BranchCount { get; }
        public int NullCount { get; }
        public int InvalidCount { get; }
        /// <summary>Unverified projected rows, separate from verified invalid rows.</summary>
        public int UnverifiedCount { get; }
        /// <summary>Filtered input occurrences before Create set, independent of representatives.</summary>
        public PanelSourceStatusCounts FilteredSourceStatuses { get; }
        public IReadOnlyDictionary<string, int> TypeCounts { get; }
        /// <summary>Counts in this filtered result, including retained empty branches.</summary>
        public IReadOnlyDictionary<string, int> BranchItemCounts { get; }

    }

    public sealed class PanelQueryResult
    {
        public PanelTableIndex? TableIndex { get; internal set; }
        public IReadOnlyDictionary<string, PanelBranchStats>? BranchStats { get; internal set; }
        internal IReadOnlyList<string>? GroupedStatPaths { get; set; }
        internal IReadOnlyList<string> StatPaths => GroupedStatPaths ?? BranchPaths;
        internal Dictionary<string, PanelPairedGroups.Group>? StatGroups { get; set; }
        internal Dictionary<int, string>? StatGroupByPosition { get; set; }
        internal string StatPathAt(int position) => StatGroupByPosition?.TryGetValue(position, out string path) == true ? path : Snapshot.Rows[position].Path;
        internal HashSet<int> StatSources { get; set; } = new HashSet<int>();
        internal string StatHeaderSuffix { get; set; } = "";
        internal Dictionary<Guid, string> ColumnStatHeaderSuffixes { get; } = new Dictionary<Guid, string>();
        public IReadOnlyList<PanelStatKinds> StatRows { get; internal set; } = Array.Empty<PanelStatKinds>();
        public PanelStatKinds StatKinds { get; internal set; } = PanelBranchStats.Default;
        public int StatDecimals { get; internal set; } = PanelUnits.AutomaticDecimals;
        internal Dictionary<Guid, IReadOnlyDictionary<string, PanelBranchStats>> ColumnBranchStats { get; } = new Dictionary<Guid, IReadOnlyDictionary<string, PanelBranchStats>>();
        internal Dictionary<Guid, PanelTableColumnSummary> TableSummaries { get; } = new Dictionary<Guid, PanelTableColumnSummary>();
        private readonly PanelResultPositionIndex _viewIndices;
        private readonly HashSet<string> _branchPaths;

        internal PanelQueryResult(PanelSnapshot snapshot, int[] rowPositions, PanelResultPositionIndex viewIndices,
            PanelStatistics statistics, List<string> orderedBranches, HashSet<string> branchPaths,
            PanelViewIndex viewIndex, PanelDisplaySetResult? displaySet = null,
            Dictionary<int, PanelPropertyValue?>? outputValues = null, PanelDataWarnings? warnings = null, bool hasFormulaValues = false)
        {
            Snapshot = snapshot;
            RowPositions = Array.AsReadOnly(rowPositions);
            _viewIndices = viewIndices;
            _branchPaths = branchPaths;
            Statistics = statistics;
            Warnings = warnings ?? new PanelDataWarnings();
            BranchPaths = orderedBranches.AsReadOnly();
            ViewIndex = viewIndex;
            DisplaySet = displaySet;
            HasFormulaValues = hasFormulaValues;
            OutputValues = outputValues == null ? null : new ReadOnlyDictionary<int, PanelPropertyValue?>(outputValues);
        }

        public PanelSnapshot Snapshot { get; }
        /// <summary>Positions in Snapshot.Rows, retaining each row's original tree address.</summary>
        public IReadOnlyList<int> RowPositions { get; }
        /// <summary>Finds a visible source position in this result's view order.</summary>
        public bool TryGetViewIndex(int position, out int index) => _viewIndices.TryGet(position, out index);
        public PanelStatistics Statistics { get; }
        public PanelDataWarnings Warnings { get; }
        /// <summary>Matching paths, including empty branches when no item filter is active.</summary>
        public IReadOnlyList<string> BranchPaths { get; }
        /// <summary>Whether a path, including a retained empty path, is present in this result.</summary>
        public bool ContainsBranchPath(string path) => _branchPaths.Contains(path);
        public PanelViewIndex ViewIndex { get; }
        public PanelDisplaySetResult? DisplaySet { get; }
        /// <summary>Matching rows include numbers or metrics to which a formula applies, including pending metrics.</summary>
        public bool HasFormulaValues { get; }
        public IReadOnlyDictionary<int, PanelPropertyValue?>? OutputValues { get; }
        /// <summary>Preview includes every set member, with a distinct tree-order slot.</summary>
        public bool TryGetPreviewIndex(int position, out int index)
        {
            if (DisplaySet != null)
            {
                index = position;
                return DisplaySet.MemberIndices.ContainsKey(position);
            }
            return TryGetViewIndex(position, out index);
        }
        public PanelSetOccurrences? SetOccurrencesAt(int position) =>
            DisplaySet != null && DisplaySet.Occurrences.TryGetValue(position, out var occurrences) ? occurrences : Snapshot.Rows[position].SetOccurrences;
    }
}
