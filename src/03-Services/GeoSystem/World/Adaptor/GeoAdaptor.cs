using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;
using PlanarRoutes = BlackThunder.GeoSystem.RouteSystem.Planar;
using Solid = BlackThunder.GeoSystem.Geometry.Solid;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Leads between an ECS World and the objects of the domain. Open makes the objects of a part of the world, which
    /// can be edited and written back. What is done in one step, it changes in the world itself.
    /// </summary>
    public partial class GeoAdaptor
    {
        // Front
        public IGeoEcsWorld World { get; }
        public IReadOnlyCollection<GeoEdit> OpenEdits => _edits;

        // Internal
        private readonly Dictionary<string, GeoConverter> _byKind = new();
        private readonly Dictionary<Type, GeoConverter> _byType = new();
        private readonly HashSet<string> _builtInKinds;
        private readonly List<GeoEdit> _edits = new();


        // Content --------------------
        // Construction
        public GeoAdaptor(IGeoEcsWorld world)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));

            AddConverter(new NodeConverter<NavNode>(GeoKinds.NavNode, () => new NavNode()));
            AddConverter(new PlanarNodeConverter<Planar.Node>(GeoKinds.PlanarNode, () => new Planar.Node()));
            AddConverter(new SolidNodeConverter<Solid.Node>(GeoKinds.SolidNode, () => new Solid.Node()));
            AddConverter(new PlanarHoldConverter<PlanarRoutes.Hold>(
                GeoKinds.PlanarHold, () => new PlanarRoutes.Hold()));

            AddConverter(new SegmentConverter<NavSegment>(
                GeoKinds.NavSegment, data => new NavSegment(data.Length)));
            AddConverter(new StraightSegmentConverter<Planar.LinearSegment, Vector2, float>(
                GeoKinds.PlanarLinearSegment, () => new Planar.LinearSegment()));
            AddConverter(new SolidLinearSegmentConverter<Solid.LinearSegment>(
                GeoKinds.SolidLinearSegment, () => new Solid.LinearSegment()));
            AddConverter(new PlanarPolySegmentConverter<Planar.PolySegment>(
                GeoKinds.PlanarPolySegment, () => new Planar.PolySegment()));
            AddConverter(new PlanarRouteConverter<PlanarRoutes.Route>(
                GeoKinds.PlanarRoute, () => new PlanarRoutes.Route()));

            AddConverter(new PlanarHandleConverter<Planar.ControlHandle>(
                GeoKinds.PlanarHandle, position => new Planar.ControlHandle(position)));
            AddConverter(new SolidHandleConverter<ControlHandle<Vector3>>(
                GeoKinds.SolidHandle, position => new ControlHandle<Vector3>(position)));
            AddConverter(new ShaperConverter<Planar.PolylineShaper>(
                GeoKinds.Polyline, () => new Planar.PolylineShaper()));
            AddConverter(new ShaperConverter<Planar.QuadraticBezierShaper>(
                GeoKinds.QuadraticBezier, () => new Planar.QuadraticBezierShaper()));
            AddConverter(new ShaperConverter<Planar.CubicBezierShaper>(
                GeoKinds.CubicBezier, () => new Planar.CubicBezierShaper()));
            AddConverter(new OffsetConverter());
            AddConverter(new JoinConverter());

            AddConverter(new PathConverter());
            AddConverter(new PlanarTracerConverter<Tracer<Vector2, float>>(
                GeoKinds.PlanarTracer, () => new Tracer<Vector2, float>()));
            AddConverter(new PlanarTracerConverter<PolyTracer<Vector2, float>>(
                GeoKinds.PlanarPolyTracer, () => new PolyTracer<Vector2, float>()));
            _builtInKinds = new HashSet<string>(_byKind.Keys) { GeoKinds.ShaperEntry };
        }

        // Converters
        /// <summary>
        /// Adds the converter of a user Kind. Each Kind and each type has one.
        /// </summary>
        public void AddConverter(GeoConverter converter)
        {
            if (converter == null) throw new ArgumentNullException(nameof(converter));
            if (_byKind.ContainsKey(converter.Kind))
                throw new ArgumentException($"The Kind {converter.Kind} has a converter already.", nameof(converter));
            if (_byType.ContainsKey(converter.Type))
                throw new ArgumentException($"{converter.Type.Name} has a converter already.", nameof(converter));

            _byKind.Add(converter.Kind, converter);
            _byType.Add(converter.Type, converter);
        }

        internal GeoConverter GetConverter(string kind) => _byKind.TryGetValue(kind, out var converter) ? converter
            : throw new NotSupportedException($"The Kind {kind} has no converter.");
        internal GeoConverter GetConverter(object target) =>
            _byType.TryGetValue(target.GetType(), out var converter) ? converter
                : throw new NotSupportedException($"{target.GetType().Name} has no converter.");

        // Edits --------------------
        /// <summary>
        /// Makes the objects of the chosen entities, of all that change with them, and of all that they are made from.
        /// The last ones are locked. Without ids the edit starts empty.
        /// </summary>
        public GeoEdit Open(params ulong[] ids)
        {
            var edit = new GeoEdit(this);
            edit.Add(ids);
            _edits.Add(edit);
            return edit;
        }

        internal void OnClosed(GeoEdit edit) => _edits.Remove(edit);

        // Whether another open edit has made the object, so that this one cannot take it for a new one.
        internal bool BelongsToOther(GeoEdit edit, object target) =>
            _edits.Any(each => !ReferenceEquals(each, edit) && each.TryGetId(target, out _));

        // References --------------------
        /// <summary>
        /// Finds the entities that point to any of the given ones, with those of user Kinds.
        /// </summary>
        internal List<ulong> FindReferrers(ISet<ulong> ids, GeoReferences references)
        {
            var referrers = new List<ulong>();
            if (ids.Count == 0) return referrers;

            World.CollectReferrers(ids, references, referrers);
            foreach (var converter in _byKind.Values.Where(each => each.HasOwnReferences))
            {
                var candidates = new List<ulong>();
                World.CollectIds(converter.Entity, candidates, converter.Kind);
                referrers.AddRange(candidates.Where(id => GetOwnReferences(converter, id).Any(ids.Contains)));
            }

            return referrers;
        }

        /// <summary>
        /// The entities that the object of an entity is made from.
        /// </summary>
        internal IEnumerable<ulong> GetSources(ulong id, GeoData data) =>
            _byKind.TryGetValue(data.Kind, out var converter) && converter.HasOwnReferences
                ? data.Sources.Concat(GetOwnReferences(converter, id)) : data.Sources;

        private List<ulong> GetOwnReferences(GeoConverter converter, ulong id)
        {
            var references = new List<ulong>();
            converter.CollectReferences(World, id, references);
            return references;
        }
    }
}
