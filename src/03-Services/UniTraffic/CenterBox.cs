using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using Corner = BlackThunder.UniTraffic.JunctionLines.Corner;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// A white line around the middle of a junction, only for its looks. Its corners are where the outer lines of
    /// neighboring roads would meet. Beside a road that passes on one side, it ends at the outer line there.
    /// </summary>
    public class CenterBox : IDisposable
    {
        // Front
        public JunctionLines Lines { get; }
        /// <summary>
        /// What LineCraft made. The material of its Shape is a RoadMaterial.
        /// </summary>
        public Structure Structure { get; }

        // Property
        public bool IsDisposed { get; private set; }

        // Internal
        // The sine of the widest turn that an outer line makes when it only passes, which is 30 degrees.
        private const float PassingSine = 0.5f;
        private readonly MeshLines _lines = new();
        // It starts in the middle of a side, where its ends meet without a gap. Then there are two Nodes for each
        // corner of the junction, which lie at one place unless the outer line passes there.
        private readonly Node[] _nodes;
        private readonly Segment[] _sides;

        private class BoxRule : Rule
        {
            protected internal override void Build(Blueprint blueprint) =>
                blueprint.AddStrip(blueprint.BaseLines[0], RoadMaterial.White);
        }


        // Content --------------------
        // Construction
        /// <summary>
        /// Makes the line in a Model. There is none as long as the outer lines do not go around a middle.
        /// </summary>
        public CenterBox(Model model, JunctionLines lines)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (model.IsDisposed) throw new ObjectDisposedException(nameof(Model));
            Lines = lines ?? throw new ArgumentNullException(nameof(lines));
            if (lines.IsDisposed) throw new ArgumentException("The lines are disposed.", nameof(lines));

            _nodes = Enumerable.Range(0, lines.Corners.Count * 2 + 1).Select(_ => new Node()).ToArray();
            _sides = _nodes.Select((node, i) => new Segment(node, _nodes[(i + 1) % _nodes.Length])).ToArray();
            PlaceNodes();
            foreach (var corner in lines.Corners)
                corner.Outline.EventHub.Connect(this)
                    .OnUpdatedWhere(events => (events & (int)GeoEvents.Shape) != 0, PlaceNodes);

            Structure = new Structure(model, new BoxRule(), _lines.AddRoute(_sides));
            Structure.EventHub.Connect(this).OnDisposing(Dispose);
            lines.Follow(this, Structure);
        }

        // Places --------------------
        private void PlaceNodes()
        {
            var places = FindPlaces();
            _nodes[0].Position = (places[places.Length - 1] + places[0]) / 2f;
            for (int i = 0; i < places.Length; i++) _nodes[i + 1].Position = places[i];
        }

        // All at one place when there is nothing to go around.
        private Vector2[] FindPlaces()
        {
            var corners = Lines.Corners;
            var count = corners.Count;
            var meetings = corners.Select(FindMeeting).ToArray();
            var places = new Vector2[count * 2];
            if (count < 3) return places;

            for (int i = 0; i < count; i++)
            {
                if (meetings[i] is { } meeting)
                {
                    places[2 * i] = places[2 * i + 1] = meeting;
                    continue;
                }

                // Straight over from the corners on both sides.
                if (meetings[(i + count - 1) % count] is not { } before || meetings[(i + 1) % count] is not { } after)
                    return new Vector2[count * 2];
                places[2 * i] = GetNearest(corners[i].Outline, before);
                places[2 * i + 1] = GetNearest(corners[i].Outline, after);
            }

            return places;
        }

        private static Vector2? FindMeeting(Corner corner)
        {
            var (from, to) = (corner.Outline.From.Position, corner.Outline.To.Position);
            if (!corner.Shaper.TryGetCorner(from, to, out var meeting)) return null;

            var (before, after) = (Vector2.Normalize(meeting - from), Vector2.Normalize(to - meeting));
            var isPassing = Vector2.Dot(before, after) > 0f
                && Math.Abs(before.X * after.Y - before.Y * after.X) <= PassingSine;
            return isPassing ? null : meeting;
        }

        private static Vector2 GetNearest(Segment line, Vector2 position) =>
            line.Hinges.Zip(line.Hinges.Skip(1), (from, to) =>
            {
                var way = to.Position - from.Position;
                var rate = Vector2.Dot(position - from.Position, way) / way.LengthSquared();
                return from.Position + way * Math.Clamp(rate, 0f, 1f);
            }).OrderBy(place => Vector2.DistanceSquared(place, position)).FirstOrDefault();

        // Lifetime --------------------
        /// <summary>
        /// Takes the line out of the Model. It also ends together with the lines of the junction or the Model.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            foreach (var corner in Lines.Corners) corner.Outline.EventHub.Disconnect(this);
            Lines.Unfollow(this, Structure);
            Structure.Dispose();
            _lines.Dispose();
            foreach (var side in _sides) side.Dispose();
            foreach (var node in _nodes) node.Dispose();
        }
    }
}
