# P11 API map

Checked against release headers in `debug_output/environment/official-sources/`
and OCCT V7_9_1 sources in [research](research-p11-continuous-bounds.md).

| API | Use / limit |
| --- | --- |
| BRep_Tool.Surface(face,location), Curve(edge,location,ref first,ref last) | Read original native coefficients; nonidentity placements unsupported initially, never silently flatten with unbounded native arithmetic |
| BRep_Tool.CurveOnSurface(edge,face,ref first,ref last,ref stored) | Read oriented pcurve including seam side; exact supported coefficients and ranges establish UV correspondence |
| BRepTools.OuterWire(face), TopoDS_Iterator | Establish loop membership/orientation, not merely edge counts |
| Geom_ElementarySurface.Position | Plane/cylinder origin and x/y/z axes used in analytic coefficient bounds |
| Geom_BezierSurface / Geom_BSplineSurface | Read degrees, rational flags, poles, weights, knots/multiplicities, periodicity; positive equal bases inside natural domain; audited clamped nonperiodic continuation uses signed interval basis and positive denominator proof |
| Geom_Line/Circle/Ellipse and Bezier/BSplineCurve | Explicit3Dtrim coefficients and matched parameter ranges; unsupported conics stay Unverified |
| Geom2d equivalents | Exact pcurve identity; conservative entire-curve UV enclosures |
| BRepCheck_Analyzer / PartitionTopology.RequireClosedSolid | Mandatory actual topology checks; validity is not a metric distance bound |
| BRepExtrema_DistShapeShape | P07A observation only; never supplies P11 proven L/U |
| Math.BitIncrement/BitDecrement, Math.Sqrt | Expand each finite basic arithmetic result to adjacent binary64 values; conservative norm upper/lower; IEEE nearest/subnormal runtime assumption checked by arithmetic oracles |
| TopExp.FirstVertex/LastVertex, BRep_Tool.Pnt | Compare actual endpoint vertex points separately; a valid edge may have nonzero vertex/curve discrepancy within native tolerance |
| System.Numerics.BigInteger | Exact dyadic coefficient equality for supported generated planar line projections; no tolerance-based projection claim |

Public reports have explicit lower/nullable upper, basis, region/reason and verdict.
Region bounds assume caller-established pairing; GeometryVerifier obtains pairing
from P10 history and keeps other mandatory metrics explicit. No native handle is
returned in immutable reports. No writer/STEP/native policy change is introduced.

Native `BSplCLib::LocateParameter`, `BSplSLib::PrepareEval/HomogeneousD0` are
implementation evidence only, not called as an interval solver. The managed
continuation recurrence bounds entire first/last exterior parameter intervals.
It rejects unclamped end knots, periodic data, degree>25, nonpositive rational
denominator enclosures and nonfinite arithmetic. All stored source trims remain
unchanged. Partial native analyzer or source writer signatures never serve as
continuous bounds.
