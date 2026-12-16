using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace BlackThunder.UniEngine.Samples.LineCraft
{
    // A picture that keeps the nearest thing at each pixel, since the bars of a grid run through each other. Points
    // have their place on the picture as X and Y, and the inverse of their distance as Z.
    internal class DepthImage
    {
        // Internal
        // Lines lie on the faces they belong to, and have to win against them.
        private const float LineBias = 1.004f;
        private readonly int _width;
        private readonly int _height;
        private readonly int[] _colors;
        private readonly float[] _depths;


        // Content --------------------
        // Construction
        public DepthImage(int width, int height)
        {
            (_width, _height) = (width, height);
            _colors = new int[width * height];
            _depths = new float[width * height];
        }

        // Drawing
        public void Clear()
        {
            Array.Clear(_colors);
            Array.Clear(_depths);
        }

        public void DrawTriangle(Vector3 a, Vector3 b, Vector3 c, int color)
        {
            var area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            if (MathF.Abs(area) < 1e-6f) return;

            var (left, right) = GetRange(a.X, b.X, c.X, _width);
            var (top, bottom) = GetRange(a.Y, b.Y, c.Y, _height);

            for (int y = top; y <= bottom; y++)
                for (int x = left; x <= right; x++)
                {
                    var first = ((b.X - x) * (c.Y - y) - (b.Y - y) * (c.X - x)) / area;
                    var second = ((c.X - x) * (a.Y - y) - (c.Y - y) * (a.X - x)) / area;
                    var third = 1f - first - second;
                    if (first >= 0f && second >= 0f && third >= 0f)
                        Draw(x, y, a.Z * first + b.Z * second + c.Z * third, color);
                }
        }

        private static (int Low, int High) GetRange(float a, float b, float c, int size) => (
            (int)Math.Clamp(MathF.Floor(MathF.Min(a, MathF.Min(b, c))), 0f, size - 1f),
            (int)Math.Clamp(MathF.Ceiling(MathF.Max(a, MathF.Max(b, c))), 0f, size - 1f));

        public void DrawLine(Vector3 from, Vector3 to, int width, int color)
        {
            var length = MathF.Max(MathF.Abs(to.X - from.X), MathF.Abs(to.Y - from.Y));
            var steps = (int)MathF.Min(length + 1f, 20000f);

            for (int i = 0; i <= steps; i++)
            {
                var point = Vector3.Lerp(from, to, i / (float)steps);
                for (int y = 0; y < width; y++)
                    for (int x = 0; x < width; x++)
                        Draw((int)point.X + x, (int)point.Y + y, point.Z * LineBias, color);
            }
        }

        private void Draw(int x, int y, float depth, int color)
        {
            if (x < 0 || y < 0 || x >= _width || y >= _height) return;
            var index = y * _width + x;
            if (depth <= _depths[index]) return;

            (_depths[index], _colors[index]) = (depth, color);
        }

        // Output
        public WriteableBitmap ToBitmap()
        {
            var bitmap = new WriteableBitmap(
                new PixelSize(_width, _height), new Avalonia.Vector(96d, 96d),
                PixelFormat.Bgra8888, AlphaFormat.Premul);
            using var frame = bitmap.Lock();
            for (int y = 0; y < _height; y++)
                Marshal.Copy(_colors, y * _width, frame.Address + y * frame.RowBytes, _width);

            return bitmap;
        }
    }
}
