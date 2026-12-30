using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Threading;

namespace BetterGhPanel.Core
{
    public static class PanelQueryEngine
    {
        public static bool HasItemFilter(PanelQueryOptions options) => PanelQueryScope.ItemFilter(options, new PanelSearchFilter(options));

        public static PanelQueryResult Execute(PanelSnapshot snapshot, PanelQueryOptions options,
            CancellationToken cancellationToken = default, IReadOnlyDictionary<int, PanelGeometryInfo>? measuredGeometry = null)
        {
            using var work = Start(snapshot, options, cancellationToken, measuredGeometry);
            return work.Complete();
        }

        // Live editors preview only searches that parse; a half-typed comparison or
        // regular expression keeps the previous view instead of flashing an error.
        public static bool IsValidSearch(PanelQueryOptions options)
        {
            if (options == null) return false;
            try
            {
                _ = new PanelSearchFilter(options);
                if (options.BranchPath != null) _ = NormalizeBranchPath(options.BranchPath);
                return true;
            }
            catch (ArgumentException) { return false; }
        }

        public static PanelQueryWork Start(PanelSnapshot snapshot, PanelQueryOptions options,
            CancellationToken cancellationToken = default, IReadOnlyDictionary<int, PanelGeometryInfo>? measuredGeometry = null)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (options == null) throw new ArgumentNullException(nameof(options));
            cancellationToken.ThrowIfCancellationRequested();
            // Capture options now, before either execution or handoff can be deferred.
            var query = options.Clone();
            if (query.ShowsDataListLength) query.GroupByPaired = false;
            query.PairedStatsByData &= query.BranchStats && !query.GroupByPaired;
            query.GroupByData = query.BranchStats && !query.GroupByPaired && (query.GroupByData || query.PairedStatsByData);
            // Legacy callers supply a single F source. New callers bind the three roles separately.
            if (query.GroupColumn == Guid.Empty && query.StatsColumn == Guid.Empty)
            {
                if (query.SearchColumn == Guid.Empty) query.ColumnSearchSource ??= query.PairedSource;
                if (query.PairedStatsByData)
                {
                    query.StatsSource = query.PairedSource;
                    query.StatsFormula = query.PairedFormula;
                }
            }
            return new PanelQueryWork(work => ExecuteSteps(snapshot, query, cancellationToken, measuredGeometry, work).GetEnumerator());
        }

        private static IEnumerable<PanelQueryResult?> ExecuteSteps(PanelSnapshot snapshot, PanelQueryOptions query,
            CancellationToken cancellationToken, IReadOnlyDictionary<int, PanelGeometryInfo>? measuredGeometry,
            PanelQueryWork work)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var search = new PanelSearchFilter(query);
            var scope = new PanelQueryScope(snapshot, query, search);
            bool unavailable = query.MissingAnalysisInput;
            var statBranches = query.BranchStats ? new Dictionary<string, PanelBranchStats>(StringComparer.Ordinal) : null;
            var pairedValues = query.PairedStatsByData || query.StatsColumn != Guid.Empty
                ? PanelBranchStats.ColumnOptions(query, query.StatsFormula) : null;
            var pairedStats = query.BranchStats && (query.GroupByPaired || query.GroupByData) ? new PanelPairedGroups(snapshot, query) : null;
            // When two other inputs supply the key and output, D still has a statistics cell in the table.
            var dataStats = query.BranchStats && pairedValues != null && !query.GroupByData && query.TableSource != null
                ? new Dictionary<string, PanelBranchStats>(StringComparer.Ordinal) : null;
            var statPaths = pairedStats == null ? null : new List<string>();
            var statGroups = pairedStats == null ? null : new Dictionary<string, PanelPairedGroups.Group>(StringComparer.Ordinal);
            var statGroupPositions = pairedStats == null ? null : new Dictionary<int, string>();
            var set = query.CreateSet && !query.BranchStats ? new PanelDisplaySet(snapshot, query) : null;
            // Grow with the work performed instead of allocating for a whole large
            // tree before the first opportunity to yield.
            var rowPositions = new List<int>();
            var outputValues = !query.BranchStats && query.OutputValues && query.DisplaysDataFilterValue && set == null ? new Dictionary<int, PanelPropertyValue?>() : null;
            bool sorting = !query.BranchStats && query.SortMode != PanelSortMode.SourceOrder && set?.IsBranchSet != true;
            // Column keys win over set keys, which win over the data's own values.
            var columnKeys = sorting && !query.SortPairedKey ? query.ColumnSortKeys : null;
            bool useSetKey = sorting && columnKeys == null && set != null && (!set.IsPaired || query.SortPairedKey);
            bool metricKeys = query.DisplaysDataFilterValue && ShowsMetric(query.SearchMode);
            var dataKeys = sorting && columnKeys == null && !useSetKey ? new List<SortKey>() : null;
            var branches = new HashSet<string>(StringComparer.Ordinal);
            var typeCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var branchCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var warnings = new PanelDataWarnings();
            var lengths = new Dictionary<int, int>();
            for (int i = 0; i < snapshot.Branches.Count; i++)
            {
                if (work.ShouldYield()) yield return null;
                CheckCancellation(i, cancellationToken);
                int length = snapshot.Branches[i].ItemCount;
                lengths.TryGetValue(length, out int frequency);
                lengths[length] = frequency + 1;
            }
            foreach (var entry in lengths)
            {
                if (work.ShouldYield()) yield return null;
                cancellationToken.ThrowIfCancellationRequested();
                if (snapshot.Branches.Count >= 4 && (long)entry.Value * 4 >= (long)snapshot.Branches.Count * 3 && entry.Value < snapshot.Branches.Count)
                { warnings.MajorityLength = entry.Key; warnings.OutlierBranches = snapshot.Branches.Count - entry.Value; }
            }

            // Empty branches remain visible when browsing the tree, but not in item-filter results.
            if (!unavailable && (!scope.HasItemFilter || query.BranchStats))
            {
                for (var i = 0; i < snapshot.Branches.Count; i++)
                {
                    if (work.ShouldYield()) yield return null;
                    CheckCancellation(i, cancellationToken);
                    var branch = snapshot.Branches[i];
                    if (scope.MatchesBranch(branch) && (set == null || set.IncludeBranch(branch.Path)))
                    {
                        branches.Add(branch.Path);
                        if (statBranches != null && pairedStats == null)
                        {
                            statBranches[branch.Path] = new PanelBranchStats(query.StatKinds);
                            dataStats?.Add(branch.Path, new PanelBranchStats(query.StatKinds));
                        }
                        branchCounts[branch.Path] = 0;
                    }
                }
            }

            var hasFormulaValues = false;
            // One regex match can take 100 ms, so the clock is read before each.
            bool slowRows = search.HasFilter && query.SearchMode == PanelSearchMode.Regex;
            for (var i = 0; i < snapshot.Rows.Count; i++)
            {
                if (work.ShouldYield(slowRows)) yield return null;
                CheckCancellation(i, cancellationToken);
                var row = snapshot.Rows[i];
                if (row.IsNull) warnings.NullCount++;
                else if (row.Validity == PanelValidity.VerifiedInvalid) warnings.InvalidCount++;
                else if (row.Validity == PanelValidity.Unverified) warnings.UnverifiedCount++;
                if (unavailable || !scope.MatchesRow(row, i)) continue;
                PanelGeometryInfo? measured = null;
                measuredGeometry?.TryGetValue(i, out measured);
                if (search.Condition != null)
                {
                    if (!search.Condition.Matches(snapshot, query, i, measured)) continue;
                }
                else if (query.SearchPaired)
                {
                    if (search.HasFilter && !MatchesPartner(query.ColumnSearchSource, i, search, snapshot.UnitConversion, cancellationToken)) continue;
                }
                else if (!search.Matches(row, snapshot.UnitConversion, measured, cancellationToken)) continue;
                if (set != null && !set.IncludeRow(i, measured)) continue;

                if (query.Formula != null && !hasFormulaValues && row.IsValid && !row.IsNull)
                {
                    hasFormulaValues = PanelFilterValue.TryFormulaInput(snapshot, row, query, measured, out _, out _);
                    var geometry = measured ?? row.GeometryInfo;
                    // Pending measurements cannot change whether a metric accepts a
                    // formula. Capture that fact here, never by scanning rows in paint.
                    if (!hasFormulaValues && geometry?.CanMeasure == true)
                        hasFormulaValues = query.DisplaysDataFilterValue
                            ? !PanelProperties.IsProperty(query.SearchMode) && PanelFilterValue.MatchesGeometry(query.SearchMode, geometry)
                            : geometry.MetricName.Length > 0;
                }

                if (statBranches != null)
                {
                    var group = pairedStats?.Add(i, measured);
                    string statPath = group?.Path ?? row.Path;
                    if (!statBranches.TryGetValue(statPath, out var stats))
                    {
                        statBranches.Add(statPath, stats = new PanelBranchStats(query.StatKinds));
                        dataStats?.Add(statPath, new PanelBranchStats(query.StatKinds));
                        if (group != null) { statPaths!.Add(statPath); statGroups!.Add(statPath, group); }
                    }
                    statGroupPositions?.Add(i, statPath);
                    dataStats?[statPath].Add(snapshot, row, i, query, measured);
                    if (pairedValues == null) stats.Add(snapshot, row, i, query, measured);
                    else if (query.StatsSource is PanelPairedQuerySource source && source.PositionAt(i) is int item)
                        // Min/Max always refer to D positions, even when the source is reordered.
                        stats.Add(source.Snapshot, source.Snapshot.Rows[item], i, pairedValues, source.GeometryAt(i), snapshot.UnitConversion);
                    else stats.MissingPartner();
                }
                rowPositions.Add(i);
                outputValues?.Add(i, PanelFilterValue.OutputValue(snapshot, row, query.SearchMode, measured,
                    query.DecimalPlaces, query.RoundUpFactor, query.Formula));
                dataKeys?.Add(metricKeys ? SortKey.Displayed(PanelDisplayedValue.Capture(snapshot, row, query, measured), i)
                    : SortKey.Row(row, measured, snapshot.UnitConversion, query, set?.IsPaired == true, i));
                branches.Add(row.Path);
                Increment(branchCounts, row.Path);
                if (set?.IsBranchSet == true) continue;
                var projected = set == null || query.GroupByPaired ? null : set.Values[i];
                Increment(typeCounts, projected == null ? row.TypeName : projected.IsNumeric ? "Number" : "Text");
            }

            if (work.ShouldYield()) yield return null;
            cancellationToken.ThrowIfCancellationRequested();
            var positions = rowPositions.ToArray();
            if (sorting)
            {
                // Data keys were taken during the scan; set and column keys are taken here.
                var keys = dataKeys?.ToArray() ?? new SortKey[positions.Length];
                for (int index = dataKeys == null ? 0 : keys.Length; index < keys.Length; index++)
                {
                    if (work.ShouldYield()) yield return null;
                    CheckCancellation(index, cancellationToken);
                    int position = positions[index];
                    if (columnKeys == null) { keys[index] = SortKey.Displayed(set!.Values[position], position); continue; }
                    if (set == null || set.IsPaired) { keys[index] = SortKey.Column(columnKeys.RowAt(position), position); continue; }
                    // A set row sorts by the same bounded member summary its cell shows.
                    var preview = new List<string>(4);
                    int count = 0, visits = 0;
                    bool hasPartner = false;
                    foreach (var row in columnKeys.GroupRows(snapshot, set.MembersAt(position)))
                    {
                        if (work.ShouldYield()) yield return null;
                        CheckCancellation(visits++, cancellationToken);
                        hasPartner |= row != null;
                        count++;
                        if (preview.Count < 4) preview.Add(row?.DisplayValue ?? "—");
                    }
                    keys[index] = SortKey.Column(hasPartner ? PanelTableText.Summary(preview, count) : null, position);
                }
                foreach (var step in SortBranches(positions, keys, snapshot.Rows, query.SortMode == PanelSortMode.ValueDescending, cancellationToken, work))
                    yield return step;
            }
            // Build the scroll index as part of the cooperative query, not in a
            // paint or gesture. The first row of the next retained non-empty
            // branch anchors each empty path without changing item numbering.
            var firstRows = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < positions.Length; index++)
            {
                if (work.ShouldYield()) yield return null;
                CheckCancellation(index, cancellationToken);
                string path = snapshot.Rows[positions[index]].Path;
                if (!firstRows.ContainsKey(path)) firstRows.Add(path, index);
            }
            var orderedBranches = new List<string>();
            var emptyPaths = new List<string>();
            var emptyOffsets = new List<int>();
            int previousOffset = 0;
            for (int index = 0; index <= snapshot.Branches.Count; index++)
            {
                if (work.ShouldYield()) yield return null;
                CheckCancellation(index, cancellationToken);
                int first = positions.Length;
                if (index < snapshot.Branches.Count)
                {
                    string path = snapshot.Branches[index].Path;
                    if (!branches.Contains(path)) continue;
                    orderedBranches.Add(path);
                    if (!firstRows.TryGetValue(path, out first)) { emptyPaths.Add(path); continue; }
                }
                // Actual tree rows are branch-ordered. Offsets never decrease, even
                // for a synthetic snapshot with interleaved branch records.
                if (emptyOffsets.Count < emptyPaths.Count) previousOffset = Math.Max(previousOffset, first);
                while (emptyOffsets.Count < emptyPaths.Count) emptyOffsets.Add(previousOffset);
            }
            var viewIndex = new PanelViewIndex(positions.Length, emptyOffsets, emptyPaths);
            if (set?.IsBranchSet == true)
            {
                // One displayed/output number per retained branch. Membership still
                // carries the source items for paired data, masks and selection.
                foreach (string path in branches)
                {
                    if (work.ShouldYield()) yield return null;
                    cancellationToken.ThrowIfCancellationRequested();
                    branchCounts[path] = 1;
                }
                if (branches.Count > 0) typeCounts.Add("Integer", branches.Count);
            }
            if (work.ShouldYield()) yield return null;
            cancellationToken.ThrowIfCancellationRequested();
            var statistics = new PanelStatistics(set?.IsBranchSet == true ? branches.Count : positions.Length, branches.Count,
                new ReadOnlyDictionary<string, int>(typeCounts), new ReadOnlyDictionary<string, int>(branchCounts));
            PanelDisplaySetResult? displaySet = null;
            if (set != null)
                foreach (var step in set.Complete(work, cancellationToken))
                    if (step == null) yield return null;
                    else displaySet = step;
            if (work.ShouldYield()) yield return null;
            cancellationToken.ThrowIfCancellationRequested();
            // Each source position holds its view index + 1; zero means outside the result.
            var viewIndices = new int[snapshot.Rows.Count];
            for (int index = 0; index < positions.Length; index++)
            {
                if (work.ShouldYield()) yield return null;
                CheckCancellation(index, cancellationToken);
                viewIndices[positions[index]] = index + 1;
            }
            cancellationToken.ThrowIfCancellationRequested();
            var result = new PanelQueryResult(snapshot, positions, viewIndices, statistics, orderedBranches, branches, viewIndex, displaySet, outputValues, warnings, hasFormulaValues);
            result.GroupColumn = query.GroupColumn;
            if (!query.BranchStats && query.TableSource?.Extras != null && displaySet == null && !(query.DisplaysDataFilterValue && query.SearchMode == PanelSearchMode.ListLength))
                foreach (var index in PanelTableIndex.Build(result, query.TableSource.Columns,
                    query.TableSource.Extras(result, rowPositions, !HasItemFilter(query)), work, cancellationToken))
                    if (index == null) yield return null;
                    else result.TableIndex = index;
            if (!query.BranchStats && query.TableSource != null && (displaySet != null || query.DisplaysDataFilterValue && query.SearchMode == PanelSearchMode.ListLength))
                foreach (var step in PanelTableSummaries.Build(result, rowPositions, query.TableSource, !HasItemFilter(query), work, cancellationToken))
                    if (step) yield return null;
            if (statBranches != null)
            {
                var sources = new HashSet<int>();
                foreach (var stats in statBranches.Values)
                {
                    // Completing a branch may sort all of its numbers for the median.
                    if (work.ShouldYield(beforeSlowStep: true)) yield return null;
                    cancellationToken.ThrowIfCancellationRequested();
                    stats.Complete(query, cancellationToken);
                    foreach (var kind in PanelBranchStats.Picks(query.StatKinds))
                        if (stats.Source(kind) >= 0) sources.Add(stats.Source(kind));
                }
                if (dataStats != null)
                {
                    foreach (var stats in dataStats.Values)
                    {
                        if (work.ShouldYield(beforeSlowStep: true)) yield return null;
                        cancellationToken.ThrowIfCancellationRequested();
                        stats.Complete(query, cancellationToken);
                    }
                    result.ColumnBranchStats.Add(Guid.Empty, dataStats);
                    result.ColumnStatHeaderSuffixes.Add(Guid.Empty, PanelBranchStats.CommonHeaderSuffix(dataStats.Values));
                }
                result.BranchStats = new ReadOnlyDictionary<string, PanelBranchStats>(statBranches);
                result.GroupedStatPaths = statPaths?.AsReadOnly();
                result.StatGroups = statGroups;
                result.ColumnStats = pairedValues != null;
                result.StatsColumn = query.StatsColumn;
                result.StatGroupByPosition = statGroupPositions;
                result.StatSources = sources;
                result.StatRows = new List<PanelStatKinds>(PanelBranchStats.Picks(query.StatKinds)).AsReadOnly();
                result.StatDecimals = query.DecimalPlaces;
                result.StatKinds = query.StatKinds;
                result.StatHeaderSuffix = PanelBranchStats.CommonHeaderSuffix(statBranches.Values);
            }
            yield return result;
        }

        private static bool MatchesPartner(PanelPairedQuerySource? source, int position, PanelSearchFilter search,
            PanelUnitConversion conversion, CancellationToken token)
        {
            var partner = source?.RowAt(position);
            if (source == null || partner == null) return false;
            if (search.IsBranchFilter)
                return source.Snapshot.BranchItemCounts.TryGetValue(partner.Path, out int count) && search.MatchesBranchCount(count);
            return search.Matches(partner, conversion, source.GeometryAt(position), token);
        }

        internal static IEnumerable<int> PairedGeometryCandidates(PanelSnapshot snapshot, PanelQueryOptions options,
            PanelPairedQuerySource source, CancellationToken token, bool? presentation = null)
        {
            var search = new PanelSearchFilter(options);
            bool grouping = presentation ?? (options.GroupByPaired || options.PairedStatsByData);
            if (!grouping && (!search.HasFilter || !search.IsGeometry && !search.UsesDisplayText)) yield break;
            var scope = new PanelQueryScope(snapshot, options, search);
            for (int position = 0; position < snapshot.Rows.Count; position++)
            {
                CheckCancellation(position, token);
                if (!scope.MatchesRow(snapshot.Rows[position], position) || source.PositionAt(position) is not int item) continue;
                if (search.CanMeasure(source.Snapshot.Rows[item], forPresentation: grouping)) yield return item;
            }
        }

        private static PanelQueryOptions DataMeasurementOptions(PanelQueryOptions options)
        {
            if (!options.SearchPaired) return options;
            var data = options.Clone();
            data.Search = string.Empty;
            data.SearchMode = PanelSearchMode.Text;
            data.DisplayFilterValue = false;
            return data;
        }

        public static bool RequiresGeometryMeasurements(PanelQueryOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            options = DataMeasurementOptions(options);
            if (UsesDisplayedText(options) || options.ConditionUses("D")) return true;
            if (PresentationNeedsGeometry(options)) return true;
            bool hasSearch = !(options.DisplayFilterValue && options.SearchMode >= PanelSearchMode.Value) && !string.IsNullOrWhiteSpace(options.Search);
            if (hasSearch && (options.SearchMode == PanelSearchMode.Length ||
                options.SearchMode == PanelSearchMode.Area || options.SearchMode == PanelSearchMode.Volume || PanelProperties.IsProperty(options.SearchMode))) return true;
            // Active scalar comparisons cannot return geometry or need geometry sort keys.
            return !options.BranchStats && !options.SortPairedKey && options.ColumnSortKeys == null && options.SortMode != PanelSortMode.SourceOrder &&
                (!hasSearch || options.SearchMode != PanelSearchMode.Value && options.SearchMode != PanelSearchMode.Text);
        }

        /// <summary>Whether row presentation can affect membership (including significant regex whitespace).</summary>
        public static bool UsesDisplayedText(PanelQueryOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            // Regex whitespace is significant, unlike the other search modes.
            if (options.SearchMode == PanelSearchMode.Regex) return !string.IsNullOrEmpty(options.Search);
            if (options.SearchMode == PanelSearchMode.Text)
                return !string.IsNullOrWhiteSpace(options.Search) && !PanelSearchFilter.IsNumericComparison(options.Search);
            return false;
        }

        /// <summary>Finds offscreen measurements needed by a query or display-text sort, after cheap tree filters.</summary>
        public static IReadOnlyList<int> GeometryCandidates(PanelSnapshot snapshot, PanelQueryOptions options,
            CancellationToken cancellationToken = default)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (options == null) throw new ArgumentNullException(nameof(options));
            cancellationToken.ThrowIfCancellationRequested();
            var query = DataMeasurementOptions(options.Clone());
            var filter = new PanelSearchFilter(query);
            var sorting = !query.BranchStats && !query.SortPairedKey && query.ColumnSortKeys == null && query.SortMode != PanelSortMode.SourceOrder;
            bool setGeometry = PresentationNeedsGeometry(query);
            if (!sorting && !setGeometry && (!filter.HasFilter || !filter.IsGeometry && !filter.UsesDisplayText)) return Array.Empty<int>();
            var scope = new PanelQueryScope(snapshot, query, filter);
            var candidates = new List<int>();
            for (int index = 0; index < snapshot.Rows.Count; index++)
            {
                CheckCancellation(index, cancellationToken);
                var row = snapshot.Rows[index];
                bool forSet = (!query.BranchStats || query.PairedStatsByData || query.GroupByData) && setGeometry && (!query.DisplayFilterValue || row.GeometryInfo != null && PanelFilterValue.MatchesGeometry(query.SearchMode, row.GeometryInfo));
                bool propertySummary = PanelProperties.IsProperty(query.SearchMode) && !query.DisplayFilterValue && (sorting || forSet);
                bool forQuery = (filter.HasFilter || sorting || forSet) && filter.CanMeasure(row, sorting || forSet, propertySummary);
                bool forStats = query.BranchStats && setGeometry && PanelBranchStats.NeedsMeasurement(row, query) && filter.CanMeasure(row, forSorting: true);
                if (!scope.MatchesRow(row, index) || !forQuery && !forStats) continue;
                candidates.Add(index);
            }
            cancellationToken.ThrowIfCancellationRequested();
            return candidates.AsReadOnly();
        }

        private static bool PresentationNeedsGeometry(PanelQueryOptions query)
        {
            // A hidden table can use D solely for row identity when another input supplies the statistics.
            if (query.BranchStats)
                return query.StatsColumn == Guid.Empty || query.GroupByData || query.PairedStatsByData || query.TableSource != null;
            return !query.GroupByPaired && (query.CreateSet || query.OutputValues && query.DisplayFilterValue) &&
                (!query.DisplayFilterValue || query.SearchMode >= PanelSearchMode.Length && query.SearchMode <= PanelSearchMode.Volume ||
                    PanelProperties.IsProperty(query.SearchMode));
        }

        /// <summary>Accepts a semicolon-separated path with or without braces. Blank means all branches.</summary>
        public static string? NormalizeBranchPath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            string text = path!.Trim();
            if (text.StartsWith("{", StringComparison.Ordinal) && text.EndsWith("}", StringComparison.Ordinal))
                text = text.Substring(1, text.Length - 2);
            var parts = text.Split(';');
            for (int index = 0; index < parts.Length; index++)
            {
                if (!int.TryParse(parts[index].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                    throw new ArgumentException("Enter a branch path such as 0;0;1 or {0;0;1}, using nonnegative integers separated by semicolons.");
                parts[index] = value.ToString(CultureInfo.InvariantCulture);
            }
            return "{" + string.Join(";", parts) + "}";
        }

        private static void Increment(Dictionary<string, int> counts, string key)
        {
            counts.TryGetValue(key, out var count);
            counts[key] = count + 1;
        }

        private static bool ShowsMetric(PanelSearchMode mode) => PanelProperties.IsProperty(mode) ||
            mode >= PanelSearchMode.Length && mode <= PanelSearchMode.Volume || mode >= PanelSearchMode.X && mode <= PanelSearchMode.Z;

        // One dense key per result row. Keys compare by Rank, Type and Kind, then by the
        // value (Text or Number, then Value), then by position. Only the value comparison
        // reverses for descending order, and the position makes the order total.
        private readonly struct SortKey
        {
            private SortKey(int id, int rank, double number = 0, string? text = null, string? type = null, int kind = 0, double value = 0)
            { Id = id; Rank = rank; Number = number; Text = text; Type = type; Kind = kind; Value = value; }
            internal int Id { get; }
            internal int Rank { get; }
            internal double Number { get; }
            internal string? Text { get; }
            internal string? Type { get; }
            internal int Kind { get; }
            internal double Value { get; }

            // Numbers first, then other rows by type; those with a measurement sort by it, so 9 precedes 10. Nulls last.
            internal static SortKey Row(PanelRow row, PanelGeometryInfo? measured, PanelUnitConversion conversion, PanelQueryOptions query, bool shownPrecision, int id)
            {
                if (row.IsNull) return new SortKey(id, 2);
                double scalar = row.IsValid && row.NumericValue.HasValue ? PanelValuePresentation.PresentedNumber(row, query.DecimalPlaces, query.RoundUpFactor, query.Formula) : double.NaN;
                bool compact = shownPrecision && query.DecimalPlaces == PanelUnits.AutomaticDecimals;
                if (!double.IsNaN(scalar) && !double.IsInfinity(scalar)) return new SortKey(id, 0, compact ? PanelNumber.GeneralValue(scalar, 12) : scalar);
                var geometry = row.IsValid ? measured ?? row.GeometryInfo : null;
                double value = geometry?.Value is double raw && raw >= 0 ? PanelUnits.Transform(PanelUnits.ConvertGeometry(raw, geometry.Power, geometry.Units, conversion), PanelUnitConversion.None, query.RoundUpFactor, query.DecimalPlaces, query.Formula) : double.NaN;
                if (double.IsNaN(value) || double.IsInfinity(value))
                    return new SortKey(id, 1, text: PanelValuePresentation.FormatDisplay(row, conversion, query.DecimalPlaces, measured, query.RoundUpFactor, query.Formula), type: row.TypeName, kind: 1);
                return new SortKey(id, 1, text: geometry!.MetricName, type: row.TypeName, value: compact ? PanelNumber.GeneralValue(value, 6) : value);
            }

            // Available before unavailable; within each, numbers before text.
            internal static SortKey Displayed(PanelDisplayedValue value, int id) => new SortKey(id,
                (value.Unavailable ? 2 : 0) + (value.SortNumber.HasValue ? 0 : 1), value.SortNumber ?? 0, value.SortNumber.HasValue ? null : value.Text);

            // Finite numbers first, then text; rows without a partner cell last.
            internal static SortKey Column(PanelRow? row, int id) => row == null || row.IsNull ? new SortKey(id, 2) :
                row.IsValid && row.NumericValue is double number && !double.IsNaN(number) && !double.IsInfinity(number)
                    ? new SortKey(id, 0, number) : new SortKey(id, 1, text: row.DisplayValue);
            internal static SortKey Column(string? summary, int id) => summary == null ? new SortKey(id, 2) : new SortKey(id, 1, text: summary);
        }

        private sealed class SortKeyComparer : IComparer<SortKey>
        {
            private readonly bool _descending;
            private readonly CancellationToken _token;
            private int _comparisons;
            internal SortKeyComparer(bool descending, CancellationToken token) { _descending = descending; _token = token; }
            public int Compare(SortKey left, SortKey right)
            {
                if ((_comparisons++ & 1023) == 0) _token.ThrowIfCancellationRequested();
                int order = left.Rank.CompareTo(right.Rank);
                if (order == 0) order = StringComparer.OrdinalIgnoreCase.Compare(left.Type, right.Type);
                if (order == 0) order = left.Kind.CompareTo(right.Kind);
                if (order != 0) return order;
                order = left.Text != null ? StringComparer.OrdinalIgnoreCase.Compare(left.Text, right.Text) : left.Number.CompareTo(right.Number);
                if (order == 0) order = left.Value.CompareTo(right.Value);
                if (order != 0) return _descending ? -order : order;
                return left.Id.CompareTo(right.Id);
            }
        }

        private static void CheckCancellation(int index, CancellationToken token)
        {
            if ((index & 255) == 0) token.ThrowIfCancellationRequested();
        }

        // A run with this many rows or characters can take longer than a UI budget to sort, and a sort cannot pause.
        private const int LongSortRun = 65536, LongNumericSortRun = 131072, LongSortText = 64 * LongSortRun;

        // Captured rows are contiguous per branch, so each run of one path sorts on its own and
        // branch order is kept; a synthetic snapshot with interleaved paths sorts within each run.
        // Array.Sort is unstable, but the keys' order is total.
        private static IEnumerable<PanelQueryResult?> SortBranches(int[] positions, SortKey[] keys, IReadOnlyList<PanelRow> rows,
            bool descending, CancellationToken token, PanelQueryWork work)
        {
            var comparer = new SortKeyComparer(descending, token);
            for (int start = 0, end; start < positions.Length; start = end)
            {
                if (work.ShouldYield()) yield return null;
                CheckCancellation(start, token);
                string path = rows[positions[start]].Path;
                bool numeric = keys[start].Rank == 0;
                long textLength = keys[start].Text?.Length ?? 0;
                for (end = start + 1; end < positions.Length && rows[positions[end]].Path == path; end++)
                {
                    if (work.ShouldYield()) yield return null;
                    CheckCancellation(end, token);
                    numeric &= keys[end].Rank == 0;
                    textLength += keys[end].Text?.Length ?? 0;
                }
                if (end - start < 2) continue;
                bool longRun = end - start >= (numeric ? LongNumericSortRun : LongSortRun) || textLength >= LongSortText;
                if (longRun ? work.ShouldYieldBeforeLongStep() : work.ShouldYield(beforeSlowStep: true)) yield return null;
                token.ThrowIfCancellationRequested();
                try { Array.Sort(keys, positions, start, end - start, comparer); }
                catch (InvalidOperationException error) when (error.InnerException is OperationCanceledException)
                { throw new OperationCanceledException(token); }
            }
            token.ThrowIfCancellationRequested();
        }
    }
}
