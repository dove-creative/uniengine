using System;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;
using Solid = BlackThunder.GeoSystem.Geometry.Solid;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Converts a Segment. A Kind of the user derives from the converter that suits its base type.
    /// </summary>
    public class SegmentConverter<TSegment> : GeoConverter<TSegment, SegmentData> where TSegment : NavSegment
    {
        private readonly Func<SegmentData, TSegment> _create;


        public SegmentConverter(string kind, Func<SegmentData, TSegment> create) : base(kind, GeoEntity.Segment) =>
            _create = create ?? throw new ArgumentNullException(nameof(create));

        protected override TSegment Create(GeoObjectReader reader, ulong id, SegmentData data)
        {
            var segment = _create(data);
            segment.TraversalOptions = data.TraversalOptions;
            segment.CostPerUnit = data.CostPerUnit;
            return segment;
        }
        protected override SegmentData Write(GeoObjectWriter writer, ulong id, TSegment segment) => new()
        {
            Kind = Kind,
            From = writer.GetId(segment.From),
            To = writer.GetId(segment.To),
            Length = segment.Length,
            TraversalOptions = segment.TraversalOptions,
            CostPerUnit = segment.CostPerUnit,
        };
    }

    /// <summary>
    /// Converts a Segment whose shape follows from its ends alone.
    /// </summary>
    public class StraightSegmentConverter<TSegment, TPosition, TRotation> : SegmentConverter<TSegment>
        where TSegment : Segment<TPosition, TRotation>
    {
        public StraightSegmentConverter(string kind, Func<TSegment> create) : base(kind, _ => create()) { }

        protected override TSegment Create(GeoObjectReader reader, ulong id, SegmentData data)
        {
            var segment = base.Create(reader, id, data);
            if (data.Epsilon is { } epsilon) segment.Epsilon = epsilon;
            return segment;
        }
        protected override SegmentData Write(GeoObjectWriter writer, ulong id, TSegment segment) =>
            base.Write(writer, id, segment) with { Epsilon = segment.Epsilon };
    }

    public class SolidLinearSegmentConverter<TSegment> : StraightSegmentConverter<TSegment, Vector3, Quaternion>
        where TSegment : Solid.LinearSegment
    {
        public SolidLinearSegmentConverter(string kind, Func<TSegment> create) : base(kind, create) { }

        protected override TSegment Create(GeoObjectReader reader, ulong id, SegmentData data)
        {
            var segment = base.Create(reader, id, data);
            if (data.Up is { } up) segment.Up = up;
            return segment;
        }
        protected override SegmentData Write(GeoObjectWriter writer, ulong id, TSegment segment) =>
            base.Write(writer, id, segment) with { Up = segment.Up };
    }

    /// <summary>
    /// Converts a planar PolySegment together with the entry that its Shaper has for it.
    /// </summary>
    public class PlanarPolySegmentConverter<TSegment> : SegmentConverter<TSegment> where TSegment : Planar.PolySegment
    {
        // Content
        public PlanarPolySegmentConverter(string kind, Func<TSegment> create) : base(kind, _ => create()) { }

        protected override TSegment Create(GeoObjectReader reader, ulong id, SegmentData data)
        {
            if (!reader.TryGetEntry(id, out var entry))
                throw new InvalidOperationException($"No Shaper has an entry for the Segment {id}.");

            var segment = base.Create(reader, id, data);
            if (data.Epsilon is { } epsilon) segment.Epsilon = epsilon;
            foreach (var (name, value) in entry.Values) segment.Values[name] = value;
            foreach (var handle in entry.Handles) segment.Handles.Add(reader.Get<ControlHandle<Vector2>>(handle));
            segment.Shaper = reader.Get<IShaper<Vector2>>(entry.Shaper);
            return segment;
        }

        protected override SegmentData Write(GeoObjectWriter writer, ulong id, TSegment segment)
        {
            writer.SetEntry(id, segment.Shaper, segment.Values, segment.Handles);
            return base.Write(writer, id, segment) with
            {
                Epsilon = segment.Epsilon,
                Hinges = segment.Hinges.ToArray(),
            };
        }
    }
}
