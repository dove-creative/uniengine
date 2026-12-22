using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.GeoSystem.World;
using NUnit.Framework;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("GeoSystemWorld")]
    public class GeoTracerTests
    {
        private TracerScene _scene;

        [SetUp]
        public void SetUp() => _scene = new TracerScene();

        [TearDown]
        public void TearDown() => _scene.Dispose();

        // Movement --------------------
        [Test]
        public void ItLeavesTheRouteAtItsEndAsInTheDomain([Values] LocationBasis basis, [Values] bool isForward)
        {
            for (int route = 0; route < _scene.Routes.Count; route++)
            {
                var length = _scene.Routes[route].Length;
                _scene.PlaceOnRoute(route, new Location(0f, isForward: isForward), basis);
                foreach (var distance in new[] { 0f, 3f, length / 2, length, 1f, 100f })
                {
                    _scene.Move(distance);
                    _scene.AssertSame(1e-3f);
                }
            }
        }

        [Test]
        public void ItTakesTheReservedTurns()
        {
            _scene.PlaceOnSegment(7, default);
            _scene.Reserve(1, 9, 0, 2);
            foreach (var distance in new[] { 5f, 10f, 10f, 20f, 40f })
            {
                _scene.Move(distance);
                _scene.AssertSame(1e-3f);
            }

            Assert.That(_scene.Data.ReservedRoutes.Count, Is.LessThan(4));
        }

        [Test]
        public void MovingIsNotToldOf()
        {
            _scene.PlaceOnRoute(0, default, LocationBasis.Route);
            _scene.World.Changes.Clear();
            _scene.Move(5);
            _scene.SetOption(MoveFailureOption.TrackingFailure);
            Assert.That(_scene.World.Changes.Single().Changed, Is.EqualTo(new[] { _scene.TracerId }));
        }

        [Test]
        public void ATracerOfAnOpenEditStaysWhereItIs()
        {
            _scene.PlaceOnRoute(0, new Location(2), LocationBasis.Route);
            var before = _scene.Data;
            var edit = _scene.Adaptor.Open(_scene.TracerId);
            var moves = new[] { new TracerMove(_scene.TracerId, 3) };
            _scene.World.World.MoveTracers(moves);
            Assert.That((moves[0].HasMoved, moves[0].Remaining), Is.EqualTo((false, 3f)));
            Assert.That(_scene.Data, Is.EqualTo(before));

            // An edit of its track does not stop it. It goes on over the track as it was.
            edit.Cancel();
            edit = _scene.Adaptor.Open(_scene.NodeIds[1]);
            _scene.World.World.MoveTracers(moves);
            Assert.That((moves[0].HasMoved, moves[0].Remaining), Is.EqualTo((true, 0f)));
            Assert.That(_scene.Data.Location, Is.EqualTo(new Location(5)));
            edit.Cancel();
        }

        [Test]
        public void ManyTracersMoveAtOnce()
        {
            var ids = Enumerable.Range(0, 50).Select(_ => _scene.Adaptor.CreateTracer()).ToArray();
            foreach (var (id, index) in ids.Select((id, index) => (id, index)))
                if (index > 0) _scene.Adaptor.PlaceOnRoute(id, _scene.RouteIds[0], new Location(index * 0.1f));

            var moves = ids.Select((id, index) => new TracerMove(id, index * 0.2f)).ToArray();
            _scene.World.World.MoveTracers(moves);
            Assert.That(moves[0].HasMoved, Is.False, "It is on no track.");
            Assert.That(moves.Skip(1).All(move => move.HasMoved && move.Remaining == 0f), Is.True);
            for (int i = 1; i < ids.Length; i++)
                Assert.That(_scene.World.Get<TracerData>(ids[i]).Location.Value, Is.EqualTo(i * 0.3f).Within(1e-4));
        }

        [Test]
        public void OnlyTracersMoveAndOnlyForward()
        {
            _scene.PlaceOnRoute(0, default, LocationBasis.Route);
            var before = _scene.Data;
            foreach (var distance in new[] { -1f, float.NaN, float.PositiveInfinity })
                Assert.Throws<ArgumentOutOfRangeException>(() => Move(_scene.TracerId, distance));
            Assert.Throws<ArgumentException>(() => Move(999, 1));
            Assert.Throws<ArgumentException>(() => Move(_scene.SegmentIds[0], 1));
            Assert.That(_scene.Data, Is.EqualTo(before), "None of them moves when one cannot.");

            void Move(ulong id, float distance) => _scene.World.World.MoveTracers(
                new[] { new TracerMove(_scene.TracerId, 1), new TracerMove(id, distance) });
        }

        // Tracks that change --------------------
        [Test]
        public void ItFollowsTheTrackThatWasMoved([Values] LocationBasis basis)
        {
            _scene.PlaceOnRoute(2, new Location(12), basis);
            _scene.Move(1);
            _scene.MoveNode(0, new Vector2(1, -2));
            _scene.AssertSame(1e-3f);
            _scene.Move(4);
            _scene.AssertSame(1e-3f);
        }

        [Test]
        public void ItPassesOverASegmentWithoutAShape([Values] LocationBasis basis, [Values] bool isForward)
        {
            for (int route = 0; route < _scene.Routes.Count; route++)
            {
                using var scene = new TracerScene();
                scene.PlaceOnRoute(route, new Location(1f, isForward: isForward), basis);
                scene.ClearHandles(2);
                scene.AssertSame(1e-3f);
                foreach (var distance in new[] { 3f, 100f, 1f })
                {
                    scene.Move(distance);
                    scene.AssertSame(1e-3f);
                }
            }
        }

        [Test]
        public void ItLeavesTheRouteWhereItsTrackEnds([Values] LocationBasis basis)
        {
            _scene.PlaceOnRoute(0, new Location(1), basis);
            _scene.SetOption(MoveFailureOption.TrackingFailure);
            var next = _scene.World.Get<SegmentData>(_scene.SegmentIds[1]);
            var noShape = default(GeoList<Hinge<Vector2, float>>);
            _scene.World.World.Set(_scene.SegmentIds[1], next with { Hinges = noShape });

            var moves = new[] { new TracerMove(_scene.TracerId, 15) };
            _scene.World.World.MoveTracers(moves);
            Assert.That((moves[0].HasMoved, moves[0].Remaining), Is.EqualTo((false, 6f)));
            Assert.That(_scene.Data.Segment, Is.EqualTo(basis == LocationBasis.Segment ? _scene.SegmentIds[0] : 0UL));
            Assert.That(_scene.Data.Transform?.Position, Is.EqualTo(new Vector2(10, 0)));
        }

        [Test]
        public void ItRollsOnOrDerailsWhenItsRouteIsCleared([Values] LocationBasis basis)
        {
            _scene.PlaceOnRoute(0, new Location(12), basis);
            _scene.Move(1);
            _scene.ClearRoute(0);
            _scene.AssertSame(1e-3f);
            Assert.That(_scene.Data.Segment, Is.EqualTo(basis == LocationBasis.Segment ? _scene.SegmentIds[1] : 0UL));

            _scene.Move(1);
            _scene.AssertSame(1e-3f);
        }

        // Placement --------------------
        [Test]
        public void APlaceGivenAsARateIsThatOfTheDomain([Values] LocationBasis basis, [Values] bool isForward)
        {
            for (int route = 0; route < _scene.Routes.Count; route++)
            {
                _scene.PlaceOnRoute(route, new Location(0.3f, LocationKind.Rate, isForward), basis);
                _scene.AssertSame(1e-3f);
                foreach (var distance in new[] { 0f, 3f })
                {
                    _scene.Move(distance);
                    _scene.AssertSame(1e-3f);
                }
            }
        }

        [Test]
        public void APlaceThatIsNotThereChangesNothing()
        {
            _scene.PlaceOnSegment(0, new Location(3, isForward: false));
            var before = _scene.Data;
            var (adaptor, id) = (_scene.Adaptor, _scene.TracerId);
            Assert.That(adaptor.PlaceOnRoute(id, _scene.RouteIds[0], new Location(500)), Is.False);
            Assert.That(adaptor.PlaceOnSegment(id, _scene.SegmentIds[0], new Location(500)), Is.False);
            Assert.Throws<ArgumentException>(() => adaptor.PlaceOnRoute(id, _scene.SegmentIds[0]));
            Assert.Throws<ArgumentException>(() => adaptor.PlaceOnSegment(id, _scene.RouteIds[0]));
            Assert.Throws<ArgumentException>(() => adaptor.PlaceOnRoute(id, 999));
            Assert.Throws<ArgumentException>(() => adaptor.PlaceOnRoute(_scene.NodeIds[0], _scene.RouteIds[0]));
            Assert.Throws<ArgumentException>(() => adaptor.CreateTracer(GeoKinds.PlanarNode));
            Assert.That(_scene.Data, Is.EqualTo(before));
        }

        [Test]
        public void ItCanBePutAnywhere()
        {
            Assert.That(_scene.Data.Transform, Is.Null);
            _scene.AssertSame();
            _scene.PlaceOnRoute(1, new Location(0.5f, LocationKind.Rate), LocationBasis.Route);
            _scene.SetTransform(new Vector2(3, 4), 50);
            _scene.AssertSame();
            _scene.Move(1);
            _scene.AssertSame();
        }
    }
}
