using Macad.Occt;

namespace Tube.Cad
{
    internal static class PartitionCurveIdentity
    {
        private static bool Point(Pnt2d a, Pnt2d b) => a.X.Equals(b.X) && a.Y.Equals(b.Y);
        private static bool Axis(Ax2d a, Ax2d b) => Point(a.Location, b.Location) && a.Direction.X.Equals(b.Direction.X) && a.Direction.Y.Equals(b.Direction.Y);
        // Exact stored coefficients, not probes or a tolerance-based distance claim.
        // Only needed when native Copy caches an originally generated planar pcurve.
        internal static bool Same(Geom2d_Curve a, Geom2d_Curve b, int depth = 0)
        {
            if (depth > 16 || a.GetType() != b.GetType()) return false;
            if (a is Geom2d_Line la && b is Geom2d_Line lb) return Axis(la.Position(), lb.Position());
            if (a is Geom2d_Conic ca && b is Geom2d_Conic cb)
            {
                if (!Axis(ca.XAxis(), cb.XAxis()) || !Axis(ca.YAxis(), cb.YAxis())) return false;
                if (a is Geom2d_Circle ra && b is Geom2d_Circle rb) return ra.Radius().Equals(rb.Radius());
                if (a is Geom2d_Ellipse ea && b is Geom2d_Ellipse eb) return ea.MajorRadius().Equals(eb.MajorRadius()) && ea.MinorRadius().Equals(eb.MinorRadius());
                if (a is Geom2d_Hyperbola ha && b is Geom2d_Hyperbola hb) return ha.MajorRadius().Equals(hb.MajorRadius()) && ha.MinorRadius().Equals(hb.MinorRadius());
                if (a is Geom2d_Parabola pa && b is Geom2d_Parabola pb) return pa.Focal().Equals(pb.Focal());
                return false;
            }
            if (a is Geom2d_BezierCurve za && b is Geom2d_BezierCurve zb)
            {
                if (za.Degree() != zb.Degree() || za.NbPoles() != zb.NbPoles() || za.NbPoles() > 65536 || za.IsRational() != zb.IsRational()) return false;
                for (int i = 1; i <= za.NbPoles(); i++) if (!Point(za.Pole(i), zb.Pole(i)) || !za.Weight(i).Equals(zb.Weight(i))) return false;
                return true;
            }
            if (a is Geom2d_BSplineCurve sa && b is Geom2d_BSplineCurve sb)
            {
                if (sa.Degree() != sb.Degree() || sa.IsPeriodic() != sb.IsPeriodic() || sa.IsRational() != sb.IsRational()
                    || sa.NbPoles() != sb.NbPoles() || sa.NbKnots() != sb.NbKnots() || sa.NbPoles() > 65536 || sa.NbKnots() > 65536) return false;
                for (int i = 1; i <= sa.NbPoles(); i++) if (!Point(sa.Pole(i), sb.Pole(i)) || !sa.Weight(i).Equals(sb.Weight(i))) return false;
                for (int i = 1; i <= sa.NbKnots(); i++) if (!sa.Knot(i).Equals(sb.Knot(i)) || sa.Multiplicity(i) != sb.Multiplicity(i)) return false;
                return true;
            }
            if (a is Geom2d_TrimmedCurve ta && b is Geom2d_TrimmedCurve tb)
            {
                if (!ta.FirstParameter().Equals(tb.FirstParameter()) || !ta.LastParameter().Equals(tb.LastParameter())) return false;
                using (var aa = ta.BasisCurve()) using (var bb = tb.BasisCurve()) return Same(aa, bb, depth + 1);
            }
            return false; // No unproven fallback to finite point sampling.
        }
        internal static bool Same(ManagedPcurve a, ManagedPcurve b, int depth = 0)
        {
            if (a == null || b == null || depth > 16 || a.ClrType != b.ClrType) return false;
            if (a.Kind == ManagedPcurveKind.Line) return Axis(a.LinePosition, b.LinePosition);
            if (a.Kind == ManagedPcurveKind.Circle || a.Kind == ManagedPcurveKind.Ellipse
                || a.Kind == ManagedPcurveKind.Hyperbola || a.Kind == ManagedPcurveKind.Parabola
                || a.Kind == ManagedPcurveKind.OtherConic)
            {
                if (!Axis(a.ConicXAxis, b.ConicXAxis) || !Axis(a.ConicYAxis, b.ConicYAxis)) return false;
                if (a.Kind == ManagedPcurveKind.Circle) return a.MajorRadius.Equals(b.MajorRadius);
                if (a.Kind == ManagedPcurveKind.Ellipse || a.Kind == ManagedPcurveKind.Hyperbola)
                    return a.MajorRadius.Equals(b.MajorRadius) && a.MinorRadius.Equals(b.MinorRadius);
                if (a.Kind == ManagedPcurveKind.Parabola) return a.Focal.Equals(b.Focal);
                return false;
            }
            if (a.Kind == ManagedPcurveKind.Bezier)
            {
                if (a.Degree != b.Degree || a.RawPoleCount != b.RawPoleCount || a.RawPoleCount > 65536 || a.IsRational != b.IsRational
                    || a.RawPoles == null || b.RawPoles == null) return false;
                for (int i = 0; i < a.RawPoleCount; i++)
                    if (!Point(a.RawPoles[i], b.RawPoles[i]) || !a.RawWeights[i].Equals(b.RawWeights[i])) return false;
                return true;
            }
            if (a.Kind == ManagedPcurveKind.BSpline)
            {
                if (a.Degree != b.Degree || a.IsPeriodic != b.IsPeriodic || a.IsRational != b.IsRational
                    || a.RawPoleCount != b.RawPoleCount || a.RawKnotCount != b.RawKnotCount
                    || a.RawPoleCount > 65536 || a.RawKnotCount > 65536
                    || a.RawPoles == null || b.RawPoles == null || a.RawKnots == null || b.RawKnots == null) return false;
                for (int i = 0; i < a.RawPoleCount; i++)
                    if (!Point(a.RawPoles[i], b.RawPoles[i]) || !a.RawWeights[i].Equals(b.RawWeights[i])) return false;
                for (int i = 0; i < a.RawKnotCount; i++)
                    if (!a.RawKnots[i].Equals(b.RawKnots[i]) || a.RawMults[i] != b.RawMults[i]) return false;
                return true;
            }
            if (a.Kind == ManagedPcurveKind.Trimmed)
            {
                if (!a.WrapperFirst.Equals(b.WrapperFirst) || !a.WrapperLast.Equals(b.WrapperLast)) return false;
                return Same(a.Basis, b.Basis, depth + 1);
            }
            return false;
        }
    }
}
