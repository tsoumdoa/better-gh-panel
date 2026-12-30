namespace BetterGhPanel.Core
{
    // View changes and downstream membership deliberately use different comparisons.
    // Compare normalized options here; the session owns their normalization.
    internal static class PanelQueryPolicy
    {
        internal static bool SameQuery(PanelQueryOptions left, PanelQueryOptions right) =>
            SameFilterSettings(left, right) && left.SortMode == right.SortMode && left.SortColumn == right.SortColumn &&
            ReferenceEquals(left.ColumnSortKeys, right.ColumnSortKeys) && ReferenceEquals(left.TableSource, right.TableSource) &&
            left.DecimalPlaces == right.DecimalPlaces;

        internal static bool SameOutputFilter(PanelQueryOptions left, PanelQueryOptions right) =>
            SameFilterSettings(left, right) &&
            left.DecimalPlaces == right.DecimalPlaces;

        // While a query is pending or has failed, an unfiltered tree may pass through.
        internal static bool HasOutputFilter(PanelQueryOptions options) =>
            options.BranchStats || options.CreateSet || options.OutputValues && options.DisplaysDataFilterValue ||
            (!options.DisplayFilterValue && (options.SearchMode == PanelSearchMode.Regex
                ? !string.IsNullOrEmpty(options.Search) : !string.IsNullOrWhiteSpace(options.Search))) ||
            options.TypeName != null || options.OnlyInvalid || !string.IsNullOrWhiteSpace(options.BranchPath);

        // These counts describe input before filtering, including rows that may no
        // longer be visible in the result or its projected set statistics.
        internal static string InputDiagnostic(PanelSnapshot snapshot, PanelQueryOptions options)
        {
            if (!HasOutputFilter(options) || snapshot.UnverifiedCount == 0 && snapshot.UnavailableTypeIdentityCount == 0)
                return string.Empty;
            string identity = snapshot.UnavailableTypeIdentityCount == 1 ? "type identity" : "type identities";
            return System.FormattableString.Invariant($"Input: {snapshot.UnverifiedCount:N0} unverified · {snapshot.UnavailableTypeIdentityCount:N0} {identity} unavailable. Active filters may omit some values.");
        }

        private static bool SameFilterSettings(PanelQueryOptions left, PanelQueryOptions right) =>
            left.Formula?.Text == right.Formula?.Text && left.RoundUpFactor == right.RoundUpFactor && left.Search == right.Search && left.SearchMode == right.SearchMode && left.TypeName == right.TypeName &&
            left.SearchColumn == right.SearchColumn && left.SearchPaired == right.SearchPaired && left.BranchPath == right.BranchPath && left.BranchPrefix == right.BranchPrefix &&
            left.OnlyInvalid == right.OnlyInvalid && left.DisplayFilterValue == right.DisplayFilterValue &&
            left.BranchStats == right.BranchStats && left.StatKinds == right.StatKinds && left.CreateSet == right.CreateSet &&
            left.GroupByData == right.GroupByData && left.GroupColumn == right.GroupColumn && left.StatsColumn == right.StatsColumn &&
            left.TypeColumn == right.TypeColumn && left.PathColumn == right.PathColumn &&
            left.PairedStatsByData == right.PairedStatsByData && left.GroupByPaired == right.GroupByPaired && left.OutputValues == right.OutputValues;
    }
}
