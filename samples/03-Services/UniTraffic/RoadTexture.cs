using System;
using System.Numerics;
using BlackThunder.UniTraffic;
using SkiaSharp;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // A picture that is repeated over a mesh. UVs are in meters, so each texture knows how much ground it covers.
    // Colors are red, green, blue and alpha from 0 to 1.
    internal class RoadTexture
    {
        // Front
        // For places in meters.
        public SKShader Shader { get; }

        // Internal
        // Far away and seen from low above, many pixels of the texture come into one of the picture.
        private const int MostSamples = 16;
        private const int Resolution = 64;
        private const float DashLength = 3f;
        private const float GuideLength = 1f;
        private const float HatchGap = 1.2f;
        private const float HatchWidth = 0.15f;
        private static readonly Vector3 _white = new(0.91f, 0.91f, 0.9f);
        private static readonly Vector3 _yellow = new(0.93f, 0.65f, 0.11f);


        // Content --------------------
        // Construction
        private RoadTexture(float width, float height, int columns, int rows, Func<Vector2, Vector4> getColor)
        {
            var step = new Vector2(width / columns, height / rows);
            using var pixels = new SKBitmap(
                new SKImageInfo(columns, rows, SKColorType.Rgba8888, SKAlphaType.Unpremul));
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++)
                {
                    var color = getColor(new Vector2(x + 0.5f, y + 0.5f) * step);
                    pixels.SetPixel(x, y, (SKColor)new SKColorF(color.X, color.Y, color.Z, color.W));
                }

            using var image = SKImage.FromBitmap(pixels);
            Shader = image.ToShader(
                SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, new SKSamplingOptions(MostSamples),
                SKMatrix.CreateScale(step.X, step.Y));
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
    }
}
