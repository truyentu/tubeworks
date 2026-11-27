using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    internal enum ManagedSurfaceKind : byte
    {
        Plane,
        Cylinder,
        Torus,
        LinearExtrusion,
        BezierSurface,
        BSplineSurface,
        Unsupported
    }

    /// <summary>
    /// Immutable pure-C# surface descriptor extracted inside CadSession.Run. Holds zero OCCT handles.
    /// </summary>
    internal sealed class ManagedSurface
    {
        internal readonly Type ClrType;
        internal readonly ManagedSurfaceKind Kind;
        internal readonly Ax3 Position;
        internal readonly double Radius;
        internal readonly double MajorRadius;
        internal readonly double MinorRadius;
        internal readonly Dir ExtrusionDirection;
        internal readonly ManagedCurve3d ExtrusionBasis;
        internal readonly ControlNet SplineNet;
        internal readonly string SplineNetError;

        private ManagedSurface(
            Type clrType,
            ManagedSurfaceKind kind,
            Ax3 position = default,
            double radius = 0,
            double majorRadius = 0,
            double minorRadius = 0,
            Dir extrusionDirection = default,
            ManagedCurve3d extrusionBasis = null,
            ControlNet splineNet = null,
            string splineNetError = null)
        {
            ClrType = clrType;
            Kind = kind;
            Position = position;
            Radius = radius;
            MajorRadius = majorRadius;
            MinorRadius = minorRadius;
            ExtrusionDirection = extrusionDirection;
            ExtrusionBasis = extrusionBasis;
            SplineNet = splineNet;
            SplineNetError = splineNetError;
        }

        internal ControlNet RequireControlNet() =>
            SplineNet ?? throw new BoundUnavailable(SplineNetError ?? ("Unsupported spline surface representation: " + ClrType?.Name));

        internal static ManagedSurface Capture(Geom_Surface surface)
        {
            if (surface == null) return null;
            var clrType = surface.GetType();
            if (surface is Geom_Plane plane)
                return new ManagedSurface(clrType, ManagedSurfaceKind.Plane, position: plane.Position());
            if (surface is Geom_CylindricalSurface cyl)
                return new ManagedSurface(clrType, ManagedSurfaceKind.Cylinder, position: cyl.Position(), radius: cyl.Radius());
            if (surface is Geom_ToroidalSurface torus)
                return new ManagedSurface(clrType, ManagedSurfaceKind.Torus, position: torus.Position(), majorRadius: torus.MajorRadius(), minorRadius: torus.MinorRadius());
            if (surface is Geom_SurfaceOfLinearExtrusion ext)
            {
                using var basis = ext.BasisCurve();
                return new ManagedSurface(
                    clrType,
                    ManagedSurfaceKind.LinearExtrusion,
                    extrusionDirection: ext.Direction(),
                    extrusionBasis: ManagedCurve3d.Capture(basis));
            }
            if (surface is Geom_BezierSurface || surface is Geom_BSplineSurface)
            {
                var sKind = surface is Geom_BezierSurface ? ManagedSurfaceKind.BezierSurface : ManagedSurfaceKind.BSplineSurface;
                try
                {
                    var net = ControlNet.Surface(surface);
                    return new ManagedSurface(clrType, sKind, splineNet: net);
                }
                catch (BoundUnavailable e)
                {
                    return new ManagedSurface(clrType, sKind, splineNetError: e.Message);
                }
            }
            return new ManagedSurface(
                clrType,
                ManagedSurfaceKind.Unsupported,
                splineNetError: "Unsupported spline surface representation: " + clrType.Name);
        }
    }

    internal enum ManagedCurve3dKind : byte
    {
        Trimmed,
        Line,
        Circle,
        Ellipse,
        OtherConic,
        Bezier,
        BSpline,
        Unsupported,
        MaxDepthExceeded
    }

    /// <summary>
    /// Immutable pure-C# 3D curve descriptor extracted inside CadSession.Run. Holds zero OCCT handles.
    /// </summary>
    internal sealed class ManagedCurve3d
    {
        internal readonly Type ClrType;
        internal readonly ManagedCurve3dKind Kind;
        internal readonly double WrapperFirst;
        internal readonly double WrapperLast;
        internal readonly ManagedCurve3d Basis;
        internal readonly Ax1 LinePosition;
        internal readonly Ax2 ConicPosition;
        internal readonly double MajorRadius;
        internal readonly double MinorRadius;
        internal readonly ControlNet SplineNet;
        internal readonly string SplineNetError;

        private ManagedCurve3d(
            Type clrType,
            ManagedCurve3dKind kind,
            double wrapperFirst = 0,
            double wrapperLast = 0,
            ManagedCurve3d basis = null,
            Ax1 linePosition = default,
            Ax2 conicPosition = default,
            double majorRadius = 0,
            double minorRadius = 0,
            ControlNet splineNet = null,
            string splineNetError = null)
        {
            ClrType = clrType;
            Kind = kind;
            WrapperFirst = wrapperFirst;
            WrapperLast = wrapperLast;
            Basis = basis;
            LinePosition = linePosition;
            ConicPosition = conicPosition;
            MajorRadius = majorRadius;
            MinorRadius = minorRadius;
            SplineNet = splineNet;
            SplineNetError = splineNetError;
        }

        internal ControlNet RequireControlNet() =>
            SplineNet ?? throw new BoundUnavailable(SplineNetError ?? ("Unsupported3Dcurve representation: " + ClrType?.Name));

        internal static ManagedCurve3d Capture(Geom_Curve curve, int depth = 0)
        {
            if (curve == null) return null;
            var clrType = curve.GetType();
            if (depth > 20)
                return new ManagedCurve3d(clrType, ManagedCurve3dKind.MaxDepthExceeded);
            if (curve is Geom_TrimmedCurve trimmed)
            {
                using var basis = trimmed.BasisCurve();
                return new ManagedCurve3d(
                    clrType,
                    ManagedCurve3dKind.Trimmed,
                    wrapperFirst: trimmed.FirstParameter(),
                    wrapperLast: trimmed.LastParameter(),
                    basis: Capture(basis, depth + 1));
            }
            if (curve is Geom_Line line)
                return new ManagedCurve3d(clrType, ManagedCurve3dKind.Line, linePosition: line.Position());
            if (curve is Geom_Circle circle)
                return new ManagedCurve3d(clrType, ManagedCurve3dKind.Circle, conicPosition: circle.Position(), majorRadius: circle.Radius(), minorRadius: circle.Radius());
            if (curve is Geom_Ellipse ellipse)
                return new ManagedCurve3d(clrType, ManagedCurve3dKind.Ellipse, conicPosition: ellipse.Position(), majorRadius: ellipse.MajorRadius(), minorRadius: ellipse.MinorRadius());
            if (curve is Geom_Conic conic)
                return new ManagedCurve3d(clrType, ManagedCurve3dKind.OtherConic, conicPosition: conic.Position());
            if (curve is Geom_BezierCurve || curve is Geom_BSplineCurve)
            {
                var cKind = curve is Geom_BezierCurve ? ManagedCurve3dKind.Bezier : ManagedCurve3dKind.BSpline;
                try
                {
                    var net = ControlNet.Curve(curve);
                    return new ManagedCurve3d(clrType, cKind, splineNet: net);
                }
                catch (BoundUnavailable e)
                {
                    return new ManagedCurve3d(clrType, cKind, splineNetError: e.Message);
                }
            }
            return new ManagedCurve3d(
                clrType,
                ManagedCurve3dKind.Unsupported,
                splineNetError: "Unsupported3Dcurve representation: " + clrType.Name);
        }
    }

    internal enum ManagedPcurveKind : byte
    {
        Trimmed,
        Line,
        Circle,
        Ellipse,
        Hyperbola,
        Parabola,
        OtherConic,
        Bezier,
        BSpline,
        Unsupported,
        MaxDepthExceeded
    }

    /// <summary>
    /// Immutable pure-C# 2D parametric curve descriptor extracted inside CadSession.Run.
    /// Precomputes ControlNet and FlatKnots once for Bezier/BSpline curves and holds zero OCCT handles.
    /// </summary>
    internal sealed class ManagedPcurve
    {
        internal readonly Type ClrType;
        internal readonly ManagedPcurveKind Kind;
        internal readonly double WrapperFirst;
        internal readonly double WrapperLast;
        internal readonly ManagedPcurve Basis;
        internal readonly Ax2d LinePosition;
        internal readonly Ax2d ConicXAxis;
        internal readonly Ax2d ConicYAxis;
        internal readonly double MajorRadius;
        internal readonly double MinorRadius;
        internal readonly double Focal;
        internal readonly int Degree;
        internal readonly bool IsRational;
        internal readonly bool IsPeriodic;
        internal readonly int RawPoleCount;
        internal readonly int RawKnotCount;
        internal readonly double FirstKnot;
        internal readonly double LastKnot;
        internal readonly Pnt2d[] RawPoles;
        internal readonly double[] RawWeights;
        internal readonly double[] RawKnots;
        internal readonly int[] RawMults;
        internal readonly ControlNet SplineNet;
        internal readonly double[] FlatKnots;
        internal readonly string SplineNetError;

        private ManagedPcurve(
            Type clrType,
            ManagedPcurveKind kind,
            double wrapperFirst = 0,
            double wrapperLast = 0,
            ManagedPcurve basis = null,
            Ax2d linePosition = default,
            Ax2d conicXAxis = default,
            Ax2d conicYAxis = default,
            double majorRadius = 0,
            double minorRadius = 0,
            double focal = 0,
            int degree = 0,
            bool isRational = false,
            bool isPeriodic = false,
            int rawPoleCount = 0,
            int rawKnotCount = 0,
            double firstKnot = 0,
            double lastKnot = 0,
            Pnt2d[] rawPoles = null,
            double[] rawWeights = null,
            double[] rawKnots = null,
            int[] rawMults = null,
            ControlNet splineNet = null,
            string splineNetError = null)
        {
            ClrType = clrType;
            Kind = kind;
            WrapperFirst = wrapperFirst;
            WrapperLast = wrapperLast;
            Basis = basis;
            LinePosition = linePosition;
            ConicXAxis = conicXAxis;
            ConicYAxis = conicYAxis;
            MajorRadius = majorRadius;
            MinorRadius = minorRadius;
            Focal = focal;
            Degree = degree;
            IsRational = isRational;
            IsPeriodic = isPeriodic;
            RawPoleCount = rawPoleCount;
            RawKnotCount = rawKnotCount;
            FirstKnot = firstKnot;
            LastKnot = lastKnot;
            RawPoles = rawPoles;
            RawWeights = rawWeights;
            RawKnots = rawKnots;
            RawMults = rawMults;
            SplineNet = splineNet;
            FlatKnots = splineNet?.CachedUFlatKnots;
            SplineNetError = splineNetError;
        }

        internal ControlNet RequireControlNet() =>
            SplineNet ?? throw new BoundUnavailable(SplineNetError ?? "Unsupported scalar pcurve control net.");

        internal static ManagedPcurve Capture(Geom2d_Curve curve, int depth = 0)
        {
            if (curve == null) return null;
            var clrType = curve.GetType();
            if (depth > 20)
                return new ManagedPcurve(clrType, ManagedPcurveKind.MaxDepthExceeded);

            if (curve is Geom2d_TrimmedCurve trimmed)
            {
                using var basis = trimmed.BasisCurve();
                return new ManagedPcurve(
                    clrType,
                    ManagedPcurveKind.Trimmed,
                    wrapperFirst: trimmed.FirstParameter(),
                    wrapperLast: trimmed.LastParameter(),
                    basis: Capture(basis, depth + 1));
            }
            if (curve is Geom2d_Line line)
                return new ManagedPcurve(clrType, ManagedPcurveKind.Line, linePosition: line.Position());
            if (curve is Geom2d_Circle circle)
                return new ManagedPcurve(clrType, ManagedPcurveKind.Circle, conicXAxis: circle.XAxis(), conicYAxis: circle.YAxis(), majorRadius: circle.Radius(), minorRadius: circle.Radius());
            if (curve is Geom2d_Ellipse ellipse)
                return new ManagedPcurve(clrType, ManagedPcurveKind.Ellipse, conicXAxis: ellipse.XAxis(), conicYAxis: ellipse.YAxis(), majorRadius: ellipse.MajorRadius(), minorRadius: ellipse.MinorRadius());
            if (curve is Geom2d_Hyperbola hyperbola)
                return new ManagedPcurve(clrType, ManagedPcurveKind.Hyperbola, conicXAxis: hyperbola.XAxis(), conicYAxis: hyperbola.YAxis(), majorRadius: hyperbola.MajorRadius(), minorRadius: hyperbola.MinorRadius());
            if (curve is Geom2d_Parabola parabola)
                return new ManagedPcurve(clrType, ManagedPcurveKind.Parabola, conicXAxis: parabola.XAxis(), conicYAxis: parabola.YAxis(), focal: parabola.Focal());
            if (curve is Geom2d_Conic conic)
                return new ManagedPcurve(clrType, ManagedPcurveKind.OtherConic, conicXAxis: conic.XAxis(), conicYAxis: conic.YAxis());

            if (curve is Geom2d_BezierCurve bz)
            {
                int nbPoles = bz.NbPoles();
                int deg = bz.Degree();
                bool rat = bz.IsRational();
                Pnt2d[] poles = null;
                double[] weights = null;
                ControlNet net = null;
                string netErr = null;

                if (nbPoles >= 1 && nbPoles <= 65536)
                {
                    poles = new Pnt2d[nbPoles];
                    weights = new double[nbPoles];
                    net = new ControlNet
                    {
                        Poles = new Pnt[nbPoles, 1],
                        Weights = new double[nbPoles, 1],
                        UDegree = deg,
                        URational = rat,
                        U0 = 0,
                        U1 = 1
                    };
                    for (int i = 0; i < nbPoles; i++)
                    {
                        var p = bz.Pole(i + 1);
                        double w = bz.Weight(i + 1);
                        poles[i] = p;
                        weights[i] = w;
                        net.Poles[i, 0] = new Pnt(p.X, p.Y, 0);
                        net.Weights[i, 0] = w;
                    }
                    net.PrecomputeFlatKnotsIfValid();
                }
                else
                {
                    netErr = "Control net exceeds65536poles.";
                }

                return new ManagedPcurve(
                    clrType,
                    ManagedPcurveKind.Bezier,
                    degree: deg,
                    isRational: rat,
                    rawPoleCount: nbPoles,
                    firstKnot: 0,
                    lastKnot: 1,
                    rawPoles: poles,
                    rawWeights: weights,
                    splineNet: net,
                    splineNetError: netErr);
            }

            if (curve is Geom2d_BSplineCurve bs)
            {
                int nbPoles = bs.NbPoles();
                int nbKnots = bs.NbKnots();
                int deg = bs.Degree();
                bool rat = bs.IsRational();
                bool periodic = bs.IsPeriodic();
                double firstK = nbKnots >= 1 ? bs.Knot(bs.FirstUKnotIndex()) : 0;
                double lastK = nbKnots >= 1 ? bs.Knot(bs.LastUKnotIndex()) : 0;

                Pnt2d[] poles = null;
                double[] weights = null;
                double[] knots = null;
                int[] mults = null;
                ControlNet net = null;
                string netErr = null;

                if (nbPoles >= 1 && nbPoles <= 65536)
                {
                    poles = new Pnt2d[nbPoles];
                    weights = new double[nbPoles];
                    for (int i = 0; i < nbPoles; i++)
                    {
                        poles[i] = bs.Pole(i + 1);
                        weights[i] = bs.Weight(i + 1);
                    }
                }
                if (nbKnots >= 1 && nbKnots <= 65536)
                {
                    knots = new double[nbKnots];
                    mults = new int[nbKnots];
                    for (int i = 0; i < nbKnots; i++)
                    {
                        knots[i] = bs.Knot(i + 1);
                        mults[i] = bs.Multiplicity(i + 1);
                    }
                }

                if (periodic)
                {
                    netErr = "Periodic scalar pcurve basis not audited.";
                }
                else if (poles == null)
                {
                    netErr = "Control net exceeds65536poles.";
                }
                else if (knots == null || nbKnots < 2)
                {
                    netErr = "Invalid/oversized knot vector.";
                }
                else
                {
                    net = new ControlNet
                    {
                        Poles = new Pnt[nbPoles, 1],
                        Weights = new double[nbPoles, 1],
                        UDegree = deg,
                        URational = rat,
                        UKnots = knots,
                        UMults = mults,
                        U0 = firstK,
                        U1 = lastK
                    };
                    for (int i = 0; i < nbPoles; i++)
                    {
                        net.Poles[i, 0] = new Pnt(poles[i].X, poles[i].Y, 0);
                        net.Weights[i, 0] = weights[i];
                    }
                    net.PrecomputeFlatKnotsIfValid();
                }

                return new ManagedPcurve(
                    clrType,
                    ManagedPcurveKind.BSpline,
                    degree: deg,
                    isRational: rat,
                    isPeriodic: periodic,
                    rawPoleCount: nbPoles,
                    rawKnotCount: nbKnots,
                    firstKnot: firstK,
                    lastKnot: lastK,
                    rawPoles: poles,
                    rawWeights: weights,
                    rawKnots: knots,
                    rawMults: mults,
                    splineNet: net,
                    splineNetError: netErr);
            }

            return new ManagedPcurve(
                clrType,
                ManagedPcurveKind.Unsupported,
                splineNetError: "Unsupported scalar pcurve control net.");
        }
    }

    internal readonly struct ExactUvEndpointOutcome
    {
        internal readonly byte State; // 0 = NotPrecomputed, 1 = Valid, 2 = Failed
        internal readonly ExactUv Value;
        internal readonly string ErrorMessage;

        private ExactUvEndpointOutcome(byte state, ExactUv value, string error)
        {
            State = state;
            Value = value;
            ErrorMessage = error;
        }

        internal static ExactUvEndpointOutcome Capture(ManagedPcurve curve, double parameter)
        {
            try
            {
                return new ExactUvEndpointOutcome(1, ExactUvEndpoint.Evaluate(curve, parameter), null);
            }
            catch (BoundUnavailable e)
            {
                return new ExactUvEndpointOutcome(2, default, e.Message);
            }
        }
    }

    internal sealed class ManagedTrimEdge
    {
        internal readonly ManagedPcurve Curve;
        internal readonly double First;
        internal readonly double Last;
        internal readonly TopAbs_Orientation EdgeOrientation;
        internal readonly bool ProjectionAudited;
        internal readonly bool ProjectionStored;
        internal readonly UvEnclosure Box;

        internal readonly bool Has3dMetadata;
        internal readonly bool IsDegenerated;
        internal readonly bool IsClosedOnFace;
        internal readonly bool HasValidEndpointCoverage;
        internal readonly bool EdgeLocationIsIdentity;
        internal readonly ManagedCurve3d Curve3d;
        internal readonly double Curve3dFirst;
        internal readonly double Curve3dLast;
        internal readonly bool HasFirstVertex;
        internal readonly bool FirstVertexIdentityLocation;
        internal readonly Pnt FirstVertexPnt;
        internal readonly bool HasLastVertex;
        internal readonly bool LastVertexIdentityLocation;
        internal readonly Pnt LastVertexPnt;

        internal readonly ExactUvEndpointOutcome PrecomputedExactFirst;
        internal readonly ExactUvEndpointOutcome PrecomputedExactLast;

        internal ManagedTrimEdge(
            ManagedPcurve curve,
            double first,
            double last,
            TopAbs_Orientation edgeOrientation,
            bool projectionAudited,
            bool projectionStored,
            UvEnclosure box,
            bool has3dMetadata = false,
            bool isDegenerated = false,
            bool isClosedOnFace = false,
            bool hasValidEndpointCoverage = false,
            bool edgeLocationIsIdentity = false,
            ManagedCurve3d curve3d = null,
            double curve3dFirst = 0,
            double curve3dLast = 0,
            bool hasFirstVertex = false,
            bool firstVertexIdentityLocation = false,
            Pnt firstVertexPnt = default,
            bool hasLastVertex = false,
            bool lastVertexIdentityLocation = false,
            Pnt lastVertexPnt = default,
            ExactUvEndpointOutcome precomputedExactFirst = default,
            ExactUvEndpointOutcome precomputedExactLast = default)
        {
            Curve = curve;
            First = first;
            Last = last;
            EdgeOrientation = edgeOrientation;
            ProjectionAudited = projectionAudited;
            ProjectionStored = projectionStored;
            Box = box;
            Has3dMetadata = has3dMetadata;
            IsDegenerated = isDegenerated;
            IsClosedOnFace = isClosedOnFace;
            HasValidEndpointCoverage = hasValidEndpointCoverage;
            EdgeLocationIsIdentity = edgeLocationIsIdentity;
            Curve3d = curve3d;
            Curve3dFirst = curve3dFirst;
            Curve3dLast = curve3dLast;
            HasFirstVertex = hasFirstVertex;
            FirstVertexIdentityLocation = firstVertexIdentityLocation;
            FirstVertexPnt = firstVertexPnt;
            HasLastVertex = hasLastVertex;
            LastVertexIdentityLocation = lastVertexIdentityLocation;
            LastVertexPnt = lastVertexPnt;
            PrecomputedExactFirst = precomputedExactFirst;
            PrecomputedExactLast = precomputedExactLast;
        }

        internal void RequireEndpointCoverage()
        {
            if (!HasValidEndpointCoverage)
                throw new BoundUnavailable("Trim span stored-vertex coverage supports only two endpoint occurrences; interior or unexplained vertices require a separate bound.");
        }

        internal ExactUv EvaluateExactEndpoint(double parameter)
        {
            if (parameter.Equals(First) && PrecomputedExactFirst.State != 0)
            {
                if (PrecomputedExactFirst.State == 1) return PrecomputedExactFirst.Value;
                throw new BoundUnavailable(PrecomputedExactFirst.ErrorMessage);
            }
            if (parameter.Equals(Last) && PrecomputedExactLast.State != 0)
            {
                if (PrecomputedExactLast.State == 1) return PrecomputedExactLast.Value;
                throw new BoundUnavailable(PrecomputedExactLast.ErrorMessage);
            }
            return ExactUvEndpoint.Evaluate(Curve, parameter);
        }

        internal static bool CheckEndpointCoverage(TopoDS_Edge edge, TopoDS_Vertex first, TopoDS_Vertex last)
        {
            var children = PartitionTopology.Children(edge);
            try
            {
                return !(children.Count != 2 || first == null || last == null || first.IsNull() || last.IsNull()
                    || children.Any(v => v.ShapeType() != TopAbs_ShapeEnum.VERTEX
                        || v.Orientation() != TopAbs_Orientation.FORWARD && v.Orientation() != TopAbs_Orientation.REVERSED
                        || !v.IsSame(first) && !v.IsSame(last)));
            }
            finally
            {
                PartitionTopology.Dispose(children);
            }
        }
    }

    internal sealed class ManagedTrimLoop
    {
        internal readonly bool Outer;
        internal readonly TopAbs_Orientation Orientation;
        internal readonly ManagedTrimEdge[] Edges;

        internal ManagedTrimLoop(bool outer, TopAbs_Orientation orientation, ManagedTrimEdge[] edges)
        {
            Outer = outer;
            Orientation = orientation;
            Edges = edges;
        }
    }

    /// <summary>
    /// Immutable pure-C# counterpart of FaceTrims. Holds zero OCCT handles.
    /// </summary>
    internal sealed class ManagedFaceTrims
    {
        internal readonly ManagedTrimLoop[] Loops;
        internal readonly ManagedTrimEdge[] AllEdges;
        internal readonly UvEnclosure Box;

        internal ManagedFaceTrims(ManagedTrimLoop[] loops, ManagedTrimEdge[] allEdges, UvEnclosure box)
        {
            Loops = loops;
            AllEdges = allEdges;
            Box = box;
        }

        /// <summary>
        /// Lightweight 2D-only snapshot from an existing FaceTrims (used by DirectionalBounds Phase 1).
        /// </summary>
        internal static ManagedFaceTrims FromFaceTrims2d(FaceTrims trims)
        {
            var loops = new ManagedTrimLoop[trims.Loops.Count];
            var allEdges = new List<ManagedTrimEdge>();
            for (int l = 0; l < trims.Loops.Count; l++)
            {
                var srcLoop = trims.Loops[l];
                var dstEdges = new ManagedTrimEdge[srcLoop.Edges.Count];
                for (int e = 0; e < srcLoop.Edges.Count; e++)
                {
                    var se = srcLoop.Edges[e];
                    var me = new ManagedTrimEdge(
                        ManagedPcurve.Capture(se.Curve),
                        se.First,
                        se.Last,
                        se.Edge != null ? se.Edge.Orientation() : TopAbs_Orientation.FORWARD,
                        se.ProjectionAudited,
                        se.ProjectionStored,
                        se.Box);
                    dstEdges[e] = me;
                    allEdges.Add(me);
                }
                loops[l] = new ManagedTrimLoop(srcLoop.Outer, srcLoop.Orientation, dstEdges);
            }
            return new ManagedFaceTrims(loops, allEdges.ToArray(), trims.Box);
        }

        internal List<(ManagedTrimEdge a, ManagedTrimEdge b)> Match(ManagedFaceTrims other)
        {
            var result = new List<(ManagedTrimEdge a, ManagedTrimEdge b)>();
            var used = new HashSet<int>();
            foreach (var loop in Loops)
            {
                var matches = new List<(int i, List<(ManagedTrimEdge a, ManagedTrimEdge b)> pairs)>();
                for (int i = 0; i < other.Loops.Length; i++)
                {
                    if (used.Contains(i)) continue;
                    var target = other.Loops[i];
                    if (loop.Outer != target.Outer || loop.Orientation != target.Orientation || loop.Edges.Length != target.Edges.Length)
                        continue;
                    var pairs = new List<(ManagedTrimEdge a, ManagedTrimEdge b)>();
                    var seen = new HashSet<int>();
                    bool valid = true;
                    foreach (var edge in loop.Edges)
                    {
                        if (!edge.ProjectionAudited) { valid = false; break; }
                        int hit = -1;
                        int hitCount = 0;
                        for (int j = 0; j < target.Edges.Length; j++)
                        {
                            if (seen.Contains(j)) continue;
                            var cand = target.Edges[j];
                            if (cand.ProjectionAudited
                                && edge.EdgeOrientation == cand.EdgeOrientation
                                && edge.First.Equals(cand.First)
                                && edge.Last.Equals(cand.Last)
                                && PartitionCurveIdentity.Same(edge.Curve, cand.Curve))
                            {
                                hit = j;
                                hitCount++;
                            }
                        }
                        if (hitCount != 1) { valid = false; break; }
                        seen.Add(hit);
                        pairs.Add((edge, target.Edges[hit]));
                    }
                    if (valid) matches.Add((i, pairs));
                }
                if (matches.Count != 1)
                    throw new BoundUnavailable("Oriented pcurve coefficients/ranges, generated projection or unique loop pairing unresolved.");
                used.Add(matches[0].i);
                result.AddRange(matches[0].pairs);
            }
            if (used.Count != other.Loops.Length)
                throw new BoundUnavailable("Uncovered target trim loop.");
            return result;
        }

        internal bool UnitRectangle()
        {
            if (Loops.Length != 1 || Loops[0].Edges.Length != 4) return false;
            var sides = new HashSet<string>();
            foreach (var e in Loops[0].Edges)
            {
                if (!e.ProjectionAudited || e.Curve.Kind != ManagedPcurveKind.Line || !e.First.Equals(0.0) || !e.Last.Equals(1.0))
                    return false;
                var a = e.Curve.LinePosition;
                var p = a.Location;
                var d = a.Direction;
                if (d.X.Equals(1.0) && d.Y.Equals(0.0) && p.X.Equals(0.0) && (p.Y.Equals(0.0) || p.Y.Equals(1.0))) sides.Add("v" + p.Y);
                else if (d.X.Equals(0.0) && d.Y.Equals(1.0) && p.Y.Equals(0.0) && (p.X.Equals(0.0) || p.X.Equals(1.0))) sides.Add("u" + p.X);
                else return false;
            }
            return sides.Count == 4;
        }
    }

    internal sealed class ManagedExplorerStep
    {
        internal readonly int[] MatchingChildIndices;
        internal readonly int[] MatchingTrimEdgeIndices;
        internal readonly ManagedTrimEdge Edge;
        internal readonly string EdgeCaptureError;
        internal readonly int OrientedFirstVertexId;
        internal readonly int OrientedLastVertexId;
        internal readonly bool OrientedLastVertexIdentityLoc;
        internal readonly Pnt OrientedLastVertexPnt;

        internal ManagedExplorerStep(
            int[] matchingChildIndices,
            int[] matchingTrimEdgeIndices,
            ManagedTrimEdge edge,
            int orientedFirstVertexId,
            int orientedLastVertexId,
            bool orientedLastVertexIdentityLoc,
            Pnt orientedLastVertexPnt,
            string edgeCaptureError = null)
        {
            MatchingChildIndices = matchingChildIndices;
            MatchingTrimEdgeIndices = matchingTrimEdgeIndices;
            Edge = edge;
            EdgeCaptureError = edgeCaptureError;
            OrientedFirstVertexId = orientedFirstVertexId;
            OrientedLastVertexId = orientedLastVertexId;
            OrientedLastVertexIdentityLoc = orientedLastVertexIdentityLoc;
            OrientedLastVertexPnt = orientedLastVertexPnt;
        }

        internal ManagedTrimEdge RequireEdge() =>
            Edge ?? throw new BoundUnavailable(EdgeCaptureError ?? "Closure audit requires a stored finite positive pcurve range.");
    }

    internal sealed class ManagedWireSnapshot
    {
        internal readonly bool IsWireShape;
        internal readonly bool IsOuter;
        internal readonly TopAbs_Orientation Orientation;
        internal readonly int ChildrenCount;
        internal readonly ManagedExplorerStep[] Steps;

        internal ManagedWireSnapshot(
            bool isWireShape,
            bool isOuter = false,
            TopAbs_Orientation orientation = TopAbs_Orientation.FORWARD,
            int childrenCount = 0,
            ManagedExplorerStep[] steps = null)
        {
            IsWireShape = isWireShape;
            IsOuter = isOuter;
            Orientation = orientation;
            ChildrenCount = childrenCount;
            Steps = steps ?? Array.Empty<ManagedExplorerStep>();
        }
    }

    /// <summary>
    /// Complete, immutable, zero-handle C# snapshot of a TopoDS_Face for parallel BoundedFaceComparer,
    /// TrimClosureAudit, TrimReferenceCycles, TrimReferenceBounds, and TrimHomotopyBounds evaluation.
    /// </summary>
    internal sealed class ManagedFaceSnapshot
    {
        internal readonly bool IsExactValid;
        internal readonly TopAbs_Orientation Orientation;
        internal readonly bool HasIdentitySurface;
        internal readonly ManagedSurface Surface;
        internal readonly ManagedFaceTrims Trims;
        internal readonly string TrimsError;
        internal readonly int RawWireCount;
        internal readonly int UniqueOuterWireCount;
        internal readonly ManagedWireSnapshot[] Wires;

        private ManagedFaceSnapshot(
            bool isExactValid,
            TopAbs_Orientation orientation,
            bool hasIdentitySurface,
            ManagedSurface surface,
            ManagedFaceTrims trims,
            string trimsError,
            int rawWireCount,
            int uniqueOuterWireCount,
            ManagedWireSnapshot[] wires)
        {
            IsExactValid = isExactValid;
            Orientation = orientation;
            HasIdentitySurface = hasIdentitySurface;
            Surface = surface;
            Trims = trims;
            TrimsError = trimsError;
            RawWireCount = rawWireCount;
            UniqueOuterWireCount = uniqueOuterWireCount;
            Wires = wires ?? Array.Empty<ManagedWireSnapshot>();
        }

        internal ManagedFaceTrims RequireTrims() =>
            Trims ?? throw new BoundUnavailable(TrimsError ?? "Unsupported face children/complexity.");

        internal static ManagedFaceSnapshot Capture(
            TopoDS_Shape faceShape,
            bool runExactValidityCheck = true,
            bool precomputeExactEndpoints = false)
        {
            using var face = faceShape.ToFace();
            return Capture(face, runExactValidityCheck, precomputeExactEndpoints);
        }

        internal static ManagedFaceSnapshot Capture(
            TopoDS_Face face,
            bool runExactValidityCheck = true,
            bool precomputeExactEndpoints = false)
        {
            if (face == null) throw new ArgumentNullException(nameof(face));

            bool isExactValid = true;
            if (runExactValidityCheck)
            {
                using var analyzer = new BRepCheck_Analyzer(face, true, false, true);
                isExactValid = analyzer.IsValid();
            }

            var orientation = face.Orientation();
            if (runExactValidityCheck && !isExactValid)
            {
                return new ManagedFaceSnapshot(
                    isExactValid: false,
                    orientation: orientation,
                    hasIdentitySurface: false,
                    surface: null,
                    trims: null,
                    trimsError: null,
                    rawWireCount: 0,
                    uniqueOuterWireCount: 0,
                    wires: Array.Empty<ManagedWireSnapshot>());
            }

            using var surfLoc = new TopLoc_Location();
            using var surface = BRep_Tool.Surface(face, surfLoc);
            if (surface == null || !surfLoc.IsIdentity())
            {
                return new ManagedFaceSnapshot(
                    isExactValid: isExactValid,
                    orientation: orientation,
                    hasIdentitySurface: false,
                    surface: null,
                    trims: null,
                    trimsError: "Nonidentity native support placement/absent surface: exact location-chain arithmetic not implemented.",
                    rawWireCount: 0,
                    uniqueOuterWireCount: 0,
                    wires: Array.Empty<ManagedWireSnapshot>());
            }

            var managedSurface = ManagedSurface.Capture(surface);
            var rawWires = PartitionTopology.Children(face);
            var rawTrimEdges = new List<TopoDS_Edge>();

            try
            {
                using var outer = BRepTools.OuterWire(face);
                int rawWireCount = rawWires.Count;
                int uniqueOuterCount = 0;
                for (int w = 0; w < rawWires.Count; w++)
                {
                    if (outer != null && !outer.IsNull() && rawWires[w].IsSame(outer))
                        uniqueOuterCount++;
                }

                // Cache shared 3D edge metadata per unique unoriented TopoDS_Edge on this face
                using var edge3dMap = new TopTools_IndexedMapOfShape();
                var edge3dCache = new List<SharedEdge3dData>();

                SharedEdge3dData GetOrCaptureEdge3d(TopoDS_Edge e)
                {
                    int idx = edge3dMap.Add(e);
                    if (idx <= edge3dCache.Count)
                        return edge3dCache[idx - 1];

                    bool isDeg = BRep_Tool.Degenerated(e);
                    bool isClosed = BRep_Tool.IsClosed(e, face);

                    using var firstV = TopExp.FirstVertex(e, false);
                    using var lastV = TopExp.LastVertex(e, false);
                    bool epCoverage = ManagedTrimEdge.CheckEndpointCoverage(e, firstV, lastV);

                    bool hasFirstV = firstV != null && !firstV.IsNull();
                    bool firstVIdLoc = false;
                    Pnt firstVPnt = default;
                    if (hasFirstV)
                    {
                        using var fl = firstV.Location();
                        firstVIdLoc = fl.IsIdentity();
                        if (firstVIdLoc) firstVPnt = BRep_Tool.Pnt(firstV);
                    }

                    bool hasLastV = lastV != null && !lastV.IsNull();
                    bool lastVIdLoc = false;
                    Pnt lastVPnt = default;
                    if (hasLastV)
                    {
                        using var ll = lastV.Location();
                        lastVIdLoc = ll.IsIdentity();
                        if (lastVIdLoc) lastVPnt = BRep_Tool.Pnt(lastV);
                    }

                    double f3 = 0, l3 = 0;
                    bool edgeIdLoc = false;
                    ManagedCurve3d managedC3 = null;
                    if (!isDeg)
                    {
                        using var eloc = new TopLoc_Location();
                        using var c3 = BRep_Tool.Curve(e, eloc, ref f3, ref l3);
                        edgeIdLoc = eloc.IsIdentity();
                        if (c3 != null && edgeIdLoc)
                            managedC3 = ManagedCurve3d.Capture(c3);
                    }
                    else
                    {
                        using var eloc = e.Location();
                        edgeIdLoc = eloc.IsIdentity();
                    }

                    var data = new SharedEdge3dData
                    {
                        IsDegenerated = isDeg,
                        IsClosedOnFace = isClosed,
                        HasValidEndpointCoverage = epCoverage,
                        EdgeLocationIsIdentity = edgeIdLoc,
                        Curve3d = managedC3,
                        Curve3dFirst = f3,
                        Curve3dLast = l3,
                        HasFirstVertex = hasFirstV,
                        FirstVertexIdentityLocation = firstVIdLoc,
                        FirstVertexPnt = firstVPnt,
                        HasLastVertex = hasLastV,
                        LastVertexIdentityLocation = lastVIdLoc,
                        LastVertexPnt = lastVPnt
                    };
                    edge3dCache.Add(data);
                    return data;
                }

                ManagedTrimEdge CaptureFullTrimEdge(TopoDS_Edge edge, bool requireBox)
                {
                    double first = 0, last = 0;
                    bool stored = false;
                    using var pcurve = BRep_Tool.CurveOnSurface(edge, face, ref first, ref last, ref stored);
                    bool audited = stored || (pcurve != null && ExactPlanarProjection.Audit(surface, pcurve, edge));
                    UvEnclosure box = default;
                    if (requireBox)
                        box = RepresentationBounds.Pcurve(pcurve, first, last);

                    var mp = ManagedPcurve.Capture(pcurve);
                    var e3d = GetOrCaptureEdge3d(edge);

                    ExactUvEndpointOutcome exactFirst = default;
                    ExactUvEndpointOutcome exactLast = default;
                    if (precomputeExactEndpoints && mp != null && double.IsFinite(first) && double.IsFinite(last) && first < last)
                    {
                        exactFirst = ExactUvEndpointOutcome.Capture(mp, first);
                        exactLast = ExactUvEndpointOutcome.Capture(mp, last);
                    }

                    return new ManagedTrimEdge(
                        mp,
                        first,
                        last,
                        edge.Orientation(),
                        audited,
                        stored,
                        box,
                        has3dMetadata: true,
                        isDegenerated: e3d.IsDegenerated,
                        isClosedOnFace: e3d.IsClosedOnFace,
                        hasValidEndpointCoverage: e3d.HasValidEndpointCoverage,
                        edgeLocationIsIdentity: e3d.EdgeLocationIsIdentity,
                        curve3d: e3d.Curve3d,
                        curve3dFirst: e3d.Curve3dFirst,
                        curve3dLast: e3d.Curve3dLast,
                        hasFirstVertex: e3d.HasFirstVertex,
                        firstVertexIdentityLocation: e3d.FirstVertexIdentityLocation,
                        firstVertexPnt: e3d.FirstVertexPnt,
                        hasLastVertex: e3d.HasLastVertex,
                        lastVertexIdentityLocation: e3d.LastVertexIdentityLocation,
                        lastVertexPnt: e3d.LastVertexPnt,
                        precomputedExactFirst: exactFirst,
                        precomputedExactLast: exactLast);
                }

                // 1. Capture ManagedFaceTrims (matching new FaceTrims(face, surface) semantics exactly)
                ManagedFaceTrims managedTrims = null;
                string trimsError = null;
                try
                {
                    var loops = new List<ManagedTrimLoop>();
                    var allEdges = new List<ManagedTrimEdge>();
                    UvEnclosure faceBox = default;
                    int count = 0;

                    foreach (var wireItem in rawWires)
                    {
                        if (wireItem.ShapeType() != TopAbs_ShapeEnum.WIRE || loops.Count >= 4096)
                            throw new BoundUnavailable("Unsupported face children/complexity.");
                        bool isOuter = outer != null && !outer.IsNull() && wireItem.IsSame(outer);
                        var loopOri = wireItem.Orientation();
                        var wireEdges = PartitionTopology.Children(wireItem);
                        var loopEdges = new List<ManagedTrimEdge>(wireEdges.Count);
                        try
                        {
                            foreach (var shape in wireEdges)
                            {
                                if (++count > 65536 || shape.ShapeType() != TopAbs_ShapeEnum.EDGE)
                                    throw new BoundUnavailable("Unsupported trim children/complexity.");
                                var te = shape.ToEdge();
                                rawTrimEdges.Add(te);
                                var me = CaptureFullTrimEdge(te, requireBox: true);
                                loopEdges.Add(me);
                                allEdges.Add(me);
                                faceBox = count == 1 ? me.Box : UvEnclosure.Hull(faceBox, me.Box);
                            }
                        }
                        finally
                        {
                            PartitionTopology.Dispose(wireEdges);
                        }
                        if (loopEdges.Count == 0)
                            throw new BoundUnavailable("Empty trim loop.");
                        loops.Add(new ManagedTrimLoop(isOuter, loopOri, loopEdges.ToArray()));
                    }
                    if (loops.Count == 0 || loops.Count(l => l.Outer) != 1)
                        throw new BoundUnavailable("No unique outer trim loop.");

                    managedTrims = new ManagedFaceTrims(loops.ToArray(), allEdges.ToArray(), faceBox);
                }
                catch (BoundUnavailable e)
                {
                    trimsError = e.Message;
                    foreach (var te in rawTrimEdges) te.Dispose();
                    rawTrimEdges.Clear();
                }

                // 2. Capture ordered wire explorer snapshots once per wire for Closure / ReferenceCycles / ReferenceBounds / Homotopy
                ManagedWireSnapshot[] wireSnapshots = Array.Empty<ManagedWireSnapshot>();
                if (rawWireCount > 0 && rawWireCount <= 4096)
                {
                    using var vertexSameMap = new TopTools_IndexedMapOfShape();
                    wireSnapshots = new ManagedWireSnapshot[rawWireCount];
                    for (int w = 0; w < rawWireCount; w++)
                    {
                        var item = rawWires[w];
                        if (item.ShapeType() != TopAbs_ShapeEnum.WIRE)
                        {
                            wireSnapshots[w] = new ManagedWireSnapshot(isWireShape: false);
                            continue;
                        }

                        bool isOuter = outer != null && !outer.IsNull() && item.IsSame(outer);
                        using var wire = item.ToWire();
                        var children = PartitionTopology.Children(wire);
                        try
                        {
                            if (children.Count == 0 || children.Count > 4096)
                            {
                                wireSnapshots[w] = new ManagedWireSnapshot(
                                    isWireShape: true,
                                    isOuter: isOuter,
                                    orientation: wire.Orientation(),
                                    childrenCount: children.Count,
                                    steps: Array.Empty<ManagedExplorerStep>());
                                continue;
                            }

                            var steps = new List<ManagedExplorerStep>(children.Count);
                            using (var explorer = new BRepTools_WireExplorer(wire, face))
                            {
                                int guardLimit = children.Count + 1;
                                for (int stepIdx = 0; explorer.More() && stepIdx < guardLimit; explorer.Next(), stepIdx++)
                                {
                                    using var expEdge = explorer.Current();
                                    var childHits = new List<int>(1);
                                    for (int ci = 0; ci < children.Count; ci++)
                                    {
                                        if (expEdge.IsEqual(children[ci]))
                                            childHits.Add(ci);
                                    }

                                    var trimHits = new List<int>(1);
                                    if (managedTrims != null)
                                    {
                                        for (int ti = 0; ti < rawTrimEdges.Count; ti++)
                                        {
                                            if (rawTrimEdges[ti].IsEqual(expEdge))
                                                trimHits.Add(ti);
                                        }
                                    }

                                    ManagedTrimEdge stepManagedEdge = null;
                                    string stepEdgeErr = null;
                                    if (trimHits.Count == 1)
                                    {
                                        stepManagedEdge = managedTrims.AllEdges[trimHits[0]];
                                    }
                                    else
                                    {
                                        try { stepManagedEdge = CaptureFullTrimEdge(expEdge, requireBox: false); }
                                        catch (BoundUnavailable e) { stepEdgeErr = e.Message; }
                                    }

                                    using var vFirst = TopExp.FirstVertex(expEdge, true);
                                    using var vLast = TopExp.LastVertex(expEdge, true);
                                    int firstId = (vFirst == null || vFirst.IsNull()) ? -1 : vertexSameMap.Add(vFirst);
                                    int lastId = (vLast == null || vLast.IsNull()) ? -1 : vertexSameMap.Add(vLast);
                                    bool lastIdLoc = false;
                                    Pnt lastPnt = default;
                                    if (lastId > 0)
                                    {
                                        using var lvl = vLast.Location();
                                        lastIdLoc = lvl.IsIdentity();
                                        if (lastIdLoc) lastPnt = BRep_Tool.Pnt(vLast);
                                    }

                                    steps.Add(new ManagedExplorerStep(
                                        childHits.ToArray(),
                                        trimHits.ToArray(),
                                        stepManagedEdge,
                                        firstId,
                                        lastId,
                                        lastIdLoc,
                                        lastPnt,
                                        stepEdgeErr));
                                }
                            }

                            wireSnapshots[w] = new ManagedWireSnapshot(
                                isWireShape: true,
                                isOuter: isOuter,
                                orientation: wire.Orientation(),
                                childrenCount: children.Count,
                                steps: steps.ToArray());
                        }
                        finally
                        {
                            PartitionTopology.Dispose(children);
                        }
                    }
                }

                return new ManagedFaceSnapshot(
                    isExactValid: isExactValid,
                    orientation: orientation,
                    hasIdentitySurface: true,
                    surface: managedSurface,
                    trims: managedTrims,
                    trimsError: trimsError,
                    rawWireCount: rawWireCount,
                    uniqueOuterWireCount: uniqueOuterCount,
                    wires: wireSnapshots);
            }
            finally
            {
                foreach (var te in rawTrimEdges) te.Dispose();
                PartitionTopology.Dispose(rawWires);
            }
        }

        private struct SharedEdge3dData
        {
            public bool IsDegenerated;
            public bool IsClosedOnFace;
            public bool HasValidEndpointCoverage;
            public bool EdgeLocationIsIdentity;
            public ManagedCurve3d Curve3d;
            public double Curve3dFirst;
            public double Curve3dLast;
            public bool HasFirstVertex;
            public bool FirstVertexIdentityLocation;
            public Pnt FirstVertexPnt;
            public bool HasLastVertex;
            public bool LastVertexIdentityLocation;
            public Pnt LastVertexPnt;
        }
    }

    /// <summary>
    /// Immutable pure-C# descriptor for one face pair in P11H / P20 closed-reference homotopy verification.
    /// </summary>
    internal sealed class ManagedHomotopyPair
    {
        internal readonly int FaceIndex;
        internal readonly string Region;
        internal readonly ManagedFaceSnapshot Source;
        internal readonly ManagedFaceSnapshot Output;
        internal readonly StationedTransform Transform;

        internal ManagedHomotopyPair(
            int faceIndex,
            string region,
            ManagedFaceSnapshot source,
            ManagedFaceSnapshot output,
            StationedTransform transform)
        {
            FaceIndex = faceIndex;
            Region = region;
            Source = source;
            Output = output;
            Transform = transform;
        }

        internal static ManagedHomotopyPair Capture(
            int faceIndex,
            string region,
            TopoDS_Face source,
            TopoDS_Face output,
            StationedTransform transform) =>
            new ManagedHomotopyPair(
                faceIndex,
                region,
                ManagedFaceSnapshot.Capture(source, runExactValidityCheck: false, precomputeExactEndpoints: true),
                ManagedFaceSnapshot.Capture(output, runExactValidityCheck: false, precomputeExactEndpoints: true),
                transform);
    }
}
