using System.Collections.Generic;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.RouteSystem.Planar;
using INode = BlackThunder.GeoSystem.Geometry.Planar.INode;
using IReadOnlySegment = BlackThunder.GeoSystem.Geometry.Planar.IReadOnlySegment;

namespace BlackThunder.GeoSystem.Gdl
{
    /// <summary>
    /// The plane, where a position is (x, y) and a line can be quadratic or cubic.
    /// </summary>
    public class PlanarGdlSpace : GdlSpace<Vector2>
    {
        // Front
        public override int Dimension => 2;
        public override IReadOnlyDictionary<string, (IShaper<Vector2> Shaper, int HandleCount)> Curves { get; } =
            new Dictionary<string, (IShaper<Vector2> Shaper, int HandleCount)>
            {
                ["quadratic"] = (new QuadraticBezierShaper(), 1),
                ["cubic"] = (new CubicBezierShaper(), 2),
            };


        // Content --------------------
        // Positions
        public override Vector2 CreatePosition(IReadOnlyList<float> numbers) => new(numbers[0], numbers[1]);
        public override IReadOnlyList<float> GetNumbers(Vector2 position) => new[] { position.X, position.Y };

        // Points and lines
        public override bool TryCreatePoint(Vector2 position, out INode<Vector2> point)
        {
            point = new Node(position);
            return true;
        }

        public override bool TryAttachPoint(
            IReadOnlySegment<Vector2> line, Location location, out INode<Vector2> point)
        {
            point = line is IReadOnlySegment anchor ? new SegmentPin(anchor, location) : null;
            return point != null;
        }

        public override bool TryCreateLine(
            INode<Vector2> from, INode<Vector2> to, out IReadOnlySegment<Vector2> line)
        {
            line = from is INode start && to is INode end ? new Segment(start, end) : null;
            return line != null;
        }

        public override Geometry.ControlHandle<Vector2> CreateHandle(Vector2 position) => new ControlHandle(position);

        public override void CopySettings(IReadOnlySegment<Vector2> source, IReadOnlySegment<Vector2> target)
        {
            base.CopySettings(source, target);
            if (source is SegmentBase<Vector2, float> from && target is SegmentBase<Vector2, float> to)
                to.Epsilon = from.Epsilon;
        }
    }
}
