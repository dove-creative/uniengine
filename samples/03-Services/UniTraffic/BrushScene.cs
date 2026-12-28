using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniTraffic;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // Roads that are drawn from point to point and joined. The points between them can be moved.
    internal abstract class BrushScene : DemoScene
    {
        // Front --------------------
        public TdlEditor Editor { get; } = new();
        // The hand that draws and changes roads. Everything that it does is a text in the end.
        public TdlManipulator Manipulator { get; }
        // One that comes back stands where it was before, and keeps its color.
        public override IReadOnlyList<Avenue> Avenues => Editor.Roads;
        public override IReadOnlyList<Node> Nodes => _things.OfType<Node>().Where(node => !node.IsDisposed).ToArray();
        public override IReadOnlyList<Vector2> Marks => _things.OfType<INode<Vector2>>()
            .Where(point => point is ISegmentPin).Select(point => point.Position).ToArray();
        public override IReadOnlyList<Segment> Guides =>
            _things.OfType<Segment>().Except(Avenues.Select(GetLine)).ToArray();
        // Where roads turn, or more than two of them meet.
        public IEnumerable<Junction> Junctions => _junctions.Where(junction => !junction.IsDisposed);
        // Every Avenue has another color than the one before it, and the vehicles keep it in a Junction.
        public override IReadOnlyList<(char Group, Lane Lane)> Lanes
        {
            get
            {
                var groups = Avenues.Select((avenue, i) => (avenue, Group: "ABCD"[i % 4]))
                    .ToDictionary(pair => pair.avenue, pair => pair.Group);
                return Avenues.SelectMany(avenue => avenue.Lanes.Select(lane => (groups[avenue], lane)))
                    .Concat(Junctions.SelectMany(junction => junction.Lanes)
                        .Select(lane => (groups[lane.Previous[0].Avenue], lane))).ToArray();
            }
        }

        // The points and lines that are there.
        protected IReadOnlyList<object> Things => _things;

        // Internal
        private readonly List<object> _things = new();
        private readonly List<Junction> _junctions = new();
        // Null where nobody selects roads.
        private readonly RoadColliders _colliders;
        // The roads only meet what looks for them, and not each other.
        private const uint SelectorLayer = 1U << 0;
        private const uint RoadLayer = 1U << 1;


        // Content --------------------
        protected BrushScene(Template template, CollisionSpace2D space = null)
        {
            if (space != null) _colliders = new RoadColliders(Editor, space, RoadLayer, SelectorLayer);
            Manipulator = new TdlManipulator(Editor, template, _colliders);
            Manipulator.Mover.Snap = place => Round(place);
            Editor.Added += _things.Add;
            Editor.Removed += thing => _things.Remove(thing);
            Editor.Drawn += avenue => Add(avenue, avenue.Shoulder);
            Editor.Erased += Hide;
            Editor.Joined += junction =>
            {
                _junctions.RemoveAll(each => each.IsDisposed);
                _junctions.Add(junction);
                Designs.Add(junction);
            };
        }

        // Nobody points more exactly than this, and the texts stay easy to read.
        protected static Vector2 Round(Vector2 place, int digits = 1) =>
            // Without a negative zero, which looks odd in a text.
            new(MathF.Round(place.X, digits) + 0f, MathF.Round(place.Y, digits) + 0f);

        // Edit --------------------
        public override void Press(Node end, Vector2 place)
        {
            Manipulator.Point(new Detection<Vector2>(end.Position, end));
            Manipulator.Press(place);
        }

        // The hand knows by itself what it holds, and nothing moves when it holds nothing any more.
        protected override void Move(Node end, Vector2 position) => Manipulator.Drag(position);

        // The scene follows a text by itself.
        public override void EndTurn()
        {
            if (Manipulator.Release() == ManipulatorResult.Canceled) Refresh();
        }

        public override void CancelTurn() => Stop();

        // Ends what the pointer has begun.
        public void Stop()
        {
            var isMoving = Manipulator.Step is TdlStep.Move or TdlStep.ModifyShoulder or TdlStep.ModifySpine;
            Manipulator.Cancel();
            if (isMoving) Refresh();
        }

        // Lifetime
        public override void Dispose()
        {
            Manipulator.Dispose();
            _colliders?.Dispose();
            // The editor still joins those that are left.
            while (Avenues.Count > 0) Remove(Avenues[^1]);
            Editor.Dispose();
            foreach (var line in _things.OfType<Segment>().Where(line => !line.IsDisposed)) line.Dispose();
            foreach (var node in Nodes) node.Dispose();
            base.Dispose();
        }
    }
}
