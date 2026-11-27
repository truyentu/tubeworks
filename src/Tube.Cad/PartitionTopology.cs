using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    internal static class PartitionTopology
    {
        internal static CadException Failure(string detail) => new CadException("PartitionCorrespondenceFailure", detail);
        internal static List<TopoDS_Shape> Items(TopoDS_Shape shape, TopAbs_ShapeEnum type)
        {
            var result = new List<TopoDS_Shape>();
            try
            {
                using (var explorer = new TopExp_Explorer(shape, type, TopAbs_ShapeEnum.SHAPE))
                    for (; explorer.More(); explorer.Next()) result.Add(explorer.Current());
                return result;
            }
            catch { Dispose(result); throw; }
        }
        internal static List<TopoDS_Shape> Children(TopoDS_Shape shape)
        {
            var result = new List<TopoDS_Shape>();
            try
            {
                using (var iterator = new TopoDS_Iterator(shape, true, true))
                    for (; iterator.More(); iterator.Next()) result.Add(iterator.Value());
                return result;
            }
            catch { Dispose(result); throw; }
        }
        internal static void Dispose(IEnumerable<TopoDS_Shape> shapes) { foreach (var shape in shapes) shape.Dispose(); }
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        internal static string Fingerprint(TopoDS_Shape shape)
        {
            using (var ms = new MemoryStream(16384))
            {
                using (var writer = new StreamWriter(ms, Utf8NoBom, 8192, leaveOpen: true))
                {
                    BRepTools.Write(shape, writer);
                    writer.Flush();
                }
                return Convert.ToHexString(SHA256.HashData(ms.GetBuffer().AsSpan(0, (int)ms.Length))).ToLowerInvariant();
            }
        }
        internal static TopoDS_Shape Solid(IEnumerable<TopoDS_Shape> faces)
        {
            using (var shell = new TopoDS_Shell()) using (var builder = new BRep_Builder())
            {
                builder.MakeShell(shell);
                foreach (var face in faces) builder.Add(shell, face);
                using (var maker = new BRepBuilderAPI_MakeSolid(shell))
                { if (!maker.IsDone()) throw Failure("Cannot construct a local region solid."); return maker.Shape(); }
            }
        }
        internal static SolidFacts RequireClosedSolid(TopoDS_Shape solid, SolidFacts precomputedFacts = null)
        {
            var facts = precomputedFacts ?? SolidInspector.Inspect(solid);
            if (!facts.Valid || !facts.ExactValid || facts.SolidCount != 1 || !double.IsFinite(facts.VolumeMm3) || facts.VolumeMm3 <= 0
                || BoundedGeometry.Count(solid, TopAbs_ShapeEnum.SHELL) != 1) throw Failure("A region must be one exact-valid positive solid with one boundary shell.");
            var topology = SurfaceTopologyInventory.Extract(solid);
            var adjacent = Enumerable.Range(0, topology.Patches.Count).Select(_ => new HashSet<int>()).ToArray();
            foreach (var edge in topology.Edges)
            {
                if (edge.Uses.Count != 2 || edge.Uses[0].Orientation == edge.Uses[1].Orientation
                    || edge.Uses.Any(x => x.Orientation != "FORWARD" && x.Orientation != "REVERSED")) throw Failure("Region boundary has an open or unoriented edge.");
                foreach (var a in edge.FaceIndices) foreach (var b in edge.FaceIndices) if (a != b) adjacent[a].Add(b);
            }
            var visited = new HashSet<int> { 0 }; var pending = new Stack<int>(); pending.Push(0);
            while (pending.Count > 0) foreach (var other in adjacent[pending.Pop()]) if (visited.Add(other)) pending.Push(other);
            if (visited.Count != adjacent.Length) throw Failure("Region boundary is disconnected.");
            return facts;
        }
        internal static TopoDS_Wire Ring(PartitionedTube tube, int left, IReadOnlyList<int> indices)
        {
            var found = new List<TopoDS_Edge>();
            try
            {
                foreach (var faceIndex in Enumerable.Range(0, tube.SourceFaces.Count).Where(i => tube.Scope.FaceSegmentIndices[i] == left))
                using (var mapped = tube.MappedOccurrence(tube.SourceFaces[faceIndex]))
                using (var explorer = new TopExp_Explorer(mapped, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.SHAPE))
                for (; explorer.More(); explorer.Next()) using (var edge = explorer.Current())
                    foreach (var index in indices) using (var expected = tube.Copier.ModifiedShape(tube.SourceEdges[index]))
                        if (edge.IsSame(expected)) { using (var reverse = edge.Reversed()) found.Add(reverse.ToEdge()); break; }
                if (found.Count != indices.Count) throw Failure("Interface ring has missing or repeated source-side edge uses.");
                var ordered = new List<TopoDS_Edge> { found[0] }; var remaining = found.Skip(1).ToList();
                using (var start = TopExp.FirstVertex(found[0], true))
                {
                    while (remaining.Count > 0)
                    {
                        using (var end = TopExp.LastVertex(ordered[ordered.Count - 1], true))
                        {
                            var next = remaining.Where(e => { using (var first = TopExp.FirstVertex(e, true)) return first.IsSame(end); }).ToArray();
                            if (next.Length != 1) throw Failure("Interface ring must form one uniquely directed native-vertex cycle.");
                            ordered.Add(next[0]); remaining.Remove(next[0]);
                        }
                    }
                    using (var end = TopExp.LastVertex(ordered[ordered.Count - 1], true))
                        if (!end.IsSame(start)) throw Failure("Interface ring has a native vertex gap.");
                }
                var wire = new TopoDS_Wire();
                try
                {
                    using (var builder = new BRep_Builder()) { builder.MakeWire(wire); foreach (var edge in ordered) builder.Add(wire, edge); }
                    if (!BRep_Tool.IsClosed(wire)) throw Failure("Native interface wire is not closed.");
                    wire.Closed(true); return wire;
                }
                catch { wire.Dispose(); throw; }
            }
            finally { foreach (var edge in found) edge.Dispose(); }
        }
        internal static double CapArea(TopoDS_Shape cap)
        { using (var properties = new GProp_GProps()) { BRepGProp.SurfaceProperties(cap, properties, false, false); return properties.Mass(); } }
    }
}
