using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniTraffic
{
    // What a designer has put together for a Design so far. Everything without a length or without any ground is left
    // out.
    internal class DesignSketch
    {
        // Front
        public List<Area> Areas { get; } = new();
        public List<Area> Pavement { get; } = new();
        public List<DesignLine> Lines { get; } = new();
        public List<DesignHatching> Hatchings { get; } = new();

        // Internal
        // How far neighbors lie on each other, so that there is no gap between them.
        public const float Overlap = 0.05f;


        // Content --------------------
        public DesignPath AddLine(
            RoadMaterial material,
            DesignPath path,
            float middle = 0f,
            float width = DesignLine.DefaultWidth,
            bool isOuter = false)
        {
            if (path != null) Lines.Add(new DesignLine(material, path, middle, width, isOuter));
            return path;
        }

        public void AddHatching(RoadMaterial material, DesignPath left, DesignPath right)
        {
            if (left != null && right != null) Hatchings.Add(new DesignHatching(material, left, right));
        }

        // Areas --------------------
        // The ground inside of some ways, each of which goes on from its start or back from its end. Between them the
        // outline is straight.
        public static void Enclose(List<Area> areas, params (DesignPath Path, bool IsForward)[] ways)
        {
            var outline = new List<IReadOnlySegment<Vector2, float>>();
            Vector2? first = null;
            Vector2 last = default;

            foreach (var (path, isForward) in ways)
            {
                if (path == null) continue;
                var hinges = path.Segment.Hinges;
                var (start, end) = (hinges[0].Position, hinges[hinges.Count - 1].Position);
                if (!isForward) (start, end) = (end, start);

                if (first == null) first = start;
                else Connect(last, start);
                outline.Add(path.Segment);
                last = end;
            }

            if (first is not { } beginning) return;
            Connect(last, beginning);
            if (outline.Count > 1) areas.Add(new Area(outline.ToArray()));

            void Connect(Vector2 from, Vector2 to)
            {
                if (Vector2.Distance(from, to) > DesignPath.MinGap / 2f)
                    outline.Add(new Segment(new Node(from), new Node(to)));
            }
        }

        // Pavement across the seam between two neighbors, whose ends lie on the same line.
        public void AddSeam(Vector2 left, Vector2 right, Vector2 direction)
        {
            var way = Vector2.Normalize(direction) * Overlap;
            Enclose(Pavement,
                (DesignPath.Create(new[] { left - way, left + way }), true),
                (DesignPath.Create(new[] { right - way, right + way }), false));
        }

        // Positions a little to the inside of an outline.
        public static IEnumerable<Vector2> PushInside(IEnumerable<Outline.Foot> feet) =>
            feet.Select(foot => foot.Position - foot.Outward * Overlap);
    }
}
