using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // APPLY quadratic((2, 3)) TO a
    // The line stays the same one, whether it was straight before or another curve.
    internal class BendSentence<TPosition> : GdlSentence<TPosition>
    {
        // Internal
        private readonly GdlCurve<TPosition> _curve;
        private readonly GdlTerm _line;


        // Content
        public BendSentence(SentenceToken token, GdlCurve<TPosition> curve, GdlTerm line) : base(token) =>
            (_curve, _line) = (curve, line);

        public override void Run(GdlChange<TPosition> change)
        {
            var line = change.FindLine(_line);
            // Its shape comes from other lines, and would do so again.
            if (line is not IShapedSegment<TPosition> { ShaperEntry: null or { Handles: { Count: > 0 } } })
                throw change.Fail(_line, $"{_line} follows other lines and cannot be curved.");

            _curve.Bend(change, line);
        }

        public override string Write(GdlSpace<TPosition> space) =>
            $"{ApplySentence<TPosition>.Word} {_curve.Write(space)} TO {_line}";
    }
}
