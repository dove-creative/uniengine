using System;
using System.Collections.Generic;
using System.Numerics;

namespace BlackThunder.UniEngine.Samples.CameraSystem
{
    internal enum LotKind { Building, Tower, Park }

    internal readonly struct Lot
    {
        public LotKind Kind { get; }
        public Vector2 Center { get; }
        public Vector2 Size { get; }
        public float Height { get; }

        // The map lies on the ground of the 3D city, with its Y axis along Z.
        public Vector3 Center3D => new(Center.X, Height / 2f, Center.Y);
        public Vector3 Size3D => new(Size.X, Height, Size.Y);


        public Lot(LotKind kind, Vector2 center, Vector2 size, float height) =>
            (Kind, Center, Size, Height) = (kind, center, size, height);
    }

    // A fixed picture to look at. The cameras know nothing about it.
    internal static class CityMap
    {
        // Front
        public const float Length = 200f;
        public const float GroundLength = Length + BlockLength;
        public static IReadOnlyList<Lot> Lots { get; } = CreateLots();
        public static IReadOnlyList<(string Name, Vector2 Position)> Places { get; } = new[]
        {
            ("중앙 광장", Vector2.Zero),
            ("북쪽 역", new Vector2(0f, 40f)),
            ("남쪽 시장", new Vector2(0f, -40f)),
            ("서쪽 학교", new Vector2(-40f, 0f)),
            ("동쪽 항구", new Vector2(40f, 0f)),
        };

        // Internal
        private const float BlockLength = 20f;
        private const float RoadWidth = 4f;


        // Content
        private static List<Lot> CreateLots()
        {
            var random = new Random(7);
            var heights = new Random(11);
            var lots = new List<Lot>();

            // Blocks are centered on the places, with roads between them.
            for (var x = -Length / 2f; x <= Length / 2f; x += BlockLength)
            {
                for (var y = -Length / 2f; y <= Length / 2f; y += BlockLength) AddBlock(new Vector2(x, y));
            }

            return lots;

            void AddBlock(Vector2 center)
            {
                var size = BlockLength - RoadWidth;
                if (center == Vector2.Zero || random.NextDouble() < 0.14d)
                {
                    lots.Add(new Lot(LotKind.Park, center, new Vector2(size), 0.3f));
                    return;
                }

                var columns = random.Next(1, 4);
                var rows = random.Next(1, 4);
                var cell = new Vector2(size / columns, size / rows);
                for (int i = 0; i < columns * rows; i++)
                {
                    var corner = center - new Vector2(size / 2f) + new Vector2(i % columns, i / columns) * cell;
                    var kind = random.NextDouble() < 0.12d ? LotKind.Tower : LotKind.Building;
                    var height = (float)heights.NextDouble() * (kind == LotKind.Tower ? 8f : 4f)
                        + (kind == LotKind.Tower ? 11f : 3f);
                    lots.Add(new Lot(kind, corner + cell / 2f, cell - new Vector2(1f), height));
                }
            }
        }
    }
}
