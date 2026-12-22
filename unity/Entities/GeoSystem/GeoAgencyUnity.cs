using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Objects;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using EcsWorld = Unity.Entities.World;
using N = System.Numerics;

namespace BlackThunder.GeoSystem.World.Unity
{
    /// <summary>
    /// An ECS World on Unity ECS, whose Tracers and scans run with Burst.
    /// </summary>
    public class GeoAgencyUnity : GeoAgency
    {
        // Front
        public override int Count => _entities.IsCreated ? _entities.Count : 0;
        /// <summary>
        /// The world that has the entities, where systems of the user can read them.
        /// </summary>
        public EcsWorld EcsWorld { get; }

        // Internal --------------------
        private readonly bool _ownsWorld;
        private readonly GeoTracerSystem _tracers;
        private readonly EntityQuery _all;
        private EntityManager Manager => EcsWorld.EntityManager;

        // Unity gives the numbers of destroyed entities to new ones, so the ids of the world are kept beside them.
        private NativeHashMap<ulong, Entity> _entities;
        // What the last new entity of each Kind consisted of. The next one starts with it, because an entity moves in
        // memory for each component that it gets afterwards.
        private readonly Dictionary<(GeoEntity, string), EntityArchetype> _archetypes = new();
        // Changes with every Segment, because a Route can lead along any of them.
        private int _version;

        // Components have numbers in place of names.
        private readonly List<string> _names = new() { null };
        private readonly Dictionary<string, int> _nameNumbers = new();

        // Components of the user
        private readonly Dictionary<(Type Value, bool IsBuffer), ExtraMap> _extras = new();


        // Content --------------------
        // Construction
        /// <summary>
        /// Makes a world of its own, which ends with the agency.
        /// </summary>
        public GeoAgencyUnity() : this(new EcsWorld("GeoSystem"), true) { }

        /// <summary>
        /// Puts the entities into a world of the user, which has to outlive the agency.
        /// </summary>
        public GeoAgencyUnity(EcsWorld world) : this(GetFree(world), false) { }

        private GeoAgencyUnity(EcsWorld world, bool ownsWorld)
        {
            (EcsWorld, _ownsWorld) = (world, ownsWorld);
            _tracers = world.AddSystemManaged(new GeoTracerSystem());
            _entities = new NativeHashMap<ulong, Entity>(0, Allocator.Persistent);
            _all = Manager.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<GeoKey>() },
                Options = EntityQueryOptions.IncludeDisabledEntities,
            });
        }

        // Checked before the agency exists, so that no unfinished one is left.
        private static EcsWorld GetFree(EcsWorld world)
        {
            if (world is not { IsCreated: true })
                throw new ArgumentException("A living world is needed.", nameof(world));
            if (world.GetExistingSystemManaged<GeoTracerSystem>() != null)
                throw new InvalidOperationException("The world has an agency already.");
            return world;
        }

        protected override void OnDisposing()
        {
            if (EcsWorld.IsCreated)
            {
                Manager.CompleteAllTrackedJobs();
                if (_ownsWorld) EcsWorld.Dispose();
                else
                {
                    Manager.DestroyEntity(_all);
                    EcsWorld.DestroySystemManaged(_tracers);
                }
            }

            _entities.Dispose();
        }

        // Entities and names for systems of the user --------------------
        public bool TryGetEntity(ulong id, out Entity entity)
        {
            ThrowIfDisposed();
            return _entities.TryGetValue(id, out entity);
        }

        /// <summary>
        /// The number that components have in place of a Kind or of the name of a value. It lasts as long as the
        /// agency.
        /// </summary>
        public int GetNameNumber(string name)
        {
            if (name == null) throw new ArgumentNullException(nameof(name));
            if (_nameNumbers.TryGetValue(name, out var number)) return number;

            number = _names.Count;
            _names.Add(name);
            _nameNumbers.Add(name, number);
            return number;
        }
        public string GetName(int number) => _names[number];

        // Reading --------------------
        public override bool TryGetKind(ulong id, out GeoEntity entity, out string kind)
        {
            (entity, kind) = default((GeoEntity, string));
            if (IsDisposed || !_entities.TryGetValue(id, out var target)) return false;

            var key = Get<GeoKey>(target);
            (entity, kind) = (key.Entity, _names[key.Kind]);
            return true;
        }

        public override bool TryGet<T>(ulong id, out T data)
        {
            data = !IsDisposed && _entities.TryGetValue(id, out var target) ? Read(target) as T : null;
            return data != null;
        }

        private GeoData Read(Entity target)
        {
            var key = Get<GeoKey>(target);
            var kind = _names[key.Kind];

            switch (key.Entity)
            {
                case GeoEntity.Node:
                    return new NodeData
                    {
                        Kind = kind,
                        Segments = GetList<NodeLink, ulong>(target, link => link.Segment),
                        PlanarPosition = GetPlanar(target),
                        SolidPosition = GetSolid(target),
                        Pin = Find<HoldPin>(target)?.Value,
                    };

                case GeoEntity.Segment:
                    var ends = Get<SegmentEnds>(target);
                    return new SegmentData
                    {
                        Kind = kind,
                        From = ends.From,
                        To = ends.To,
                        Length = ends.Length,
                        TraversalOptions = ends.TraversalOptions,
                        CostPerUnit = ends.CostPerUnit,
                        Epsilon = Find<SegmentEpsilon>(target)?.Value,
                        Hinges = FindList<PlanarHinge, Hinge<N.Vector2, float>>(target, hinge =>
                            new Hinge<N.Vector2, float>(ToBody(hinge.Position), hinge.Rotation, hinge.Distance)),
                        Up = Find<SolidUp>(target) is { } up ? ToBody(up.Value) : null,
                        Views = FindList<RouteView, ViewData>(target, view => view.Value),
                    };

                case GeoEntity.Handle:
                    return new HandleData
                    {
                        Kind = kind, PlanarPosition = GetPlanar(target), SolidPosition = GetSolid(target),
                    };

                case GeoEntity.Shaper:
                    return new ShaperData
                    {
                        Kind = kind,
                        References = GetList<ShaperReference, (string, ulong)>(target,
                            reference => (_names[reference.Name], reference.Id)),
                        Values = GetValues(target),
                    };

                case GeoEntity.ShaperEntry:
                    var entry = Get<ShaperEntry>(target);
                    return new ShaperEntryData
                    {
                        Kind = kind,
                        Shaper = entry.Shaper,
                        Segment = entry.Segment,
                        Values = GetValues(target),
                        Handles = GetList<EntryHandle, ulong>(target, handle => handle.Handle),
                    };

                case GeoEntity.Path:
                    return new PathData
                    {
                        Kind = kind,
                        From = Get<PathStart>(target).From,
                        Arrows = GetList<PathArrow, ulong>(target, arrow => arrow.Segment),
                    };

                case GeoEntity.Tracer:
                    var (place, pose) = (Get<TracerPlace>(target), Get<PlanarPose>(target));
                    return new TracerData
                    {
                        Kind = kind,
                        Route = place.Route,
                        Segment = place.Segment,
                        Location = place.Location,
                        LocationBasis = place.LocationBasis,
                        MoveFailureOption = Get<TracerWheel>(target).MoveFailureOption,
                        ReservedRoutes = GetList<ReservedRoute, int>(target, reservation => reservation.Turn),
                        Transform = pose.HasValue ? new Transform2D(ToBody(pose.Position), pose.Rotation) : null,
                    };

                default:
                    var members = Manager.GetBuffer<GroupMember>(target, true).AsNativeArray().ToArray();
                    var list = 0;
                    // Select goes through the lists in their order.
                    return new GroupData { Kind = kind }.Select(_ =>
                    {
                        var number = list++;
                        return members.Where(member => member.List == number)
                            .Select(member => (member.Id, member.Index)).ToArray();
                    });
            }
        }

        private N.Vector2? GetPlanar(Entity target) =>
            Find<PlanarPosition>(target) is { } position ? ToBody(position.Value) : null;
        private N.Vector3? GetSolid(Entity target) =>
            Find<SolidPosition>(target) is { } position ? ToBody(position.Value) : null;
        private GeoList<(string, float)> GetValues(Entity target) =>
            GetList<ShaperValue, (string, float)>(target, value => (_names[value.Name], value.Value));

        private T Get<T>(Entity target) where T : unmanaged, IComponentData => Manager.GetComponentData<T>(target);
        private T? Find<T>(Entity target) where T : unmanaged, IComponentData =>
            Manager.HasComponent<T>(target) ? Get<T>(target) : null;

        private GeoList<TValue> GetList<T, TValue>(Entity target, Func<T, TValue> convert)
            where T : unmanaged, IBufferElementData
        {
            var buffer = Manager.GetBuffer<T>(target, true);
            var values = new TValue[buffer.Length];
            for (int i = 0; i < values.Length; i++) values[i] = convert(buffer[i]);
            return values;
        }

        private GeoList<TValue>? FindList<T, TValue>(Entity target, Func<T, TValue> convert)
            where T : unmanaged, IBufferElementData =>
            Manager.HasBuffer<T>(target) ? GetList(target, convert) : (GeoList<TValue>?)null;

        private static N.Vector2 ToBody(float2 value) => new(value.x, value.y);
        private static N.Vector3 ToBody(float3 value) => new(value.x, value.y, value.z);
        private static float2 ToUnity(N.Vector2 value) => new(value.X, value.Y);
        private static float3 ToUnity(N.Vector3 value) => new(value.X, value.Y, value.Z);

        // Writing --------------------
        protected override void Write(ulong id, GeoData data, bool isNew)
        {
            if (!isNew)
            {
                Write(_entities[id], id, data);
                return;
            }

            var isKnown = _archetypes.TryGetValue((data.Entity, data.Kind), out var archetype);
            var target = isKnown ? Manager.CreateEntity(archetype) : Manager.CreateEntity();
            _entities.Add(id, target);
            Write(target, id, data);
            _archetypes[(data.Entity, data.Kind)] = Manager.GetChunk(target).Archetype;
        }

        private void Write(Entity target, ulong id, GeoData data)
        {
            Manager.AddComponentData(target,
                new GeoKey { Id = id, Entity = data.Entity, Kind = GetNameNumber(data.Kind) });
            if (data is SegmentData) _version++;

            switch (data)
            {
                case NodeData node:
                    PutList(target, node.Segments, segment => new NodeLink { Segment = segment });
                    PutPositions(target, node.PlanarPosition, node.SolidPosition);
                    Put(target, node.Pin, pin => new HoldPin { Value = pin });
                    break;

                case SegmentData segment:
                    Manager.AddComponentData(target, new SegmentEnds
                    {
                        From = segment.From,
                        To = segment.To,
                        Length = segment.Length,
                        TraversalOptions = segment.TraversalOptions,
                        CostPerUnit = segment.CostPerUnit,
                    });
                    Put(target, segment.Epsilon, epsilon => new SegmentEpsilon { Value = epsilon });
                    Put(target, segment.Up, up => new SolidUp { Value = ToUnity(up) });
                    PutList(target, segment.Hinges, hinge => new PlanarHinge
                    {
                        Position = ToUnity(hinge.Position), Rotation = hinge.Rotation, Distance = hinge.Distance,
                    });
                    PutList(target, segment.Views, view => new RouteView { Value = view });
                    PutPieces(target, segment.Views.HasValue);
                    break;

                case HandleData handle:
                    PutPositions(target, handle.PlanarPosition, handle.SolidPosition);
                    break;

                case ShaperData shaper:
                    PutList(target, shaper.References, reference =>
                        new ShaperReference { Name = GetNameNumber(reference.Name), Id = reference.Id });
                    PutValues(target, shaper.Values);
                    break;

                case ShaperEntryData entry:
                    Manager.AddComponentData(target,
                        new ShaperEntry { Shaper = entry.Shaper, Segment = entry.Segment });
                    PutValues(target, entry.Values);
                    PutList(target, entry.Handles, handle => new EntryHandle { Handle = handle });
                    break;

                case PathData path:
                    Manager.AddComponentData(target, new PathStart { From = path.From });
                    PutList(target, path.Arrows, segment => new PathArrow { Segment = segment });
                    break;

                case TracerData tracer:
                    WriteTracer(target, tracer);
                    break;

                case GroupData group:
                    var members = group.Lists.SelectMany((list, number) => list.Select(member =>
                        new GroupMember { List = number, Id = member.Id, Index = member.Index }));
                    PutList(target, new GeoList<GroupMember>(members), member => member);
                    break;

                default:
                    throw new NotSupportedException($"{data.GetType().Name} is no data of an entity.");
            }
        }

        private void WriteTracer(Entity target, TracerData tracer)
        {
            Manager.AddComponentData(target, new TracerPlace
            {
                Route = tracer.Route,
                Segment = tracer.Segment,
                Location = tracer.Location,
                LocationBasis = tracer.LocationBasis,
            });
            Manager.AddComponentData(target, new TracerWheel { MoveFailureOption = tracer.MoveFailureOption });
            PutList(target, tracer.ReservedRoutes, turn => new ReservedRoute { Turn = turn });
            Manager.AddComponentData(target, tracer.Transform is not { } pose ? default : new PlanarPose
            {
                HasValue = true, Position = ToUnity(pose.Position), Rotation = pose.Rotation,
            });
        }

        protected override void Remove(ulong id)
        {
            _entities.TryGetValue(id, out var target);
            if (Get<GeoKey>(target).Entity == GeoEntity.Segment) _version++;
            _entities.Remove(id);
            Manager.DestroyEntity(target);
        }

        private void PutPositions(Entity target, N.Vector2? planar, N.Vector3? solid)
        {
            Put(target, planar, position => new PlanarPosition { Value = ToUnity(position) });
            Put(target, solid, position => new SolidPosition { Value = ToUnity(position) });
        }

        private void PutValues(Entity target, GeoList<(string Name, float Value)> values) => PutList(target, values,
            value => new ShaperValue { Name = GetNameNumber(value.Name), Value = value.Value });

        private void PutPieces(Entity target, bool isRoute)
        {
            if (!isRoute)
            {
                Manager.RemoveComponent<RoutePiece>(target);
                Manager.RemoveComponent<RoutePieceVersion>(target);
                return;
            }

            if (!Manager.HasBuffer<RoutePiece>(target)) Manager.AddBuffer<RoutePiece>(target);
            Manager.AddComponentData(target, new RoutePieceVersion());
        }

        private void Put<TValue, T>(Entity target, TValue? value, Func<TValue, T> convert)
            where TValue : struct where T : unmanaged, IComponentData
        {
            if (value.HasValue) Manager.AddComponentData(target, convert(value.Value));
            else Manager.RemoveComponent<T>(target);
        }

        private void PutList<TValue, T>(Entity target, GeoList<TValue>? values, Func<TValue, T> convert)
            where T : unmanaged, IBufferElementData
        {
            if (values.HasValue) PutList(target, values.Value, convert);
            else Manager.RemoveComponent<T>(target);
        }

        private void PutList<TValue, T>(Entity target, GeoList<TValue> values, Func<TValue, T> convert)
            where T : unmanaged, IBufferElementData
        {
            var buffer = Manager.HasBuffer<T>(target) ? Manager.GetBuffer<T>(target) : Manager.AddBuffer<T>(target);
            buffer.Clear();
            foreach (var value in values) buffer.Add(convert(value));
        }

        // Data of user Kinds --------------------
        /// <summary>
        /// Keeps the single values of a type in a component of the user that has the same fields.
        /// </summary>
        public void Map<TValue, TComponent>() where TValue : unmanaged where TComponent : unmanaged, IComponentData =>
            AddMap<TValue>(false, new ComponentMap<TValue, TComponent>());

        /// <summary>
        /// Keeps the buffers of a type in a buffer of the user whose elements have the same fields.
        /// </summary>
        public void MapBuffer<TValue, TElement>()
            where TValue : unmanaged where TElement : unmanaged, IBufferElementData =>
            AddMap<TValue>(true, new BufferMap<TValue, TElement>());

        private void AddMap<TValue>(bool isBuffer, ExtraMap map)
        {
            ThrowIfDisposed();
            if (_extras.Values.Any(each => each.Component == map.Component))
                throw new ArgumentException($"{map.Component} has other data already.");
            if (!_extras.TryAdd((typeof(TValue), isBuffer), map))
                throw new ArgumentException($"{typeof(TValue).Name} has a component already.");
        }

        public override bool CanHaveExtra<T>(bool isBuffer) => _extras.ContainsKey((typeof(T), isBuffer));

        public override bool HasExtra(ulong id) => !IsDisposed && _entities.TryGetValue(id, out var target)
            && _extras.Values.Any(map => Manager.HasComponent(target, map.Component));

        protected override bool TryReadExtra<T>(ulong id, bool isBuffer, out GeoList<T> values)
        {
            values = default;
            if (IsDisposed || !_entities.TryGetValue(id, out var target)
                || !_extras.TryGetValue((typeof(T), isBuffer), out var map)
                || !Manager.HasComponent(target, map.Component)) return false;

            values = ((ExtraMap<T>)map).Read(Manager, target);
            return true;
        }

        protected override void WriteExtra<T>(ulong id, bool isBuffer, GeoList<T> values) =>
            ((ExtraMap<T>)_extras[(typeof(T), isBuffer)]).Write(Manager, _entities[id], values);

        // Tracers --------------------
        protected override void Move(Span<TracerMove> moves)
        {
            if (!_tracers.TryMove(moves, _entities, _version, RefreshPieces,
                HasCheckedOut ? IsCheckedOut : null, out var missing))
                throw CreateNoTracerException(missing);
        }

        private void RefreshPieces(ulong route)
        {
            var target = _entities[route];
            var pieces = Manager.GetBuffer<RoutePiece>(target);
            pieces.Clear();
            foreach (var piece in TracerSpans.Create(this, route)) pieces.Add(new RoutePiece { Value = piece });
            Manager.SetComponentData(target, new RoutePieceVersion { Value = _version });
        }

        // Scans --------------------
        public override void CollectIds(GeoEntity entity, ICollection<ulong> ids, string kind = null)
        {
            ThrowIfDisposed();
            var number = 0;
            if (kind != null && !_nameNumbers.TryGetValue(kind, out number)) return;

            using var keys = _all.ToComponentDataArray<GeoKey>(Allocator.TempJob);
            foreach (var key in keys)
                if (key.Entity == entity && (kind == null || key.Kind == number)) ids.Add(key.Id);
        }

        public override void CollectReferrers(
            ISet<ulong> ids, GeoReferences references, ICollection<ulong> referrers)
        {
            ThrowIfDisposed();
            if (ids.Count == 0) return;

            using var targets = new NativeHashSet<ulong>(ids.Count, Allocator.TempJob);
            using var found = new NativeList<ulong>(Allocator.TempJob);
            foreach (var id in ids) targets.Add(id);
            Manager.CompleteAllTrackedJobs();
            new ReferrerScan(Manager, targets, references, found).Run(_all);
            foreach (var id in found) referrers.Add(id);
        }
    }
}
