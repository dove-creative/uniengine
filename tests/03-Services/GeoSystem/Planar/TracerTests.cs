using System;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.GeoSystem.RouteSystem.Planar;
using SegmentView = BlackThunder.GeoSystem.RouteSystem.Planar.SegmentView;
using NUnit.Framework;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;
using Route = BlackThunder.GeoSystem.RouteSystem.Planar.Route;

namespace BlackThunder.UniEngine.Tests
{
    [Category("GeoSystem")]
    [Category("Tracer")]
    public class TracerTests
    {
        private static Planar.Node Node(float x, float y = 0f) => new(new Vector2(x, y));

        private static void CheckMove(ITracer<Vector2, float> tracer, float distance, bool success,
            TracerState state, float remaining)
        {
            Assert.That(tracer.Move(distance, out var actualState, out var actualRemaining), Is.EqualTo(success));
            Assert.That(actualState, Is.EqualTo(state));
            Assert.That(tracer.State, Is.EqualTo(state));
            Assert.That(actualRemaining, Is.EqualTo(remaining).Within(0.00001f));
        }

        private static void CheckTransformOf(Tracer<Vector2, float> tracer, IReadOnlySegment<Vector2, float> way)
        {
            var location = tracer.Route != null ? tracer.RouteLocation : tracer.Location;
            Assert.That(way.TryGetTransform(location, out var position, out var rotation), Is.True);
            Assert.That(tracer.TryGetTransform(out var actual, out var actualRotation), Is.True);
            Assert.That(Vector2.Distance(actual, position), Is.LessThan(0.00001f));
            Assert.That(actualRotation, Is.EqualTo(rotation).Within(0.001f));
        }

        private static void CheckPosition(ITracer<Vector2, float> tracer, float x, float y = 0f)
        {
            Assert.That(tracer.TryGetTransform(out var position, out _), Is.True);
            Assert.That(Vector2.Distance(position, new Vector2(x, y)), Is.LessThan(0.00001f));
        }

        [Test]
        public void LocationSourceControlsResizeRouteLossAndReversal()
        {
            using var start = Node(0f);
            using var joint = Node(4f);
            using var end = Node(10f);
            using var b = new Planar.LinearSegment(start, joint);
            using var a = new Planar.LinearSegment(joint, end);
            using var route = new Route();
            route.Append(new SegmentView(b));
            route.Append(new SegmentView(a));
            var routeTracer = new Tracer<Vector2, float>();
            var segmentTracer = new Tracer<Vector2, float>();
            Assert.That(routeTracer.PlaceOnRoute(route, new Location(6f)), Is.True);
            Assert.That(segmentTracer.PlaceOnRoute(route, new Location(6f), LocationBasis.Segment), Is.True);
            start.Position = new Vector2(-1, 0);
            CheckPosition(routeTracer, 5f);
            CheckPosition(segmentTracer, 6f);
            CheckMove(routeTracer, 8f, true, TracerState.Tracking, 3f);
            CheckPosition(routeTracer, 10f);
            route.Dispose();
            CheckMove(routeTracer, 2f, false, TracerState.Derailed, 2f);
            Assert.That(segmentTracer.Wheel.MoveFailureOption, Is.EqualTo(MoveFailureOption.Derailed));
            Assert.That((int)MoveFailureOption.Derailed, Is.Zero);
            segmentTracer.Wheel.MoveFailureOption = MoveFailureOption.TrackingFailure;
            CheckMove(segmentTracer, 2f, false, TracerState.Rolling, 2f);
            CheckPosition(segmentTracer, 6f);
            segmentTracer.Wheel.MoveFailureOption = MoveFailureOption.Derailed;
            CheckMove(segmentTracer, 8f, true, TracerState.Rolling, 4f);
            segmentTracer.IsForward = false;
            CheckMove(segmentTracer, 8f, true, TracerState.Rolling, 0f);
            CheckPosition(segmentTracer, 2f);
            b.Dispose();
            CheckMove(segmentTracer, 1f, false, TracerState.Derailed, 1f);
        }

        [TestCase(1, 2, 0)]
        [TestCase(-1, 2, 0)]
        [TestCase(20, 2, 0)]
        [TestCase(0, 1, 1)]
        public void ReservationsUseFilteredOrderAndActualCrossings(int reservation, int x, int y)
        {
            using var start = Node(0f);
            using var joint = Node(1f);
            using var lead = new Planar.LinearSegment(start, joint);
            using var blocked = new Planar.LinearSegment(joint, Node(1f, -2f));
            blocked.TraversalOptions = TraversalOptions.Backward;
            using var turn = new Planar.LinearSegment(joint, Node(1f, 3f));
            using var straight = new Planar.LinearSegment(Node(5f), joint);
            var tracer = new Tracer<Vector2, float>();
            tracer.PlaceOnSegment(lead);
            tracer.Wheel.ReservedRoutes.Enqueue(reservation);
            tracer.Wheel.ReservedRoutes.Enqueue(0);
            CheckMove(tracer, 1f, true, TracerState.Rolling, 0f);
            Assert.That(tracer.Wheel.ReservedRoutes.Count, Is.EqualTo(2));
            CheckMove(tracer, 1f, true, TracerState.Rolling, 0f);
            Assert.That(tracer.Wheel.ReservedRoutes.ToArray(), Is.EqualTo(new[] { 0 }));
            CheckPosition(tracer, x, y);
        }

        [Test]
        public void OneMoveConsumesTwoReservationsButSkipsSingleExits()
        {
            using var joint = Node(1f);
            using var single = Node(2f);
            using var fork = Node(3f);
            using var first = new Planar.LinearSegment(Node(0f), joint);
            using var spare = new Planar.LinearSegment(joint, Node(1f, 5f));
            using var middle = new Planar.LinearSegment(joint, single);
            using var next = new Planar.LinearSegment(single, fork);
            using var turn = new Planar.LinearSegment(fork, Node(3f, 2f));
            using var straight = new Planar.LinearSegment(fork, Node(6f));
            var tracer = new Tracer<Vector2, float>();
            tracer.PlaceOnSegment(first);
            tracer.Wheel.ReservedRoutes.Enqueue(1);
            tracer.Wheel.ReservedRoutes.Enqueue(0);
            CheckMove(tracer, 4f, true, TracerState.Rolling, 0f);
            Assert.That(tracer.Segment, Is.SameAs(turn));
            Assert.That(tracer.Wheel.ReservedRoutes, Is.Empty);
            CheckPosition(tracer, 3f, 1f);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void EqualOrUnmeasurableAnglesChooseFirstCandidate(bool measurable)
        {
            using var joint = Node(1f);
            using var first = new Planar.LinearSegment(Node(0f), joint);
            using var a = new Planar.LinearSegment(joint, Node(2f, 1f));
            using var b = new Planar.LinearSegment(joint, Node(2f, -1f));
            var tracer = new Tracer<Vector2, float>(measurable ? null : (_, _) => float.NaN);
            tracer.PlaceOnSegment(first);
            CheckMove(tracer, 1.5f, true, TracerState.Rolling, 0f);
            Assert.That(tracer.Segment, Is.SameAs(a));
        }

        [Test]
        public void ATransformThatIsSetDerailsTheTracerThereUntilItIsPlacedAgain()
        {
            using var segment = new Planar.LinearSegment(Node(0f), Node(10f));
            using var route = new Route();
            route.Append(new SegmentView(segment));
            var tracer = new Tracer<Vector2, float>();
            Assert.That(tracer.TryGetTransform(out _, out _), Is.False);

            foreach (var isOnRoute in new[] { true, false })
            {
                Assert.That(isOnRoute ? tracer.PlaceOnRoute(route, new Location(2f), LocationBasis.Segment)
                    : tracer.PlaceOnSegment(segment, new Location(2f)), Is.True);
                CheckPosition(tracer, 2f);

                tracer.SetTransform(new Vector2(3f, 5f), 45f);
                Assert.That(tracer.State, Is.EqualTo(TracerState.Derailed));
                Assert.That(tracer.Route, Is.Null);
                Assert.That(tracer.Segment, Is.Null);
                Assert.That(tracer.TryGetTransform(out var position, out var rotation), Is.True);
                Assert.That((position, rotation), Is.EqualTo((new Vector2(3f, 5f), 45f)));
                CheckMove(tracer, 1f, false, TracerState.Derailed, 1f);
                CheckPosition(tracer, 3f, 5f);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DerailedTracersKeepThePoseTheyHadLast(bool isOnRoute)
        {
            using var segment = new Planar.LinearSegment(Node(0f), Node(10f));
            using var route = new Route();
            route.Append(new SegmentView(segment));
            var tracer = new Tracer<Vector2, float>();
            Assert.That(isOnRoute ? tracer.PlaceOnRoute(route, new Location(2f))
                : tracer.PlaceOnSegment(segment, new Location(2f)), Is.True);
            CheckMove(tracer, 3f, true, isOnRoute ? TracerState.Tracking : TracerState.Rolling, 0f);

            if (isOnRoute) route.Dispose();
            segment.Dispose();
            Assert.That(tracer.State, Is.EqualTo(TracerState.Derailed));
            CheckPosition(tracer, 5f);

            using var other = new Planar.LinearSegment(Node(0f, 1f), Node(10f, 1f));
            Assert.That(tracer.PlaceOnSegment(other, new Location(1f)), Is.True);
            CheckPosition(tracer, 1f, 1f);
        }

        [Test]
        public void RollingUsesClipEndpointsAndExposesTheUnderlyingSegment()
        {
            using var source = new Planar.LinearSegment(Node(0f), Node(10f));
            using var from = new SegmentPin(source, new Location(8f));
            using var to = new SegmentPin(source, new Location(2f));
            using var clip = new Clip(from, to);
            using var lead = new Planar.LinearSegment(Node(10f), from);
            using var exit = new Planar.LinearSegment(to, Node(2f, 4f));
            var tracer = new Tracer<Vector2, float>();
            tracer.PlaceOnSegment(lead);
            CheckMove(tracer, 4f, true, TracerState.Rolling, 0f);
            Assert.That(tracer.Segment, Is.SameAs(source));
            Assert.That(tracer.Route, Is.Null);
            CheckPosition(tracer, 6f);
            CheckMove(tracer, 6f, true, TracerState.Rolling, 0f);
            Assert.That(tracer.Segment, Is.SameAs(exit));
            CheckPosition(tracer, 2f, 2f);
        }

        [Test]
        public void DetachRouteIsLocalToTheTracer()
        {
            using var edge = new Planar.LinearSegment(Node(0f), Node(8f));
            using var route = new Route();
            route.Append(new SegmentView(edge, false));
            var segmentTracer = new Tracer<Vector2, float>();
            var routeTracer = new Tracer<Vector2, float>();
            segmentTracer.PlaceOnRoute(route, new Location(2f), LocationBasis.Segment);
            routeTracer.PlaceOnRoute(route, new Location(2f));
            segmentTracer.DetachRoute();
            Assert.That(segmentTracer.Route, Is.Null);
            CheckMove(segmentTracer, 1f, true, TracerState.Rolling, 0f);
            CheckPosition(segmentTracer, 5f);
            CheckMove(routeTracer, 1f, true, TracerState.Tracking, 0f);
            routeTracer.DetachRoute();
            CheckMove(routeTracer, 1f, false, TracerState.Derailed, 1f);
            Assert.That(route.Views.Count, Is.EqualTo(1));
        }

        [TestCase(24f, 0f, 0f)]
        [TestCase(1073741824f, 3f, 1f)]
        public void RollingOnACycleConsumesWholeLaps(float distance, float x, float y)
        {
            using var origin = Node(0f);
            using var east = Node(3f);
            using var top = Node(3f, 4f);
            using var first = new Planar.LinearSegment(origin, east);
            using var second = new Planar.LinearSegment(east, top);
            using var third = new Planar.LinearSegment(top, origin);
            var tracer = new Tracer<Vector2, float>();
            tracer.PlaceOnSegment(first);
            CheckMove(tracer, distance, true, TracerState.Rolling, 0f);
            CheckPosition(tracer, x, y);
            Assert.That(tracer.Segment, Is.SameAs(distance == 24f ? third : second));
        }

        [Test]
        public void SegmentBasisTracksOccurrenceAcrossPrependAndRemoval()
        {
            using var edge = new Planar.LinearSegment(Node(0f), Node(5f));
            using var route = new Route();
            route.Append(new SegmentView(edge));
            route.Append(new SegmentView(edge, false));
            var tracer = new Tracer<Vector2, float>();
            tracer.PlaceOnRoute(route, new Location(6f), LocationBasis.Segment);
            route.Append(new SegmentView(edge), false);
            route.Remove(edge);
            route.Remove(edge);
            CheckMove(tracer, 1f, true, TracerState.Tracking, 0f);
            CheckPosition(tracer, 3f);
            route.Clear();
            route.Append(new SegmentView(edge, false));
            CheckMove(tracer, 1f, true, TracerState.Rolling, 0f);
            CheckPosition(tracer, 2f);
        }

        [Test]
        public void NestedClippedJoinUsesTravelDirectionWithEveryHint()
        {
            using var joint = Node(4f);
            using var a = new Planar.LinearSegment(Node(0f), joint);
            using var b = new Planar.LinearSegment(joint, Node(4f, 6f));
            using var inner = new Route();
            inner.Append(new SegmentView(a));
            inner.Append(new SegmentView(b));
            using var from = new SegmentPin(inner, new Location(8f));
            using var to = new SegmentPin(inner, new Location(2f));
            using var clip = new Clip(from, to);
            using var outer = new Route();
            outer.Append(new SegmentView(clip, false));
            foreach (var hint in new[] { -1, 0, 1, int.MaxValue })
            foreach (var forward in new[] { true, false })
            {
                var atJoin = new Location(forward ? 2f : 4f, isForward: forward);
                Assert.That(outer.TryGetTerminalSegment(
                    atJoin, hint, out var segment, out var local, out var index), Is.True);
                Assert.That(segment, Is.SameAs(forward ? a : b));
                Assert.That(index, Is.EqualTo(forward ? 0 : 1));
                Assert.That(local, Is.EqualTo(new Location(forward ? 4f : 6f, isForward: forward)));
            }
            from.Location = new Location(4f);
            Assert.That(outer.TryGetTerminalSegment(new Location(0f, isForward: false),
                out var atClipEnd, out _), Is.True);
            Assert.That(atClipEnd, Is.SameAs(b));
        }

        [TestCase(0.1f)]
        [TestCase(0.3f)]
        public void RoundedRouteLengthPreservesExactTerminalEndpoints(float lastLength)
        {
            using var joint = Node(0f);
            using var end = Node(0f, lastLength);
            using var first = new Planar.LinearSegment(Node(-16f), joint);
            using var last = new Planar.LinearSegment(joint, end);
            using var route = new Route();
            route.Append(new SegmentView(first));
            route.Append(new SegmentView(last));
            using var reverse = new Route();
            reverse.Append(new SegmentView(route, false));

            foreach (var forward in new[] { true, false })
            {
                var location = new Location(forward ? 1f : 0f, LocationKind.Rate, forward);
                Assert.That(route.TryGetTerminalSegment(location, out var leaf, out var local, 0f), Is.True);
                Assert.That(leaf, Is.SameAs(last));
                Assert.That(local.Value, Is.EqualTo(forward ? last.Length : 0f));
                Assert.That(route.TryGetPosition(location, out var position, 0f), Is.True);
                Assert.That(position, Is.EqualTo(end.Position));
            }
            Assert.That(reverse.TryGetTerminalSegment(default, out var nested, out var atEnd, 0f), Is.True);
            Assert.That(nested, Is.SameAs(last));
            Assert.That(atEnd, Is.EqualTo(new Location(0f, isForward: false)));
        }

        [Test]
        public void TheKeptHingeSurvivesReversalAndReplacementShape()
        {
            using var poly = new Planar.PolySegment(Node(0f), Node(4f, 4f));
            using var corner = new Planar.ControlHandle(new Vector2(4f, 0f));
            poly.Handles.Add(corner);
            var tracer = new Tracer<Vector2, float>();
            tracer.PlaceOnSegment(poly);
            foreach (var (distance, pieceLength) in new[] { (4f, 0.5f), (1f, 10f), (1f, 0.7f), (2f, 10f) })
            {
                CheckMove(tracer, distance, true, TracerState.Rolling, 0f);
                CheckTransformOf(tracer, poly);
                tracer.IsForward = !tracer.IsForward;
                CheckTransformOf(tracer, poly);
                poly.Values[ShaperValues.TargetSegmentLength] = pieceLength;
                CheckTransformOf(tracer, poly);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ATracerIsWhereTheRouteOfStraightBentAndCutSegmentsIs(bool isForward)
        {
            using var joint = Node(4f);
            using var end = Node(8f, 4f);
            using var straight = new Planar.LinearSegment(Node(0f), joint);
            using var bent = new Planar.PolySegment(end, joint);
            using var corner = new Planar.ControlHandle(new Vector2(8f, 0f));
            bent.Handles.Add(corner);
            using var source = new Planar.PolySegment(end, Node(8f, 12f));
            using var start = new SegmentPin(source, new Location(0f));
            using var stop = new SegmentPin(source, new Location(5f));
            using var clip = new Clip(start, stop);

            using var route = new Route();
            route.Append(new SegmentView(straight));
            route.Append(new SegmentView(bent, false));
            using var tail = new Route();
            tail.Append(new SegmentView(clip));

            foreach (var way in new[] { route, tail })
            {
                var tracer = new Tracer<Vector2, float>();
                Assert.That(tracer.PlaceOnRoute(way, new Location(0f, isForward: isForward)), Is.True);
                for (var distance = 0.3f; distance < way.Length; distance += 0.3f)
                {
                    CheckMove(tracer, 0.3f, true, TracerState.Tracking, 0f);
                    CheckTransformOf(tracer, way);
                }
            }
        }

        [Test]
        public void FailedPlacementAndInvalidDistancePreserveCurrentSegment()
        {
            using var edge = new Planar.LinearSegment(Node(0f), Node(4f));
            using var route = new Route();
            var tracer = new Tracer<Vector2, float>();
            Assert.That(tracer.PlaceOnSegment(edge, new Location(.5f, LocationKind.Rate)), Is.True);
            Assert.That(tracer.PlaceOnRoute(route), Is.False);
            Assert.Throws<ArgumentOutOfRangeException>(() => tracer.Move(float.NaN, out _, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => tracer.Move(-1f, out _, out _));
            CheckPosition(tracer, 2f);
            CheckMove(tracer, 1f, true, TracerState.Rolling, 0f);
            Assert.That(tracer.Location, Is.EqualTo(new Location(.75f, LocationKind.Rate)));
        }
    }
}
