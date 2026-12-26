using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Landscaping;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    // Checks the direction, angle and flip that the placer receives with each point.
    [TestFixture, Category("Landscaping")]
    public class PropPlacementTests
    {
        private class Prop<P> : ISpatialProp<Vector2>
        {
            public ColliderHandle<Vector2> Collider { get; set; }
            public int Appearance;
            public PropPlacement<P> Placement;
            public void Dispose() => Collider.Dispose();
        }

        private class Factory<P> : IPropFactory
        {
            public LandscapeTestSpace Space;
            public IProp Create(Random random)
            {
                var prop = new Prop<P> { Appearance = random.Next() };
                prop.Collider = Space.Bind(prop, Vector2.Zero, new[] { "decor" });
                return prop;
            }
        }

        private class Placer<P> : IPropPlacer<P>
        {
            public void Move(IProp prop, PropPlacement<P> placement) => ((Prop<P>)prop).Placement = placement;
            public void Place(IReadOnlyList<IProp> props) { }
        }

        private static readonly Vector2[] _square = { new(0, 0), new(40, 0), new(40, 40), new(0, 40) };

        private LandscapeTestSpace _space;


        [SetUp]
        public void SetUp() => _space = new LandscapeTestSpace();

        [TearDown]
        public void TearDown() => _space.Dispose();

        private Landscaper<Vector2> Create(int seed = 7) =>
            new(new[] { new Factory<Vector2> { Space = _space } }, new Placer<Vector2>(),
                seed: seed, spatial: _space.Query);

        private PropPlacement<Vector2>[] Placements(PlaceMachine<Vector2> machine) =>
            machine.PreviewProps.Cast<Prop<Vector2>>().Select(prop => prop.Placement).ToArray();

        private void Draw(PolyPlaceMachine<Vector2> machine)
        {
            machine.Start(_square[0]);
            foreach (var corner in _square.Skip(1)) { machine.AddPreview(corner); machine.Decide(); }
        }

        // Lines
        [TestCase(-15, 15)]
        [TestCase(30, 50)]
        [TestCase(-180, 180)]
        public void ALineGivesItsDirectionAndSpreadsAnglesOverTheRange(float min, float max)
        {
            using var line = Create().Linear(1, minAngle: min, maxAngle: max);
            line.Start(new Vector2(5, 5));
            line.SetEndpoint(new Vector2(1205, 1605));
            var placements = Placements(line);

            Assert.That(placements.Length, Is.EqualTo(2001));
            Assert.That(placements.All(placement => placement.HasDirection), Is.True);
            Assert.That(
                placements.All(placement => Vector2.Distance(placement.Direction, new Vector2(0.6f, 0.8f)) < 1e-6f),
                Is.True);

            var angles = placements.Select(placement => placement.Angle).ToArray();
            var range = max - min;
            Assert.That(angles.Min(), Is.InRange(min, min + range * 0.02f));
            Assert.That(angles.Max(), Is.InRange(max - range * 0.02f, max));
            Assert.That(angles.Average(), Is.EqualTo((min + max) / 2).Within(range * 0.03));
        }

        [Test]
        public void ARangeOfOneAngleGivesExactlyThatAngle()
        {
            using var line = Create().Linear(1, minAngle: 90, maxAngle: 90);
            line.Start(Vector2.Zero);
            line.SetEndpoint(new Vector2(100, 0));
            Assert.That(Placements(line).All(placement => placement.Angle == 90), Is.True);
        }

        [Test]
        public void ALineInSpaceGivesItsUnitDirection()
        {
            using var line = new Landscaper<Vector3>(
                new[] { new Factory<Vector3> { Space = _space } }, new Placer<Vector3>()).Linear(1);
            line.Start(new Vector3(1, 2, 3));
            line.SetEndpoint(new Vector3(3, 5, 9));
            foreach (Prop<Vector3> prop in line.PreviewProps)
                Assert.That(
                    Vector3.Distance(prop.Placement.Direction, new Vector3(2, 3, 6) / 7), Is.LessThan(1e-6f));
        }

        [Test]
        public void EditingALineTurnsItsPropsButKeepsTheirAnglesAndFlips()
        {
            using var line = Create().Linear(1, 0.5, -30, 30, true);
            line.Start(Vector2.Zero);
            line.SetEndpoint(new Vector2(20, 0));
            var before = Placements(line);
            line.SetEndpoint(new Vector2(0, 4));
            line.SetEndpoint(new Vector2(0, 20));
            var after = Placements(line);

            Assert.That(before.All(placement => placement.Direction == Vector2.UnitX), Is.True);
            Assert.That(after.All(placement => placement.Direction == Vector2.UnitY), Is.True);
            Assert.That(before.Select(placement => placement.Angle).Distinct().Count(), Is.EqualTo(21));
            Assert.That(
                after.Select(placement => (placement.Angle, placement.IsFlipped)),
                Is.EqualTo(before.Select(placement => (placement.Angle, placement.IsFlipped))));
        }

        [TestCase(float.NaN, 0)]
        [TestCase(0, float.NaN)]
        [TestCase(float.NegativeInfinity, 0)]
        [TestCase(0, float.PositiveInfinity)]
        [TestCase(10, -10)]
        public void InvalidAnglesAreRejected(float min, float max) =>
            Assert.Throws<ArgumentOutOfRangeException>(() => Create().Linear(1, 0, min, max));

        // Without a line
        [Test]
        public void ALineWithoutLengthHasAnAngleButNoDirection()
        {
            using var line = Create().Linear(1, minAngle: 90, maxAngle: 90);
            line.Start(Vector2.One);
            var placement = Placements(line).Single();
            Assert.That((placement.Point, placement.HasDirection), Is.EqualTo((Vector2.One, false)));
            Assert.That(placement.Angle, Is.EqualTo(90));
        }

        [Test]
        public void PointsAndPolygonsHaveNeitherDirectionNorAngle()
        {
            using var point = Create().Point(true);
            point.Start(Vector2.One);
            using var area = Create().Poly(0.1, randomFlip: true);
            Draw(area);

            var placements = Placements(point).Concat(Placements(area)).ToArray();
            Assert.That(placements.Length, Is.GreaterThan(1));
            Assert.That(placements.Any(placement => placement.HasDirection || placement.Angle != 0), Is.False);
        }

        // Flips
        [TestCase(true)]
        [TestCase(false)]
        public void HalfOfThePropsAreFlippedOnlyWhenAsked(bool flip)
        {
            using var line = Create().Linear(1, randomFlip: flip);
            line.Start(Vector2.Zero);
            line.SetEndpoint(new Vector2(2000, 0));
            using var area = Create().Poly(1, randomFlip: flip);
            Draw(area);

            var points = new List<PropPlacement<Vector2>>();
            var landscaper = Create();
            for (var index = 0; index < 1000; index++)
            {
                using var point = landscaper.Point(flip);
                point.Start(Vector2.Zero);
                points.AddRange(Placements(point));
            }

            foreach (var placements in new[] { Placements(line), Placements(area), points.ToArray() })
            {
                var rate = placements.Count(placement => placement.IsFlipped) / (double)placements.Length;
                Assert.That(placements.Length, Is.GreaterThan(400));
                Assert.That(rate, flip ? Is.EqualTo(0.5).Within(0.08) : Is.Zero);
            }
        }

        // A saved seed must keep its scenery when these options are turned on.
        [Test]
        public void AnglesAndFlipsDoNotChangePositionsAndLooks()
        {
            var plain = Results(false);
            var varied = Results(true);
            Assert.That(varied, Is.EqualTo(plain));

            (int Appearance, Vector2 Point)[] Results(bool vary)
            {
                using var line = Create().Linear(1, 1, vary ? -45 : 0, vary ? 45 : 0, vary);
                line.Start(Vector2.Zero);
                line.SetEndpoint(new Vector2(50, 0));
                using var area = Create().Poly(0.1, randomFlip: vary);
                Draw(area);

                return line.PreviewProps.Concat(area.PreviewProps).Cast<Prop<Vector2>>()
                    .Select(prop => (prop.Appearance, prop.Placement.Point)).ToArray();
            }
        }
    }
}
