using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // DROP a and SINGLE DROP a
    internal class DropSentence<TPosition> : GdlSentence<TPosition>
    {
        // Internal
        private readonly IReadOnlyList<GdlTerm> _things;
        private readonly bool _isSingle;


        // Content
        public DropSentence(SentenceToken token, IReadOnlyList<GdlTerm> things, bool isSingle) : base(token) =>
            (_things, _isSingle) = (things, isSingle);

        public override void Run(GdlChange<TPosition> change)
        {
            var things = change.FindParts(_things);
            if (things.Any(thing => thing is not (INode<TPosition> or IReadOnlySegment<TPosition>)))
                throw change.Fail(_things[0], "A handle is a part of its line and cannot be dropped.");

            if (!_isSingle)
            {
                foreach (var thing in things) change.DropAll(thing);
                return;
            }

            // Points go first, so that those which are meant as well do not get free when their line goes. Where the
            // lines end is found before any of them goes, so that it does not depend on their order.
            var made = new List<INode<TPosition>>();
            foreach (var (thing, ends) in things.OrderBy(thing => thing is not INode<TPosition>)
                .Select(thing => (thing, FindEnds(change, thing as INode<TPosition>, things))).ToArray())
            {
                foreach (var attached in change.Network.FindAttached(thing))
                    change.Release(attached, attached.Position);
                change.Drop(thing);

                foreach (var (line, side, place) in ends)
                {
                    var point = change.CreatePoint(new Detection<TPosition>(place));
                    change.Connect(line, side, (INavNode)point);
                    made.Add(point);
                }
            }

            change.NameParts(made);
        }

        // The lines of a domain that go on without the point, and where they end then.
        private static (NavSegment Line, ConnectionSide Side, TPosition Place)[] FindEnds(
            GdlChange<TPosition> change, INode<TPosition> point, IReadOnlyList<object> dropped)
        {
            var ends = new List<(NavSegment, ConnectionSide, TPosition)>();
            if (point == null) return ends.ToArray();

            foreach (IReadOnlySegment<TPosition> line in ((INavNode)point).Segments)
            {
                if (dropped.Contains(line) || change.Network.Space.FindLineKind(line) is not { } kind
                    || !kind.TryFindEnd(line, point, out var place)) continue;
                ends.Add(((NavSegment)line, line.From == point ? ConnectionSide.From : ConnectionSide.To, place));
            }

            return ends.ToArray();
        }

        public override string Write(GdlSpace<TPosition> space) =>
            $"{(_isSingle ? "SINGLE " : "")}DROP {GdlText.Write(_things)}";
    }
}
