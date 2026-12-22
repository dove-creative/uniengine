using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.GeoSystem.World;
using BlackThunder.UniEngine.Objects;
using NUnit.Framework;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;
using PlanarRoutes = BlackThunder.GeoSystem.RouteSystem.Planar;

namespace BlackThunder.UniEngine.Tests
{
    /// <summary>
    /// One network twice, as objects of the domain and as entities of a world, with a Tracer on each of them.
    /// </summary>
    internal class TracerScene : IDisposable
    {
        // Front
        public GeoWorldScene World { get; } = new();
        public GeoAdaptor Adaptor => World.Adaptor;
        public Tracer<Vector2, float> Tracer { get; }
        public ulong TracerId { get; }
        public TracerData Data => World.Get<TracerData>(TracerId);

        // The objects and the ids of the same things have the same places in the lists.
        public List<Planar.Node> Nodes { get; }
        public List<Planar.ISegment> Segments { get; }
        public List<PlanarRoutes.Route> Routes { get; }
        public ulong[] NodeIds { get; }
        public ulong[] SegmentIds { get; }
        public ulong[] RouteIds { get; }


        // Content --------------------
        // Construction
        public TracerScene(bool isPoly = false)
        {
            (Nodes, Segments, Routes) = Create();
            var (nodes, segments, routes) = Create();
            var ids = World.Write(nodes.Concat<object>(segments).Concat(routes).ToArray());
            NodeIds = ids[..Nodes.Count];
            SegmentIds = ids[Nodes.Count..(Nodes.Count + Segments.Count)];
            RouteIds = ids[(Nodes.Count + Segments.Count)..];

            Tracer = isPoly ? new PolyTracer<Vector2, float>() : new Tracer<Vector2, float>();
            TracerId = Adaptor.CreateTracer(isPoly ? GeoKinds.PlanarPolyTracer : GeoKinds.PlanarTracer);
        }

        public void Dispose()
        {
            World.Dispose();
            foreach (var target in Routes.Concat<IDisposable>(Segments.Cast<IDisposable>()).Concat(Nodes))
                target.Dispose();
        }

        // Two loops with a common side, and a dead end:  D - C - F
        //                                                |   |   |
        //                                            G - A - B - E
        private static (List<Planar.Node>, List<Planar.ISegment>, List<PlanarRoutes.Route>) Create()
        {
            var nodes = new[] { (0, 0), (10, 0), (11, 10), (0, 9), (20, 1), (21, 12), (-7, -3) }
                .Select(at => new Planar.Node(new Vector2(at.Item1, at.Item2))).ToList();
            var segments = new List<Planar.ISegment>
            {
                new Planar.LinearSegment(nodes[0], nodes[1]),
                new Planar.LinearSegment(nodes[1], nodes[2]),
                Curve(nodes[3], nodes[2], new Planar.QuadraticBezierShaper(), new Vector2(5, 16)),
                new Planar.LinearSegment(nodes[3], nodes[0]),
                Curve(nodes[1], nodes[4], new Planar.CubicBezierShaper(), new Vector2(13, 5), new Vector2(17, -6)),
                new Planar.LinearSegment(nodes[4], nodes[5]) { TraversalOptions = TraversalOptions.Forward },
                new Planar.LinearSegment(nodes[2], nodes[5]),
                new Planar.LinearSegment(nodes[6], nodes[0]),
            };

            var around = Route((segments[0], true), (segments[1], true), (segments[2], false));
            var twice = Route((segments[3], false), (segments[3], true), (segments[0], true), (segments[0], false),
                (segments[0], true));
            var nested = Route((segments[7], true), (around, true), (segments[3], true));
            var clip = Route(
                (Clip(segments[2], 0.75f, 0.25f), true), (Clip(segments[2], 0.25f, 0.5f), true), (around, false));
            return (nodes, segments, new List<PlanarRoutes.Route> { around, twice, nested, clip });

            Planar.PolySegment Curve(
                Planar.INode from, Planar.INode to, IShaper<Vector2> shaper, params Vector2[] handles)
            {
                var curve = new Planar.PolySegment(from, to, shaper);
                foreach (var handle in handles) curve.Handles.Add(new Planar.ControlHandle(handle));
                return curve;
            }

            PlanarRoutes.Clip Clip(Planar.ISegment source, float from, float to) => new(
                new PlanarRoutes.SegmentPin(source, new Location(from, LocationKind.Rate)),
                new PlanarRoutes.SegmentPin(source, new Location(to, LocationKind.Rate)));
        }

        private static PlanarRoutes.Route Route(params (Planar.ISegment Source, bool IsForward)[] views)
        {
            var route = new PlanarRoutes.Route();
            foreach (var (source, isForward) in views) route.Append(new PlanarRoutes.SegmentView(source, isForward));
            return route;
        }

        // The same for both --------------------
        public void PlaceOnRoute(int route, Location location, LocationBasis basis) => Assert.That(
            Adaptor.PlaceOnRoute(TracerId, RouteIds[route], location, basis),
            Is.EqualTo(Tracer.PlaceOnRoute(Routes[route], location, basis)));

        public void PlaceOnSegment(int segment, Location location) => Assert.That(
            Adaptor.PlaceOnSegment(TracerId, SegmentIds[segment], location),
            Is.EqualTo(Tracer.PlaceOnSegment(Segments[segment], location)));

        public void SetTransform(Vector2 position, float rotation)
        {
            Tracer.SetTransform(position, rotation);
            Adaptor.SetTransform(TracerId, position, rotation);
        }

        public void SetOption(MoveFailureOption option)
        {
            Tracer.Wheel.MoveFailureOption = option;
            Adaptor.SetMoveFailureOption(TracerId, option);
        }

        public void Reserve(params int[] turns)
        {
            foreach (var turn in turns) Tracer.Wheel.ReservedRoutes.Enqueue(turn);
            Adaptor.ReserveRoutes(TracerId, turns);
        }

        public void Move(float distance)
        {
            var hasMoved = Tracer.Move(distance, out _, out var remaining);
            var moves = new[] { new TracerMove(TracerId, distance) };
            World.World.MoveTracers(moves);
            Assert.That(moves[0].HasMoved, Is.EqualTo(hasMoved));
            Assert.That(moves[0].Remaining, Is.EqualTo(remaining).Within(1e-3));
        }

        public void MoveNode(int node, Vector2 position)
        {
            Nodes[node].Position = position;
            using var edit = Adaptor.Open(NodeIds[node]);
            edit.Get<Planar.Node>(NodeIds[node]).Position = position;
            edit.Apply();
        }

        /// <summary>
        /// Takes the handles from a curve, so that it has no shape any more.
        /// </summary>
        public void ClearHandles(int segment)
        {
            ((Planar.PolySegment)Segments[segment]).Handles.Clear();
            using var edit = Adaptor.Open(SegmentIds[segment]);
            edit.Get<Planar.PolySegment>(SegmentIds[segment]).Handles.Clear();
            edit.Apply();
        }

        public void ClearRoute(int route)
        {
            Routes[route].Clear();
            using var edit = Adaptor.Open(RouteIds[route]);
            edit.Get<PlanarRoutes.Route>(RouteIds[route]).Clear();
            edit.Apply();
        }

        // Comparison
        /// <param name="tolerance">0 where both calculate in the same way. Whole laps are left out differently.</param>
        public void AssertSame(float tolerance = 0f)
        {
            var data = Data;
            var state = Tracer.State;
            var expected = state switch
            {
                TracerState.Tracking => (RouteIds[Routes.IndexOf((PlanarRoutes.Route)Tracer.Route)], 0UL),
                TracerState.Rolling => (0UL, SegmentIds[Segments.IndexOf((Planar.ISegment)Tracer.Segment)]),
                _ => (0UL, 0UL),
            };
            Assert.That((data.Route, data.Segment), Is.EqualTo(expected), state.ToString());

            var location = state == TracerState.Tracking ? Tracer.RouteLocation
                : state == TracerState.Rolling ? Tracer.Location : default;
            Assert.That(data.Location.Value, Is.EqualTo(location.Value).Within(tolerance));
            Assert.That((data.Location.Kind, data.Location.IsForward),
                Is.EqualTo((location.Kind, location.IsForward)));
            if (state != TracerState.Derailed) Assert.That(data.LocationBasis, Is.EqualTo(Tracer.LocationBasis));
            Assert.That(data.ReservedRoutes, Is.EqualTo(Tracer.Wheel.ReservedRoutes));

            var hasTransform = Tracer.TryGetTransform(out var position, out var rotation);
            Assert.That(data.Transform.HasValue, Is.EqualTo(hasTransform));
            if (data.Transform is not { } pose) return;
            Assert.That(Vector2.Distance(pose.Position, position), Is.LessThanOrEqualTo(tolerance));
            Assert.That(pose.Rotation, Is.EqualTo(rotation).Within(tolerance));

            // A Tracer of the domain comes back when its place does. One of a world has left its track for good.
            if (state == TracerState.Derailed) Tracer.SetTransform(position, rotation);
        }
    }
}
