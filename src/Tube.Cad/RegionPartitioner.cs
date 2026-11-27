using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public sealed class PartitionRegion : IDisposable
    {
        public int SourceSegmentIndex { get; }
        public CarrierSegmentKind Kind { get; }
        public TopoDS_Shape Shape { get; }
        internal PartitionRegion(int index, CarrierSegmentKind kind, TopoDS_Shape shape) { SourceSegmentIndex = index; Kind = kind; Shape = shape; }
        public void Dispose() { Shape.Dispose(); }
    }
    // Native shapes/geometry are read-only and must be used under CadSession.
    // Source geometry is shared; use copy-producing operations for subsequent work.
    public sealed class PartitionedTube : IDisposable
    {
        internal TopoDS_Shape Source;
        internal TopoDS_Shape Copy;
        internal BRepBuilderAPI_Copy Copier;
        internal readonly List<TopoDS_Shape> SourceFaces = new List<TopoDS_Shape>();
        internal readonly List<TopoDS_Shape> SourceEdges = new List<TopoDS_Shape>();
        internal readonly List<TopoDS_Face> CapFaces = new List<TopoDS_Face>();
        internal readonly List<PartitionRegion> NativeRegions = new List<PartitionRegion>();
        internal ScopeResult Scope;
        internal NumericalPolicy Policy;
        internal SolidFacts KnownSourceFacts;
        internal string SourceFingerprint;
        internal readonly string Id = Guid.NewGuid().ToString("N");
        private bool disposed;
        public IReadOnlyList<PartitionRegion> Regions => NativeRegions.AsReadOnly();
        public PartitionReport Report { get; internal set; }
        internal PartitionedTube() { }
        internal TopoDS_Shape MappedOccurrence(TopoDS_Shape source)
        {
            // ModifiedShape is an identity map, not an oriented-occurrence map.
            using (var mapped = Copier.ModifiedShape(source)) return mapped.Oriented(source.Orientation());
        }
        public PartitionReport Verify()
        {
            if (disposed) throw new ObjectDisposedException(nameof(PartitionedTube));
            return PartitionVerifier.Verify(this);
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            foreach (var region in NativeRegions) region.Dispose();
            foreach (var face in CapFaces) face.Dispose();
            PartitionTopology.Dispose(SourceFaces); PartitionTopology.Dispose(SourceEdges);
            Copy?.Dispose(); Copier?.Dispose(); Source?.Dispose();
        }
    }
    public static class RegionPartitioner
    {
        public static PartitionedTube Partition(TopoDS_Shape source, NumericalPolicy policy)
            => PartitionCore(source, policy, null, null, CancellationToken.None);

        internal static PartitionedTube PartitionCore(TopoDS_Shape source, NumericalPolicy policy, ScopeResult prevalidatedScope, SolidFacts knownSourceFacts = null, CancellationToken cancellation = default)
        {
            var tube = new PartitionedTube();
            try
            {
                cancellation.ThrowIfCancellationRequested();
                tube.Scope = prevalidatedScope ?? ScopeValidator.Validate(source, policy);
                tube.Policy = policy;
                tube.KnownSourceFacts = knownSourceFacts;
                tube.Source = source.Oriented(source.Orientation()); tube.SourceFingerprint = PartitionTopology.Fingerprint(source);
                tube.SourceFaces.AddRange(PartitionTopology.Items(source, TopAbs_ShapeEnum.FACE));
                using (var map = new TopTools_IndexedMapOfShape())
                foreach (var face in tube.SourceFaces)
                using (var explorer = new TopExp_Explorer(face, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.SHAPE))
                    for (; explorer.More(); explorer.Next()) using (var edge = explorer.Current())
                        if (map.Add(edge) > tube.SourceEdges.Count) tube.SourceEdges.Add(edge.Oriented(edge.Orientation()));
                cancellation.ThrowIfCancellationRequested();
                tube.Copier = new BRepBuilderAPI_Copy(source, false, false); tube.Copy = tube.Copier.Shape();
                var chain = tube.Scope.Chain;
                for (int i = 0; i < chain.Interfaces.Count; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var ring = chain.Interfaces[i]; var normal = chain.Segments[i].EndTangent;
                    using (var outer = PartitionTopology.Ring(tube, i, ring.OuterEdgeIndices))
                    using (var inner = PartitionTopology.Ring(tube, i, ring.InnerEdgeIndices))
                    using (var maker = new BRepBuilderAPI_MakeFace(new Pln(new Pnt(ring.Center.X, ring.Center.Y, ring.Center.Z), new Dir(normal.X, normal.Y, normal.Z)), outer, false))
                    {
                        maker.Add(inner);
                        if (!maker.IsDone()) throw PartitionTopology.Failure("Annular cap creation failed.");
                        tube.CapFaces.Add(maker.Face());
                    }
                }
                for (int i = 0; i < chain.Segments.Count; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var faces = new List<TopoDS_Shape>();
                    try
                    {
                        for (int f = 0; f < tube.SourceFaces.Count; f++) if (tube.Scope.FaceSegmentIndices[f] == i) faces.Add(tube.MappedOccurrence(tube.SourceFaces[f]));
                        if (i > 0) faces.Add(tube.CapFaces[i - 1].Reversed());
                        if (i < tube.CapFaces.Count) faces.Add(tube.CapFaces[i].Oriented(TopAbs_Orientation.FORWARD));
                        tube.NativeRegions.Add(new PartitionRegion(i, chain.Segments[i].Kind, PartitionTopology.Solid(faces)));
                    }
                    finally { PartitionTopology.Dispose(faces); }
                }
                tube.Report = PartitionVerifier.Verify(tube, cancellation); return tube;
            }
            catch { tube.Dispose(); throw; }
        }
    }
}
