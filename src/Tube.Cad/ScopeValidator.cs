using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public static class ScopeValidator
    {
        // Run under CadSession. Recognition and ownership always derive from this shape afresh.
        public static ScopeResult Validate(TopoDS_Shape shape, NumericalPolicy policy)
        {
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            if (shape == null || shape.IsNull()) throw new CadException("EmptyShape", "No scope input.");
            var solids = BoundedGeometry.Count(shape, TopAbs_ShapeEnum.SOLID);
            if (solids > 1) throw new CadException("MultipleBodies", "Scope supports exactly one tube solid.");
            if (solids == 0) throw new CadException(BoundedGeometry.Count(shape, TopAbs_ShapeEnum.FACE) > 0 ? "SurfaceOnly" : "NonSolidInput", "Scope requires a solid.");
            var pre = CarrierObservationReader.Preextract(shape, null, inspectIfNull: true);
            var chain = CarrierRecognizer.RecognizeCore(pre, policy);
            return ValidateCore(shape, policy, chain, pre.Topology);
        }

        internal static ScopeResult ValidateCore(TopoDS_Shape shape, NumericalPolicy policy, CarrierChain chain, SurfaceTopologySnapshot topology)
        {
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            if (shape == null || shape.IsNull()) throw new CadException("EmptyShape", "No scope input.");
            if (chain == null) throw new ArgumentNullException(nameof(chain));
            if (topology == null) throw new ArgumentNullException(nameof(topology));
            var owners = Enumerable.Repeat(-1, topology.Patches.Count).ToArray();
            var adjacency = Enumerable.Range(0, owners.Length).Select(_ => new HashSet<int>()).ToArray();
            foreach (var edge in topology.Edges)
            {
                if (edge.Uses.Count != 2 || edge.FaceIndices.Count > 2) throw new CadException("UnsupportedTopology", "A closed two-use boundary is required.");
                foreach (var a in edge.FaceIndices) foreach (var b in edge.FaceIndices) if (a != b) adjacency[a].Add(b);
            }
            if (Component(0, adjacency, _ => true).Count != owners.Length) throw new CadException("UnsupportedTopology", "Disconnected boundary shells are unsupported.");
            for (int i = 0; i < chain.Segments.Count; i++) foreach (var f in chain.Segments[i].InnerFaceIndices.Concat(chain.Segments[i].OuterFaceIndices)) owners[f] = i;
            var ringEdges = chain.Interfaces.SelectMany(x => x.InnerEdgeIndices.Concat(x.OuterEdgeIndices)).ToHashSet();
            foreach (var segment in chain.Segments.Where(x => x.Kind == CarrierSegmentKind.Arc))
            foreach (var skin in new[] { segment.InnerFaceIndices, segment.OuterFaceIndices })
            {
                var faces = skin.ToHashSet();
                foreach (var edge in topology.Edges.Where(e => e.FaceIndices.Any(faces.Contains)))
                    if (edge.Degenerate || (!ringEdges.Contains(edge.EdgeIndex) && edge.FaceIndices.Any(f => !faces.Contains(f))))
                        throw new CadException("FeatureInBend", "A toroidal skin has a boundary outside its seams/splits and evidenced annular interfaces.");
            }
            var seen = new HashSet<int>();
            foreach (var face in chain.PayloadFaceIndices)
            {
                if (seen.Contains(face)) continue;
                var component = Component(face, adjacency, f => owners[f] < 0);
                foreach (var f in component) seen.Add(f);
                var adjacentOwners = component.SelectMany(f => adjacency[f]).Where(f => owners[f] >= 0).Select(f => owners[f]).Distinct().ToArray();
                if (adjacentOwners.Any(i => chain.Segments[i].Kind == CarrierSegmentKind.Arc)) throw new CadException("FeatureInBend", "Cut payload touches a bend.");
                if (adjacentOwners.Length != 1) throw new CadException("AmbiguousRegionOwnership", "A payload component must attach to exactly one straight portion.");
                var owner = adjacentOwners[0]; var line = chain.Segments[owner];
                if (line.Start.HasValue || line.End.HasValue)
                {
                    var anchor = line.Start ?? line.End.Value;
                    using (var payload = BoundedGeometry.Faces(shape, component))
                    {
                        var range = BoundedGeometry.Project(payload, Frame.Initial(anchor, line.StartTangent, 0, policy), policy);
                        if ((line.Start.HasValue && range.MinMm <= policy.InterfaceClearanceMm) ||
                            (line.End.HasValue && range.MaxMm >= (line.End.Value - anchor).Dot(line.StartTangent) - policy.InterfaceClearanceMm))
                            throw new CadException("FeatureTouchesInterface", "The full bounded payload is not strictly clear of its adjacent interface planes.");
                    }
                }
                foreach (var f in component) owners[f] = owner;
            }
            return new ScopeResult(chain, owners);
        }
        private static HashSet<int> Component(int root, IReadOnlyList<HashSet<int>> adjacent, Func<int, bool> allowed)
        {
            var result = new HashSet<int> { root }; var pending = new Stack<int>(); pending.Push(root);
            while (pending.Count > 0) foreach (var other in adjacent[pending.Pop()]) if (allowed(other) && result.Add(other)) pending.Push(other);
            return result;
        }
    }
}
