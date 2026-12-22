using System;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniEngine.Samples.GeoSystem
{
    internal sealed class TracerDemoScene : IDisposable
    {
        public GeoDemoScene Graph { get; } = new();
        public Planar.Node BranchEnd { get; } = new(new Vector2(6f, 3.5f));
        public Planar.ControlHandle Bend { get; } = new(new Vector2(3.5f, 3.5f));
        public Planar.Segment Branch { get; }
        public Tracer<Vector2, float> RouteTracer { get; private set; }
        public Tracer<Vector2, float> SegmentTracer { get; private set; }
        public (bool Success, float Remaining)? RouteMove { get; private set; }
        public (bool Success, float Remaining)? SegmentMove { get; private set; }
        public event Action Changed;


        public TracerDemoScene()
        {
            var bezier = new Planar.QuadraticBezierShaper().CreateEntry();
            bezier.Handles.Add(Bend);
            Branch = new Planar.Segment(Graph.Nodes[2], BranchEnd, bezier);
            Graph.Changed += Notify;
            Place();
        }

        public void Place()
        {
            var policy = SegmentTracer?.Wheel.MoveFailureOption ?? MoveFailureOption.Derailed;
            RouteTracer = new Tracer<Vector2, float>();
            SegmentTracer = new Tracer<Vector2, float>();
            SegmentTracer.Wheel.MoveFailureOption = policy;
            var middle = new Location(Graph.Segments[0].Length + Graph.Segments[1].Length / 2f);
            RouteTracer.PlaceOnRoute(Graph.Route, middle, LocationBasis.Route);
            SegmentTracer.PlaceOnRoute(Graph.Route, middle, LocationBasis.Segment);
            RouteMove = SegmentMove = null;
            Notify();
        }

        public void Detach()
        {
            RouteTracer.DetachRoute();
            SegmentTracer.DetachRoute();
            RouteMove = SegmentMove = null;
            Notify();
        }

        public void ReserveBranch()
        {
            // C-D is candidate 0 and C-E is candidate 1 when arriving from B.
            SegmentTracer.Wheel.ReservedRoutes.Enqueue(1);
            Notify();
        }

        public void SetFailureOption(bool requireTracking)
        {
            SegmentTracer.Wheel.MoveFailureOption = requireTracking ? MoveFailureOption.TrackingFailure : MoveFailureOption.Derailed;
            Notify();
        }

        public void Move(float distance)
        {
            var routeMoved = RouteTracer.Move(distance, out _, out var routeRemaining);
            var segmentMoved = SegmentTracer.Move(distance, out _, out var segmentRemaining);
            RouteMove = (routeMoved, routeRemaining);
            SegmentMove = (segmentMoved, segmentRemaining);
            Notify();
        }

        public string SegmentName(IReadOnlySegment segment)
        {
            if (ReferenceEquals(segment, Branch)) return "C–E";
            for (int i = 0; i < Graph.Segments.Count; i++)
                if (ReferenceEquals(segment, Graph.Segments[i])) return $"{(char)('A' + i)}–{(char)('B' + i)}";
            return "—";
        }

        private void Notify() => Changed?.Invoke();

        public void Dispose()
        {
            Graph.Changed -= Notify;
            Branch.Dispose();
            Bend.Dispose();
            BranchEnd.Dispose();
            Graph.Dispose();
        }
    }
}
