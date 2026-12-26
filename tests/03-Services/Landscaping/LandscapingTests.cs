using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Landscaping;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [TestFixture, Category("Landscaping")]
    public class LandscapingTests
    {
        private class Prop : ISpatialProp<Vector2>
        {
            public ColliderHandle<Vector2> Collider { get; set; }
            public readonly int Appearance;
            public object Position;
            public int Disposals;
            public bool ThrowOnDispose;
            public Prop(int appearance) => Appearance = appearance;
            public void Dispose()
            {
                Disposals++;
                Collider?.Dispose();
                if (ThrowOnDispose) throw new InvalidOperationException("dispose");
            }
        }

        private class Factory : IPropFactory
        {
            public LandscapeTestSpace Space;
            public readonly List<Prop> Created = new();
            public IProp Create(Random random)
            {
                var prop = new Prop(random.Next());
                if (Space != null) prop.Collider = Space.Bind(prop, Vector2.Zero, new[] { "decor" });
                Created.Add(prop);
                return prop;
            }
        }

        private class Placer<P> : IPropPlacer<P>
        {
            public readonly List<IProp> Committed = new();
            public bool FailMove;
            public bool FailPlace;
            public void Move(IProp prop, PropPlacement<P> placement)
            {
                if (FailMove) throw new InvalidOperationException("move");
                ((Prop)prop).Position = placement.Point;
                if (((Prop)prop).Collider is ColliderHandle2D collider && placement.Point is Vector2 position)
                    collider.Pose = new Transform2D(position, 0);
            }
            public void Place(IReadOnlyList<IProp> props)
            {
                if (FailPlace) throw new InvalidOperationException("place");
                Committed.AddRange(props);
            }
        }

        private static readonly Vector2[] Square =
        {
            new(0, 0), new(2, 0), new(2, 2), new(0, 2),
        };

        private LandscapeTestSpace _space;

        [SetUp]
        public void SetUp() => _space = new LandscapeTestSpace();

        [TearDown]
        public void TearDown() => _space.Dispose();

        private Landscaper<Vector2> SpatialLandscaper(Factory factory, Placer<Vector2> placer, int? seed = null)
        {
            factory.Space = _space;
            return new Landscaper<Vector2>(new[] { factory }, placer, seed: seed, spatial: _space.Query);
        }


        private static PolyPlaceMachine<Vector2> Polygon(Landscaper<Vector2> landscaper, double density)
        {
            var machine = landscaper.Poly(density);
            machine.Start(Square[0]);
            foreach (var point in Square.Skip(1)) { machine.AddPreview(point); machine.Decide(); }
            return machine;
        }

        [Test]
        public void PointMovesSamePropAndTransfersOwnershipOnlyOnCommit()
        {
            var factory = new Factory();
            var placer = new Placer<Vector2>();
            using var machine = new Landscaper<Vector2>(new[] { factory }, placer, seed: 5).Point();
            Assert.That(machine.CanPlace, Is.False);
            machine.Start(Vector2.Zero);
            var prop = factory.Created.Single();
            machine.SetPoint(new Vector2(3, 7));
            Assert.That(factory.Created.Count, Is.EqualTo(1));
            Assert.That(prop.Position, Is.EqualTo(new Vector2(3, 7)));
            Assert.That(machine.Place(), Is.True);
            machine.Dispose();
            Assert.That(placer.Committed.Single(), Is.SameAs(prop));
            Assert.That(prop.Disposals, Is.Zero);
            Assert.That(machine.PreviewProps, Is.Empty);
            prop.Dispose();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CancellationReleasesPreviewsOnceAndPreventsReuse(bool dispose)
        {
            var factory = new Factory();
            var machine = new Landscaper<Vector2>(new[] { factory }, new Placer<Vector2>()).Point();
            machine.Start(Vector2.Zero);
            if (dispose) machine.Dispose();
            else machine.Cancel();
            machine.Dispose();
            machine.Cancel();
            Assert.That(factory.Created.Single().Disposals, Is.EqualTo(1));
            Assert.That(machine.CanPlace, Is.False);
            Assert.Throws<ObjectDisposedException>(() => machine.SetPoint(Vector2.One));
        }

        [Test]
        public void InvalidLifecycleCallsDoNotModifyProps()
        {
            var factory = new Factory();
            var machine = new Landscaper<Vector2>(new[] { factory }, new Placer<Vector2>()).Point();
            Assert.Throws<InvalidOperationException>(() => machine.SetPoint(Vector2.One));
            machine.Start(Vector2.Zero);
            Assert.Throws<InvalidOperationException>(() => machine.Start(Vector2.One));
            Assert.That(machine.Place(), Is.True);
            Assert.Throws<InvalidOperationException>(() => machine.Place());
            Assert.Throws<InvalidOperationException>(() => machine.Start(Vector2.One));
            machine.Dispose();
            Assert.That(factory.Created.Single().Disposals, Is.Zero);
        }

        [Test]
        public void InvalidPointPreservesExistingPreview()
        {
            var factory = new Factory();
            using var machine = new Landscaper<Vector2>(new[] { factory }, new Placer<Vector2>()).Point();
            Assert.Throws<ArgumentOutOfRangeException>(() => machine.Start(new Vector2(float.NaN, 0)));
            Assert.That(machine.State, Is.EqualTo(PlaceState.Created));
            machine.Start(Vector2.One);
            Assert.Throws<ArgumentOutOfRangeException>(() => machine.SetPoint(new Vector2(0, float.PositiveInfinity)));
            Assert.That(factory.Created.Single().Position, Is.EqualTo(Vector2.One));
        }

        [Test]
        public void LineUsesWorldGapAndReusesAppearanceAfterShrinking()
        {
            var factory = new Factory();
            using var machine = new Landscaper<Vector2>(new[] { factory }, new Placer<Vector2>(), seed: 12).Linear(2);
            machine.Start(new Vector2(10, 20));
            machine.SetEndpoint(new Vector2(16, 20));
            var before = machine.PreviewProps.Cast<Prop>().ToArray();
            Assert.That(before.Select(prop => ((Vector2)prop.Position).X), Is.EqualTo(new[] { 10, 12, 14, 16 }));
            machine.SetEndpoint(new Vector2(12, 20));
            Assert.That(before[2].Disposals, Is.EqualTo(1));
            machine.SetEndpoint(new Vector2(16, 20));
            Assert.That(machine.PreviewProps[0], Is.SameAs(before[0]));
            Assert.That(machine.PreviewProps.Cast<Prop>().Select(prop => prop.Appearance),
                Is.EqualTo(before.Select(prop => prop.Appearance)));
        }

        [Test]
        public void RandomizedLineIsStableBoundedAndUsesThreeDimensionalLength()
        {
            var factory = new Factory();
            using var machine = new Landscaper<Vector3>(
                new[] { factory },
                new Placer<Vector3>(),
                seed: 45).Linear(1, 1);
            machine.Start(new Vector3(2, 3, 4));
            machine.SetEndpoint(new Vector3(2, 3, 14));
            var points = machine.PreviewProps.Cast<Prop>().Select(prop => (Vector3)prop.Position).ToArray();
            Assert.That(points.Length, Is.EqualTo(11));
            for (var index = 0; index < points.Length; index++)
            {
                Assert.That(points[index].X, Is.EqualTo(2));
                Assert.That(points[index].Y, Is.EqualTo(3));
                Assert.That(points[index].Z, Is.InRange(4f, 14f));
                Assert.That(Math.Abs(points[index].Z - (4 + index)), Is.LessThanOrEqualTo(0.50001));
            }

            machine.SetEndpoint(new Vector3(2, 3, 14));
            Assert.That(
                machine.PreviewProps.Cast<Prop>().Select(prop => prop.Position),
                Is.EqualTo(points.Cast<object>()));
        }

        [Test]
        public void PolygonPreviewIsReplaceableAndCommitUsesOnlyDecidedPoints()
        {
            var factory = new Factory();
            var placer = new Placer<Vector2>();
            using var machine = SpatialLandscaper(factory, placer, 9).Poly(1);
            machine.Start(Square[0]);
            machine.AddPreview(Square[1]);
            machine.Decide();
            machine.AddPreview(Square[2]);
            Assert.That(machine.CandidateCount, Is.EqualTo(2));
            Assert.That(machine.CanPlace, Is.False);
            Assert.That(machine.Place(), Is.False);
            machine.AddPreview(new Vector2(2, 4));
            Assert.That(machine.Points.Count, Is.EqualTo(2));
            Assert.That(machine.CandidateCount, Is.EqualTo(4));
            machine.AddPreview(Square[2]);
            machine.Decide();
            machine.AddPreview(Square[3]);
            Assert.That(machine.CandidateCount, Is.EqualTo(4));
            Assert.That(machine.Place(), Is.True);
            Assert.That(machine.CandidateCount, Is.EqualTo(2));
            Assert.That(placer.Committed.Count, Is.InRange(0, 2));
            Assert.That(
                factory.Created.Except(placer.Committed.Cast<Prop>()).All(prop => prop.Disposals == 1), Is.True);
        }

        [Test]
        public void RemovingLastPolygonPointAllowsContinuingFromAnEmptyOutline()
        {
            using var machine = SpatialLandscaper(new Factory(), new Placer<Vector2>()).Poly(1);
            machine.Start(Vector2.Zero);
            machine.RemoveLastPoint();
            machine.RemoveLastPoint();
            Assert.That(machine.Points, Is.Empty);
            foreach (var point in Square) { machine.AddPreview(point); machine.Decide(); }
            Assert.That(machine.CanPlace, Is.True);
            Assert.That(machine.CandidateCount, Is.EqualTo(4));
        }

        [Test]
        public void PolygonPreviewDoesNotRerollOrRecreateUnchangedProps()
        {
            var factory = new Factory();
            using var machine = Polygon(
                SpatialLandscaper(factory, new Placer<Vector2>(), 123),
                5);
            var original = machine.PreviewProps.Cast<Prop>().ToArray();
            var positions = original.Select(prop => prop.Position).ToArray();
            machine.AddPreview(Square[0]);
            Assert.That(machine.PreviewProps, Is.EqualTo(original));
            Assert.That(machine.PreviewProps.Cast<Prop>().Select(prop => prop.Position), Is.EqualTo(positions));
            Assert.That(machine.CandidateCount, Is.EqualTo(20));
            Assert.That(original.All(prop => prop.Disposals == 0), Is.True);
        }

        [Test]
        public void FractionalDensityHasTheExpectedMeanAcrossIndependentSeeds()
        {
            var total = 0;
            for (var seed = 0; seed < 2000; seed++)
            {
                using var machine = Polygon(
                    SpatialLandscaper(new Factory(), new Placer<Vector2>(), seed), 0.075);
                total += machine.PreviewProps.Count;
            }

            Assert.That(total / 2000d, Is.EqualTo(0.3).Within(0.04));
        }

        [Test]
        public void ZeroDensityCreatesNothingButCanCommitAValidPolygon()
        {
            var placer = new Placer<Vector2>();
            using var machine = Polygon(new Landscaper<Vector2>(new[] { new Factory() }, placer), 0);
            Assert.That(machine.Place(), Is.True);
            Assert.That(placer.Committed, Is.Empty);
        }

        [TestCase(-1, 0)]
        [TestCase(0, 0)]
        [TestCase(1, -0.1)]
        [TestCase(1, 1.1)]
        [TestCase(double.NaN, 0)]
        [TestCase(double.PositiveInfinity, 0)]
        public void InvalidLineSettingsAreRejected(double gap, double randomize)
        {
            var landscaper = new Landscaper<Vector2>(new[] { new Factory() }, new Placer<Vector2>());
            Assert.Throws<ArgumentOutOfRangeException>(() => landscaper.Linear(gap, randomize));
        }

        [TestCase(-1)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void InvalidDensityIsRejected(double density)
        {
            var landscaper = new Landscaper<Vector2>(new[] { new Factory() }, new Placer<Vector2>());
            Assert.Throws<ArgumentOutOfRangeException>(() => landscaper.Poly(density));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PlacerFailureCancelsAndReleasesAllPreviews(bool commit)
        {
            var factory = new Factory();
            var placer = new Placer<Vector2>();
            using var machine = new Landscaper<Vector2>(new[] { factory }, placer).Linear(1);
            machine.Start(Vector2.Zero);
            machine.SetEndpoint(new Vector2(3, 0));
            placer.FailMove = !commit;
            placer.FailPlace = commit;
            Assert.Throws<InvalidOperationException>(() =>
            {
                if (commit) machine.Place();
                else machine.SetEndpoint(new Vector2(3, 1));
            });
            Assert.That(machine.State, Is.EqualTo(PlaceState.Cancelled));
            Assert.That(factory.Created.All(prop => prop.Disposals == 1), Is.True);
            Assert.That(placer.Committed, Is.Empty);
        }

        [Test]
        public void OneFailingDisposeDoesNotLeaveOtherPropsAlive()
        {
            var factory = new Factory();
            using var machine = new Landscaper<Vector2>(new[] { factory }, new Placer<Vector2>()).Linear(1);
            machine.Start(Vector2.Zero);
            machine.SetEndpoint(new Vector2(3, 0));
            factory.Created[0].ThrowOnDispose = true;
            Assert.Throws<AggregateException>(() => machine.Cancel());
            Assert.That(factory.Created.All(prop => prop.Disposals == 1), Is.True);
        }

        [Test]
        public void FactoriesAreChosenUniformlyAndCapturedAtConstruction()
        {
            var first = new Factory();
            var second = new Factory();
            var factories = new[] { first, second };
            var landscaper = new Landscaper<Vector2>(factories, new Placer<Vector2>(), seed: 42);
            factories[0] = null;
            using var machine = landscaper.Linear(1);
            machine.Start(Vector2.Zero);
            machine.SetEndpoint(new Vector2(2000, 0));
            Assert.That(first.Created.Count, Is.InRange(900, 1100));
            Assert.That(second.Created.Count, Is.InRange(900, 1100));
        }

        private class ScalarGeometry : ILandscapeGeometry<double>
        {
            public void Validate(double point) { }
            public double Distance(double first, double second) => Math.Abs(second - first);
            public double Lerp(double first, double second, double amount) => first + (second - first) * amount;
            public bool TryGetDirection(double first, double second, out double direction)
            {
                direction = Math.Sign(second - first);
                return direction != 0;
            }

            public bool TryCreatePolygon(IReadOnlyList<double> points, out LandscapePolygon<double> polygon)
            {
                polygon = null;
                return false;
            }
        }

        [Test]
        public void CustomPointGeometryWorksWithoutRuntimeVectorCasts()
        {
            using var machine = new Landscaper<double>(
                new[] { new Factory() }, new Placer<double>(), new ScalarGeometry()).Linear(0.5);
            machine.Start(1);
            machine.SetEndpoint(2);
            Assert.That(
                machine.PreviewProps.Cast<Prop>().Select(prop => prop.Position),
                Is.EqualTo(new[] { 1d, 1.5, 2 }));
        }
    }
}
