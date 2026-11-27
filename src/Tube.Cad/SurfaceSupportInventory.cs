using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public static class SurfaceSupportInventory
    {
        // Call under CadSession.Run. Returned snapshot owns no native wrappers.
        public static IReadOnlyList<SurfacePatch> Extract(TopoDS_Shape shape)
        {
            if (shape == null || shape.IsNull()) throw new CadException("EmptyShape", "Cannot inventory an empty shape.");
            var patches = new List<SurfacePatch>();
            using (var explorer = new TopExp_Explorer(shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
            for (; explorer.More(); explorer.Next())
            using (var item = explorer.Current())
            using (var face = item.ToFace())
            using (var surface = new BRepAdaptor_Surface(face, true))
            {
                var type = surface.GetSurfaceType();
                AnalyticSurfaceSupport support = null;
                if (type == GeomAbs_SurfaceType.Cylinder)
                {
                    using (var cylinder = surface.Cylinder())
                    {
                        var axis = cylinder.Axis();
                        support = new AnalyticSurfaceSupport(AnalyticSupportKind.Cylinder, Point(axis.Location), Direction(axis.Direction), cylinder.Radius());
                    }
                }
                else if (type == GeomAbs_SurfaceType.Torus)
                {
                    using (var torus = surface.Torus())
                    {
                        var axis = torus.Axis();
                        support = new AnalyticSurfaceSupport(AnalyticSupportKind.Torus, Point(torus.Location()), Direction(axis.Direction), torus.MinorRadius(), torus.MajorRadius());
                    }
                }
                patches.Add(new SurfacePatch(patches.Count, type.ToString(), support,
                    surface.FirstUParameter(), surface.LastUParameter(), surface.FirstVParameter(), surface.LastVParameter()));
            }
            return patches.AsReadOnly();
        }

        // Pure metadata operation. Grouping does not imply adjacency, tube membership or accuracy certification.
        public static IReadOnlyList<AnalyticSupportGroup> Group(IReadOnlyList<SurfacePatch> patches, NumericalPolicy policy)
        {
            if (patches == null) throw new ArgumentNullException(nameof(patches));
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            const int maximumPatchCount = 4096;
            if (patches.Count > maximumPatchCount) throw new CadException("UnsupportedComplexity", "Support grouping is bounded to4096 face patches in this slice.");
            var snapshot = patches.ToArray();
            if (snapshot.Any(x => x == null) || snapshot.Select(x => x.FaceIndex).Distinct().Count() != snapshot.Length)
                throw new ArgumentException("Expected nonnull patches with distinct local face indices.", nameof(patches));
            var analytic = snapshot.Where(x => x.Support != null).OrderBy(x => x.FaceIndex).ToArray();
            var matches = new bool[analytic.Length, analytic.Length];
            for (int i = 0; i < analytic.Length; i++)
            for (int j = i; j < analytic.Length; j++)
                matches[i, j] = matches[j, i] = Equivalent(analytic[i].Support, analytic[j].Support, policy);

            var groups = new List<AnalyticSupportGroup>();
            var visited = new bool[analytic.Length];
            for (int root = 0; root < analytic.Length; root++)
            {
                if (visited[root]) continue;
                var pending = new Stack<int>();
                var component = new List<int>();
                pending.Push(root); visited[root] = true;
                while (pending.Count > 0)
                {
                    var i = pending.Pop(); component.Add(i);
                    for (int j = 0; j < analytic.Length; j++)
                        if (!visited[j] && matches[i, j]) { visited[j] = true; pending.Push(j); }
                }
                foreach (var i in component)
                foreach (var j in component)
                    if (!matches[i, j]) throw new CadException("AmbiguousSupportGrouping", "Pairwise tolerance chain cannot define a unique support group; faces " + analytic[i].FaceIndex + " and " + analytic[j].FaceIndex + " disagree.");
                component.Sort();
                groups.Add(new AnalyticSupportGroup(analytic[component[0]].Support, component.Select(i => analytic[i].FaceIndex)));
            }
            return groups.AsReadOnly();
        }

        private static bool Equivalent(AnalyticSurfaceSupport a, AnalyticSurfaceSupport b, NumericalPolicy policy)
        {
            if (a.Kind != b.Kind || Math.Abs(a.RadiusMm - b.RadiusMm) > policy.RecognizeLinearMm) return false;
            var angle = Math.Atan2(a.Axis.Cross(b.Axis).Length, Math.Abs(a.Axis.Dot(b.Axis)));
            if (angle > policy.RecognizeAngularRad) return false;
            var delta = a.Location - b.Location;
            return a.Kind == AnalyticSupportKind.Cylinder
                ? delta.Cross(a.Axis).Length <= policy.RecognizeLinearMm && delta.Cross(b.Axis).Length <= policy.RecognizeLinearMm
                : delta.Length <= policy.RecognizeLinearMm && Math.Abs(a.MajorRadiusMm - b.MajorRadiusMm) <= policy.RecognizeLinearMm;
        }

        private static Vec3 Point(Pnt value) => new Vec3(value.X, value.Y, value.Z);
        private static Vec3 Direction(Dir value) => new Vec3(value.X, value.Y, value.Z);
    }
}
