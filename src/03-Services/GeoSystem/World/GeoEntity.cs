namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// The sorts of entities in an ECS World. A Hold is a Node with a pin, and a Route is a Segment with views.
    /// </summary>
    public enum GeoEntity
    {
        Node,
        Segment,
        Handle,
        Shaper,
        ShaperEntry,
        Path,
        Tracer,
        Group,
    }
}
