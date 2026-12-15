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


        public Lot(LotKind kind, Vector2 center, Vector2 size) => (Kind, Center, Size) = (kind, center, size);
    }

    // A fixed picture to look at. The cameras know nothing about it.
    internal static class CityMap
    {
        // Front
        public const float Length = 200f;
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
                    lots.Add(new Lot(LotKind.Park, center, new Vector2(size)));
                    return;
                }

                var columns = random.Next(1, 4);
                var rows = random.Next(1, 4);
                var cell = new Vector2(size / columns, size / rows);
                for (int i = 0; i < columns * rows; i++)
                {
                    var corner = center - new Vector2(size / 2f) + new Vector2(i % columns, i / columns) * cell;
                    var kind = random.NextDouble() < 0.12d ? LotKind.Tower : LotKind.Building;
                    lots.Add(new Lot(kind, corner + cell / 2f, cell - new Vector2(1f)));
                }
            }
        }
    }
}
