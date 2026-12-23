using System;
using System.Numerics;
using BlackThunder.UniTraffic;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // A picture that is repeated over a mesh. UVs are in meters, so each texture knows how much ground it covers.
    // Colors are red, green, blue and alpha from 0 to 1.
    internal class RoadTexture
    {
        // Internal
        private const int Resolution = 64;
        private const float DashLength = 3f;
        private const float GuideLength = 1f;
        private const float HatchGap = 1.2f;
        private const float HatchWidth = 0.15f;
        private static readonly Vector3 _white = new(0.91f, 0.91f, 0.9f);
        private static readonly Vector3 _yellow = new(0.93f, 0.65f, 0.11f);
        private readonly Vector2 _size;
        private readonly int _width;
        private readonly int _height;
        private readonly Vector4[] _pixels;


        // Content --------------------
        // Construction
        private RoadTexture(float width, float height, int columns, int rows, Func<Vector2, Vector4> getColor)
        {
            (_size, _width, _height) = (new Vector2(width, height), columns, rows);
            _pixels = new Vector4[columns * rows];
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++)
                    _pixels[y * columns + x] = getColor(new Vector2((x + 0.5f) / columns, (y + 0.5f) / rows) * _size);
        }

        public static RoadTexture Create(RoadMaterial material) => material switch
        {
            RoadMaterial.Pavement => CreatePlain(new Vector3(0.2f)),
            RoadMaterial.WhiteHatch => CreateHatching(_white),
            RoadMaterial.YellowHatch => CreateHatching(_yellow),
            RoadMaterial.White => CreatePlain(_white),
            RoadMaterial.WhiteDashed => CreateDashes(DashLength),
            RoadMaterial.WhiteGuide => CreateDashes(GuideLength),
            _ => CreatePlain(_yellow),
        };

        private static RoadTexture CreatePlain(Vector3 color) => new(1f, 1f, 1, 1, _ => new Vector4(color, 1f));

        // Painted for one length and left out for another one.
        private static RoadTexture CreateDashes(float length) => new(1f, length * 2f, 1, Resolution * 2,
            place => new Vector4(_white, place.Y < length ? 1f : 0f));

        // Stripes that run along the Spine and away from its left side by the same length.
        private static RoadTexture CreateHatching(Vector3 color) => new(
            HatchGap, HatchGap, Resolution, Resolution, place =>
            {
                var way = (place.Y - place.X + HatchGap) % HatchGap / MathF.Sqrt(2f);
                return new Vector4(color, way < HatchWidth ? 1f : 0f);
            });

        // Query
        // Goes over from each pixel to the next one, so that the stripes have soft edges.
        public Vector4 Sample(Vector2 uv)
        {
            if (_pixels.Length == 1) return _pixels[0];

            var (x, y) = (uv.X / _size.X * _width - 0.5f, uv.Y / _size.Y * _height - 0.5f);
            var (column, row) = ((int)MathF.Floor(x), (int)MathF.Floor(y));
            var (right, down) = (x - column, y - row);

            return Vector4.Lerp(
                Vector4.Lerp(GetPixel(column, row), GetPixel(column + 1, row), right),
                Vector4.Lerp(GetPixel(column, row + 1), GetPixel(column + 1, row + 1), right),
                down);
        }

        private Vector4 GetPixel(int column, int row) =>
            _pixels[Wrap(row, _height) * _width + Wrap(column, _width)];

        private static int Wrap(int index, int count) => (index % count + count) % count;
    }
}
