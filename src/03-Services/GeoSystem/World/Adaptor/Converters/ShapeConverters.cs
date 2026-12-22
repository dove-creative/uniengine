using System;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.GeoSystem.World
{
    public class PlanarHandleConverter<THandle> : GeoConverter<THandle, HandleData>
        where THandle : ControlHandle<Vector2>
    {
        private readonly Func<Vector2, THandle> _create;


        public PlanarHandleConverter(string kind, Func<Vector2, THandle> create) : base(kind, GeoEntity.Handle) =>
            _create = create ?? throw new ArgumentNullException(nameof(create));

        protected override THandle Create(GeoObjectReader reader, ulong id, HandleData data) =>
            _create(data.PlanarPosition ?? default);
        protected override HandleData Write(GeoObjectWriter writer, ulong id, THandle handle) =>
            new() { Kind = Kind, PlanarPosition = handle.Position };
    }

    public class SolidHandleConverter<THandle> : GeoConverter<THandle, HandleData>
        where THandle : ControlHandle<Vector3>
    {
        private readonly Func<Vector3, THandle> _create;


        public SolidHandleConverter(string kind, Func<Vector3, THandle> create) : base(kind, GeoEntity.Handle) =>
            _create = create ?? throw new ArgumentNullException(nameof(create));

        protected override THandle Create(GeoObjectReader reader, ulong id, HandleData data) =>
            _create(data.SolidPosition ?? default);
        protected override HandleData Write(GeoObjectWriter writer, ulong id, THandle handle) =>
            new() { Kind = Kind, SolidPosition = handle.Position };
    }

    /// <summary>
    /// Converts a Shaper that has no inputs of its own.
    /// </summary>
    public class ShaperConverter<TShaper> : GeoConverter<TShaper, ShaperData> where TShaper : class
    {
        private readonly Func<TShaper> _create;


        public ShaperConverter(string kind, Func<TShaper> create) : base(kind, GeoEntity.Shaper) =>
            _create = create ?? throw new ArgumentNullException(nameof(create));

        protected override TShaper Create(GeoObjectReader reader, ulong id, ShaperData data) => _create();
        protected override ShaperData Write(GeoObjectWriter writer, ulong id, TShaper shaper) => new() { Kind = Kind };
    }

    internal class OffsetConverter : GeoConverter<Planar.OffsetShaper, ShaperData>
    {
        // Front
        public override bool MovesEnds => true;


        // Content
        public OffsetConverter() : base(GeoKinds.Offset, GeoEntity.Shaper) { }

        protected override Planar.OffsetShaper Create(GeoObjectReader reader, ulong id, ShaperData data) =>
            new(reader.GetInput(data, nameof(Planar.OffsetShaper.Source)));
        protected override ShaperData Write(GeoObjectWriter writer, ulong id, Planar.OffsetShaper shaper) => new()
        {
            Kind = Kind,
            References = new[] { (nameof(shaper.Source), writer.GetId(shaper.Source)) },
        };
    }

    internal class JoinConverter : GeoConverter<Planar.JoinShaper, ShaperData>
    {
        public JoinConverter() : base(GeoKinds.Join, GeoEntity.Shaper) { }

        protected override Planar.JoinShaper Create(GeoObjectReader reader, ulong id, ShaperData data)
        {
            return new Planar.JoinShaper(
                reader.GetInput(data, nameof(Planar.JoinShaper.Source)), GetSide(nameof(Planar.JoinShaper.SourceSide)),
                reader.GetInput(data, nameof(Planar.JoinShaper.Target)), GetSide(nameof(Planar.JoinShaper.TargetSide)));

            ConnectionSide GetSide(string name) => data.Values.TryGet(name, out var side)
                ? (ConnectionSide)side : throw new InvalidOperationException($"The Shaper {id} has no {name}.");
        }

        protected override ShaperData Write(GeoObjectWriter writer, ulong id, Planar.JoinShaper shaper) => new()
        {
            Kind = Kind,
            References = new[]
            {
                (nameof(shaper.Source), writer.GetId(shaper.Source)),
                (nameof(shaper.Target), writer.GetId(shaper.Target)),
            },
            Values = new[]
            {
                (nameof(shaper.SourceSide), (float)shaper.SourceSide),
                (nameof(shaper.TargetSide), (float)shaper.TargetSide),
            },
        };
    }

    internal static class ShaperInputReader
    {
        public static IReadOnlySegment<Vector2, float> GetInput(
            this GeoObjectReader reader, ShaperData data, string name) =>
            data.References.TryGet(name, out var id) && id != 0
                ? reader.Get<IReadOnlySegment<Vector2, float>>(id)
                : throw new InvalidOperationException($"A Shaper of the Kind {data.Kind} needs a {name}.");
    }
}
