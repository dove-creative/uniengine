using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Holds a whole network as the entities of an ECS. It reads and writes them one entity at a time, so that each
    /// agency can keep them in the way that suits its engine. The event hub tells of everything that Apply, an ECS
    /// edit or Load changed, once for each of them.
    /// </summary>
    public interface IGeoEcsWorld : IEventSubject<GeoWorldChange>, IDisposable
    {
        // Identity
        /// <summary>
        /// Tells this world from others, so that data finds the world it belongs to.
        /// </summary>
        Guid Id { get; }
        /// <summary>
        /// The id that the next new entity gets. No id is ever given twice.
        /// </summary>
        ulong NextId { get; }
        int Count { get; }
        ulong NewId();
        /// <summary>
        /// Makes an empty world the one with the given id.
        /// </summary>
        void Restore(Guid id, ulong nextId);

        // Entities
        bool TryGetKind(ulong id, out GeoEntity entity, out string kind);
        bool TryGet<T>(ulong id, out T data) where T : GeoData;
        /// <summary>
        /// Writes all values of an entity, and makes it if it does not exist. Equal values change nothing.
        /// </summary>
        void Set(ulong id, GeoData data);
        /// <summary>
        /// Deletes the entity alone. Whoever points to it has to be put right by the caller.
        /// </summary>
        bool Delete(ulong id);

        // Data of user Kinds
        /// <summary>
        /// Whether the engine of the world can keep such data.
        /// </summary>
        bool CanHaveExtra<T>(bool isBuffer) where T : unmanaged;
        bool HasExtra(ulong id);
        bool TryGetExtra<T>(ulong id, out T value) where T : unmanaged;
        bool TryGetExtraBuffer<T>(ulong id, out GeoList<T> values) where T : unmanaged;
        void SetExtra<T>(ulong id, in T value) where T : unmanaged;
        void SetExtraBuffer<T>(ulong id, ReadOnlySpan<T> values) where T : unmanaged;

        // Scans
        void CollectIds(GeoEntity entity, ICollection<ulong> ids, string kind = null);
        /// <summary>
        /// Collects the entities that point to any of the given ones in one of the given ways.
        /// </summary>
        void CollectReferrers(ISet<ulong> ids, GeoReferences references, ICollection<ulong> referrers);

        // Tracers
        /// <summary>
        /// Moves Tracers along the network and writes the results into the moves. A Tracer can be in them only once.
        /// The event hub does not tell of it.
        /// </summary>
        void MoveTracers(Span<TracerMove> moves);

        // Changes
        /// <summary>
        /// Joins all changes until the scope is disposed into one that the event hub tells of. Only the owner of an
        /// open edit can write the entities that the edit has checked out.
        /// </summary>
        IDisposable BeginChange(object owner = null);

        // Edits
        bool IsCheckedOut(ulong id);
        /// <summary>
        /// Reserves entities for an open edit. Nobody else can write any of them until they are checked in, and an
        /// entity that one edit writes can neither be written nor read by another one.
        /// </summary>
        void CheckOut(object owner, IReadOnlyCollection<ulong> written, IReadOnlyCollection<ulong> read);
        void CheckIn(object owner);
    }
}
