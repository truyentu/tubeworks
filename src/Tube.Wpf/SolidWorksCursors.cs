using System;
using System.IO;
using System.Windows.Input;

namespace Tube.Wpf
{
    /// <summary>
    /// Generates crisp 32x32 ARGB Windows .cur mouse cursors in memory for SOLIDWORKS Light
    /// 3D navigation feedback (Orbit, Pan, Continuous Zoom, In-Plane Roll) with high-contrast
    /// dark-navy/cobalt strokes and a bright white halo over sky-gradient viewports.
    /// </summary>
    public static class SolidWorksCursors
    {
        private const int Size = 32;
        private const ushort Hotspot = 16;

        private static readonly Lazy<Cursor> OrbitCursor = new Lazy<Cursor>(() => BuildSafe(DrawOrbitGlyph, Cursors.ScrollAll));
        private static readonly Lazy<Cursor> PanCursor = new Lazy<Cursor>(() => BuildSafe(DrawPanGlyph, Cursors.SizeAll));
        private static readonly Lazy<Cursor> ZoomCursor = new Lazy<Cursor>(() => BuildSafe(DrawZoomGlyph, Cursors.SizeNS));
        private static readonly Lazy<Cursor> RollCursor = new Lazy<Cursor>(() => BuildSafe(DrawRollGlyph, Cursors.Hand));

        public static Cursor ForMode(ViewportNavigationMode mode)
        {
            switch (mode)
            {
                case ViewportNavigationMode.Orbit:
                    return OrbitCursor.Value;
                case ViewportNavigationMode.Pan:
                    return PanCursor.Value;
                case ViewportNavigationMode.Zoom:
                    return ZoomCursor.Value;
                case ViewportNavigationMode.Roll:
                    return RollCursor.Value;
                default:
                    return Cursors.Arrow;
            }
        }

        private static Cursor BuildSafe(Action<uint[]> drawAction, Cursor fallback)
        {
            try
            {
                var pixels = new uint[Size * Size];
                drawAction(pixels);
                AddWhiteHaloOutline(pixels);
                byte[] curBytes = EncodeCursorBytes(pixels, Hotspot, Hotspot);
                return new Cursor(new MemoryStream(curBytes));
            }
            catch
            {
                return fallback;
            }
        }

        private static void DrawOrbitGlyph(uint[] px)
        {
            const uint swBlue = 0xFF005FB8;
            const uint navy = 0xFF0F172A;
            const uint magenta = 0xFFDB2777;

            // Tilted 3D horizontal ellipse arc + arrowheads (SOLIDWORKS tumble icon style)
            DrawEllipseArc(px, 16, 16, 11.5, 6.0, -155, 135, swBlue, 2.2);
            DrawLine(px, 24, 19, 27, 15, navy, 2.0);
            DrawLine(px, 24, 19, 20, 20, navy, 2.0);

            // Vertical meridian orbit arc + arrowhead
            DrawEllipseArc(px, 16, 16, 5.5, 11.5, -65, 215, navy, 1.9);
            DrawLine(px, 13, 6, 17, 4, swBlue, 2.0);
            DrawLine(px, 13, 6, 17, 9, swBlue, 2.0);

            // Center pivot dot (SOLIDWORKS magenta pivot cue)
            FillDisc(px, 16, 16, 2.3, magenta);
        }

        private static void DrawPanGlyph(uint[] px)
        {
            const uint swBlue = 0xFF005FB8;
            const uint navy = 0xFF0F172A;

            // Cross shafts
            DrawLine(px, 16, 4, 16, 28, navy, 2.0);
            DrawLine(px, 4, 16, 28, 16, navy, 2.0);

            // 4 arrowheads (Up, Down, Left, Right)
            DrawLine(px, 16, 3, 12, 8, swBlue, 2.1);
            DrawLine(px, 16, 3, 20, 8, swBlue, 2.1);

            DrawLine(px, 16, 29, 12, 24, swBlue, 2.1);
            DrawLine(px, 16, 29, 20, 24, swBlue, 2.1);

            DrawLine(px, 3, 16, 8, 12, swBlue, 2.1);
            DrawLine(px, 3, 16, 8, 20, swBlue, 2.1);

            DrawLine(px, 29, 16, 24, 12, swBlue, 2.1);
            DrawLine(px, 29, 16, 24, 20, swBlue, 2.1);
        }

        private static void DrawZoomGlyph(uint[] px)
        {
            const uint swBlue = 0xFF005FB8;
            const uint navy = 0xFF0F172A;
            const uint orange = 0xFFD97706;

            // Magnifier lens + handle
            DrawEllipseArc(px, 13, 13, 8.0, 8.0, 0, 360, swBlue, 2.2);
            DrawLine(px, 19, 19, 27, 27, navy, 2.7);

            // +/- inside lens
            DrawLine(px, 10, 13, 16, 13, navy, 1.8);
            DrawLine(px, 13, 10, 13, 16, navy, 1.8);

            // Vertical up/down zoom cue on right
            DrawLine(px, 26, 4, 26, 15, orange, 1.9);
            DrawLine(px, 26, 4, 23, 7, orange, 1.9);
            DrawLine(px, 26, 4, 29, 7, orange, 1.9);
            DrawLine(px, 26, 15, 23, 12, orange, 1.9);
            DrawLine(px, 26, 15, 29, 12, orange, 1.9);
        }

        private static void DrawRollGlyph(uint[] px)
        {
            const uint swBlue = 0xFF005FB8;
            const uint navy = 0xFF0F172A;
            const uint magenta = 0xFFDB2777;

            // Circular planar roll arc + bold clockwise arrowhead
            DrawEllipseArc(px, 16, 16, 10.5, 10.5, -130, 165, swBlue, 2.3);
            DrawLine(px, 6, 19, 4, 13, navy, 2.2);
            DrawLine(px, 6, 19, 12, 18, navy, 2.2);
            FillDisc(px, 16, 16, 2.3, magenta);
        }

        private static void DrawEllipseArc(uint[] px, double cx, double cy, double rx, double ry, double startDeg, double endDeg, uint argb, double radius)
        {
            int steps = 96;
            for (int i = 0; i <= steps; i++)
            {
                double deg = startDeg + (endDeg - startDeg) * (i / (double)steps);
                double rad = deg * Math.PI / 180.0;
                double x = cx + rx * Math.Cos(rad);
                double y = cy + ry * Math.Sin(rad);
                FillDisc(px, x, y, radius * 0.55, argb);
            }
        }

        private static void DrawLine(uint[] px, double x0, double y0, double x1, double y1, uint argb, double thickness)
        {
            double dx = x1 - x0;
            double dy = y1 - y0;
            int steps = Math.Max(8, (int)(Math.Sqrt(dx * dx + dy * dy) * 3.0));
            double r = thickness * 0.5;
            for (int i = 0; i <= steps; i++)
            {
                double t = i / (double)steps;
                FillDisc(px, x0 + dx * t, y0 + dy * t, r, argb);
            }
        }

        private static void FillDisc(uint[] px, double cx, double cy, double r, uint argb)
        {
            int xMin = Math.Max(0, (int)Math.Floor(cx - r - 1));
            int xMax = Math.Min(Size - 1, (int)Math.Ceiling(cx + r + 1));
            int yMin = Math.Max(0, (int)Math.Floor(cy - r - 1));
            int yMax = Math.Min(Size - 1, (int)Math.Ceiling(cy + r + 1));
            double r2 = r * r;

            for (int y = yMin; y <= yMax; y++)
            {
                for (int x = xMin; x <= xMax; x++)
                {
                    double d2 = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                    if (d2 <= r2)
                    {
                        px[y * Size + x] = argb;
                    }
                }
            }
        }

        private static void AddWhiteHaloOutline(uint[] px)
        {
            const uint halo = 0xF8FFFFFF;
            var copy = (uint[])px.Clone();
            for (int y = 1; y < Size - 1; y++)
            {
                for (int x = 1; x < Size - 1; x++)
                {
                    if ((copy[y * Size + x] >> 24) != 0)
                        continue;

                    bool touchesForeground =
                        (copy[(y - 1) * Size + x] >> 24) != 0 ||
                        (copy[(y + 1) * Size + x] >> 24) != 0 ||
                        (copy[y * Size + (x - 1)] >> 24) != 0 ||
                        (copy[y * Size + (x + 1)] >> 24) != 0 ||
                        (copy[(y - 1) * Size + (x - 1)] >> 24) != 0 ||
                        (copy[(y - 1) * Size + (x + 1)] >> 24) != 0 ||
                        (copy[(y + 1) * Size + (x - 1)] >> 24) != 0 ||
                        (copy[(y + 1) * Size + (x + 1)] >> 24) != 0;

                    if (touchesForeground)
                        px[y * Size + x] = halo;
                }
            }
        }

        private static byte[] EncodeCursorBytes(uint[] argbTopDown, ushort hotX, ushort hotY)
        {
            const int headerSize = 6 + 16;
            const int dibHeaderSize = 40;
            const int xorBytes = Size * Size * 4;
            const int andBytes = Size * 4;
            const int imageSize = dibHeaderSize + xorBytes + andBytes;

            var buffer = new byte[headerSize + imageSize];
            using (var ms = new MemoryStream(buffer))
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write((ushort)0);
                bw.Write((ushort)2);
                bw.Write((ushort)1);

                bw.Write((byte)Size);
                bw.Write((byte)Size);
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write(hotX);
                bw.Write(hotY);
                bw.Write((uint)imageSize);
                bw.Write((uint)headerSize);

                bw.Write((uint)dibHeaderSize);
                bw.Write((int)Size);
                bw.Write((int)(Size * 2));
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)0);
                bw.Write((uint)(xorBytes + andBytes));
                bw.Write((int)0);
                bw.Write((int)0);
                bw.Write((uint)0);
                bw.Write((uint)0);

                for (int y = Size - 1; y >= 0; y--)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        uint c = argbTopDown[y * Size + x];
                        bw.Write((byte)(c & 0xFF));
                        bw.Write((byte)((c >> 8) & 0xFF));
                        bw.Write((byte)((c >> 16) & 0xFF));
                        bw.Write((byte)((c >> 24) & 0xFF));
                    }
                }

                for (int y = Size - 1; y >= 0; y--)
                {
                    uint rowMask = 0;
                    for (int x = 0; x < Size; x++)
                    {
                        byte alpha = (byte)((argbTopDown[y * Size + x] >> 24) & 0xFF);
                        if (alpha == 0)
                            rowMask |= (1u << (31 - x));
                    }
                    bw.Write((byte)((rowMask >> 24) & 0xFF));
                    bw.Write((byte)((rowMask >> 16) & 0xFF));
                    bw.Write((byte)((rowMask >> 8) & 0xFF));
                    bw.Write((byte)(rowMask & 0xFF));
                }
            }

            return buffer;
        }
    }
}
