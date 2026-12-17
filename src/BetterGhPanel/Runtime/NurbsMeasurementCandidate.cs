using System;
using BetterGhPanel.Core;
using Rhino;
using Rhino.Geometry;

namespace BetterGhPanel.Runtime
{
    // Reconstruct selected values without duplicating source geometry or metadata.
    // A managed type check cannot prove the native subclass or prevent external
    // concurrent mutation/disposal; those remain platform limitations.
    internal static class NurbsMeasurementCandidate
    {
        internal static PreparedMeasurement<PanelGeometryInfo>? PrepareCapturedCurve(NurbsCurve source, string units)
        {
            IDisposable? reservation = null;
            NurbsCurve? owned = null;
            try
            {
                if (source == null || source.GetType() != typeof(NurbsCurve) || !ValidContext(units) ||
                    !SafeGooInspection.CurveCandidatePreflight(source)) return null;
                int dimension = source.Dimension, order = source.Order, count = source.Points.Count, knotCount = source.Knots.Count;
                if (!NurbsCandidateLimits.Curve(dimension, order, count, knotCount, out int payload)) return null;
                reservation = NurbsCandidateLimits.TryReserve(payload, out var released);
                if (reservation == null)
                {
                    if (released != null) throw new MeasurementCapacityException(released);
                    return null;
                }
                bool rational = source.IsRational;
                var domain = source.Domain;
                if (!ValidDomain(domain)) return null;
                var knots = new double[knotCount];
                var points = new Point4d[count];
                for (int i = 0; i < knots.Length; i++)
                    if (!ValidNumber(knots[i] = source.Knots[i])) return null;
                for (int i = 0; i < points.Length; i++)
                {
                    // The Point4d GetPoint overload uses NonConstPointer on the
                    // source; the indexer uses ConstPointer in Rhino 8.36.
                    var cv = source.Points[i];
                    points[i] = new Point4d(cv.X, cv.Y, cv.Z, cv.Weight);
                    if (!ValidPoint(points[i]) || (dimension == 2 && !Same(points[i].Z, 0.0))) return null;
                }
                owned = new NurbsCurve(dimension, rational, order, count);
                for (int i = 0; i < knots.Length; i++) owned.Knots[i] = knots[i];
                for (int i = 0; i < points.Length; i++) if (!owned.Points.SetPoint(i, points[i])) return null;
                if (!owned.IsValid || owned.Dimension != dimension || owned.Order != order || owned.IsRational != rational ||
                    owned.Points.Count != count || owned.Knots.Count != knotCount || !SameDomain(owned.Domain, domain)) return null;

                // Read back every value from the exact worker copy and compare it
                // against the source capture before accepting it.
                for (int i = 0; i < knots.Length; i++)
                    if (!Same(owned.Knots[i], knots[i])) return null;
                for (int i = 0; i < points.Length; i++)
                {
                    var point = owned.Points[i];
                    if (!SamePoint(new Point4d(point.X, point.Y, point.Z, point.Weight), points[i])) return null;
                }
                var worker = owned;
                var resource = new OwnedMeasurementResource(worker, reservation);
                var prepared = new PreparedMeasurement<PanelGeometryInfo>(() => GeometryHints.Measure(worker, false, units), resource);
                owned = null; reservation = null;
                return prepared;
            }
            finally { try { owned?.Dispose(); } finally { try { reservation?.Dispose(); } finally { GC.KeepAlive(source); } } }
        }

        private static bool ValidContext(string units) => units != null && units.Length <= 128;
        private static bool ValidNumber(double value) => RhinoMath.IsValidDouble(value);
        private static bool ValidDomain(Interval domain) => ValidNumber(domain.T0) && ValidNumber(domain.T1) && domain.T0 < domain.T1;
        private static bool ValidPoint(Point4d point) => ValidNumber(point.X) && ValidNumber(point.Y) && ValidNumber(point.Z) &&
            ValidNumber(point.W) && point.W > 0;
        private static bool Same(double first, double second) => BitConverter.DoubleToInt64Bits(first) == BitConverter.DoubleToInt64Bits(second);
        private static bool SameDomain(Interval first, Interval second) => Same(first.T0, second.T0) && Same(first.T1, second.T1);
        private static bool SamePoint(Point4d first, Point4d second) => Same(first.X, second.X) && Same(first.Y, second.Y) &&
            Same(first.Z, second.Z) && Same(first.W, second.W);
    }
}
