using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.JunctionFixture;
using static BlackThunder.UniEngine.Tests.TrafficFixture;

namespace BlackThunder.UniEngine.Tests
{
    // A junction on the ground with straight roads around (0, 0), and a drawing of it that is worked out from the
    // numbers of the roads alone. The Design is compared with the drawing at many places, as it is seen from above.
    internal class JunctionScene
    {
        // Front --------------------
        public Junction Junction { get; }
        public IReadOnlyDictionary<char, AvenueEnd> Ends { get; }
        public DesignManager Designs { get; } = new();
        public Design Design => Designs.GetDesign(Junction);

        // Internal
        private const float StopWidth = 0.6f;
        // Near the edge of something nothing is asked about it. Curves are made of straight pieces of half a meter.
        private float _margin;
        private readonly Dictionary<char, Place> _places;


        // Content --------------------
        // Construction
        public JunctionScene(IEnumerable<Place> places, (char From, char To)? through = null)
        {
            _places = places.ToDictionary(place => place.Name);
            Junction = CreateJunction(_places.Values, out var ends, through);
            Ends = ends;

            foreach (var end in ends.Values) Designs.Add(end.Avenue);
            Designs.Add(Junction);
            Designs.Update();
        }

        public JunctionScene(string picture, float distance = 12f, float shoulder = 1f, bool isReversed = false) :
            this(GetPlaces(picture, distance, shoulder, isReversed), picture == "Through" ? ('W', 'E') : null) { }

        // Roads --------------------
        public void Move(char name, float angle, float distance)
        {
            (_places[name].Angle, _places[name].Distance) = (angle, distance);
            JunctionFixture.Move(_places[name], Ends[name].Avenue);
            Designs.Update();
        }

        public Place GetPlace(char name) => _places[name];

        // For the message of a failure.
        public override string ToString() => string.Join("; ", _places.Values.Select(place => $"{place.Name} at "
            + $"{place.Angle}, {place.Distance}, {place.In} in, {place.Out} out, shoulder {place.Shoulder}"))
            + $"; through {Junction.Through != null}; " + string.Join(" ", Describe(Junction, Ends));

        // Drawing --------------------
        // The roads around the junction, counterclockwise. One without a lane to another one does not belong to it.
        public Place[] SortPlaces() => _places.Values.Where(place => Junction.Ends.Contains(Ends[place.Name]))
            .OrderBy(place => (place.Angle % 360f + 360f) % 360f).ToArray();

        // Where both directions meet, the part of a circle that touches both ways there, stretched along each of them
        // as far as the end lies from the corner. Straight where they are the same, and over to the side where they do
        // not meet.
        public static Vector2[] DrawCurve(Vector2 from, Vector2 leaving, Vector2 to, Vector2 arriving)
        {
            var way = to - from;
            var turn = leaving.X * arriving.Y - leaving.Y * arriving.X;
            var ahead = (way.X * arriving.Y - way.Y * arriving.X) / turn;
            var before = (leaving.X * way.Y - leaving.Y * way.X) / turn;
            var distance = way.Length();

            if (MathF.Abs(turn) > 1e-3f && ahead > 0f && before > 0f)
            {
                var angle = MathF.Acos(Vector2.Dot(leaving, arriving));
                var corner = from + leaving * ahead;
                return Enumerable.Range(0, 101).Select(i => corner + (from - corner) * GetPart(1f - i / 100f)
                    + (to - corner) * GetPart(i / 100f)).ToArray();

                // How far the circle has come away from one of the ways, compared with the other end.
                float GetPart(float rate) =>
                    MathF.Pow(MathF.Sin(angle * rate / 2f) / MathF.Sin(angle / 2f), 2f);
            }

            Assert.That(Vector2.Dot(leaving, arriving), Is.GreaterThan(0f), "The drawing knows no half turns.");
            var points = new[] { from, from + leaving * distance / 2f, to - arriving * distance / 2f, to };
            return Enumerable.Range(0, 101).Select(i =>
            {
                var (t, s) = (i / 100f, 1f - i / 100f);
                return points[0] * (s * s * s) + points[1] * (3f * s * s * t) + points[2] * (3f * s * t * t)
                    + points[3] * (t * t * t);
            }).ToArray();
        }

        private static Vector2[] Join(Place from, float start, Place to, float end) =>
            DrawCurve(from.Get(start), -from.Outward, to.Get(end), to.Outward);

        private static float GetDistance(Vector2[] line, Vector2 point)
        {
            var nearest = float.PositiveInfinity;

            for (int i = 1; i < line.Length; i++)
            {
                var way = line[i] - line[i - 1];
                var square = way.LengthSquared();
                var rate = square > 0f ? Math.Clamp(Vector2.Dot(point - line[i - 1], way) / square, 0f, 1f) : 0f;
                nearest = MathF.Min(nearest, Vector2.Distance(point, line[i - 1] + way * rate));
            }

            return nearest;
        }

        private static bool IsInside(Vector2[] outline, Vector2 point)
        {
            var isInside = false;
            for (int i = 0; i < outline.Length; i++)
            {
                var (a, b) = (outline[i], outline[(i + 1) % outline.Length]);
                if (a.Y > point.Y != b.Y > point.Y && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X)
                    isInside = !isInside;
            }

            return isInside;
        }

        // The line on the left of each lane, counted from the right, where both roads have the same kind of line. The
        // center line lies on the left of the innermost lanes.
        private (Vector2[][] Dashed, Vector2[][] Yellow) DrawThrough()
        {
            var (dashed, yellow) = (new List<Vector2[]>(), new List<Vector2[]>());
            if (Junction.Through is not { } ends) return (dashed.ToArray(), yellow.ToArray());

            foreach (var (from, to) in new[] { (Find(ends.From), Find(ends.To)), (Find(ends.To), Find(ends.From)) })
            {
                for (int i = 0; i < Math.Min(from.In, to.Out) - 1; i++)
                    dashed.Add(Join(from, from.GetInLeft(i), to, to.GetOutLeft(i)));
                if (from is { In: > 0, Out: > 0 } && to is { In: > 0, Out: > 0 })
                    yellow.Add(Join(from, from.Center, to, to.Center));
            }

            return (dashed.ToArray(), yellow.ToArray());
        }

        private Place Find(AvenueEnd end) => _places[Ends.Single(each => each.Value == end).Key];

        // The left sides of both lanes that a lane of the junction joins.
        private Vector2[] DrawGuide(Lane lane)
        {
            var (from, start, to, end) = Read(lane, Ends);
            return Join(_places[from], _places[from].GetInLeft(start), _places[to], _places[to].GetOutLeft(end));
        }

        // Checks --------------------
        // The box in the middle is not a part of the drawing.
        public void Check(float gap = 0.37f, float margin = 0.04f)
        {
            _margin = margin;
            var places = SortPlaces();
            var corners = places.Select((place, i) => (From: place, To: places[(i + 1) % places.Length])).ToArray();
            // The middle of the pavement, and the same without the shoulders.
            var edge = DrawAround(place => place.Half + place.Shoulder);
            var inside = DrawAround(place => place.Half);
            var outlines = corners.Select(corner => Join(corner.From, corner.From.Half, corner.To, -corner.To.Half))
                .ToArray();
            var guides = Junction.Guides.Select(DrawGuide).ToArray();
            var (dashed, yellow) = DrawThrough();
            var through = Junction.Through is { } ends
                ? new[] { Find(ends.From), Find(ends.To) }
                : Array.Empty<Place>();
            var stops = places.Length < 3 ? Array.Empty<Place>() : places.Except(through).ToArray();

            var tiles = Design.GetTiles();
            var reach = edge.Max(point => MathF.Max(MathF.Abs(point.X), MathF.Abs(point.Y))) + 2f;
            var asked = 0;
            for (float x = -reach; x <= reach; x += gap)
                for (float y = -reach; y <= reach; y += gap) Ask(new Vector2(x, y));
            // Places beside every line, which the grid can miss.
            foreach (var line in outlines.Concat(guides).Concat(dashed).Concat(yellow))
                for (int i = 5; i < line.Length - 5; i += 9)
                    foreach (var side in new[] { -0.3f, -0.075f, 0f, 0.075f, 0.3f })
                        Ask(line[i] + GetRight(line[i + 1] - line[i - 1]) * side);
            foreach (var place in places)
                for (float offset = -place.Half + 0.2f; offset < place.Half; offset += 0.45f)
                    foreach (var outward in new[] { 0.05f, 0.3f, 0.55f, 0.65f }) Ask(place.Get(offset, outward));
            Assert.That(asked, Is.GreaterThan(300));
            CheckSeenFromAbove(tiles);

            Vector2[] DrawAround(Func<Place, float> getHalf) => corners.SelectMany(corner =>
                Join(corner.From, getHalf(corner.From), corner.To, -getHalf(corner.To))
                    .Prepend(corner.From.Get(-getHalf(corner.From)))).ToArray();

            void Ask(Vector2 point)
            {
                asked++;
                var found = tiles.Look(point);
                // Between shoulders of different widths their edge can come nearer than the outer line, which has
                // pavement anyway. Everything lies on the ends of the roads a little.
                Compare(RoadMaterial.Pavement, Combine(new[] { edge, inside }.Select(outline =>
                    GetDistance(outline.Append(outline[0]).ToArray(), point) < _margin + 0.03f
                        ? null : (bool?)IsInside(outline, point))));
                Compare(RoadMaterial.White, Combine(outlines.Select(line => IsOnOutline(line, point))
                    .Concat(stops.Select(place => IsOnStop(place, point)))));
                Compare(RoadMaterial.WhiteGuide, IsOn(guides));
                Compare(RoadMaterial.WhiteDashed, IsOn(dashed));
                Compare(RoadMaterial.Yellow, IsOn(yellow));
                Compare(RoadMaterial.WhiteHatch, false);
                Compare(RoadMaterial.YellowHatch, false);

                void Compare(RoadMaterial material, bool? isThere)
                {
                    if (isThere == null) return;
                    Assert.That(found.Contains(material), Is.EqualTo(isThere), () =>
                        $"{material} at {point}, where there is {string.Join(", ", found)}: {this}");
                }

                bool? IsOn(Vector2[][] lines) => Combine(lines.Select(line => IsNear(line, point, LineWidth / 2f)));
            }

            // An outline lies inside of its border with the whole width.
            bool? IsOnOutline(Vector2[] line, Vector2 point)
            {
                var isNear = IsNear(line, point, LineWidth);
                if (isNear == false) return false;
                if (isNear == null || GetDistance(line, point) < _margin) return null;
                return IsInside(inside, point);
            }
        }

        // Nothing is known at the ends of a line, where it is cut off, and at its sides.
        private bool? IsNear(Vector2[] line, Vector2 point, float reach)
        {
            var distance = GetDistance(line, point);
            if (distance > reach + _margin) return false;
            var isAtEnd = Vector2.Distance(point, line[0]) < 0.3f || Vector2.Distance(point, line[^1]) < 0.3f;
            return isAtEnd || distance > reach - _margin ? null : true;
        }

        private bool? IsOnStop(Place place, Vector2 point)
        {
            var way = point - place.Get(0f);
            var (outward, offset) = (
                Vector2.Dot(way, place.Outward), Vector2.Dot(way, new Vector2(-place.Outward.Y, place.Outward.X)));
            var distance = MathF.Max(
                MathF.Abs(outward - StopWidth / 2f) - StopWidth / 2f,
                MathF.Max(place.Center - offset, offset - place.Half));
            return MathF.Abs(distance) < _margin ? null : distance < 0f;
        }
    }
}
