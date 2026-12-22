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
    /// Converts a planar Segment together with the entry that its Shaper has for it. Without one it is straight, and
    /// its shape follows from its ends alone.
    /// </summary>
    public class PlanarSegmentConverter<TSegment> : SegmentConverter<TSegment> where TSegment : Planar.Segment
    {
        // Content
        public PlanarSegmentConverter(string kind, Func<TSegment> create) : base(kind, _ => create()) { }

        protected override TSegment Create(GeoObjectReader reader, ulong id, SegmentData data)
        {
            var segment = base.Create(reader, id, data);
            if (data.Epsilon is { } epsilon) segment.Epsilon = epsilon;
            if (reader.TryGetEntry(id, out var entry)) segment.ShaperEntry = CreateEntry(reader, entry);
            return segment;
        }

        private ShaperEntry<Vector2> CreateEntry(GeoObjectReader reader, ShaperEntryData data)
        {
            var entry = reader.Get<IShaper<Vector2>>(data.Shaper).CreateEntry();
            foreach (var (name, value) in data.Values) entry.Values[name] = value;
            foreach (var handle in data.Handles) entry.Handles.Add(reader.Get<ControlHandle<Vector2>>(handle));
            return entry;
        }

        protected override SegmentData Write(GeoObjectWriter writer, ulong id, TSegment segment)
        {
            var data = base.Write(writer, id, segment) with { Epsilon = segment.Epsilon };
            if (segment.ShaperEntry is not { } entry) return data;

            writer.SetEntry(id, entry.Shaper, entry.Values, entry.Handles);
            return data with { Hinges = segment.Hinges.ToArray() };
        }
    }

    /// <summary>
    /// Converts a straight solid Segment.
    /// </summary>
    public class SolidSegmentConverter<TSegment> : SegmentConverter<TSegment> where TSegment : Solid.Segment
    {
        // Content
        public SolidSegmentConverter(string kind, Func<TSegment> create) : base(kind, _ => create()) { }

        protected override TSegment Create(GeoObjectReader reader, ulong id, SegmentData data)
        {
            var segment = base.Create(reader, id, data);
            if (data.Epsilon is { } epsilon) segment.Epsilon = epsilon;
            if (data.Up is { } up) segment.Up = up;
            return segment;
        }

        protected override SegmentData Write(GeoObjectWriter writer, ulong id, TSegment segment) =>
            segment.ShaperEntry == null
                ? base.Write(writer, id, segment) with { Epsilon = segment.Epsilon, Up = segment.Up }
                : throw new NotSupportedException("The world has no Hinges for a solid Segment with a Shaper.");
    }
}
