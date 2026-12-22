using System;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Tells that a change cannot be made in the world itself, because other entities would have to be worked out
    /// again. Open an edit for it.
    /// </summary>
    public class GeoEntangledException : InvalidOperationException
    {
        /// <summary>
        /// The entity that the change cannot be made for.
        /// </summary>
        public ulong Id { get; }


        public GeoEntangledException(ulong id)
            : base($"The change entangles the entity {id}. Open an edit to make it with the objects of the domain.") =>
            Id = id;
    }
}
