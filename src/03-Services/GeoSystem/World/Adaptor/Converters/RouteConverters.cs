using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Mathematics;
using BlackThunder.UniEngine.Objects;
using PlanarRoutes = BlackThunder.GeoSystem.RouteSystem.Planar;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Converts a planar Route. It gets its views back as they were, without a search for the way.
    /// </summary>
    public class PlanarRouteConverter<TRoute> : GeoConverter<TRoute, SegmentData> where TRoute : PlanarRoutes.Route
    {
        // Internal
        private readonly Func<TRoute> _create;


        // Content
        public PlanarRouteConverter(string kind, Func<TRoute> create) : base(kind, GeoEntity.Segment) =>
            _create = create ?? throw new ArgumentNullException(nameof(create));

        protected override TRoute Create(GeoObjectReader reader, ulong id, SegmentData data)
        {
            var route = _create();
            route.TraversalOptions = data.TraversalOptions;
            route.CostPerUnit = data.CostPerUnit;
            if (data.Epsilon is { } epsilon) route.Epsilon = epsilon;

            var views = data.Views ?? default;
            foreach (var view in views)
                route.Append(new PlanarRoutes.SegmentView(CreateSource(reader, view), view.IsForward));

            // Without views it has at most one end, or both at the same Node, so that there is no way to look for.
            if (views.Count > 0) return route;
            if (data.From != 0) route.ConnectNode(ConnectionSide.From, reader.Get<Planar.INode>(data.From));
            if (data.To != 0) route.ConnectNode(ConnectionSide.To, reader.Get<Planar.INode>(data.To));
            return route;
        }

        private Planar.IReadOnlySegment CreateSource(GeoObjectReader reader, ViewData view)
        {
            var source = reader.Get<Planar.IReadOnlySegment>(view.Source);
            return !view.IsClip ? source : reader.Own(new PlanarRoutes.Clip(
                reader.Own(new PlanarRoutes.SegmentPin(source, view.From)),
                reader.Own(new PlanarRoutes.SegmentPin(source, view.To))));
        }

        protected override SegmentData Write(GeoObjectWriter writer, ulong id, TRoute route) => new()
        {
            Kind = Kind,
            From = GetEnd(writer, route.From),
            To = GetEnd(writer, route.To),
            Length = route.Length,
            TraversalOptions = route.TraversalOptions,
            CostPerUnit = route.CostPerUnit,
            Epsilon = route.Epsilon,
            Views = route.Views.Select(view => GetView(writer, view)).ToArray(),
        };

        // A Route that ends in a clip ends at no Node.
        private ulong GetEnd(GeoObjectWriter writer, INode end) => end is ISegmentPin ? 0 : writer.GetId(end);

        private ViewData GetView(GeoObjectWriter writer, ISegmentView view)
        {
            if (view.Source is not IClip clip) return new ViewData(writer.GetId(view.Source), view.IsForward);

            if (clip.SegmentSource == null) throw new NotSupportedException("A clip needs a Segment to be written.");
            if (clip.From.Segments.Count() > 1 || clip.To.Segments.Count() > 1)
                throw new NotSupportedException("The pin of a clip cannot be the end of another Segment.");
            if (view.Source.TraversalOptions != TraversalOptions.Both || view.Source.CostPerUnit != 1f
                || clip is RouteSystem.Clip<Vector2, float> { Epsilon: not UniMath.Epsilon })
                throw new NotSupportedException(
                    "A clip has no Epsilon, TraversalOptions or CostPerUnit of its own in the world.");

            return new ViewData(
                writer.GetId(clip.SegmentSource), view.IsForward, clip.From.Location, clip.To.Location);
        }
    }

    /// <summary>
    /// Converts a planar Tracer. How it measures a turn is code, so that the user has to give it again.
    /// </summary>
    public class PlanarTracerConverter<TTracer> : GeoConverter<TTracer, TracerData>
        where TTracer : Tracer<Vector2, float>
    {
        // Internal
        private readonly Func<TTracer> _create;


        // Content
        public PlanarTracerConverter(string kind, Func<TTracer> create) : base(kind, GeoEntity.Tracer) =>
            _create = create ?? throw new ArgumentNullException(nameof(create));

        protected override TTracer Create(GeoObjectReader reader, ulong id, TracerData data)
        {
            var tracer = _create();
            tracer.Wheel.MoveFailureOption = data.MoveFailureOption;
            foreach (var each in data.ReservedRoutes) tracer.Wheel.ReservedRoutes.Enqueue(each);

            if (data.Transform is { } transform) tracer.SetTransform(transform.Position, transform.Rotation);
            if (data.Route != 0) tracer.PlaceOnRoute(reader.Get<IRoute>(data.Route), data.Location, data.LocationBasis);
            else if (data.Segment != 0)
                tracer.PlaceOnSegment(reader.Get<IReadOnlySegment<Vector2, float>>(data.Segment), data.Location);
            return tracer;
        }

        protected override TracerData Write(GeoObjectWriter writer, ulong id, TTracer tracer)
        {
            var state = tracer.State;
            return new TracerData
            {
                Kind = Kind,
                Route = state == TracerState.Tracking ? writer.GetId(tracer.Route) : 0,
                Segment = state == TracerState.Rolling ? writer.GetId(tracer.Segment) : 0,
                Location = state switch
                {
                    TracerState.Tracking => tracer.RouteLocation,
                    TracerState.Rolling => tracer.Location,
                    _ => default,
                },
                LocationBasis = state == TracerState.Derailed ? LocationBasis.Route : tracer.LocationBasis,
                MoveFailureOption = tracer.Wheel.MoveFailureOption,
                ReservedRoutes = tracer.Wheel.ReservedRoutes.ToArray(),
                Transform = tracer.TryGetTransform(out var position, out var rotation)
                    ? new Transform2D(position, rotation) : null,
            };
        }
    }
}
