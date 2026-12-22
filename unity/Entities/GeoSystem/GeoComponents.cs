using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using Unity.Entities;
using Unity.Mathematics;

// The entities of GeoAgencyUnity consist of these components. An entity has a component only when it has the value. A
// system of the user can read all of them, but only the agency writes them, because its event hub tells of changes.
namespace BlackThunder.GeoSystem.World.Unity
{
    // Every entity
    public struct GeoKey : IComponentData
    {
        public ulong Id;
        public GeoEntity Entity;
        /// <summary>
        /// The number that the agency has for the name of the Kind.
        /// </summary>
        public int Kind;
    }

    // Nodes and Handles --------------------
    [InternalBufferCapacity(4)]
    public struct NodeLink : IBufferElementData { public ulong Segment; }
    public struct PlanarPosition : IComponentData { public float2 Value; }
    public struct SolidPosition : IComponentData { public float3 Value; }
    public struct HoldPin : IComponentData { public PinData Value; }

    // Segments --------------------
    public struct SegmentEnds : IComponentData
    {
        public ulong From;
        public ulong To;
        public float Length;
        public TraversalOptions TraversalOptions;
        public float CostPerUnit;
    }

    public struct SegmentEpsilon : IComponentData { public float Value; }
    public struct SolidUp : IComponentData { public float3 Value; }

    [InternalBufferCapacity(0)]
    public struct PlanarHinge : IBufferElementData
    {
        public float2 Position;
        public float Rotation;
        public float Distance;
    }

    // Routes --------------------
    [InternalBufferCapacity(0)]
    public struct RouteView : IBufferElementData { public ViewData Value; }

    /// <summary>
    /// The pieces of Segments that a Route leads along. They are worked out only when a Tracer needs them.
    /// </summary>
    [InternalBufferCapacity(0)]
    internal struct RoutePiece : IBufferElementData { public TracerSpan Value; }

    /// <summary>
    /// The state of the network that the pieces are from.
    /// </summary>
    internal struct RoutePieceVersion : IComponentData { public int Value; }

    // Shapes --------------------
    [InternalBufferCapacity(2)]
    public struct ShaperReference : IBufferElementData
    {
        public int Name;
        public ulong Id;
    }

    /// <summary>
    /// A value of a Shaper or of an entry of it.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct ShaperValue : IBufferElementData
    {
        public int Name;
        public float Value;
    }

    public struct ShaperEntry : IComponentData
    {
        public ulong Shaper;
        public ulong Segment;
    }

    [InternalBufferCapacity(2)]
    public struct EntryHandle : IBufferElementData { public ulong Handle; }

    // Paths, Tracers and groups --------------------
    public struct PathStart : IComponentData { public ulong From; }
    [InternalBufferCapacity(0)]
    public struct PathArrow : IBufferElementData { public ulong Segment; }

    public struct TracerPlace : IComponentData
    {
        public ulong Route;
        public ulong Segment;
        public Location Location;
        public LocationBasis LocationBasis;
    }

    public struct TracerWheel : IComponentData { public MoveFailureOption MoveFailureOption; }
    [InternalBufferCapacity(4)]
    public struct ReservedRoute : IBufferElementData { public int Turn; }

    /// <summary>
    /// The pose of a Tracer. Every Tracer has it, so that none changes its place in memory when it gets the first one.
    /// </summary>
    public struct PlanarPose : IComponentData
    {
        public bool HasValue;
        public float2 Position;
        public float Rotation;
    }

    [InternalBufferCapacity(0)]
    public struct GroupMember : IBufferElementData
    {
        /// <summary>
        /// The number of the list among those of GroupData.
        /// </summary>
        public int List;
        public ulong Id;
        public int Index;
    }
}
