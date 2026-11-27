using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Tube.Contracts;
using Tube.Transport;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class ProtocolChecks
    {
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("GateA.FragmentedFrameReads", () =>
            {
                var request = Envelope();
                var text = JsonCodec.Serialize(request);
                using (var stream = new MemoryStream())
                {
                    FrameCodec.WriteAsync(stream, text).GetAwaiter().GetResult();
                    using (var fragmented = new FragmentedStream(stream.ToArray()))
                        Check.Equal(request.RequestId, JsonCodec.Deserialize<ProtocolEnvelope>(FrameCodec.ReadAsync(fragmented).GetAwaiter().GetResult()).RequestId, "Fragmented frame correlation");
                }
            });
            cases.Add("GateA.TruncatedZeroOversizeFramesRejected", () =>
            {
                foreach (var bytes in new[] { new byte[0], new byte[] { 1, 0 }, new byte[] { 0, 0, 0, 0 }, new byte[] { 1, 0, 64, 0 }, new byte[] { 2, 0, 0, 0, 65 }, new byte[] { 2, 0, 0, 0, 0xc3, 0x28 } })
                    ExpectFailure(() => FrameCodec.ReadAsync(new FragmentedStream(bytes)).GetAwaiter().GetResult());
            });
            cases.Add("GateA.ProtocolVersionAndJsonChecks", () =>
            {
                var envelope = Envelope(); envelope.Major = 2; ExpectFailure(() => envelope.Validate());
                envelope.Major = 1; envelope.Minor = 3; envelope.Validate();
                var json = JsonCodec.Serialize(envelope);
                var compatible = JsonCodec.Deserialize<ProtocolEnvelope>(json.Insert(1, "\"FutureField\":123,"));
                compatible.Validate();
                ExpectFailure(() => JsonCodec.Deserialize<ProtocolEnvelope>("{bad-json}"));
                ExpectFailure(() => JsonCodec.Deserialize<ProtocolEnvelope>(json + "{}"));
                envelope.Operation = "ArbitraryOperation"; ExpectFailure(() => envelope.Validate());
                var request = Envelope(); var wrong = Envelope();
                ExpectFailure(() => wrong.ValidateReplyTo(request));
                wrong.RequestId = request.RequestId; wrong.ValidateReplyTo(request);
            });
            cases.Add("GateA.UnicodePathInvariantDecimal", () =>
            {
                var old = CultureInfo.CurrentCulture;
                try
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("vi-VN");
                    var request = new JobRequest { InputPath = "C:\\đường dẫn\\ống.step", InputSha256 = new string('a', 64), OutputDirectory = "C:\\kết quả", AngularOffsetDegrees = 12.5 };
                    request.Validate();
                    var json = JsonCodec.Serialize(request);
                    Check.True(json.Contains("12.5"), "Invariant JSON number");
                    var roundtrip = JsonCodec.Deserialize<JobRequest>(json);
                    Check.Equal(request.InputPath, roundtrip.InputPath, "Unicode source path");
                    Check.Near(12.5, roundtrip.AngularOffsetDegrees, 1e-12, "Decimal roundtrip");
                    roundtrip.AngularOffsetDegrees = double.NaN; ExpectFailure(() => roundtrip.Validate());
                }
                finally { CultureInfo.CurrentCulture = old; }
            });
        }
        private static ProtocolEnvelope Envelope() => new ProtocolEnvelope { RequestId = Guid.NewGuid().ToString("N"), Operation = "GetCapabilities" };
        private static void ExpectFailure(Action action)
        {
            try { action(); }
            catch (Exception error) when (error is IOException || error is ArgumentException || error is ProtocolException) { return; }
            throw new InvalidOperationException("Expected protocol failure.");
        }
        private sealed class FragmentedStream : MemoryStream
        {
            internal FragmentedStream(byte[] bytes) : base(bytes) { }
            public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(1, count));
            public override System.Threading.Tasks.Task<int> ReadAsync(byte[] buffer, int offset, int count, System.Threading.CancellationToken cancellationToken) => base.ReadAsync(buffer, offset, Math.Min(1, count), cancellationToken);
        }
    }
}
