using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Objects;
using Friflo.Engine.ECS;

// The entities of GeoAgencyFriflo consist of these components. An entity has a component only when it has the value.
namespace BlackThunder.GeoSystem.World.Friflo
{
    // Every entity
    internal struct GeoKey : IComponent
    {
        public ulong Id;
        public GeoEntity Entity;
        public string Kind;
    }

    internal struct ExtraData : IComponent
    {
        public Dictionary<(Type Type, bool IsBuffer), Array> Items;
    }

    // Nodes and Handles
    internal struct NodeLinks : IComponent { public GeoList<ulong> Segments; }
    internal struct PlanarPosition : IComponent { public Vector2 Value; }
    internal struct SolidPosition : IComponent { public Vector3 Value; }
    internal struct HoldPin : IComponent { public PinData Value; }

    // Segments
    internal struct SegmentEnds : IComponent
    {
        public ulong From;
        public ulong To;
        public float Length;
        public TraversalOptions TraversalOptions;
    }

    internal struct SegmentEpsilon : IComponent { public float Value; }
    internal struct PlanarHinges : IComponent { public GeoList<Hinge<Vector2, float>> Items; }
    internal struct SolidUp : IComponent { public Vector3 Value; }
    internal struct RouteViews : IComponent { public GeoList<ViewData> Items; }

    // Shapes
    internal struct ShaperInputs : IComponent
    {
        public GeoList<(string Name, ulong Id)> References;
        public GeoList<(string Name, float Value)> Values;
    }

    internal struct EntryInputs : IComponent
    {
        public ulong Shaper;
        public ulong Segment;
        public GeoList<(string Name, float Value)> Values;
        public GeoList<ulong> Handles;
    }

    // Paths, Tracers and groups
    internal struct PathSteps : IComponent
    {
        public ulong From;
        public GeoList<ulong> Arrows;
    }

    internal struct TracerPlace : IComponent
    {
        public ulong Route;
        public ulong Segment;
        public Location Location;
        public LocationBasis LocationBasis;
    }

    internal struct TracerWheel : IComponent
    {
        public MoveFailureOption MoveFailureOption;
        public GeoList<int> ReservedRoutes;
    }

    internal struct PlanarPose : IComponent { public Transform2D Value; }
    internal struct GroupMembers : IComponent { public GroupData Value; }
}
