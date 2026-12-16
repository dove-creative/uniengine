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
    public class PolyDensityTests
    {
        private class Prop : ISpatialProp<Vector2>
        {
            public ColliderHandle<Vector2> Collider { get; set; }
            public Vector2 Position;
            public int Appearance, Disposals;
            public void Dispose() { Disposals++; Collider.Dispose(); }
        }

        private class Factory : IPropFactory
        {
            public readonly List<Prop> Created = new();
            public readonly LandscapeTestSpace World;
            public string[] Tags = { "decor", "grass" };
            public Factory(LandscapeTestSpace world) => World = world;
            public IProp Create(Random random)
            {
                var prop = new Prop { Appearance = random.Next() };
                prop.Collider = World.Bind(prop, Vector2.Zero, Tags);
                Created.Add(prop);
                return prop;
            }
        }

        private class Placer : IPropPlacer<Vector2>
        {
            public readonly List<Prop> Placed = new();
            public void Move(IProp value, Vector2 point)
            {
                var prop = (Prop)value;
                prop.Position = point;
                ((ColliderHandle2D)prop.Collider).Pose = new Transform2D(point, 0);
            }
            public void Place(IReadOnlyList<IProp> props) => Placed.AddRange(props.Cast<Prop>());
        }

        private LandscapeTestSpace _world;
        private Factory _factory;
        private Placer _placer;
        private Landscaper<Vector2> _landscaper;

        [SetUp]
        public void SetUp()
        {
            _world = new LandscapeTestSpace();
            _factory = new Factory(_world);
            _placer = new Placer();
            _landscaper = new Landscaper<Vector2>(new[] { _factory }, _placer, seed: 20, spatial: _world.Query);
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        private PolyPlaceMachine<Vector2> Square(double density = 1, float size = 1, string[] tags = null)
        {
            var machine = _landscaper.Poly(density, tags);
            machine.Start(Vector2.Zero);
            foreach (var point in new[] { new Vector2(size, 0), new Vector2(size), new Vector2(0, size) })
            {
                machine.AddPreview(point);
                machine.Decide();
            }
            return machine;
        }

        [TestCase("decor", "grass", 0)]
        [TestCase("decor", "stone", 1)]
        [TestCase("decor", "Grass", 1)]
        public void DefaultTagsRequireAllExactStrings(string first, string second, int expected)
        {
            using var existing = _world.Bind(new object(), Vector2.Zero, new[] { first, second }, radius: 10);
            using var machine = Square();
            Assert.That(machine.CandidateCount, Is.EqualTo(1));
            Assert.That(machine.PreviewProps.Count, Is.EqualTo(expected));
            Assert.That(machine.RejectedCount, Is.EqualTo(1 - expected));
            Assert.That(_world.LastRadius, Is.EqualTo(1));
            Assert.That(_world.Advances, Is.Zero);
        }

        [Test]
        public void OverrideIsCopiedAndDoesNotChangeColliderTags()
        {
            using var existing = _world.Bind(new object(), Vector2.Zero, new[] { "decor", "stone" }, radius: 10);
            var tags = new[] { "decor" };
            using var machine = _landscaper.Poly(1, tags);
            tags[0] = "missing";
            machine.Start(Vector2.Zero);
            foreach (var point in new[] { Vector2.UnitX, Vector2.One, Vector2.UnitY })
            {
                machine.AddPreview(point);
                machine.Decide();
            }
            Assert.That(machine.DensityTags, Is.EqualTo(new[] { "decor" }));
            Assert.That(machine.PreviewProps, Is.Empty);
            using var allowed = Square(tags: new[] { "missing" });
            Assert.That(((Prop)allowed.PreviewProps.Single()).Collider.Tags,
                Is.EqualTo(new[] { "decor", "grass" }));
        }

        [Test]
        public void EmptyOverrideMatchesUntaggedObjects()
        {
            using var existing = _world.Bind(new object(), Vector2.Zero, Array.Empty<string>(), radius: 10);
            using var machine = Square(tags: Array.Empty<string>());
            Assert.That(machine.PreviewProps, Is.Empty);
        }

        [Test]
        public void QueryBoundaryAndTagChangesAreObservedOnRefresh()
        {
            using var machine = Square();
            var candidate = ((Prop)machine.PreviewProps.Single()).Position;
            using var existing = _world.Bind(new object(), candidate + Vector2.UnitX, new[] { "decor", "grass" });
            machine.AddPreview(Vector2.UnitY);
            Assert.That(machine.PreviewProps, Is.Empty);
            existing.Pose = new Transform2D(candidate + Vector2.UnitX * 1.01f, 0);
            machine.AddPreview(Vector2.UnitY);
            Assert.That(machine.PreviewProps.Count, Is.EqualTo(1));
            existing.Pose = new Transform2D(candidate, 0);
            existing.SetTags(new[] { "stone" });
            machine.AddPreview(Vector2.UnitY);
            Assert.That(machine.PreviewProps.Count, Is.EqualTo(1));
        }

        [Test]
        public void CandidatesAreNotReplenishedAndAcceptedSlotsRemainStable()
        {
            using var machine = Square(size: 5);
            var props = machine.PreviewProps.Cast<Prop>().ToArray();
            var positions = props.Select(p => p.Position).ToArray();
            Assert.That(machine.CandidateCount, Is.EqualTo(25));
            Assert.That(props.Length, Is.InRange(1, 24));
            Assert.That(machine.RejectedCount, Is.EqualTo(25 - props.Length));
            for (var first = 0; first < positions.Length; first++)
            for (var second = first + 1; second < positions.Length; second++)
                Assert.That(Vector2.Distance(positions[first], positions[second]), Is.GreaterThan(1));

            machine.AddPreview(new Vector2(0, 5));
            Assert.That(machine.PreviewProps, Is.EqualTo(props));
            Assert.That(props.Select(p => p.Position), Is.EqualTo(positions));
            Assert.That(machine.Place(), Is.True);
            Assert.That(_placer.Placed, Is.EqualTo(props));
            machine.Dispose();
            Assert.That(props.All(p => p.Disposals == 0), Is.True);
            Assert.That(_factory.Created.Except(props).All(p => p.Disposals == 1), Is.True);
        }

        [Test]
        public void CommitRechecksTheWorldAndCanCommitAnEmptyResult()
        {
            using var machine = Square();
            using var existing = _world.Bind(new object(), Vector2.Zero, new[] { "decor", "grass" }, radius: 10);
            Assert.That(machine.Place(), Is.True);
            Assert.That(machine.State, Is.EqualTo(PlaceState.Placed));
            Assert.That(_placer.Placed, Is.Empty);
            Assert.That(_factory.Created.All(p => p.Disposals == 1), Is.True);
        }

        [Test]
        public void ZeroDensityPointAndLinearNeverQueryTheSpace()
        {
            using var zero = Square(0);
            Assert.That(zero.Place(), Is.True);
            using var point = _landscaper.Point();
            point.Start(Vector2.Zero);
            Assert.That(point.Place(), Is.True);
            using var line = _landscaper.Linear(1);
            line.Start(Vector2.Zero);
            line.SetEndpoint(new Vector2(2, 0));
            Assert.That(line.Place(), Is.True);
            Assert.That(_world.QueryCount, Is.Zero);
            Assert.That(_placer.Placed.Count, Is.EqualTo(4));
        }

        [Test]
        public void PointPlacementParticipatesInLaterPolyQueries()
        {
            using var point = _landscaper.Point();
            point.Start(new Vector2(0.5f));
            point.Place();
            using var poly = Square();
            Assert.That(poly.PreviewProps, Is.Empty);
        }

        [Test]
        public void MissingOrForeignSpatialServicesAreRejected()
        {
            var withoutSpace = new Landscaper<Vector2>(new[] { _factory }, _placer);
            Assert.Throws<ArgumentException>(() => withoutSpace.Poly(1));
            using var other = new LandscapeTestSpace();
            var mismatched = new Landscaper<Vector2>(new[] { _factory }, _placer, spatial: other.Query);
            using var machine = mismatched.Poly(1);
            machine.Start(Vector2.Zero);
            machine.AddPreview(new Vector2(2, 0));
            machine.Decide();
            Assert.Throws<InvalidOperationException>(() => machine.AddPreview(new Vector2(2, 2)));
            Assert.That(machine.State, Is.EqualTo(PlaceState.Cancelled));
            Assert.That(_factory.Created.All(p => p.Disposals == 1), Is.True);
        }

        [Test]
        public void QueryFailureCancelsAndReleasesAllCandidates()
        {
            using var machine = Square();
            _world.FailQuery = true;
            Assert.Throws<InvalidOperationException>(() => machine.AddPreview(Vector2.UnitY));
            Assert.That(machine.State, Is.EqualTo(PlaceState.Cancelled));
            Assert.That(machine.PreviewProps, Is.Empty);
            Assert.That(_factory.Created.All(p => p.Disposals == 1), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RejectedCandidatesAreNotMadeAgainOnEachRefresh(bool givenTags)
        {
            using var machine = Square(size: 5, tags: givenTags ? new[] { "decor" } : null);
            Assert.That(machine.RejectedCount, Is.GreaterThan(0));
            var created = _factory.Created.Count;
            for (var index = 0; index < 10; index++) machine.AddPreview(new Vector2(0, 5));
            Assert.That(_factory.Created.Count, Is.EqualTo(created));
        }

        [Test]
        public void GivenTagsDecideBeforeAnyPropIsMade()
        {
            using var existing = _world.Bind(new object(), Vector2.Zero, new[] { "decor" }, radius: 100);
            using var machine = Square(size: 5, tags: new[] { "decor" });
            Assert.That(machine.RejectedCount, Is.EqualTo(25));
            Assert.That(_factory.Created, Is.Empty);
        }

        [Test]
        public void ARejectedCandidateComesBackWithTheSameLook()
        {
            using var machine = Square(size: 5);
            var looks = machine.PreviewProps.Cast<Prop>().Select(p => (p.Appearance, p.Position)).ToArray();
            var existing = _world.Bind(new object(), Vector2.Zero, new[] { "decor", "grass" }, radius: 100);
            machine.AddPreview(new Vector2(0, 5));
            Assert.That(machine.PreviewProps, Is.Empty);
            existing.Dispose();
            machine.AddPreview(new Vector2(0, 5));
            Assert.That(machine.PreviewProps.Cast<Prop>().Select(p => (p.Appearance, p.Position)), Is.EqualTo(looks));
        }

        // The preview must depend only on the seed, the outline and the space, whatever earlier refreshes kept.
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void EditingHistoryDoesNotChangeTheResult(int seed)
        {
            var random = new Random(seed);
            var outline = new List<Vector2> { Vector2.Zero };
            var landscaper = new Landscaper<Vector2>(
                new[] { _factory }, _placer, seed: seed, spatial: _world.Query);
            using var machine = landscaper.Poly(1);
            machine.Start(Vector2.Zero);
            for (var step = 0; step < 100; step++)
            {
                var preview = new Vector2(random.Next(1, 25), random.Next(1, 25));
                machine.AddPreview(preview);
                AssertSameAsNew();
                if (outline.Count < 5 && random.Next(3) == 0)
                {
                    machine.Decide();
                    outline.Add(preview);
                }
                else if (outline.Count > 1 && random.Next(4) == 0)
                {
                    machine.RemoveLastPoint();
                    outline.RemoveAt(outline.Count - 1);
                }

                void AssertSameAsNew()
                {
                    using var world = new LandscapeTestSpace();
                    var other = new Landscaper<Vector2>(
                        new[] { new Factory(world) }, new Placer(), seed: seed, spatial: world.Query);
                    using var fresh = other.Poly(1);
                    fresh.Start(Vector2.Zero);
                    foreach (var point in outline.Skip(1).Append(preview)) { fresh.AddPreview(point); fresh.Decide(); }
                    var props = machine.PreviewProps.Cast<Prop>().ToArray();
                    Assert.That(
                        props.Select(p => (p.Appearance, p.Position)),
                        Is.EqualTo(fresh.PreviewProps.Cast<Prop>().Select(p => (p.Appearance, p.Position))));
                    Assert.That(machine.RejectedCount, Is.EqualTo(machine.CandidateCount - props.Length));
                    for (var first = 0; first < props.Length; first++)
                    for (var second = first + 1; second < props.Length; second++)
                        if (Vector2.Distance(props[first].Position, props[second].Position) <= 1)
                            Assert.Fail($"Props {first} and {second} are too close at step {step}.");
                }
            }
        }

        // Measures in single precision, where these points are 1 apart although their rings are not next to each other.
        private class RoundedGeometry : ILandscapeGeometry<Vector2>
        {
            private class FixedPolygon : LandscapePolygon<Vector2>
            {
                private readonly Queue<Vector2> _points = new(
                    new Vector2[] { new(0, 0), new(0.99999994f, 0), new(2, 0) });
                public override double Area => 3;
                public override Vector2 Sample(double triangle, double first, double second) => _points.Dequeue();
            }

            public void Validate(Vector2 point) { }
            public double Distance(Vector2 first, Vector2 second) => Vector2.Distance(first, second);
            public Vector2 Lerp(Vector2 first, Vector2 second, double amount) =>
                Vector2.Lerp(first, second, (float)amount);

            public bool TryCreatePolygon(IReadOnlyList<Vector2> points, out LandscapePolygon<Vector2> polygon)
            {
                polygon = new FixedPolygon();
                return true;
            }
        }

        [Test]
        public void RoundedDistancesDoNotHideACloseCandidate()
        {
            // Only the first candidate touches this one, which leaves the other two to be compared with each other.
            using var existing = _world.Bind(new object(), new Vector2(-1, 0), new[] { "decor", "grass" });
            var landscaper = new Landscaper<Vector2>(
                new[] { _factory }, _placer, new RoundedGeometry(), seed: 20, spatial: _world.Query);
            using var machine = landscaper.Poly(1);
            machine.Start(Vector2.Zero);
            Assert.That(machine.PreviewProps.Cast<Prop>().Select(p => p.Position.X), Is.EqualTo(new[] { 0.99999994f }));
        }
    }
}
