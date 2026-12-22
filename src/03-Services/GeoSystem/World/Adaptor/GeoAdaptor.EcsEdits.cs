using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Mathematics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.GeoSystem.World
{
    // Changes that are made in one step in the world itself. One that turns out to be entangled is an error, and then
    // nothing is written.
    public partial class GeoAdaptor
    {
        // Internal
        // Whether they are straight as well depends on their entry.
        private static readonly HashSet<string> PlainKinds = new()
        {
            GeoKinds.NavSegment, GeoKinds.PlanarSegment, GeoKinds.SolidSegment,
        };


        // Content --------------------
        // Connections
        /// <summary>
        /// Connects an empty end of a straight Segment that nothing else depends on.
        /// </summary>
        public void Connect(ulong segment, ConnectionSide side, ulong node)
        {
            var data = GetSegment(segment);
            var end = GetData<NodeData>(node);
            if ((side == ConnectionSide.From ? data.From : data.To) != 0)
                throw new InvalidOperationException("The endpoint is already occupied.");
            if (data.From == node || data.To == node)
                throw new ArgumentException("A segment cannot connect both ends to the same node.", nameof(node));
            if (end.PlanarPosition.HasValue != (data.Kind == GeoKinds.PlanarSegment)
                || end.SolidPosition.HasValue != (data.Kind == GeoKinds.SolidSegment))
                throw new ArgumentException($"A {data.Kind} cannot end at a {end.Kind}.", nameof(node));

            var batch = new GeoBatch(World);
            batch.Set(node, end with { Segments = end.Segments.Append(segment).ToArray() });
            data = side == ConnectionSide.From ? data with { From = node } : data with { To = node };
            batch.Set(segment, data with { Length = GetLength(batch, data) });
            Write(batch);
        }

        /// <summary>
        /// Disconnects an end of a straight Segment that nothing else depends on.
        /// </summary>
        public void Disconnect(ulong segment, ConnectionSide side)
        {
            var data = GetSegment(segment);
            var node = side == ConnectionSide.From ? data.From : data.To;
            if (node == 0) return;

            var batch = new GeoBatch(World);
            var end = GetData<NodeData>(node);
            batch.Set(node, end with { Segments = end.Segments.Where(id => id != segment).ToArray() });
            data = side == ConnectionSide.From ? data with { From = 0 } : data with { To = 0 };
            batch.Set(segment, data with { Length = GetLength(batch, data) });
            Write(batch);
        }

        // A Segment whose length can be told from its ends, and that no other shape depends on.
        private SegmentData GetSegment(ulong id)
        {
            var data = GetData<SegmentData>(id);
            var dependents = FindReferrers(new HashSet<ulong> { id }, GeoScope.Dependents);
            var isShaped = dependents.Any(
                each => World.TryGet<ShaperEntryData>(each, out var entry) && entry.Segment == id);
            if (!PlainKinds.Contains(data.Kind) || isShaped || World.HasExtra(id)) throw new GeoEntangledException(id);
            if (dependents.Count > 0) throw new GeoEntangledException(dependents[0]);
            return data;
        }

        private float GetLength(GeoBatch batch, SegmentData segment)
        {
            if (segment.Kind == GeoKinds.NavSegment) return segment.Length;

            var (from, to) = (batch.Find<NodeData>(segment.From), batch.Find<NodeData>(segment.To));
            if (from == null || to == null) return 0f;
            return from.PlanarPosition is { } start && to.PlanarPosition is { } end
                ? (float)UniMath.Distance(start, end)
                : (float)UniMath.Distance(from.SolidPosition ?? default, to.SolidPosition ?? default);
        }

        // Movement --------------------
        /// <summary>
        /// Moves planar Nodes and Handles. Straight Segments follow, and so does every shape whose inputs all move
        /// together.
        /// </summary>
        public void Move(IEnumerable<ulong> ids, Vector2 offset)
        {
            if (!UniMath.IsFinite(offset)) throw new ArgumentOutOfRangeException(nameof(offset));
            Move(ids, offset, default, data => data is NodeData { PlanarPosition: not null }
                or HandleData { PlanarPosition: not null });
        }
        /// <summary>
        /// Moves solid Nodes and Handles.
        /// </summary>
        public void Move(IEnumerable<ulong> ids, Vector3 offset)
        {
            if (!UniMath.IsFinite(offset)) throw new ArgumentOutOfRangeException(nameof(offset));
            Move(ids, default, offset, data => data is NodeData { SolidPosition: not null }
                or HandleData { SolidPosition: not null });
        }

        private void Move(IEnumerable<ulong> ids, Vector2 planar, Vector3 solid, Func<GeoData, bool> canMove)
        {
            var chosen = new HashSet<ulong>(ids);
            foreach (var id in chosen)
                if (!canMove(GetData<GeoData>(id)) || GetData<GeoData>(id) is NodeData { Pin: not null })
                    throw new ArgumentException($"The entity {id} has no such position of its own.", nameof(ids));

            var scope = new GeoScope(this).Expand(chosen);
            var moved = FindMoved(scope, chosen);
            var batch = new GeoBatch(World);
            foreach (var id in moved) batch.Set(id, Translate(GetData<GeoData>(id), planar, solid));
            foreach (var id in scope.Written)
            {
                if (moved.Contains(id)) continue;
                if (GetData<GeoData>(id) is not SegmentData segment || !PlainKinds.Contains(segment.Kind)
                    || scope.Entries.ContainsKey(id) || World.HasExtra(id)) throw new GeoEntangledException(id);
                batch.Set(id, segment with { Length = GetLength(batch, segment) });
            }

            Write(batch);
        }

        // All that moves as a whole, because whatever it is made from does.
        private HashSet<ulong> FindMoved(GeoScope scope, HashSet<ulong> chosen)
        {
            var moved = new HashSet<ulong>(chosen);
            var rest = scope.Written.Where(id => !chosen.Contains(id)).ToList();
            while (rest.RemoveAll(id => IsMoved(id) && moved.Add(id)) > 0) { }
            return moved;

            bool IsMoved(ulong id)
            {
                var data = GetData<GeoData>(id);
                if (!_builtInKinds.Contains(data.Kind) || World.HasExtra(id)) return false;
                if (data is NodeData { Pin: null } or HandleData or ShaperData) return false;
                // Without a place there is nothing that could move, and what depends on it stays where it was.
                if (data is SegmentData { Views: null } segment && (segment.From == 0 || segment.To == 0)) return false;
                if (data is NodeData { Pin: { } pin } && !HasPlace(pin)) return false;

                var sources = GetSources(id, data).Where(source => source != 0).ToList();
                if (scope.Entries.TryGetValue(id, out var entry))
                {
                    var inputs = GetData<ShaperEntryData>(entry);
                    var shaper = GetData<ShaperData>(inputs.Shaper);
                    if (!_builtInKinds.Contains(shaper.Kind) || shaper.References.Count > 0) return false;
                    sources.AddRange(inputs.Handles);
                }

                return sources.Count > 0 && sources.All(moved.Contains);
            }
        }

        private bool HasPlace(PinData pin)
        {
            if (pin.Segment == 0) return pin.Node != 0;

            var segment = GetData<SegmentData>(pin.Segment);
            var epsilon = segment.Epsilon ?? UniMath.Epsilon;
            return segment.Length > epsilon && pin.Location.TryGetDistance(segment.Length, epsilon, out _);
        }

        private GeoData Translate(GeoData data, Vector2 planar, Vector3 solid) => data switch
        {
            NodeData node => node with
            {
                PlanarPosition = node.PlanarPosition + planar, SolidPosition = node.SolidPosition + solid,
            },
            HandleData handle => handle with
            {
                PlanarPosition = handle.PlanarPosition + planar, SolidPosition = handle.SolidPosition + solid,
            },
            SegmentData { Hinges: { } hinges } segment => segment with
            {
                Hinges = hinges.Select(hinge => new Hinge<Vector2, float>(
                    hinge.Position + planar, hinge.Rotation, hinge.Distance)).ToArray(),
            },
            TracerData { Transform: { } pose } tracer => tracer with
            {
                Transform = new Transform2D(pose.Position + planar, pose.Rotation),
            },
            _ => data,
        };

        // Duplication --------------------
        /// <summary>
        /// Copies entities together with all that they are made from, and puts the copies beside them.
        /// </summary>
        /// <returns>The id of the copy for each entity that was copied.</returns>
        public IReadOnlyDictionary<ulong, ulong> Duplicate(IEnumerable<ulong> ids, Vector2 offset = default)
        {
            if (!UniMath.IsFinite(offset)) throw new ArgumentOutOfRangeException(nameof(offset));
            return Duplicate(ids, offset, default);
        }
        public IReadOnlyDictionary<ulong, ulong> Duplicate(IEnumerable<ulong> ids, Vector3 offset)
        {
            if (!UniMath.IsFinite(offset)) throw new ArgumentOutOfRangeException(nameof(offset));
            return Duplicate(ids, default, offset);
        }

        private IReadOnlyDictionary<ulong, ulong> Duplicate(IEnumerable<ulong> ids, Vector2 planar, Vector3 solid)
        {
            var sources = new GeoScope(this).FollowSources(ids);
            foreach (var id in sources)
                if (!_builtInKinds.Contains(GetData<GeoData>(id).Kind) || World.HasExtra(id))
                    throw new GeoEntangledException(id);

            var copies = sources.OrderBy(id => id).ToDictionary(id => id, _ => World.NewId());
            var batch = new GeoBatch(World);
            foreach (var (id, copy) in copies)
                batch.Set(copy, Translate(Redirect(GetData<GeoData>(id), GetCopy), planar, solid));
            Write(batch);
            return copies;

            ulong GetCopy(ulong id) => copies.TryGetValue(id, out var copy) ? copy : 0;
        }

        // The same values with every reference put through a function. A Node forgets the Segments that lead to none.
        private GeoData Redirect(GeoData data, Func<ulong, ulong> get)
        {
            return data switch
            {
                NodeData node => node with
                {
                    Segments = GetAll(node.Segments).Where(id => id != 0).ToArray(),
                    Pin = node.Pin is not { } pin ? null
                        : pin.Segment != 0 ? new PinData(get(pin.Segment), pin.Location) : new PinData(get(pin.Node)),
                },
                SegmentData segment => segment with
                {
                    From = get(segment.From),
                    To = get(segment.To),
                    Views = segment.Views is { } views ? GetViews(views) : (GeoList<ViewData>?)null,
                },
                ShaperData shaper => shaper with
                {
                    References = shaper.References.Select(each => (each.Name, get(each.Id))).ToArray(),
                },
                ShaperEntryData entry => entry with
                {
                    Shaper = get(entry.Shaper), Segment = get(entry.Segment), Handles = GetAll(entry.Handles),
                },
                PathData path => path with { From = get(path.From), Arrows = GetAll(path.Arrows) },
                TracerData tracer => tracer with { Route = get(tracer.Route), Segment = get(tracer.Segment) },
                _ => data,
            };

            GeoList<ulong> GetAll(GeoList<ulong> ids) => ids.Select(get).ToArray();
            GeoList<ViewData> GetViews(GeoList<ViewData> views) => views.Select(view => view.IsClip
                ? new ViewData(get(view.Source), view.IsForward, view.From, view.To)
                : new ViewData(get(view.Source), view.IsForward)).ToArray();
        }

        // Groups --------------------
        public ulong CreateGroup(params ulong[] members)
        {
            var id = World.NewId();
            var batch = new GeoBatch(World);
            batch.Set(id, AddMembers(id, new GroupData(), members));
            Write(batch);
            return id;
        }

        /// <summary>
        /// Puts entities behind the ones that a group has. Members stay where they are.
        /// </summary>
        public void AddToGroup(ulong group, params ulong[] members)
        {
            var batch = new GeoBatch(World);
            batch.Set(group, AddMembers(group, GetData<GroupData>(group), members));
            Write(batch);
        }

        public void RemoveFromGroup(ulong group, params ulong[] members)
        {
            var batch = new GeoBatch(World);
            batch.Set(group, GetData<GroupData>(group).Select(
                list => list.Where(member => !members.Contains(member.Id)).ToArray()));
            Write(batch);
        }

        /// <summary>
        /// Deletes a group alone. Its members stay in the world.
        /// </summary>
        public void DeleteGroup(ulong group)
        {
            GetData<GroupData>(group);
            var batch = new GeoBatch(World);
            batch.Delete(group);
            Write(batch);
        }

        private GroupData AddMembers(ulong group, GroupData data, IEnumerable<ulong> members)
        {
            foreach (var id in members)
            {
                data = GetData<GeoData>(id) switch
                {
                    NodeData { Pin: null } => data with { Nodes = Append(data.Nodes, id) },
                    NodeData => data with { Holds = Append(data.Holds, id) },
                    SegmentData { Views: null } => data with { Segments = Append(data.Segments, id) },
                    SegmentData => data with { Routes = Append(data.Routes, id) },
                    HandleData => data with { Handles = Append(data.Handles, id) },
                    ShaperData => data with { Shapers = Append(data.Shapers, id) },
                    PathData => data with { Paths = Append(data.Paths, id) },
                    TracerData => data with { Tracers = Append(data.Tracers, id) },
                    GroupData when !Contains(id, group) => data with { ChildGroups = Append(data.ChildGroups, id) },
                    GroupData => throw new ArgumentException("A group cannot contain itself.", nameof(members)),
                    _ => throw new ArgumentException("An entry goes with its Shaper.", nameof(members)),
                };
            }

            return data;

            GeoList<(ulong Id, int Index)> Append(GeoList<(ulong Id, int Index)> list, ulong id) =>
                list.Any(member => member.Id == id) ? list
                    : list.Append((id, list.Count == 0 ? 0 : list.Max(member => member.Index) + 1)).ToArray();

            bool Contains(ulong parent, ulong child) => parent == child
                || GetData<GroupData>(parent).ChildGroups.Any(member => Contains(member.Id, child));
        }

        // Writing --------------------
        private T GetData<T>(ulong id) where T : GeoData => World.TryGet<T>(id, out var data) ? data
            : throw new ArgumentException($"The world has no {typeof(T).Name} with the id {id}.", nameof(id));

        private void Write(GeoBatch batch)
        {
            batch.Complete(new HashSet<ulong>());
            batch.WriteAlone();
        }
    }
}
