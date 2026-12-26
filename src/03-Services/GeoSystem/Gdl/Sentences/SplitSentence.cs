using System;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Mathematics;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // SPLIT a AT p [INTO a, b]
    internal class SplitSentence<TPosition> : GdlSentence<TPosition>
    {
        // Front
        // Where both parts meet. It takes the place of the attached point.
        public INode<TPosition> Point { get; private set; }

        // Internal
        private readonly GdlTerm _line;
        private readonly GdlTerm _point;
        private string _frontName;
        private string _backName;


        // Content --------------------
        public SplitSentence(
            SentenceToken token, GdlTerm line, GdlTerm point, string frontName = null, string backName = null)
            : base(token) => (_line, _point, _frontName, _backName) = (line, point, frontName, backName);

        // The line stays the front part. The back part is a new one of the same kind.
        public override void Run(GdlChange<TPosition> change)
        {
            var (front, attached) = (change.FindLine(_line), change.FindPoint(_point));
            var pin = GdlNetwork<TPosition>.GetPin(attached);
            if (pin == null || !ReferenceEquals(pin.AnchorSegment, front))
                throw change.Fail(_point, $"{_point} is not attached to {_line}.");
            if (front is not IShapedSegment<TPosition> shaped)
                throw change.Fail(_line, $"{_line} follows other lines and cannot be split.");

            var length = front.Length;
            if (!TryGetDistance(pin.Location, length, out var distance)
                || distance <= UniMath.Epsilon || length - distance <= UniMath.Epsilon)
                throw change.Fail(_point, $"{_point} is not between the ends of {_line}.");

            _frontName ??= change.GetName(front);
            var others = change.Network.FindAttached(front).Where(each => each != attached)
                .Select(GdlNetwork<TPosition>.GetPin).ToArray();
            // By whether they go along the line against its direction.
            var bundles = change.Network.FindNames(front).Where(name => change.Network.GetMeaning(name).Count > 1)
                .ToLookup(name => change.Network.FindWay(name).Any(view => view.Source == front && !view.IsForward));
            var (end, place) = ((INode<TPosition>)front.To, attached.Position);
            ShaperEntry<TPosition> frontShape = null, backShape = null;
            if (shaped.ShaperEntry != null && !shaped.ShaperEntry.TrySplit(
                front.From.Position, end.Position, distance, change.Network.Space.CreateHandle,
                out place, out frontShape, out backShape))
            {
                throw change.Fail(_line, $"The shape of {_line} cannot be split.");
            }

            Point = change.Release(attached, place);
            change.Disconnect((NavSegment)front, ConnectionSide.To);
            change.SetShape(shaped, frontShape);
            change.Connect((NavSegment)front, ConnectionSide.To, (INavNode)Point);

            var kind = change.Network.Space.FindLineKind(front);
            var back = change.CreateLine(Point, end, kind, kind?.GetValue(front));
            change.Network.Space.CopySettings(front, back);
            kind?.Split(front, back);
            if (backShape != null)
            {
                var bent = back as IShapedSegment<TPosition> ?? throw change.Fail("The new line cannot be curved.");
                change.SetShape(bent, backShape);
            }

            foreach (var other in others) Move(change, other, front, back, distance, length);
            AddToBundles(change, front, back, bundles);
            change.SetName(_frontName, front);
            _backName = change.SetName(_backName, back);
        }

        // Nothing gets out of a bundle by being split. The back part stands where the bundle goes on along the line, so
        // that lines which follow each other still do.
        private static void AddToBundles(
            GdlChange<TPosition> change,
            IReadOnlySegment<TPosition> front,
            IReadOnlySegment<TPosition> back,
            ILookup<bool, string> bundles)
        {
            foreach (var names in bundles)
            {
                foreach (var name in names)
                {
                    var things = change.Network.GetMeaning(name).ToList();
                    things.Insert(things.IndexOf(front) + (names.Key ? 0 : 1), back);
                    change.SetName(name, things);
                }
            }
        }

        // Keeps another attached point where it is, on the part that is there now.
        private void Move(
            GdlChange<TPosition> change,
            ISegmentPin pin,
            IReadOnlySegment<TPosition> front,
            IReadOnlySegment<TPosition> back,
            float distance,
            float length)
        {
            if (!TryGetDistance(pin.Location, length, out var along)) return;

            // The parts of a curve run through other places of it than before, and are not exactly as long as the way
            // was.
            var isFront = along <= distance;
            var part = isFront ? front : back;
            var way = isFront ? distance : length - distance;
            along = isFront ? along : along - distance;
            if (((IShapedSegment<TPosition>)part).ShaperEntry != null) along *= part.Length / way;

            var (kind, isForward) = (pin.Location.Kind, pin.Location.IsForward);
            var value = isForward ? along : part.Length - along;
            var location = new Location(kind == LocationKind.Rate ? value / part.Length : value, kind, isForward);
            if (!isFront || location != pin.Location) change.Attach(pin, part, location);
        }

        private static bool TryGetDistance(Location location, float length, out float distance) =>
            location.TryGetDistance(length, UniMath.Epsilon, out distance) && length > 0f;

        public override string Write(GdlSpace<TPosition> space) =>
            $"SPLIT {_line} AT {_point} INTO {_frontName}, {_backName}";
    }
}
