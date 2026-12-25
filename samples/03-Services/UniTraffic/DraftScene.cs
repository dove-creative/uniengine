using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // What a click or a drag on a draft does.
    internal enum DraftTool
    {
        Create,
        Move,
        Erase,
    }

    // Empty ground, on which straight roads are drawn from point to point, and also from and to the middle of one that
    // is there already. The Brush says where one can be drawn, makes it and joins it with the others. The scene only
    // tells it what is pointed at.
    internal class DraftScene : BrushScene
    {
        // Front --------------------
        public override Vector2 Size => new(110f, 64f);
        public override bool CanTurn => Tool == DraftTool.Move;

        // The next road starts somewhere else after another tool was used.
        public DraftTool Tool
        {
            get => _tool;
            set
            {
                if (_tool == value) return;
                Stop();
                (_tool, Erased) = (value, null);
            }
        }

        // The next road
        public bool IsDrawing => Brush.Creator.AnchorNode != null;
        // Whether a click where the pointer is now does something.
        public bool CanDraw => Brush.CanDraw;
        public Vector2 Start => Brush.Creator.AnchorNode?.Position ?? End;
        public Vector2 End => Pointed.Position;
        // Whether the pointer is on a road, or at a point of one.
        public bool IsOnRoad => Pointed.Node is { IsIsolated: false } || Pointed.Segment != null;
        // The road that a click would erase.
        public Avenue Erased { get; private set; }
        // From the Spine to the left and the right edge of the pavement.
        public (float Left, float Right) Sides => (
            Brush.Template.Lanes.Min(lane => lane.DeltaPosition - lane.Width / 2f) - Brush.Template.Shoulder,
            Brush.Template.Lanes.Max(lane => lane.DeltaPosition + lane.Width / 2f) + Brush.Template.Shoulder);
        // All that was done since the ground was empty.
        public DraftLog Log { get; } = new();

        // The kinds of roads that are there at first.
        public static IReadOnlyList<Template> Templates { get; } = new[]
        {
            Create(-0.5f, 0.5f), Create(-1.5f, -0.5f, 0.5f, 1.5f), Create(0f),
        };

        // Internal
        private DraftTool _tool;
        // Before it goes to the line of a road.
        private (Vector2 Place, bool IsAtNode) _pointer;


        // Content --------------------
        // Construction
        public DraftScene() : base(Templates[0]) => Refresh();

        // The lanes on the left of the Spine come toward its start.
        private static Template Create(params float[] sides) => new(Shoulder, sides.Select(side =>
            new LaneData(side * LaneWidth, side < 0f ? Backward : Forward, LaneWidth)).ToArray());

        // Drawing --------------------
        // The pointer is at a place, or at a point that is there already. On the pavement of a road it goes to the
        // line in the middle, and on a Junction to its point.
        public void Point(Vector2 place, Node node)
        {
            _pointer = (node?.Position ?? place, node != null);
            // The nearest one, where some of them meet.
            Erased = Tool != DraftTool.Erase ? null : Avenues.Where(avenue => FindOn(avenue, place).HasValue)
                .OrderBy(avenue => Vector2.Distance(GetNearest(GetLine(avenue), place), place)).FirstOrDefault();
            Pointed = node != null ? new Detection<Vector2>(node.Position, node)
                : Avenues.Select(avenue => FindOn(avenue, place)).Where(each => each.HasValue)
                    .OrderBy(each => Vector2.Distance(each.Value.Position, place)).FirstOrDefault()
                ?? new Detection<Vector2>(place);
            Brush.Creator.Update();
        }

        // Null when the place does not lie on the road.
        private static Detection<Vector2>? FindOn(Avenue avenue, Vector2 place)
        {
            var line = GetLine(avenue);
            var (from, to) = ((Node)line.From, (Node)line.To);
            var length = Vector2.Distance(from.Position, to.Position);
            var way = (to.Position - from.Position) / length;
            var along = Vector2.Dot(place - from.Position, way);
            var side = Vector2.Dot(place - from.Position, new Vector2(way.Y, -way.X));
            var (left, right) = GetSides(avenue);
            if (along < 0f || along > length || side < left || side > right) return null;

            // Before the Avenue begins or behind its end lies a Junction.
            var start = Vector2.Distance(from.Position, avenue.Spine.GetPosition((0f, 0f)));
            return along < start ? new Detection<Vector2>(from.Position, from)
                : along > start + avenue.Spine.Length ? new Detection<Vector2>(to.Position, to)
                : new Detection<Vector2>(from.Position + way * along, segment: line);
        }

        private static Vector2 GetNearest(Segment line, Vector2 place)
        {
            var (from, way) = (((Node)line.From).Position, ((Node)line.To).Position - ((Node)line.From).Position);
            return from + way * Math.Clamp(Vector2.Dot(place - from, way) / way.LengthSquared(), 0f, 1f);
        }

        // Does what the tool is for, where the pointer is.
        public bool Click() => Tool switch
        {
            DraftTool.Create => Put(),
            DraftTool.Erase => Erase(),
            _ => false,
        };

        // A road that has come to another one ends there.
        private bool Put()
        {
            var isOnRoad = IsOnRoad;
            NetworkCreation<Vector2> creation = default;
            var isDone = CanDraw && Brush.Creator.TryConfirm(out creation);
            Log.AddClick(Brush.Template, _pointer.Place, _pointer.IsAtNode, isOnRoad, isDone);
            if (!isDone) return false;

            if (creation.Segment != null && isOnRoad) base.Stop();
            Refresh();

            return true;
        }

        public override void Stop()
        {
            if (IsDrawing) Log.AddStop();
            base.Stop();
        }

        // Edit --------------------
        protected override void Move(Node end, Vector2 position)
        {
            var from = end.Position;
            base.Move(end, position);
            Log.AddDrag(end, from, position, end.Position == position);
        }

        // From the Spine to the left and the right edge of the pavement of a road that is there.
        public static (float Left, float Right) GetSides(Avenue avenue)
        {
            var lanes = avenue.Lanes.Select(lane => (avenue.Spine.GetPlace(lane.Start).Side, lane.Width)).ToArray();
            return (lanes.Min(lane => lane.Side - lane.Width / 2f) - avenue.Shoulder,
                lanes.Max(lane => lane.Side + lane.Width / 2f) + avenue.Shoulder);
        }

        private bool Erase()
        {
            if (Erased == null) return false;

            Remove(Erased);
            Erased = null;
            Log.AddErase(_pointer.Place);
            Refresh();

            return true;
        }

        public void EraseLast()
        {
            base.Stop();
            if (Avenues.Count > 0) Remove(Avenues[^1]);
            Erased = null;
            Log.AddEraseLast();
            Refresh();
        }

        public void EraseAll()
        {
            base.Stop();
            while (Avenues.Count > 0) Remove(Avenues[^1]);
            Erased = null;
            Log.Clear();
            Refresh();
        }
    }
}
