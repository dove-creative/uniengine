using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // A picture that keeps the nearest thing at each pixel. Points have their place on the picture as X and Y, and the
    // inverse of their distance as Z. Something with holes has to be drawn after what is seen through them.
    internal class DepthImage
    {
        // Internal
        // Lines lie on the faces they belong to, and have to win against them.
        private const float LineBias = 1.0005f;
        // Neighbors do not round their common edge in the same way, and there is no gap between them.
        private const float EdgeTolerance = 0.002f;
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

        public void DrawTriangle(
            (Vector3 Place, Vector2 UV) a, (Vector3 Place, Vector2 UV) b, (Vector3 Place, Vector2 UV) c,
            RoadTexture texture)
        {
            var (u, v, w) = (a.Place, b.Place, c.Place);
            var area = (v.X - u.X) * (w.Y - u.Y) - (v.Y - u.Y) * (w.X - u.X);
            if (MathF.Abs(area) < 1e-6f) return;

            // UVs divided by the distance change evenly on the picture.
            var (first, second, third) = (a.UV * u.Z, b.UV * v.Z, c.UV * w.Z);
            var top = (int)Math.Clamp(MathF.Ceiling(MathF.Min(u.Y, MathF.Min(v.Y, w.Y))), 0f, _height);
            var bottom = (int)Math.Clamp(MathF.Floor(MathF.Max(u.Y, MathF.Max(v.Y, w.Y))), -1f, _height - 1f);

            for (int y = top; y <= bottom; y++)
            {
                var (left, right) = (0f, _width - 1f);
                Narrow(v, w, y);
                Narrow(w, u, y);
                Narrow(u, v, y);

                for (int x = (int)MathF.Ceiling(left - EdgeTolerance); x <= right + EdgeTolerance; x++)
                {
                    var atFirst = ((v.X - x) * (w.Y - y) - (v.Y - y) * (w.X - x)) / area;
                    var atSecond = ((w.X - x) * (u.Y - y) - (w.Y - y) * (u.X - x)) / area;
                    var atThird = 1f - atFirst - atSecond;
                    var depth = u.Z * atFirst + v.Z * atSecond + w.Z * atThird;
                    var uv = (first * atFirst + second * atSecond + third * atThird) / depth;
                    Draw(x, y, depth, texture.Sample(uv));
                }

                // Leaves the part of the row that lies on the inner side of an edge.
                void Narrow(Vector3 from, Vector3 to, int row)
                {
                    var slope = (from.Y - to.Y) / area;
                    var rest = (from.X * (to.Y - row) - (from.Y - row) * to.X) / area;
                    if (slope > 0f) left = MathF.Max(left, -rest / slope);
                    else if (slope < 0f) right = MathF.Min(right, -rest / slope);
                    else if (rest < 0f) right = -1f;
                }
            }
        }

        public void DrawLine(Vector3 from, Vector3 to, int width, Vector4 color)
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

        private void Draw(int x, int y, float depth, Vector4 color)
        {
            if (x < 0 || y < 0 || x >= _width || y >= _height || color.W <= 0f) return;
            var index = y * _width + x;
            if (depth <= _depths[index]) return;

            // The holes and their soft edges do not hide what is drawn later.
            if (color.W >= 0.5f) _depths[index] = depth;
            _colors[index] = Mix(_colors[index], color);
        }

        // Both the picture and the result have their colors multiplied by their alpha.
        private static int Mix(int back, Vector4 color)
        {
            var rest = 1f - color.W;
            return Add(24, 1f) | Add(16, color.X) | Add(8, color.Y) | Add(0, color.Z);

            int Add(int shift, float value) =>
                (int)Math.Clamp(value * color.W * 255f + (back >> shift & 255) * rest + 0.5f, 0f, 255f) << shift;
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
