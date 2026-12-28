using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniTraffic;
using NUnit.Framework;
using static BlackThunder.UniEngine.Tests.TrafficFixture;

namespace BlackThunder.UniEngine.Tests
{
    // The way of a curved road, compared with one that is followed in very small steps.
    [TestFixture, Category("UniTraffic")]
    public class RoadShapeTests
    {
        private static IEnumerable<RoadShape> CreateShapes(int seed)
        {
            var random = new Random(seed);
            for (int i = 0; i < 40; i++)
            {
                var (from, to) = (Pick(), Pick());
                yield return new RoadShape(from, to, Pick());
                yield return new RoadShape(CreateLine(from, to, new CubicBezierShaper(), Pick(), Pick()));
            }

            Vector2 Pick() => new(random.Next(-60, 61), random.Next(-60, 61));
        }

        private static Segment CreateLine(
            Vector2 from, Vector2 to, IShaper<Vector2> shaper = null, params Vector2[] handles)
        {
            var entry = shaper?.CreateEntry();
            foreach (var handle in handles)
                entry.Handles.Add(new BlackThunder.GeoSystem.Geometry.Planar.ControlHandle(handle));
            return new Segment(new Node(from), new Node(to), entry);
        }

        private static Vector2 Evaluate(RoadShape shape, double rate)
        {
            var (x, y) = Get(shape, rate);
            return new Vector2((float)x, (float)y);
        }

        private static (double X, double Y) Get(RoadShape shape, double rate)
        {
            var points = shape.Handles.Prepend(shape.From).Append(shape.To)
                .Select(point => (X: (double)point.X, Y: (double)point.Y)).ToArray();
            for (int count = points.Length - 1; count > 0; count--)
                for (int i = 0; i < count; i++)
                    points[i] = (points[i].X + (points[i + 1].X - points[i].X) * rate,
                        points[i].Y + (points[i + 1].Y - points[i].Y) * rate);
            return points[0];
        }


        // Content --------------------
        [TestCase(0f, 0f), TestCase(0.25f, 25f), TestCase(1f, 100f)]
        public void AStraightOneIsAPlainLine(float rate, float along)
        {
            var shape = new RoadShape(new Vector2(3f, 4f), new Vector2(63f, 84f));
            Assert.That((shape.IsStraight, shape.Length, shape.Handles.Count), Is.EqualTo((true, 100f, 0)));
            Assert.That(shape.Positions, Is.EqualTo(new[] { shape.From, shape.To }));
            Assert.That((shape.GetWay(SpineSide.Start), shape.GetWay(SpineSide.End)),
                Is.EqualTo((shape.To - shape.From, shape.To - shape.From)));
            CheckNear(shape.GetPosition(along), Vector2.Lerp(shape.From, shape.To, rate), 1e-4f);
            CheckNear(shape.GetPosition(along, 5f), Vector2.Lerp(shape.From, shape.To, rate) + new Vector2(4f, -3f));
            Assert.That(shape.FindRadii(), Is.EqualTo((float.PositiveInfinity, float.PositiveInfinity)));
            Assert.That(shape.FindRate(shape.GetPosition(along)), Is.EqualTo(rate).Within(1e-4f));
        }

        // The same as the line that a text would make, which measures itself.
        [TestCase(0), TestCase(1)]
        public void ACurveIsAsLongAsItsLine(int seed)
        {
            foreach (var shape in CreateShapes(seed))
            {
                using var line = CreateLine(shape.From, shape.To,
                    shape.Handles.Count == 1 ? new QuadraticBezierShaper() : new CubicBezierShaper(),
                    shape.Handles.ToArray());
                Assert.That(shape.Length, Is.EqualTo(line.Length).Within(1e-3f));
                var own = new RoadShape(line);
                Assert.That((own.IsOf(line), own.Handles), Is.EqualTo((true, shape.Handles)));
                Assert.That(own.IsSame(own.Move(own.From, own.To)) && !own.IsSame(own.Bend(0, Vector2.One)), Is.True);

                var along = shape.Length * 0.4f;
                line.TryGetPosition(new Location(along), out var place);
                CheckNear(shape.GetPosition(along), place, 0.05f);
                Assert.That(shape.Measure(place), Is.EqualTo(along).Within(0.01f));
                line.ShaperEntry.Handles[0].Position += Vector2.One;
                Assert.That(own.IsOf(line), Is.False);
            }
        }

        // The ways at the ends and in between are those of the curve, and both parts of it are the same curve.
        [TestCase(0), TestCase(1)]
        public void ACurveIsDividedAnywhere(int seed)
        {
            foreach (var shape in CreateShapes(seed))
            {
                CheckWay(shape.GetWay(SpineSide.Start), Evaluate(shape, 1e-3d) - Evaluate(shape, 0d));
                CheckWay(shape.GetWay(SpineSide.End), Evaluate(shape, 1d) - Evaluate(shape, 1d - 1e-3d));

                var along = shape.Length * 0.3f;
                var (front, back) = shape.Divide(along);
                Assert.That((front.From, back.To, front.To), Is.EqualTo((shape.From, shape.To, back.From)));
                Assert.That(front.Length + back.Length, Is.EqualTo(shape.Length).Within(1).Percent);
                CheckWay(front.GetWay(SpineSide.End), back.GetWay(SpineSide.Start));
                CheckWay(shape.GetDirection(along), front.GetWay(SpineSide.End));
                foreach (var part in new[] { front, back })
                    foreach (var rate in new[] { 0.2d, 0.7d })
                    {
                        var place = Evaluate(part, rate);
                        // A cubic one can come by the same place twice.
                        CheckNear(Evaluate(shape, shape.FindRate(place)), place, shape.Handles.Count == 1 ? 0.01f : 1f);
                    }
            }

            static void CheckWay(Vector2 way, Vector2 other) =>
                CheckNear(Vector2.Normalize(way), Vector2.Normalize(other), 0.03f);
        }

        // From three places that lie near to each other. A turn to the left is a positive one.
        [TestCase(0), TestCase(1)]
        public void TheLeastRadiusIsFound(int seed)
        {
            foreach (var shape in CreateShapes(seed))
            {
                var (left, right) = (double.PositiveInfinity, double.PositiveInfinity);
                const int steps = 2000;
                for (int i = 1; i < steps; i++)
                {
                    var (rate, step) = (i / (double)steps, 0.5d / steps);
                    var (a, b, c) = (Get(shape, rate - step), Get(shape, rate), Get(shape, rate + step));
                    var cross = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
                    var radius = Distance(a, b) * Distance(b, c) * Distance(a, c) / (2d * Math.Abs(cross));
                    if (cross > 0d) left = Math.Min(left, radius);
                    else right = Math.Min(right, radius);
                }

                var found = shape.FindRadii();
                // A cubic one is only looked at here and there.
                foreach (var (radius, expected) in new[] { (found.Left, left), (found.Right, right) })
                    if (expected < 1000d && (shape.Handles.Count == 1 || expected > 5d))
                    {
                        var tolerance = expected * (shape.Handles.Count == 1 ? 0.02 : 0.1) + 0.05;
                        Assert.That(radius, Is.EqualTo(expected).Within(tolerance),
                            $"{shape.From} {string.Join(" ", shape.Handles)} {shape.To}");
                    }
            }

            static double Distance((double X, double Y) one, (double X, double Y) other) =>
                Math.Sqrt((one.X - other.X) * (one.X - other.X) + (one.Y - other.Y) * (one.Y - other.Y));
        }

        [TestCase(0f, 0f, 60f, 0f, 30f, 0f, float.PositiveInfinity)]
        [TestCase(0f, 0f, 60f, 0f, 80f, 0f, 0f, TestName = "ItTurnsRightAround")]
        [TestCase(0f, 0f, 60f, 0f, 0f, 0f, 0f, TestName = "ItBeginsAtItsHandle")]
        public void ACurveCanLieOnALine(float x, float y, float toX, float toY, float bendX, float bendY, float radius)
        {
            var shape = new RoadShape(new Vector2(x, y), new Vector2(toX, toY), new Vector2(bendX, bendY));
            Assert.That(shape.FindRadii(), Is.EqualTo((radius, radius)));
            // Where a handle lies at an end, the next one tells the way.
            Assert.That(Vector2.Normalize(shape.GetWay(SpineSide.Start)), Is.EqualTo(Vector2.UnitX));
        }

        // A handle that goes on by a way divided through the weight takes the curve along by that way.
        [TestCase(0), TestCase(1)]
        public void AHandleTakesTheCurveAlong(int seed)
        {
            var way = new Vector2(3f, -5f);
            foreach (var shape in CreateShapes(seed).Append(new RoadShape(Vector2.Zero, new Vector2(50f, 20f))))
                foreach (var rate in new[] { 0.2f, 0.5f, 0.8f })
                {
                    var (index, place, weight) = shape.FindHandle(rate);
                    if (!shape.IsStraight) Assert.That(place, Is.EqualTo(shape.Handles[index]));
                    var bent = shape.Bend(index, place + way / weight);
                    Assert.That((bent.IsStraight, bent.From, bent.To), Is.EqualTo((false, shape.From, shape.To)));
                    CheckNear(Evaluate(bent, rate), Evaluate(shape, rate) + way, 1e-3f);
                    if (shape.Handles.Count == 2 && rate != 0.5f) Assert.That(index, Is.EqualTo(rate < 0.5f ? 0 : 1));
                }
        }
    }
}
