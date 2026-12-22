using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    /// <summary>
    /// Which components the entities of a Kind have in a file.
    /// </summary>
    internal class GeoKindFormat
    {
        // Front
        public GeoEntity Entity { get; }
        public bool IsBuiltIn { get; }
        /// <summary>
        /// The components of GeoSystem itself. One that is not required can be missing.
        /// </summary>
        public IReadOnlyList<(IGeoComponentSerializer Serializer, bool IsRequired)> Common { get; }
        /// <summary>
        /// The components that a user Kind adds.
        /// </summary>
        public IReadOnlyList<IGeoComponentSerializer> Own { get; }
        public IEnumerable<IGeoComponentSerializer> All => Common.Select(each => each.Serializer).Concat(Own);

        // Internal --------------------
        // What all entities of a sort have
        private static readonly IGeoComponentSerializer[] Node = { NavigationSerializers.NodeSegments };
        private static readonly IGeoComponentSerializer[] Segment =
        {
            NavigationSerializers.SegmentFrom, NavigationSerializers.SegmentTo,
            NavigationSerializers.SegmentLength, NavigationSerializers.SegmentOptions,
        };
        private static readonly IGeoComponentSerializer[] Shaper =
        {
            GeometrySerializers.ShaperReferences, GeometrySerializers.ShaperValues,
        };
        private static readonly IGeoComponentSerializer[] Entry =
        {
            GeometrySerializers.EntryShaper, GeometrySerializers.EntrySegment,
            GeometrySerializers.EntryValues, GeometrySerializers.EntryHandles,
        };
        private static readonly IGeoComponentSerializer[] Path =
        {
            NavigationSerializers.PathFrom, NavigationSerializers.PathArrows,
        };
        private static readonly IGeoComponentSerializer[] Tracer = { RouteSerializers.TracerWheel };
        private static readonly IGeoComponentSerializer[] TracerPlace =
        {
            RouteSerializers.TracerRoute, RouteSerializers.TracerSegment, RouteSerializers.TracerLocation,
            RouteSerializers.TracerBasis, RouteSerializers.TracerTransform,
        };
        private static readonly IGeoComponentSerializer[] Group =
        {
            NavigationSerializers.GroupNodes, NavigationSerializers.GroupSegments, NavigationSerializers.GroupPaths,
            NavigationSerializers.GroupChildren, GeometrySerializers.GroupHandles, GeometrySerializers.GroupShapers,
            RouteSerializers.GroupHolds, RouteSerializers.GroupRoutes, RouteSerializers.GroupTracers,
        };


        // Content --------------------
        // Construction
        private GeoKindFormat(
            GeoEntity entity,
            bool isBuiltIn,
            IEnumerable<IGeoComponentSerializer> required,
            IEnumerable<IGeoComponentSerializer> optional,
            IReadOnlyList<IGeoComponentSerializer> own)
        {
            (Entity, IsBuiltIn, Own) = (entity, isBuiltIn, own);
            Common = required.Select(each => (each, true)).Concat(optional.Select(each => (each, false))).ToArray();
        }

        private static GeoKindFormat CreateBuiltIn(
            GeoEntity entity,
            IEnumerable<IGeoComponentSerializer> required,
            params IGeoComponentSerializer[] optional) =>
            new(entity, true, required, optional, Array.Empty<IGeoComponentSerializer>());

        /// <summary>
        /// The format of a user Kind. It can have every component of its sort, and its own ones.
        /// </summary>
        public static GeoKindFormat CreateOfUser(GeoEntity entity, IReadOnlyList<IGeoComponentSerializer> own)
        {
            var (required, optional) = entity switch
            {
                GeoEntity.Node => (Node, new[] { PositionSerializer.Any, RouteSerializers.HoldPin }),
                GeoEntity.Segment => (Segment, new[]
                {
                    NavigationSerializers.SegmentCost, GeometrySerializers.SegmentEpsilon,
                    GeometrySerializers.SegmentHinges, GeometrySerializers.SegmentUp, RouteSerializers.RouteViews,
                }),
                GeoEntity.Handle => (Array.Empty<IGeoComponentSerializer>(), new[] { PositionSerializer.Any }),
                GeoEntity.Shaper => (Shaper, Array.Empty<IGeoComponentSerializer>()),
                GeoEntity.Path => (Path, Array.Empty<IGeoComponentSerializer>()),
                GeoEntity.Tracer => (Tracer, TracerPlace),
                _ => throw new ArgumentException($"A {entity} has no Kinds of the user.", nameof(entity)),
            };
            return new GeoKindFormat(entity, false, required, optional, own);
        }

        public static Dictionary<string, GeoKindFormat> CreateBuiltIns()
        {
            var shaper = CreateBuiltIn(GeoEntity.Shaper, Shaper);
            var tracer = CreateBuiltIn(GeoEntity.Tracer, Tracer, TracerPlace);
            var shape = Segment.Append(GeometrySerializers.SegmentEpsilon);

            return new Dictionary<string, GeoKindFormat>
            {
                [GeoKinds.NavNode] = CreateBuiltIn(GeoEntity.Node, Node),
                [GeoKinds.PlanarNode] = CreateBuiltIn(GeoEntity.Node, Node.Append(PositionSerializer.Planar)),
                [GeoKinds.SolidNode] = CreateBuiltIn(GeoEntity.Node, Node.Append(PositionSerializer.Solid)),
                [GeoKinds.PlanarHold] = CreateBuiltIn(
                    GeoEntity.Node, Node.Append(PositionSerializer.Planar).Append(RouteSerializers.HoldPin)),
                [GeoKinds.NavSegment] = CreateSegment(Segment),
                [GeoKinds.PlanarLinearSegment] = CreateSegment(shape),
                [GeoKinds.SolidLinearSegment] = CreateSegment(shape.Append(GeometrySerializers.SegmentUp)),
                [GeoKinds.PlanarPolySegment] = CreateSegment(shape.Append(GeometrySerializers.SegmentHinges)),
                [GeoKinds.PlanarRoute] = CreateSegment(shape.Append(RouteSerializers.RouteViews)),
                [GeoKinds.PlanarHandle] = CreateBuiltIn(GeoEntity.Handle, new[] { PositionSerializer.Planar }),
                [GeoKinds.SolidHandle] = CreateBuiltIn(GeoEntity.Handle, new[] { PositionSerializer.Solid }),
                [GeoKinds.Polyline] = shaper,
                [GeoKinds.QuadraticBezier] = shaper,
                [GeoKinds.CubicBezier] = shaper,
                [GeoKinds.Offset] = shaper,
                [GeoKinds.Join] = shaper,
                [GeoKinds.ShaperEntry] = CreateBuiltIn(GeoEntity.ShaperEntry, Entry),
                [GeoKinds.Path] = CreateBuiltIn(GeoEntity.Path, Path),
                [GeoKinds.PlanarTracer] = tracer,
                [GeoKinds.PlanarPolyTracer] = tracer,
                [GeoKinds.Group] = CreateBuiltIn(GeoEntity.Group, Group),
            };

            static GeoKindFormat CreateSegment(IEnumerable<IGeoComponentSerializer> required) =>
                CreateBuiltIn(GeoEntity.Segment, required, NavigationSerializers.SegmentCost);
        }

        // Empty entities
        /// <summary>
        /// An entity of the Kind before its components are read.
        /// </summary>
        public GeoData CreateData(string kind) => Entity switch
        {
            GeoEntity.Node => new NodeData { Kind = kind },
            GeoEntity.Segment => new SegmentData { Kind = kind },
            GeoEntity.Handle => new HandleData { Kind = kind },
            GeoEntity.Shaper => new ShaperData { Kind = kind },
            GeoEntity.ShaperEntry => new ShaperEntryData { Kind = kind },
            GeoEntity.Path => new PathData { Kind = kind },
            GeoEntity.Tracer => new TracerData { Kind = kind },
            _ => new GroupData { Kind = kind },
        };
    }
}
