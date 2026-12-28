using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Puts the roads of an editor into a space, so that they are found there, such as by a ray or in a rectangle. A
    /// road reaches from point to point and has a box for each straight part of its line, whose Subject is the Avenue.
    /// The boxes follow each text and each Undo. When the space is updated is up to the caller, and like everything
    /// that is moved, they are only sure to be found where they are after that.
    /// </summary>
    public class RoadColliders : IDisposable
    {
        // Front
        public CollisionSpace2D Space { get; }

        // Property
        public bool IsDisposed { get; private set; }

        // Internal
        private readonly TdlEditor _editor;
        private readonly uint _layers;
        private readonly uint _masks;
        private readonly Dictionary<Avenue, List<BoxCollider2D>> _boxes = new();


        // Content --------------------
        // Construction
        /// <summary>
        /// The editor and the space stay the caller's. The space has to live longer.
        /// </summary>
        /// <param name="editor">Draws and changes the roads.</param>
        /// <param name="space">Where they are put.</param>
        /// <param name="layers">What the roads are, as for any other collider.</param>
        /// <param name="masks">What they meet. Without their own layer they do not meet each other.</param>
        public RoadColliders(
            TdlEditor editor, CollisionSpace2D space, uint layers = 1U, uint masks = uint.MaxValue)
        {
            _editor = editor ?? throw new ArgumentNullException(nameof(editor));
            Space = space ?? throw new ArgumentNullException(nameof(space));
            (_layers, _masks) = (layers, masks);
            Follow();
            _editor.Changed += Follow;
        }

        // Query
        /// <summary>
        /// Finds the boxes of a road, from its start to its end. It is empty when the road is not there.
        /// </summary>
        public IReadOnlyList<ColliderHandle2D> Find(Avenue road) =>
            _boxes.TryGetValue(road ?? throw new ArgumentNullException(nameof(road)), out var boxes)
                ? boxes.ToArray() : Array.Empty<ColliderHandle2D>();

        // Updates --------------------
        // Whoever has selected a box still has it when its road moves.
        private void Follow()
        {
            var roads = _editor.Roads;
            foreach (var road in _boxes.Keys.Except(roads).ToArray()) Remove(road);
            foreach (var road in roads) Put(road);
        }

        private void Put(Avenue road)
        {
            if (!_boxes.TryGetValue(road, out var boxes))
            {
                boxes = new List<BoxCollider2D>();
                _boxes.Add(road, boxes);
                // It can also end without a text.
                road.Ended += RemoveEnded;
            }

            var parts = CreateParts(road);
            for (int i = 0; i < parts.Count; i++)
            {
                var (pose, size) = parts[i];
                if (i == boxes.Count)
                {
                    boxes.Add(Space.CreateBoxCollider(road, size, pose, layers: _layers, masks: _masks));
                    continue;
                }

                if (boxes[i].Pose != pose) boxes[i].Pose = pose;
                if (boxes[i].Size != size) boxes[i].Size = size;
            }

            foreach (var box in boxes.Skip(parts.Count)) box.Dispose();
            boxes.RemoveRange(parts.Count, boxes.Count - parts.Count);
        }

        private void RemoveEnded()
        {
            foreach (var road in _boxes.Keys.Where(road => road.IsDisposed).ToArray()) Remove(road);
        }

        private void Remove(Avenue road)
        {
            _boxes.Remove(road, out var boxes);
            road.Ended -= RemoveEnded;
            foreach (var box in boxes) box.Dispose();
        }

        // Shapes --------------------
        // As wide as the pavement, which can reach farther on one side of the Spine.
        private List<(Transform2D Pose, Vector2 Size)> CreateParts(Avenue road)
        {
            var parts = new List<(Transform2D, Vector2)>();
            var positions = _editor.Network.FindRoad(road).Line.Shape.Positions;
            var (left, right) = FindSides(road);
            if (left >= right) return parts;

            var places = positions.Where((place, i) => i == 0 || place != positions[i - 1]).ToArray();
            var ways = places.Skip(1).Select((place, i) => Vector2.Normalize(place - places[i])).ToArray();
            var reach = MathF.Max(MathF.Abs(left), MathF.Abs(right));
            for (int i = 0; i < ways.Length; i++)
            {
                var way = ways[i];
                var from = places[i] - way * (i == 0 ? 0f : FindOverlap(ways[i - 1], way));
                var to = places[i + 1] + way * (i == ways.Length - 1 ? 0f : FindOverlap(way, ways[i + 1]));
                parts.Add((new Transform2D(
                        (from + to) / 2f + new Vector2(way.Y, -way.X) * (left + right) / 2f,
                        MathF.Atan2(way.Y, way.X) * 180f / MathF.PI),
                    new Vector2(Vector2.Distance(from, to), right - left)));
            }

            return parts;

            // Both boxes reach to where their outer sides cross, so that there is no gap on the outside of a turn. No
            // curve that a road can follow turns by more than a right angle between them.
            float FindOverlap(Vector2 one, Vector2 other)
            {
                var cosine = Math.Clamp(Vector2.Dot(one, other), 0f, 1f);
                return reach * MathF.Sqrt((1f - cosine) / (1f + cosine));
            }
        }

        private static (float Left, float Right) FindSides(Avenue road)
        {
            var sides = road.Lanes.SelectMany(lane =>
            {
                var way = road.GetWay(lane);
                return new[] { (way.From.Side, lane.Width), (way.To.Side, lane.Width) };
            }).ToArray();

            return sides.Length == 0 ? default
                : (sides.Min(each => each.Side - each.Width / 2f) - road.Shoulder,
                    sides.Max(each => each.Side + each.Width / 2f) + road.Shoulder);
        }

        // Lifetime
        /// <summary>
        /// Takes the roads out of the space. They stay in the editor.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            _editor.Changed -= Follow;
            foreach (var road in _boxes.Keys.ToArray()) Remove(road);
        }
    }
}
