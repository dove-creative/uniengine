using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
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
            var things = change.Find(_things);
            if (things.Any(thing => thing is not (INode<TPosition> or IReadOnlySegment<TPosition>)))
                throw change.Fail(_things[0], "A handle is a part of its line and cannot be dropped.");

            if (!_isSingle)
            {
                foreach (var thing in things) change.DropAll(thing);
                return;
            }

            // Points go first, so that those which are meant as well do not get free when their line goes.
            foreach (var thing in things.OrderBy(thing => thing is not INode<TPosition>))
            {
                foreach (var attached in change.Network.FindAttached(thing))
                    change.Release(attached, attached.Position);
                change.Drop(thing);
            }
        }

        public override string Write(GdlSpace<TPosition> space) =>
            $"{(_isSingle ? "SINGLE " : "")}DROP {GdlText.Write(_things)}";
    }
}
