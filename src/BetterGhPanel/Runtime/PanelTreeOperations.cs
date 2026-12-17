using System.Collections.Generic;
using System.Linq;
using BetterGhPanel.Core;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;

namespace BetterGhPanel.Runtime
{
    // Structural copies own their paths and lists; typed values remain untouched.
    internal static class PanelTreeOperations
    {
        internal static GH_Structure<IGH_Goo> CopyStructure(GH_Structure<IGH_Goo> source)
        {
            var copy = new GH_Structure<IGH_Goo>();
            for (int b = 0; b < source.PathCount; b++)
            {
                var path = new GH_Path(source.Paths[b]);
                copy.EnsurePath(path);
                copy.AppendRange(source.Branches[b], path);
            }
            return copy;
        }

        internal static bool StructureStillMatches(GH_Structure<IGH_Goo>? source, GH_Structure<IGH_Goo>? captured)
        {
            try
            {
                if (source == null || captured == null || source.PathCount != captured.PathCount) return false;
                for (int b = 0; b < source.PathCount; b++)
                {
                    if (source.Paths[b].CompareTo(captured.Paths[b]) != 0 || source.Branches[b].Count != captured.Branches[b].Count) return false;
                    for (int i = 0; i < source.Branches[b].Count; i++)
                        if (!ReferenceEquals(source.Branches[b][i], captured.Branches[b][i])) return false;
                }
                return true;
            }
            catch (System.Exception) { return false; }
        }

        internal static GH_Structure<IGH_Goo> Filter(GH_Structure<IGH_Goo> source, PanelQueryResult query)
        {
            if (query.RowPositions.Count == source.DataCount && query.BranchPaths.Count == source.PathCount) return source;
            return FilterRows(source, new HashSet<int>(query.RowPositions), new HashSet<string>(query.BranchPaths));
        }

        // Selection emits only selected rows, in tree order rather than view or
        // selection order. It reads branch counts up to the last selected row.
        internal static GH_Structure<IGH_Goo> Select(GH_Structure<IGH_Goo> source, IReadOnlyList<int> positions)
        {
            var result = new GH_Structure<IGH_Goo>();
            var sorted = positions.Where(position => position >= 0).Distinct().ToArray();
            System.Array.Sort(sorted);
            int next = 0, start = 0;
            for (int b = 0; b < source.PathCount && next < sorted.Length; b++)
            {
                var items = source.Branches[b];
                int end = start + items.Count;
                if (sorted[next] < end)
                {
                    var branch = result.EnsurePath(new GH_Path(source.Paths[b]));
                    for (; next < sorted.Length && sorted[next] < end; next++) branch.Add(items[sorted[next] - start]);
                }
                start = end;
            }
            return result;
        }

        // Filter retains matching empty paths and traverses the tree in order.
        private static GH_Structure<IGH_Goo> FilterRows(GH_Structure<IGH_Goo> source, HashSet<int> positions, HashSet<string> paths)
        {
            var result = new GH_Structure<IGH_Goo>();
            int position = 0;
            for (int b = 0; b < source.PathCount; b++)
            {
                var path = new GH_Path(source.Paths[b]);
                var branch = paths.Contains(path.ToString()) ? result.EnsurePath(path) : null;
                foreach (var item in source.Branches[b])
                {
                    if (positions.Contains(position)) (branch ??= result.EnsurePath(path)).Add(item);
                    position++;
                }
            }
            return result;
        }

        internal static GH_Structure<IGH_Goo> ApplyWithSources(GH_Structure<IGH_Goo> source,
            int trimDepth, bool simplify, bool flatten, bool reverse, out IReadOnlyList<PanelSourceAddress> retainedSources, bool clean = false)
        {
            var retained = new List<PanelSourceAddress>(source.DataCount);
            if (trimDepth == 0 && !simplify && !flatten && !reverse)
            {
                var filtered = clean ? new GH_Structure<IGH_Goo>() : source;
                for (int b = 0; b < source.PathCount; b++)
                {
                    var branch = source.Branches[b];
                    if (branch.Count == 0) continue;
                    var path = source.Paths[b];
                    if (clean) filtered.EnsurePath(new GH_Path(path)).AddRange(branch);
                    var pathText = path.ToString();
                    for (int i = 0; i < branch.Count; i++)
                        retained.Add(new PanelSourceAddress(pathText, i));
                }
                retainedSources = retained.AsReadOnly();
                return filtered;
            }
            // Transform positions so typed input and original addresses stay aligned.
            // Create set belongs to the displayed-value query, after filters and units.
            var markers = new GH_Structure<IGH_Goo>();
            var inputs = new List<(IGH_Goo Item, PanelSourceAddress Address)>(source.DataCount);
            for (int b = 0; b < source.PathCount; b++)
            {
                if (clean && source.Branches[b].Count == 0) continue;
                var path = new GH_Path(source.Paths[b]);
                var pathText = path.ToString();
                var positions = markers.EnsurePath(path);
                positions.Capacity = source.Branches[b].Count;
                for (int i = 0; i < source.Branches[b].Count; i++)
                {
                    positions.Add(new GH_Integer(inputs.Count));
                    inputs.Add((source.Branches[b][i], new PanelSourceAddress(pathText, i)));
                }
            }
            if (markers.PathCount > 0 || !clean)
                markers = Transform(markers, trimDepth, simplify, flatten, reverse);
            foreach (var branch in markers.Branches)
                for (int i = 0; i < branch.Count; i++)
                {
                    var (item, address) = inputs[((GH_Integer)branch[i]).Value];
                    branch[i] = item;
                    retained.Add(address);
                }
            retainedSources = retained.AsReadOnly();
            return markers;
        }
        private static GH_Structure<IGH_Goo> Transform(GH_Structure<IGH_Goo> source,
            int trimDepth, bool simplify, bool flatten, bool reverse)
        {
            if (trimDepth == 0 && !simplify && !flatten && !reverse) return source;
            var result = source;
            // Trim creates its own structure; in-place tools need a copy first.
            if (simplify || trimDepth == 0)
            {
                result = CopyStructure(source);
                if (simplify) result.Simplify(GH_SimplificationMode.CollapseAllOverlaps);
            }
            if (trimDepth > 0)
            {
                var trimmed = new GH_Structure<IGH_Goo>();
                for (int b = 0; b < result.PathCount; b++)
                {
                    var indices = result.Paths[b].Indices;
                    var path = trimDepth >= indices.Length ? new GH_Path(0) :
                        new GH_Path(indices.Take(indices.Length - trimDepth).ToArray());
                    trimmed.EnsurePath(path);
                    trimmed.AppendRange(result.Branches[b], path);
                }
                result = trimmed;
            }
            if (flatten) result.Flatten(new GH_Path(0));
            if (reverse) result.Reverse();
            return result;
        }

    }
}
