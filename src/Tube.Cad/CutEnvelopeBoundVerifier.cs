using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    internal static class CutEnvelopeBoundVerifier
    {
        internal static IReadOnlyList<ValidationMetric> Verify(TopoDS_Shape source, DatumResult datum)
        {
            if (source == null || datum == null) throw new ArgumentNullException();
            var rows = new List<ValidationMetric>(); var chain = datum.Scope.Chain;
            foreach (var end in new[] { datum.EndA, datum.EndB })
            {
                string region = "terminal/" + end.Id;
                try
                {
                    int index = end.SourceSegmentIndex;
                    if (index != 0 && index != chain.Segments.Count - 1)
                        throw new BoundUnavailable("Terminal is not owned by a source-chain end.");
                    var portion = datum.Scope.LinePortions.Single(p => p.SourceSegmentIndex == index);
                    Vec3 origin, direction; bool minimum = false;
                    if (chain.Segments.Count == 1)
                    {
                        direction = chain.Segments[0].StartTangent;
                        int refFace = chain.Segments[0].InnerFaceIndices.Count > 0
                            ? chain.Segments[0].InnerFaceIndices[0]
                            : chain.Segments[0].OuterFaceIndices[0];
                        origin = chain.SourcePatches[refFace].Support.Location;
                        var sign = BoundVector.From(end.OutwardTangent).Dot(BoundVector.From(direction));
                        if (sign.Hi < 0) minimum = true;
                        else if (sign.Lo <= 0) throw new BoundUnavailable("Single-line terminal direction has unresolved sign.");
                    }
                    else
                    {
                        origin = (index == 0 ? chain.Segments[index].End : chain.Segments[index].Start)
                            ?? throw new BoundUnavailable("Terminal interface anchor missing.");
                        direction = end.OutwardTangent;
                    }
                    var bound = DirectionalBounds.Project(source, origin, direction, portion.FaceIndices);
                    var interval = minimum ? bound.Minimum : bound.Maximum;
                    double nominal = minimum ? end.Projection.MinMm : end.Projection.MaxMm;
                    var error = DirectionalEnclosure.Error(interval, nominal);
                    rows.Add(new ValidationMetric("EndEnvelope", region, error.Lo, error.Hi,
                        FormattableString.Invariant($"Conditional stored-axis scalar {(minimum ? "minimum" : "maximum")} of actual source portion: enclosure=[{interval.Lo:R},{interval.Hi:R}]mm; nominal={nominal:R}mm; all selected surfaces, 3D curves and vertices enclosed with bounded curve/vertex witnesses; source axis/ownership/normalization remain separate")));
                }
                catch (BoundUnavailable e)
                { rows.Add(new ValidationMetric("EndEnvelope", region, 0, null, "Independent terminal directional enclosure unavailable", e.Message)); }
            }
            return rows.AsReadOnly();
        }
    }
}
