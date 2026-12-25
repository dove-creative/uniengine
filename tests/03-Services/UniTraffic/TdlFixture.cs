using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using BlackThunder.UniTraffic;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    internal static class TdlFixture
    {
        // The templates two, four and one, whose lanes are those of BrushHand.
        public const string Templates =
            "DEFINE template two AS (-1.5b, 1.5f) WIDTH 3 SHOULDER 1\n"
            + "DEFINE template four AS (-4.5b, -1.5b, 1.5f, 4.5f) WIDTH 3 SHOULDER 1\n"
            + "DEFINE template one AS (0f) WIDTH 3 SHOULDER 0.5\n";

        public static TdlEditor CreateEditor(string text = "")
        {
            var editor = new TdlEditor();
            editor.Run(Templates + text);
            return editor;
        }

        // Everything that can be seen of the roads, in millimeters. The order of the Junctions does not count.
        public static string Describe(TdlEditor editor)
        {
            var roads = editor.Roads.Select(road =>
            {
                var line = BrushHand.GetLine(road);
                return $"{editor.GetName(line)}: {Write(line.From.Position)} to {Write(line.To.Position)}, "
                    + $"{Write(road.Spine.GetPosition((0f, 0f)))} {Write(road.Spine.Length)} {Write(road.Shoulder)} "
                    + string.Join(" ", road.Lanes.Select(lane => $"{Write(lane.Start.Position)}>"
                        + $"{Write(lane.End.Position)}/{lane.Width}/{lane.Next.Count}/{lane.Previous.Count}"));
            });
            var junctions = editor.Junctions.Select(junction => $"junction of {junction.Ends.Count}: "
                + string.Join(" ", junction.Lanes.Select(lane =>
                    $"{Write(lane.Start.Position)}>{Write(lane.End.Position)}").OrderBy(each => each)));

            return string.Join("\n", roads.Concat(junctions.OrderBy(each => each)));
        }

        private static string Write(Vector2 place) => $"({Write(place.X)}, {Write(place.Y)})";
        // Without a negative zero.
        private static string Write(float value) =>
            (MathF.Round(value * 1000f) + 0f).ToString(CultureInfo.InvariantCulture);

        // Runs all that was done once more in another editor.
        public static void CheckSentences(TdlEditor editor)
        {
            using var again = new TdlEditor();
            again.Run(string.Join("\n", editor.Sentences));
            Assert.That(Describe(again), Is.EqualTo(Describe(editor)));
            Assert.That(again.Names, Is.EquivalentTo(editor.Names));
        }
    }
}
