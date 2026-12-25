using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // MOVE p TO (1, 2) and MOVE b BY (1, 0)
    internal class MoveSentence<TPosition> : GdlSentence<TPosition>
    {
        // Internal
        private const string AttachedPoint = "An attached point only moves together with the line that it is on.";
        private readonly IReadOnlyList<GdlTerm> _things;
        private readonly bool _isBy;
        // The place, or the way there.
        private readonly TPosition _position;


        // Content --------------------
        public MoveSentence(SentenceToken token, IReadOnlyList<GdlTerm> things, bool isBy, TPosition position)
            : base(token) => (_things, _isBy, _position) = (things, isBy, position);

        public override void Run(GdlChange<TPosition> change)
        {
            var things = change.FindParts(_things);
            if (_isBy) MoveBy(change, things);
            else MoveTo(change, things);
        }

        private void MoveTo(GdlChange<TPosition> change, IReadOnlyList<object> things)
        {
            if (things.Count != 1 || things[0] is IReadOnlySegment<TPosition>)
                throw change.Fail(_things[0], "Only one point or handle can move TO a place. The rest moves BY.");

            change.Move(GetMovable(things[0]) ?? throw change.Fail(_things[0], AttachedPoint), _position);
        }

        // A line moves with its ends and its handles. Whatever is there more than once still moves once.
        private void MoveBy(GdlChange<TPosition> change, IReadOnlyList<object> things)
        {
            var lines = things.OfType<IReadOnlySegment<TPosition>>().ToArray();
            if (!lines.All(HasShapeOfItsOwn))
                throw change.Fail(_things[0], "A line that follows other lines cannot be moved.");

            var points = things.Concat(lines.SelectMany(line => line.Nodes)).OfType<INode<TPosition>>().ToArray();
            var handles = things.Where(thing => thing is not (INode<TPosition> or IReadOnlySegment<TPosition>))
                .Select(GetMovable).Concat(lines.SelectMany(GetHandles));
            var moving = new HashSet<object>(points.Concat<object>(handles));
            if (!points.All(IsMoving)) throw change.Fail(_things[0], AttachedPoint);

            foreach (var each in moving.OfType<IMovable<TPosition>>())
                change.Move(each, change.Network.Space.Add(each.Position, _position));

            // An attached point is carried along when its line moves as a whole.
            bool IsMoving(INode<TPosition> point) => point is IMovable<TPosition>
                ? moving.Contains(point)
                : GdlNetwork<TPosition>.GetPin(point)?.AnchorSegment is IReadOnlySegment<TPosition> line
                    && HasShapeOfItsOwn(line)
                    && line.Nodes.Cast<INode<TPosition>>().All(IsMoving) && GetHandles(line).All(moving.Contains);
        }

        // Its ends and handles decide where such a line is, and not another line.
        private static bool HasShapeOfItsOwn(IReadOnlySegment<TPosition> line) =>
            line is IShapedSegment<TPosition> { ShaperEntry: null or { Handles: { Count: > 0 } } };

        private static IMovable<TPosition> GetMovable(object thing) =>
            thing is GdlHandle<TPosition> handle ? handle.Find() : thing as IMovable<TPosition>;

        private static IEnumerable<IMovable<TPosition>> GetHandles(IReadOnlySegment<TPosition> line) =>
            ((IShapedSegment<TPosition>)line).ShaperEntry?.Handles ?? Enumerable.Empty<IMovable<TPosition>>();

        public override string Write(GdlSpace<TPosition> space) =>
            $"MOVE {GdlText.Write(_things)} {(_isBy ? "BY" : "TO")} {space.Write(_position)}";
    }
}
