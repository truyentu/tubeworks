using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Tube.Contracts;

namespace Tube.Transport
{
    public static class FrameCodec
    {
        public const int MaxFrameBytes = 4 * 1024 * 1024;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        public static async Task WriteAsync(Stream stream, string json, CancellationToken cancellation = default)
        {
            byte[] body;
            try { body = Utf8.GetBytes(json ?? throw new ArgumentNullException(nameof(json))); }
            catch (ArgumentException error) { throw new ProtocolException("InvalidUtf8", "Cannot encode frame body.", error); }
            if (body.Length < 1 || body.Length > MaxFrameBytes) throw new ProtocolException("InvalidFrameLength", "Frame must contain1..4MiB UTF8 bytes.");
            var size = (uint)body.Length;
            var header = new[] { (byte)size, (byte)(size >> 8), (byte)(size >> 16), (byte)(size >> 24) };
            await stream.WriteAsync(header, 0, header.Length, cancellation).ConfigureAwait(false);
            await stream.WriteAsync(body, 0, body.Length, cancellation).ConfigureAwait(false);
            await stream.FlushAsync(cancellation).ConfigureAwait(false);
        }
        public static async Task<string> ReadAsync(Stream stream, CancellationToken cancellation = default)
        {
            var header = new byte[4];
            await ReadExactly(stream, header, cancellation).ConfigureAwait(false);
            uint size = (uint)header[0] | ((uint)header[1] << 8) | ((uint)header[2] << 16) | ((uint)header[3] << 24);
            if (size < 1 || size > MaxFrameBytes) throw new ProtocolException("InvalidFrameLength", "Incoming frame length is outside1..4MiB.");
            var body = new byte[(int)size];
            await ReadExactly(stream, body, cancellation).ConfigureAwait(false);
            try { return Utf8.GetString(body); }
            catch (DecoderFallbackException error) { throw new ProtocolException("InvalidUtf8", "Incoming body contains invalid UTF8.", error); }
        }
        private static async Task ReadExactly(Stream stream, byte[] buffer, CancellationToken cancellation)
        {
            int offset = 0;
            while (offset < buffer.Length)
            {
                int count = await stream.ReadAsync(buffer, offset, buffer.Length - offset, cancellation).ConfigureAwait(false);
                if (count == 0) throw new EndOfStreamException("EOF before the framed message was complete.");
                offset += count;
            }
        }
    }
}
