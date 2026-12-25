using System.Collections.Generic;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Solid;
using BlackThunder.GeoSystem.RouteSystem;

namespace BlackThunder.GeoSystem.Gdl
{
    /// <summary>
    /// The three-dimensional space, where a position is (x, y, z). Its lines are straight.
    /// </summary>
    public class SolidGdlSpace : GdlSpace<Vector3>
    {
        // Front
        public override int Dimension => 3;


        // Content --------------------
        // Positions
        public override Vector3 CreatePosition(IReadOnlyList<float> numbers) => new(numbers[0], numbers[1], numbers[2]);
        public override IReadOnlyList<float> GetNumbers(Vector3 position) =>
            new[] { position.X, position.Y, position.Z };

        // Points and lines
        public override bool TryCreatePoint(Vector3 position, out INode<Vector3> point)
        {
            point = new Node(position);
            return true;
        }

        public override bool TryAttachPoint(
            IReadOnlySegment<Vector3> line, Location location, out INode<Vector3> point)
        {
            point = line is IReadOnlySegment<Vector3, Quaternion> anchor
                ? new SegmentPin<Vector3, Quaternion>(anchor, location)
                : null;
            return point != null;
        }

        public override bool TryCreateLine(
            INode<Vector3> from, INode<Vector3> to, out IReadOnlySegment<Vector3> line)
        {
            line = new Segment(from, to);
            return true;
        }

        public override ControlHandle<Vector3> CreateHandle(Vector3 position) => new(position);

        public override void CopySettings(IReadOnlySegment<Vector3> source, IReadOnlySegment<Vector3> target)
        {
            base.CopySettings(source, target);
            if (source is SegmentBase<Vector3, Quaternion> from && target is SegmentBase<Vector3, Quaternion> to)
                to.Epsilon = from.Epsilon;
            if (source is Segment solid && target is Segment other) other.Up = solid.Up;
        }
    }
}
