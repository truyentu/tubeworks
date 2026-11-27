namespace Tube.Domain
{
    public sealed class TerminalEnvelope
    {
        public string Id { get; }
        public int SourceSegmentIndex { get; }
        public Vec3 Marker { get; }
        public Vec3 OutwardTangent { get; }
        public DirectionalRange Projection { get; }
        public TerminalEnvelope(string id, int index, Vec3 marker, Vec3 outward, DirectionalRange projection)
        { Id = id; SourceSegmentIndex = index; Marker = marker; OutwardTangent = outward; Projection = projection; }
    }
    public sealed class DatumSegment
    {
        public int SourceSegmentIndex { get; }
        public CarrierSegmentKind Kind { get; }
        public Vec3 Start { get; }
        public Vec3 End { get; }
        public double StartStationMm { get; }
        public double EndStationMm { get; }
        public double LengthMm => EndStationMm - StartStationMm;
        public Frame StartFrame { get; }
        public Frame EndFrame { get; }
        // This rigid transform applies to straight portions only, never to a whole arc.
        public StationedTransform StraightTransform => Kind == CarrierSegmentKind.Line ? new StationedTransform(StartFrame, StartStationMm) : null;
        public DatumSegment(int index, CarrierSegmentKind kind, Vec3 start, Vec3 end, double station, double endStation, Frame startFrame, Frame endFrame)
        { SourceSegmentIndex = index; Kind = kind; Start = start; End = end; StartStationMm = station; EndStationMm = endStation; StartFrame = startFrame; EndFrame = endFrame; }
    }
}
