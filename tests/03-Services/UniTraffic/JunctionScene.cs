using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;
using static BlackThunder.UniEngine.Tests.JunctionFixture;
using static BlackThunder.UniEngine.Tests.RoadMeshFixture;

namespace BlackThunder.UniEngine.Tests
{
    // A junction on the ground with straight roads around (0, 0), and a drawing of it that is worked out from the
    // numbers of the roads alone. The meshes are compared with the drawing at many places, as they are seen from
    // above.
    internal class JunctionScene : IDisposable
    {
        // Front --------------------
        public Junction Junction { get; }
        public IReadOnlyDictionary<char, Arm> Arms { get; }
        public IReadOnlyDictionary<char, RoadLines> Roads => _roads;
        public JunctionLines Lines { get; private set; }
        public JunctionMesh Mesh { get; private set; }

        // Internal
        private const float LineWidth = 0.15f;
        private const float StopWidth = 0.6f;
        // Near the edge of something nothing is asked about it. Curves are made of straight pieces of half a meter.
        private float _margin;
        private readonly Dictionary<char, RoadLines> _roads = new();
        private readonly Dictionary<char, Place> _places = new();

        // Where a road comes to the junction, with its lanes as they are seen from the middle. Offsets count from the
        // middle of the road to the left.
        public class Place
        {
            public char Name;
            public float Angle;
            public float Distance;
            public int In;
            public int Out;
            public float Shoulder;
            public bool HasZone;
            // It starts at the junction.
            public bool IsReversed;
            public Vector2 Outward => new(MathF.Cos(Angle * MathF.PI / 180f), MathF.Sin(Angle * MathF.PI / 180f));
            public float Half => (In + Out) * LaneWidth / 2f;
            // The center line, and the left side of the lanes out of the junction.
            public float Center => Out * LaneWidth - Half;
            public float OutLeft => HasZone ? Center - LaneWidth : Center;

            public Vector2 Get(float offset, float outward = 0f) =>
                Outward * (Distance + outward) + new Vector2(-Outward.Y, Outward.X) * offset;
            // Where a lane meets the junction, counted from the right for its drivers.
            public Vector2 GetIn(int lane) => Get(Half - (lane + 0.5f) * LaneWidth);
            public Vector2 GetOut(int lane) => Get((lane + 0.5f) * LaneWidth - Half);
        }


        // Content --------------------
        // Construction
        public JunctionScene(string picture, float distance = 12f, float shoulder = 1f, bool isReversed = false)
        {
            Junction = CreateJunction(picture, out var arms, isReversed);
            Arms = arms;

            foreach (var (name, angle, inbound, outbound) in Pictures[picture])
                AddLines(new Place
                {
                    Name = name,
                    Angle = angle,
                    Distance = distance,
                    In = inbound,
                    Out = outbound,
                    Shoulder = shoulder,
                    HasZone = picture == "Zone" && name == 'E',
                    IsReversed = isReversed,
                });
        }

        public JunctionScene(IEnumerable<Place> places)
        {
            var arms = new Dictionary<char, Arm>();
            (Junction, Arms) = (new Junction(), arms);

            foreach (var place in places)
            {
                var road = CreateRoad(place.In, place.Out, place.IsReversed);
                if (place.HasZone) CoverInner(road, place.In, place.Out, place.IsReversed);
                arms.Add(place.Name,
                    Junction.Add(road, place.IsReversed ? RoadSide.Start : RoadSide.End, place.Angle));
                AddLines(place);
            }
        }

        private void AddLines(Place place)
        {
            var road = Arms[place.Name].Road;
            var (near, far) = (new Node(), new Node());
            PlaceNodes(place, near, far);

            road.Shoulder = place.Shoulder;
            _places.Add(place.Name, place);
            _roads.Add(place.Name, new RoadLines(
                road, place.IsReversed ? new Segment(near, far) : new Segment(far, near)));
        }

        public JunctionScene Build()
        {
            Lines = new JunctionLines(Junction, _roads.Values.ToArray());
            Mesh = new JunctionMesh(new Model(), Lines);
            return this;
        }

        // Roads --------------------
        public void Move(char name, float angle, float distance)
        {
            var baseline = (Segment)_roads[name].Baseline;
            (_places[name].Angle, _places[name].Distance) = (angle, distance);
            var place = _places[name];
            var (near, far) = place.IsReversed ? (baseline.From, baseline.To) : (baseline.To, baseline.From);
            PlaceNodes(place, (Node)near, (Node)far);
        }

        public Place GetPlace(char name) => _places[name];

        private static void PlaceNodes(Place place, Node near, Node far) =>
            (far.Position, near.Position) = (place.Get(place.Center, RoadLength), place.Get(place.Center));

        // Drawing --------------------
        // The roads around the junction, counterclockwise.
        private Place[] SortPlaces() => _places.Values.OrderBy(place => (place.Angle % 360f + 360f) % 360f).ToArray();

        // Straight where both directions are the same, otherwise a curve with its corner where they meet, and over to
        // the side where they do not.
        public static Vector2[] DrawCurve(Vector2 from, Vector2 leaving, Vector2 to, Vector2 arriving)
        {
            var way = to - from;
            var turn = leaving.X * arriving.Y - leaving.Y * arriving.X;
            var ahead = (way.X * arriving.Y - way.Y * arriving.X) / turn;
            var before = (leaving.X * way.Y - leaving.Y * way.X) / turn;
            var distance = way.Length();
            var isSimple = MathF.Abs(turn) > 1e-3f && ahead > 0f && before > 0f;

            if (isSimple) (ahead, before) = (MathF.Min(ahead, distance) / 1.5f, MathF.Min(before, distance) / 1.5f);
            else
            {
                Assert.That(Vector2.Dot(leaving, arriving), Is.GreaterThan(0f), "The drawing knows no half turns.");
                (ahead, before) = (distance / 2f, distance / 2f);
            }

            var points = new[] { from, from + leaving * ahead, to - arriving * before, to };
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

        // The line on the left of each lane, counted from the right, where both roads have the same kind of line.
        private (Vector2[][] Dashed, Vector2[][] Yellow) DrawThrough()
        {
            var (dashed, yellow) = (new List<Vector2[]>(), new List<Vector2[]>());
            if (Junction.Through is not { } arms) return (dashed.ToArray(), yellow.ToArray());

            foreach (var (from, to) in new[] { (Find(arms.From), Find(arms.To)), (Find(arms.To), Find(arms.From)) })
                for (int i = 1; i <= Math.Min(from.In, to.Out); i++)
                {
                    var line = Join(from, from.Half - i * LaneWidth, to, i * LaneWidth - to.Half);
                    if (i < from.In && i < to.Out) dashed.Add(line);
                    else if (i == from.In && i == to.Out && from.Out > 0 && to.In > 0) yellow.Add(line);
                }

            return (dashed.ToArray(), yellow.ToArray());
        }

        private Place Find(Arm arm) => _places[Arms.Single(each => each.Value == arm).Key];

        // Checks --------------------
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
            var guides = Junction.Guides.Select(guide => (From: Find(guide.From), To: Find(guide.To)))
                .Where(guide => guide.From.In > 0 && guide.To.Out > 0)
                .Select(guide => Join(guide.From, guide.From.Center, guide.To, guide.To.OutLeft)).ToArray();
            var (dashed, yellow) = DrawThrough();
            var through = Junction.Through is { } arms
                ? new[] { Find(arms.From), Find(arms.To) }
                : Array.Empty<Place>();
            var stops = places.Length < 3 ? Array.Empty<Place>() : places.Except(through).ToArray();

            var tiles = GetTiles(Mesh.Structure);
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
            CheckSeenFromAbove(Mesh.Structure);

            Vector2[] DrawAround(Func<Place, float> getHalf) => corners.SelectMany(corner =>
                Join(corner.From, getHalf(corner.From), corner.To, -getHalf(corner.To))
                    .Prepend(corner.From.Get(-getHalf(corner.From)))).ToArray();

            void Ask(Vector2 point)
            {
                asked++;
                var found = tiles.Where(tile => tile.Covers(point)).Select(tile => tile.Material).ToHashSet();
                Compare(RoadMaterial.Pavement, GetDistance(edge.Append(edge[0]).ToArray(), point) < _margin
                    ? null : IsInside(edge, point));
                Compare(RoadMaterial.White, Combine(outlines.Select(line => IsOnOutline(line, point))
                    .Concat(stops.Select(place => IsOnStop(place, point)))));
                Compare(RoadMaterial.WhiteGuide, IsOn(guides));
                Compare(RoadMaterial.WhiteDashed, IsOn(dashed));
                Compare(RoadMaterial.Yellow, IsOn(yellow));
                Compare(RoadMaterial.Zone, false);

                void Compare(RoadMaterial material, bool? isThere)
                {
                    if (isThere == null) return;
                    Assert.That(found.Contains(material), Is.EqualTo(isThere),
                        $"{material} at {point}, where there is {string.Join(", ", found)}");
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

        private static bool? Combine(IEnumerable<bool?> answers)
        {
            var all = answers.ToArray();
            return all.Contains(true) ? true : all.Contains(null) ? null : false;
        }

        private static Vector2 GetRight(Vector2 way) => Vector2.Normalize(new Vector2(way.Y, -way.X));

        // Lifetime --------------------
        public void Dispose()
        {
            foreach (var lines in _roads.Values) lines.Dispose();
        }
    }
}
