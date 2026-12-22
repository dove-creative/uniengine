using System.Collections.Generic;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// What one Apply, ECS edit or Load did to an ECS World. Each entity is in one of the lists at most, and each list
    /// goes by id.
    /// </summary>
    public class GeoWorldChange
    {
        // Front
        public IReadOnlyList<ulong> Created { get; }
        public IReadOnlyList<ulong> Changed { get; }
        public IReadOnlyList<ulong> Deleted { get; }


        // Content
        public GeoWorldChange(
            IReadOnlyList<ulong> created, IReadOnlyList<ulong> changed, IReadOnlyList<ulong> deleted) =>
            (Created, Changed, Deleted) = (created, changed, deleted);
    }
}
