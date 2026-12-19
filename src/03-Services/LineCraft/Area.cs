using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// The sheet inside of a line that comes back to its start, in either direction. It is empty as long as the line
    /// does not come back, crosses itself or has nothing inside. The V of its texture goes the way that the line
    /// starts, and the U to the right of it, both as long as they are and counted from the start.
    /// </summary>
    public class Area : Sheet
    {
        // Front
        public Line Border { get; }

        // Internal
        private readonly Blueprint _blueprint;


        // Content
        internal Area(Structure structure, Blueprint blueprint, Line border) : base(structure)
        {
            (_blueprint, Border) = (blueprint, border);
            Follow(border, this);
        }

        private protected override PatchShape GetShape()
        {
            var path = Border.Path;
            if (path.IsEmpty) return PatchShape.Empty;

            var (start, last) = (path.Stops[0], path.Stops[path.Stops.Count - 1]);
            var isClosed = Vector3.Distance(start.Position, last.Position) <= LinePath.MinGap;
            if (!isClosed || path.Stops.Count < 4) return PatchShape.Empty;

            var places = path.Stops.Take(path.Stops.Count - 1).Select(stop => stop.Position).ToArray();
            // Both sides of a triangle could be seen otherwise, when the line goes around to the left.
            if (GetTurn(places.Select(GetOffset).ToArray()) < 0d) Array.Reverse(places, 1, places.Length - 1);
            var outline = places.Select(GetOffset).Select(offset => new Vector3(offset.X, 0f, offset.Z)).ToArray();
            if (!Filling.TryFill(outline, out var triangles)) return PatchShape.Empty;

            var forward = GetForward(start.Direction);
            var right = Vector3.Cross(Vector3.UnitY, forward);
            var lift = Border.Up * Height;
            return new PatchShape(places.Select(place => (place + lift, GetUV(GetOffset(place)))).ToArray(), triangles);

            Vector3 GetOffset(Vector3 place) => place - start.Position;
            Vector2 GetUV(Vector3 offset) => new(Vector3.Dot(offset, right), Vector3.Dot(offset, forward));
        }

        // Twice the area, which is positive when the line goes around to the right, as it is seen from above.
        private double GetTurn(IReadOnlyList<Vector3> outline) => outline.Select((from, i) =>
        {
            var to = outline[(i + 1) % outline.Count];
            return (double)from.Z * to.X - (double)from.X * to.Z;
        }).Sum();

        private Vector3 GetForward(Vector3 direction)
        {
            var forward = new Vector3(direction.X, 0f, direction.Z);
            return forward.LengthSquared() > 1e-8f ? Vector3.Normalize(forward) : Vector3.UnitZ;
        }

        private protected override void OnDisposing()
        {
            Border.EventHub.Disconnect(this);
            _blueprint.Remove(this);
        }
    }
}
