using System;
using System.Collections.Generic;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// The members of a group. The index of a member is its place in the group.
    /// </summary>
    public record GroupData : GeoData
    {
        // Front
        public override GeoEntity Entity => GeoEntity.Group;
        public GeoList<(ulong Id, int Index)> Nodes { get; init; }
        public GeoList<(ulong Id, int Index)> Segments { get; init; }
        public GeoList<(ulong Id, int Index)> Paths { get; init; }
        public GeoList<(ulong Id, int Index)> ChildGroups { get; init; }
        public GeoList<(ulong Id, int Index)> Handles { get; init; }
        public GeoList<(ulong Id, int Index)> Shapers { get; init; }
        public GeoList<(ulong Id, int Index)> Holds { get; init; }
        public GeoList<(ulong Id, int Index)> Routes { get; init; }
        public GeoList<(ulong Id, int Index)> Tracers { get; init; }
        public IEnumerable<GeoList<(ulong Id, int Index)>> Lists => new[]
        {
            Nodes, Segments, Paths, ChildGroups, Handles, Shapers, Holds, Routes, Tracers,
        };


        // Content
        public GroupData() => Kind = GeoKinds.Group;

        /// <summary>
        /// The same group with each of its lists put through a function.
        /// </summary>
        public GroupData Select(Func<GeoList<(ulong Id, int Index)>, GeoList<(ulong Id, int Index)>> change) =>
            this with
            {
                Nodes = change(Nodes),
                Segments = change(Segments),
                Paths = change(Paths),
                ChildGroups = change(ChildGroups),
                Handles = change(Handles),
                Shapers = change(Shapers),
                Holds = change(Holds),
                Routes = change(Routes),
                Tracers = change(Tracers),
            };
    }
}
