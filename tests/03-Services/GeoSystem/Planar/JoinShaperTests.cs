using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;
using NUnit.Framework;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemPlanar")]
    [Category("Segment")]
    public class JoinShaperTests
    {
        // Fixture --------------------
        // Two straight segments, each given by its end at the curve and its direction there. They run toward the curve
        // or away from it.
        private class Scene : IDisposable
        {
            public Planar.Segment Source { get; }
            public Planar.Segment Target { get; }
            public JoinShaper Shaper { get; }

            private const float Length = 10f;
            private readonly List<IDisposable> _owned = new();


            public Scene(
                Vector2 from, float leaving, Vector2 to, float arriving, bool isReversed = false)
            {
                Source = CreateSegment(from - GetDirection(leaving) * Length, from, isReversed);
                Target = CreateSegment(to, to + GetDirection(arriving) * Length, isReversed);
                Shaper = Own(new JoinShaper(
                    Source, isReversed ? ConnectionSide.From : ConnectionSide.To,
                    Target, isReversed ? ConnectionSide.To : ConnectionSide.From));
            }

            private Planar.Segment CreateSegment(Vector2 from, Vector2 to, bool isReversed) =>
                Own(new Planar.Segment(CreateNode(isReversed ? to : from), CreateNode(isReversed ? from : to)));

            public T Own<T>(T item) where T : IDisposable
            {
                _owned.Add(item);
                return item;
            }

            public Planar.Node CreateNode(Vector2 position) => Own(new Planar.Node(position));

            public Planar.Segment AddCurve(Vector2 from, Vector2 to, IShaper<Vector2> shaper = null)
            {
                var entry = (shaper ?? Shaper).CreateEntry();
                entry.Values[ShaperValues.TargetSegmentLength] = 0.25f;
                return Own(new Planar.Segment(CreateNode(from), CreateNode(to), entry));
            }

            public Planar.Segment AddBezier(params Vector2[] points)
            {
                var curve = AddCurve(points[0], points[points.Length - 1], new CubicBezierShaper());
                foreach (var point in points.Skip(1).Take(points.Length - 2))
                    curve.ShaperEntry.Handles.Add(Own(new Planar.ControlHandle(point)));
                return curve;
            }

            public void Dispose()
            {
                foreach (var item in Enumerable.Reverse(_owned)) item.Dispose();
            }
        }

        private static Vector2 GetDirection(float degrees) =>
            new(MathF.Cos(degrees * MathF.PI / 180f), MathF.Sin(degrees * MathF.PI / 180f));

        private static Vector2[] GetPositions(IReadOnlySegment<Vector2, float> segment) =>
            segment.Hinges.Select(hinge => hinge.Position).ToArray();

        private static void CheckSame(Planar.Segment actual, Planar.Segment expected)
        {
            var (positions, others) = (GetPositions(actual), GetPositions(expected));
            Assert.That(positions.Length, Is.EqualTo(others.Length).And.GreaterThan(2));
            for (int i = 0; i < positions.Length; i++)
                Assert.That(Vector2.Distance(positions[i], others[i]), Is.LessThan(1e-4f), $"At {i}");
        }

        // The part of a circle that touches both ways from the corner, stretched along each of them as far as the end
        // lies from there.
        private static void CheckRound(Planar.Segment curve, Vector2 corner)
        {
            var positions = GetPositions(curve);
            var (start, end) = (positions[0] - corner, positions[^1] - corner);
            var angle = Math.PI - Math.Acos(Vector2.Dot(Vector2.Normalize(start), Vector2.Normalize(end)));
            var round = Enumerable.Range(0, 2001).Select(i => corner
                + start * GetPart(1d - i / 2000d) + end * GetPart(i / 2000d)).ToArray();

            Assert.That(positions.Length, Is.GreaterThan(10));
            foreach (var position in positions)
                Assert.That(round.Min(place => Vector2.Distance(place, position)), Is.LessThan(0.01f), $"{position}");

            float GetPart(double rate) => (float)Math.Pow(Math.Sin(angle * rate / 2d) / Math.Sin(angle / 2d), 2d);
        }

        // Shapes --------------------
        [TestCase(false)]
        [TestCase(true)]
        public void ACurveTurnsAtTheCornerAhead(bool isReversed)
        {
            var (from, to) = (new Vector2(1f, 2f), new Vector2(7f, 6f));
            using var scene = new Scene(from, 0f, to, 90f, isReversed);

            // A quarter of an ellipse around (1, 6).
            var curve = scene.AddCurve(from, to);
            CheckRound(curve, new Vector2(7f, 2f));
            foreach (var place in GetPositions(curve))
                Assert.That(new Vector2((place.X - 1f) / 6f, (6f - place.Y) / 4f).Length(),
                    Is.EqualTo(1f).Within(0.001f));
            Assert.That(scene.Shaper.TryGetCorner(from, to, out var corner), Is.True);
            Assert.That(Vector2.Distance(corner, new Vector2(7f, 2f)), Is.LessThan(1e-4f));
        }

        [Test]
        public void ManyCurvesShareOneShaper()
        {
            using var scene = new Scene(Vector2.Zero, 0f, new Vector2(6f, 6f), 90f);
            for (int side = -2; side <= 2; side++)
            {
                var (from, to) = (new Vector2(0f, side), new Vector2(6f - side, 6f));
                CheckRound(scene.AddCurve(from, to), new Vector2(6f - side, side));
            }
        }

        // However far they turn, all of them go around the same middle.
        [Test]
        public void CurvesSideBySideStayAsFarApart([Values(5f, 45f, 90f, 120f, 150f, 175f)] float angle)
        {
            var middle = new Vector2(0f, 10f);
            var end = GetDirection(angle - 90f);
            using var scene = new Scene(Vector2.Zero, 0f, middle + end * 10f, angle);

            foreach (var radius in new[] { 2f, 6f, 10f, 14f })
            {
                var curve = scene.AddCurve(new Vector2(0f, 10f - radius), middle + end * radius);
                foreach (var position in GetPositions(curve))
                    Assert.That(Vector2.Distance(position, middle), Is.EqualTo(radius).Within(radius * 0.018f));
            }
        }

        [Test]
        public void ACurveOnOneLineIsStraight()
        {
            var (from, to) = (new Vector2(1f, 1f), new Vector2(5f, 5f));
            using var scene = new Scene(from, 45f, to, 45f);

            Assert.That(GetPositions(scene.AddCurve(from, to)), Is.EqualTo(new[] { from, to }));
            // Back over the same line it is not.
            Assert.That(GetPositions(scene.AddCurve(to, from)).Length, Is.GreaterThan(2));
        }

        [TestCase(3f)]
        [TestCase(-3f)]
        public void ACurveMovesOverToAnotherLine(float side)
        {
            var (from, to) = (Vector2.Zero, new Vector2(12f, side));
            using var scene = new Scene(from, 0f, to, 0f);
            var reach = new Vector2(to.Length() / 2f, 0f);

            CheckSame(scene.AddCurve(from, to), scene.AddBezier(from, from + reach, to - reach, to));
            Assert.That(scene.Shaper.TryGetCorner(from, to, out _), Is.False);
        }

        [TestCase(6f)]
        [TestCase(-6f)]
        public void ACurveTurnsRightAround(float side)
        {
            var (from, to) = (Vector2.Zero, new Vector2(0f, side));
            using var scene = new Scene(from, 0f, to, 180f);
            var curve = scene.AddCurve(from, to);

            foreach (var position in GetPositions(curve))
                Assert.That(Vector2.Distance(position, to / 2f), Is.EqualTo(3f).Within(0.06f));
            Assert.That(scene.Shaper.TryGetCorner(from, to, out _), Is.False);
        }

        [Test]
        public void ACurveDoesNotJumpWhileItsTargetTurns()
        {
            // The target goes around the middle of a circle, from a flat right turn over a half turn to a flat left
            // one.
            var last = default(Vector2?);
            for (float angle = 20f; angle <= 340f; angle += 1f)
            {
                var (from, to) = (new Vector2(-8f, 0f), GetDirection(180f + angle) * 8f);
                if (angle == 180f) to = new Vector2(8f, 0f);
                using var scene = new Scene(from, 0f, to, 180f + angle);
                var curve = scene.AddCurve(from, to);
                Assert.That(curve.TryGetTransform(new Location(0.5f, LocationKind.Rate), out Vector2 middle, out _));
                if (last is { } before) Assert.That(Vector2.Distance(before, middle), Is.LessThan(0.4f), $"{angle}");
                last = middle;
            }
        }

        // The corner goes far away and comes back from behind, and the curve stays beside its ends.
        [Test]
        public void ACurveDoesNotFollowAFarCorner()
        {
            var (from, to) = (Vector2.Zero, new Vector2(0f, 6f));
            var last = default(Vector2?);
            for (float angle = 100f; angle <= 260f; angle += 1f)
            {
                using var scene = new Scene(from, 0f, to, angle);
                var curve = scene.AddCurve(from, to);
                Assert.That(GetPositions(curve).Max(position => position.X), Is.LessThan(3.5f), $"{angle}");
                Assert.That(curve.TryGetTransform(new Location(0.5f, LocationKind.Rate), out Vector2 middle, out _));
                if (last is { } before) Assert.That(Vector2.Distance(before, middle), Is.LessThan(0.2f), $"{angle}");
                last = middle;
            }
        }

        // The ends do not lie across from each other, so that one of them is nearer to the corner.
        [TestCase(5f)]
        [TestCase(-5f)]
        public void ACurveDoesNotJumpAtAHalfTurn(float ahead)
        {
            var (from, to) = (Vector2.Zero, new Vector2(ahead, 6f));
            var last = default(Vector2?);
            for (float angle = 150f; angle <= 210f; angle += 0.5f)
            {
                using var scene = new Scene(from, 0f, to, angle);
                var curve = scene.AddCurve(from, to);
                Assert.That(curve.TryGetTransform(new Location(0.5f, LocationKind.Rate), out Vector2 middle, out _));
                if (last is { } before) Assert.That(Vector2.Distance(before, middle), Is.LessThan(0.1f), $"{angle}");
                last = middle;
            }
        }

        // The start lies in the line of the target, and the curve goes around to come from the other side.
        [TestCase(195f)]
        [TestCase(225f)]
        [TestCase(300f)]
        public void ACurveHasRoomBeyondAHalfTurn(float angle)
        {
            var (from, to) = (Vector2.Zero, GetDirection(angle) * -8f);
            using var scene = new Scene(from, 0f, to, angle);
            var curve = scene.AddCurve(from, to);
            curve.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.01f;

            var positions = GetPositions(curve);
            Assert.That(Vector2.Normalize(positions[1] - positions[0]).X, Is.GreaterThan(0.995f));
            Assert.That(Vector2.Dot(Vector2.Normalize(positions[^1] - positions[^2]), GetDirection(angle)),
                Is.GreaterThan(0.995f));
        }

        [Test]
        public void ACurveLeavesAndArrivesInTheDirectionsOfTheSegments()
        {
            for (int leaving = 0; leaving < 360; leaving += 30)
            for (int arriving = 0; arriving < 360; arriving += 30)
            {
                // No direction leads from one to the other, where a corner would have no room.
                var (from, to) = (new Vector2(2f, 1f), new Vector2(9f, 7f));
                using var scene = new Scene(from, leaving, to, arriving);
                var curve = scene.AddCurve(from, to);
                curve.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.01f;

                var positions = GetPositions(curve);
                Assert.That((positions.First(), positions.Last()), Is.EqualTo((from, to)));
                CheckDirection(positions[0], positions[1], leaving);
                CheckDirection(positions[positions.Length - 2], positions[positions.Length - 1], arriving);
            }

            void CheckDirection(Vector2 start, Vector2 end, float degrees) =>
                Assert.That(
                    Vector2.Dot(Vector2.Normalize(end - start), GetDirection(degrees)), Is.GreaterThan(0.995f),
                    $"{degrees}");
        }

        // Changes --------------------
        [Test]
        public void ACurveFollowsItsSegmentsAndLeavesItsNodes()
        {
            var (from, to) = (Vector2.Zero, new Vector2(6f, 6f));
            using var scene = new Scene(from, 0f, to, 90f);
            var curve = scene.AddCurve(from, to);
            var updates = 0;
            curve.EventHub.Connect(this)
                .OnUpdatedWhere(events => (events & (int)GeoEvents.Shape) != 0, () => updates++);

            ((Planar.Node)scene.Target.To).Position = to + new Vector2(10f, 10f);
            Assert.That(updates, Is.EqualTo(1));
            Assert.That((curve.From.Position, curve.To.Position), Is.EqualTo((from, to)));
            ((Planar.Node)scene.Target.To).Position = to + new Vector2(5f, 10f);
            CheckRound(curve, new Vector2(3f, 0f));

            ((Planar.Node)curve.To).Position = new Vector2(8f, 6f);
            CheckRound(curve, new Vector2(5f, 0f));
        }

        [Test]
        public void ACurveNeedsBothDirectionsAndTwoPlaces()
        {
            var (from, to) = (Vector2.Zero, new Vector2(6f, 6f));
            using var scene = new Scene(from, 0f, to, 90f);
            var curve = scene.AddCurve(from, to);
            Assert.That(scene.AddCurve(from, from).Hinges, Is.Empty);

            var end = (Planar.Node)scene.Target.To;
            var place = end.Position;
            end.Position = to;
            Assert.That((curve.Hinges.Count, scene.Shaper.TryGetCorner(from, to, out _)), Is.EqualTo((0, false)));
            end.Position = place;
            Assert.That((curve.Hinges.Count > 2, scene.Shaper.TryGetCorner(from, to, out _)), Is.EqualTo((true, true)));

            // It makes the shape itself.
            curve.ShaperEntry.Handles.Add(scene.Own(new Planar.ControlHandle(Vector2.One)));
            Assert.That(curve.Hinges, Is.Empty);
        }

        [Test]
        public void BothEndsOfOneSegmentCanBeJoined()
        {
            using var scene = new Scene(Vector2.Zero, 0f, new Vector2(6f, 6f), 90f);
            using var shaper = new JoinShaper(scene.Source, ConnectionSide.To, scene.Source, ConnectionSide.From);
            var curve = scene.AddCurve(Vector2.Zero, new Vector2(-10f, 0f), shaper);
            Assert.That(curve.Hinges.Count, Is.GreaterThan(2));

            scene.Source.Dispose();
            Assert.That((shaper.IsDisposed, curve.Hinges.Count), Is.EqualTo((true, 0)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ACurveLosesItsShapeWithEitherSegment(bool isSource)
        {
            var (from, to) = (Vector2.Zero, new Vector2(6f, 6f));
            using var scene = new Scene(from, 0f, to, 90f);
            var curve = scene.AddCurve(from, to);
            var (ended, other) = isSource ? (scene.Source, scene.Target) : (scene.Target, scene.Source);

            ended.Dispose();
            Assert.That((scene.Shaper.IsDisposed, curve.IsDisposed), Is.EqualTo((true, false)));
            Assert.That((curve.Hinges.Count, curve.Length), Is.EqualTo((0, 0f)));
            Assert.That(scene.Shaper.TryGetCorner(from, to, out _), Is.False);
            // A listener can only be connected once, so the shaper no longer is one.
            Assert.DoesNotThrow(() => other.EventHub.Connect(scene.Shaper));

            Assert.Throws<ArgumentException>(
                () => new JoinShaper(ended, ConnectionSide.To, other, ConnectionSide.From));
            Assert.Throws<ArgumentException>(
                () => new JoinShaper(other, ConnectionSide.To, ended, ConnectionSide.From));
            Assert.Throws<ArgumentNullException>(
                () => new JoinShaper(null, ConnectionSide.To, other, ConnectionSide.From));
            Assert.Throws<ArgumentNullException>(
                () => new JoinShaper(other, ConnectionSide.To, null, ConnectionSide.From));
        }

        [Test]
        public void ACurveCannotDependOnItself()
        {
            var (from, to) = (Vector2.Zero, new Vector2(6f, 6f));
            using var scene = new Scene(from, 0f, to, 90f);
            var curve = scene.AddCurve(from, to);
            using var second = new JoinShaper(scene.Source, ConnectionSide.To, curve, ConnectionSide.From);

            Assert.Throws<ArgumentException>(() => curve.ShaperEntry = second.CreateEntry());
            Assert.That(curve.ShaperEntry.Shaper, Is.SameAs(scene.Shaper));
        }

        // It leaves the Nodes of ways that follow the same segments, as the lines of a road do.
        [Test]
        public void ACurveGoesOnFromAWayBesideItsSource()
        {
            var (from, to) = (Vector2.Zero, new Vector2(6f, 6f));
            using var scene = new Scene(from, 0f, to, 90f);
            var offset = scene.Own(new OffsetShaper(scene.Source));
            var (start, end) = (scene.CreateNode(default), scene.CreateNode(default));
            var way = scene.Own(new Planar.Segment(start, end, offset.CreateEntry()));
            (way.ShaperEntry.Values[OffsetShaper.From], way.ShaperEntry.Values[OffsetShaper.To]) = (0f, 10f);
            (way.ShaperEntry.Values[OffsetShaper.FromSide], way.ShaperEntry.Values[OffsetShaper.ToSide]) = (2f, 2f);
            var curve = scene.Own(new Planar.Segment(end, scene.CreateNode(to), scene.Shaper.CreateEntry()));
            curve.ShaperEntry.Values[ShaperValues.TargetSegmentLength] = 0.25f;
            CheckRound(curve, new Vector2(6f, -2f));

            // The source turns by a quarter around its end.
            ((Planar.Node)scene.Source.From).Position = new Vector2(0f, -10f);
            Assert.That(Vector2.Distance(end.Position, new Vector2(2f, 0f)), Is.LessThan(1e-4f));
            var reach = new Vector2(0f, Vector2.Distance(end.Position, to) / 2f);
            CheckSame(curve, scene.AddBezier(end.Position, end.Position + reach, to - reach, to));
        }
    }
}
