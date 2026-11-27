using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;
namespace Tube.Cad
{
    public sealed class JoinedRegion
    {
        // Borrowed read-only final boundary faces, owned by JoinedTube.
        public TopoDS_Shape Shape { get; }
        public int PieceIndex { get; }
        internal JoinedRegion(int piece, TopoDS_Shape shape) { PieceIndex = piece; Shape = shape; }
    }
    public sealed class JoinedTube : IDisposable
    {
        public TopoDS_Shape Shape { get; internal set; }
        public AssemblyReport Report { get; internal set; }
        public IReadOnlyList<JoinedRegion> Regions => NativeRegions.AsReadOnly();
        internal UnbentTube Input;
        internal readonly List<BRepBuilderAPI_Copy> Copiers = new List<BRepBuilderAPI_Copy>();
        internal BRepBuilderAPI_Sewing Sewing;
        internal string Fingerprint;
        internal SolidFacts VerifiedFacts;
        internal string CachedStageFingerprintKey;
        internal DatumResult CachedStage3Datum;
        internal bool HasCachedStage3;
        internal double? CachedStage3UpperMm;
        internal string CachedStage3Evidence;
        internal bool HasCachedStage4Base;
        internal double? CachedStage4MaxFaceUpperMm;
        internal string CachedStage4ErrorReason;
        internal Dictionary<string, BoundedFaceComparison> CachedFaceComparisons;
        internal int RemovedCaps;
        internal readonly List<AssemblyFace> Exterior = new List<AssemblyFace>();
        internal readonly List<JoinedRegion> NativeRegions = new List<JoinedRegion>();
        private bool disposed;
        internal bool IsDisposed => disposed;
        public AssemblyReport Verify()
        { if (disposed) throw new ObjectDisposedException(nameof(JoinedTube)); return AssemblyVerifier.Verify(this); }
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            foreach (var region in NativeRegions) region.Shape.Dispose();
            foreach (var face in Exterior) face.Dispose();
            Shape?.Dispose(); Sewing?.Dispose(); foreach (var copier in Copiers) copier.Dispose();
        }
    }
    internal sealed class AssemblyFace : IDisposable
    {
        internal int Piece, PrefuseIndex, FinalIndex;
        internal int? SourceIndex;
        internal bool Payload;
        internal TopoDS_Shape Prefuse, Copied;
        internal Geom_Surface Support;
        internal TopLoc_Location Placement;
        internal string SupportFingerprint;
        public void Dispose() { Prefuse?.Dispose(); Copied?.Dispose(); Support?.Dispose(); Placement?.Dispose(); }
    }
    public static class SolidAssembler
    {
        public static JoinedTube Join(UnbentTube pieces, CancellationToken cancellation = default)
            => JoinCore(pieces, cancellation);

        internal static JoinedTube JoinCore(UnbentTube pieces, CancellationToken cancellation = default)
        {
            if (pieces == null) throw new ArgumentNullException(nameof(pieces));
            cancellation.ThrowIfCancellationRequested();
            if (!pieces.HasUnchangedVerifiedSnapshots())
                UnbendVerifier.Verify(pieces, cancellation); // Validate P09 snapshots before trusting any cap or face map.
            var joined = new JoinedTube { Input = pieces };
            try
            {
                foreach (var piece in pieces.Pieces)
                {
                    cancellation.ThrowIfCancellationRequested();
                    // Adding an original root to a compound changes its TShape Free flag.
                    // Copy each complete piece before any assembly container is built.
                    var copier = new BRepBuilderAPI_Copy(piece.Shape, true, false); joined.Copiers.Add(copier);
                    AssemblyVerifier.Require(copier.IsDone(), "Independent assembly copy failed.");
                }
                RequireInputsUnchanged(pieces, "after deep copy");
                var policy = pieces.Policy;
                joined.Sewing = new BRepBuilderAPI_Sewing(policy.SewingToleranceMm, true, true, true, false);
                joined.Sewing.SetMinTolerance(policy.NativeLinearResolutionMm);
                joined.Sewing.SetMaxTolerance(policy.MaxWorkingLinearMm);
                joined.Sewing.SetLocalTolerancesMode(false); joined.Sewing.SetSameParameterMode(false);
                joined.Sewing.SetNonManifoldMode(false);
                for (int p = 0; p < pieces.Pieces.Count; p++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var piece = pieces.Pieces[p]; var faces = PartitionTopology.Items(piece.Shape, TopAbs_ShapeEnum.FACE);
                    try
                    {
                        int caps = 0;
                        for (int f = 0; f < faces.Count; f++)
                        {
                            var map = piece.Segment.Kind == CarrierSegmentKind.Line ? piece.FaceMap.Single(x => x.OutputFaceIndex == f) : null;
                            bool cap = map?.PartitionCapIndex != null;
                            if (piece.Segment.Kind == CarrierSegmentKind.Arc)
                                using (var face = faces[f].ToFace()) using (var surface = new BRepAdaptor_Surface(face, true)) cap = surface.GetSurfaceType() == GeomAbs_SurfaceType.Plane;
                            if (cap) { joined.RemovedCaps++; caps++; continue; }
                            var row = new AssemblyFace
                            {
                                Piece = p,
                                PrefuseIndex = f,
                                SourceIndex = map?.OriginalSourceFaceIndex,
                                Payload = map?.OriginalSourceFaceIndex is int s && pieces.Datum.Scope.Chain.PayloadFaceIndices.Contains(s)
                            };
                            joined.Exterior.Add(row);
                            row.Prefuse = faces[f].Oriented(faces[f].Orientation());
                            using (var copy = joined.Copiers[p].ModifiedShape(faces[f])) row.Copied = copy.Oriented(faces[f].Orientation());
                            AssemblyVerifier.Require(!row.Copied.IsSame(row.Prefuse), "Assembly copy shares input topology.");
                            row.Placement = new TopLoc_Location();
                            using (var face = row.Copied.ToFace()) row.Support = BRep_Tool.Surface(face, row.Placement);
                            using (var face = row.Prefuse.ToFace()) using (var loc = new TopLoc_Location()) using (var support = BRep_Tool.Surface(face, loc))
                            {
                                AssemblyVerifier.Require(row.Support != null && !row.Support.Equals(support), "Assembly copy shares input surface geometry.");
                                row.SupportFingerprint = AssemblyVerifier.SupportFingerprint(support, loc);
                                AssemblyVerifier.Require(row.SupportFingerprint == AssemblyVerifier.SupportFingerprint(row.Support, row.Placement), "Deep copy changed support coefficients or placement.");
                            }
                            joined.Sewing.Add(row.Copied);
                        }
                        int expected = piece.Segment.Kind == CarrierSegmentKind.Arc ? 2 : (p > 0 ? 1 : 0) + (p < pieces.Pieces.Count - 1 ? 1 : 0);
                        AssemblyVerifier.Require(caps == expected, "Unaccounted internal cap ownership.");
                    }
                    finally { PartitionTopology.Dispose(faces); }
                }
                AssemblyVerifier.Require(joined.RemovedCaps == 2 * (pieces.Pieces.Count - 1), "Missing paired internal caps.");
                joined.Sewing.Perform();
                AssemblyVerifier.Require(joined.Sewing.NbDeletedFaces() == 0 && joined.Sewing.NbFreeEdges() == 0 && joined.Sewing.NbMultipleEdges() == 0, "Sewing removed a face or left an open/nonmanifold boundary.");
                using (var sewn = joined.Sewing.SewedShape())
                {
                    AssemblyVerifier.Require(sewn != null && !sewn.IsNull() && sewn.ShapeType() == TopAbs_ShapeEnum.SHELL, "Sewing did not produce exactly one shell.");
                    using (var shell = sewn.ToShell()) using (var solid = new BRepBuilderAPI_MakeSolid(shell))
                    { AssemblyVerifier.Require(solid.IsDone(), "Solid wrapping failed."); joined.Shape = solid.Shape(); }
                }
                var actual = PartitionTopology.Items(joined.Shape, TopAbs_ShapeEnum.FACE); var used = new HashSet<int>();
                try
                {
                    foreach (var row in joined.Exterior) using (var mapped = joined.Sewing.Modified(row.Copied))
                    {
                        AssemblyVerifier.Require(mapped != null && !mapped.IsNull() && mapped.ShapeType() == TopAbs_ShapeEnum.FACE, "Sewing split or removed a retained face.");
                        var targets = Enumerable.Range(0, actual.Count).Where(i => actual[i].IsEqual(mapped)).ToArray();
                        AssemblyVerifier.Require(targets.Length == 1 && used.Add(targets[0]), "Retained face history is missing, ambiguous or misoriented."); row.FinalIndex = targets[0];
                    }
                    AssemblyVerifier.Require(used.Count == actual.Count, "Final shell contains an unexplained face.");
                    for (int p = 0; p < pieces.Pieces.Count; p++) joined.NativeRegions.Add(new JoinedRegion(p, Compound(joined.Exterior.Where(r => r.Piece == p).Select(r => actual[r.FinalIndex]))));
                }
                finally { PartitionTopology.Dispose(actual); }
                cancellation.ThrowIfCancellationRequested();
                joined.Fingerprint = PartitionTopology.Fingerprint(joined.Shape);
                joined.Report = AssemblyVerifier.Verify(joined, cancellation); return joined;
            }
            catch { joined.Dispose(); throw; }
        }
        internal static TopoDS_Shape Compound(IEnumerable<TopoDS_Shape> shapes)
        {
            var result = new TopoDS_Compound();
            try { using (var builder = new BRep_Builder()) { builder.MakeCompound(result); foreach (var shape in shapes) builder.Add(result, shape); } return result; }
            catch { result.Dispose(); throw; }
        }
        private static void RequireInputsUnchanged(UnbentTube pieces, string stage)
        {
            for (int i = 0; i < pieces.Pieces.Count; i++)
                AssemblyVerifier.Require(PartitionTopology.Fingerprint(pieces.Pieces[i].Shape) == pieces.Pieces[i].OutputFingerprint, "P09 piece " + i + " changed " + stage + ".");
        }
    }
}
