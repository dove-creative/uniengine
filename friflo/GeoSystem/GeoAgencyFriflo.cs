using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Objects;
using Friflo.Engine.ECS;

namespace BlackThunder.GeoSystem.World.Friflo
{
    /// <summary>
    /// An ECS World on Friflo.Engine.ECS, for everything outside of Unity.
    /// </summary>
    public class GeoAgencyFriflo : GeoAgency
    {
        // Front
        public override int Count => _entities.Count;

        // Internal
        // Friflo gives the numbers of deleted entities to new ones, so the ids of the world are kept beside them.
        private readonly Dictionary<ulong, Entity> _entities = new();
        private readonly EntityStore _store = new();
        private GeoTracerNetwork _network;


        // Content --------------------
        // Construction
        public GeoAgencyFriflo() =>
            _network = new GeoTracerNetwork(id => _entities.TryGetValue(id, out var target) ? Read(target) : null);

        // Reading
        public override bool TryGetKind(ulong id, out GeoEntity entity, out string kind)
        {
            var exists = _entities.TryGetValue(id, out var target);
            (entity, kind) = exists ? (Get<GeoKey>(target).Entity, Get<GeoKey>(target).Kind) : default;
            return exists;
        }

        public override bool TryGet<T>(ulong id, out T data)
        {
            data = _entities.TryGetValue(id, out var target) ? Read(target) as T : null;
            return data != null;
        }

        private GeoData Read(Entity target)
        {
            var key = Get<GeoKey>(target);
            var (kind, planar, solid) = (
                key.Kind, Find<PlanarPosition>(target)?.Value, Find<SolidPosition>(target)?.Value);

            switch (key.Entity)
            {
                case GeoEntity.Node:
                    return new NodeData
                    {
                        Kind = kind,
                        Segments = Get<NodeLinks>(target).Segments,
                        PlanarPosition = planar,
                        SolidPosition = solid,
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
                        Epsilon = Find<SegmentEpsilon>(target)?.Value,
                        Hinges = Find<PlanarHinges>(target)?.Items,
                        Up = Find<SolidUp>(target)?.Value,
                        Views = Find<RouteViews>(target)?.Items,
                    };

                case GeoEntity.Handle:
                    return new HandleData { Kind = kind, PlanarPosition = planar, SolidPosition = solid };

                case GeoEntity.Shaper:
                    var inputs = Get<ShaperInputs>(target);
                    return new ShaperData { Kind = kind, References = inputs.References, Values = inputs.Values };

                case GeoEntity.ShaperEntry:
                    var entry = Get<EntryInputs>(target);
                    return new ShaperEntryData
                    {
                        Kind = kind,
                        Shaper = entry.Shaper,
                        Segment = entry.Segment,
                        Values = entry.Values,
                        Handles = entry.Handles,
                    };

                case GeoEntity.Path:
                    var steps = Get<PathSteps>(target);
                    return new PathData { Kind = kind, From = steps.From, Arrows = steps.Arrows };

                case GeoEntity.Tracer:
                    var (place, wheel) = (Get<TracerPlace>(target), Get<TracerWheel>(target));
                    return new TracerData
                    {
                        Kind = kind,
                        Route = place.Route,
                        Segment = place.Segment,
                        Location = place.Location,
                        LocationBasis = place.LocationBasis,
                        MoveFailureOption = wheel.MoveFailureOption,
                        ReservedRoutes = wheel.ReservedRoutes,
                        Transform = Find<PlanarPose>(target)?.Value,
                    };

                default:
                    return Get<GroupMembers>(target).Value;
            }
        }

        public override bool HasExtra(ulong id) =>
            _entities.TryGetValue(id, out var target) && Find<ExtraData>(target) != null;

        protected override bool TryReadExtra<T>(ulong id, bool isBuffer, out GeoList<T> values)
        {
            values = default;
            if (!_entities.TryGetValue(id, out var target) || Find<ExtraData>(target) is not { } extra) return false;
            if (!extra.Items.TryGetValue((typeof(T), isBuffer), out var items)) return false;

            values = (T[])items;
            return true;
        }

        private T Get<T>(Entity target) where T : struct, IComponent => target.GetComponent<T>();

        private T? Find<T>(Entity target) where T : struct, IComponent =>
            target.TryGetComponent<T>(out var component) ? component : null;

        // Writing
        protected override void Write(ulong id, GeoData data, bool isNew)
        {
            var key = new GeoKey { Id = id, Entity = data.Entity, Kind = data.Kind };
            if (isNew) _entities.Add(id, _store.CreateEntity(key));
            var target = _entities[id];
            target.AddComponent(key);
            if (data is NodeData or SegmentData) _network.Clear();

            switch (data)
            {
                case NodeData node:
                    target.AddComponent(new NodeLinks { Segments = node.Segments });
                    Put(target, node.PlanarPosition, planar => new PlanarPosition { Value = planar });
                    Put(target, node.SolidPosition, solid => new SolidPosition { Value = solid });
                    Put(target, node.Pin, pin => new HoldPin { Value = pin });
                    break;

                case SegmentData segment:
                    target.AddComponent(new SegmentEnds
                    {
                        From = segment.From,
                        To = segment.To,
                        Length = segment.Length,
                        TraversalOptions = segment.TraversalOptions,
                    });
                    Put(target, segment.Epsilon, epsilon => new SegmentEpsilon { Value = epsilon });
                    Put(target, segment.Hinges, hinges => new PlanarHinges { Items = hinges });
                    Put(target, segment.Up, up => new SolidUp { Value = up });
                    Put(target, segment.Views, views => new RouteViews { Items = views });
                    break;

                case HandleData handle:
                    Put(target, handle.PlanarPosition, flat => new PlanarPosition { Value = flat });
                    Put(target, handle.SolidPosition, deep => new SolidPosition { Value = deep });
                    break;

                case ShaperData shaper:
                    target.AddComponent(new ShaperInputs { References = shaper.References, Values = shaper.Values });
                    break;

                case ShaperEntryData entry:
                    target.AddComponent(new EntryInputs
                    {
                        Shaper = entry.Shaper,
                        Segment = entry.Segment,
                        Values = entry.Values,
                        Handles = entry.Handles,
                    });
                    break;

                case PathData path:
                    target.AddComponent(new PathSteps { From = path.From, Arrows = path.Arrows });
                    break;

                case TracerData tracer:
                    target.AddComponent(new TracerPlace
                    {
                        Route = tracer.Route,
                        Segment = tracer.Segment,
                        Location = tracer.Location,
                        LocationBasis = tracer.LocationBasis,
                    });
                    target.AddComponent(new TracerWheel
                    {
                        MoveFailureOption = tracer.MoveFailureOption,
                        ReservedRoutes = tracer.ReservedRoutes,
                    });
                    Put(target, tracer.Transform, pose => new PlanarPose { Value = pose });
                    break;

                case GroupData group:
                    target.AddComponent(new GroupMembers { Value = group });
                    break;

                default:
                    throw new NotSupportedException($"{data.GetType().Name} is no data of an entity.");
            }
        }

        protected override void Remove(ulong id)
        {
            _entities.Remove(id, out var target);
            if (Get<GeoKey>(target).Entity is GeoEntity.Node or GeoEntity.Segment) _network.Clear();
            target.DeleteEntity();
        }

        protected override void WriteExtra<T>(ulong id, bool isBuffer, GeoList<T> values)
        {
            var target = _entities[id];
            var items = Find<ExtraData>(target)?.Items ?? new Dictionary<(Type, bool), Array>();
            items[(typeof(T), isBuffer)] = values.ToArray();
            target.AddComponent(new ExtraData { Items = items });
        }

        private void Put<TValue, T>(Entity target, TValue? value, Func<TValue, T> create)
            where TValue : struct where T : struct, IComponent
        {
            if (value.HasValue) target.AddComponent(create(value.Value));
            else target.RemoveComponent<T>();
        }

        // Tracers
        protected override void Move(Span<TracerMove> moves)
        {
            foreach (var move in moves)
                if (!TryGetKind(move.Tracer, out var entity, out _) || entity != GeoEntity.Tracer)
                    throw CreateNoTracerException(move.Tracer);

            foreach (ref var move in moves)
            {
                var canMove = !IsCheckedOut(move.Tracer);
                (move.HasMoved, move.Remaining) = (canMove, move.Distance);
                if (canMove) Move(_entities[move.Tracer], ref move);
            }
        }

        private void Move(Entity target, ref TracerMove move)
        {
            ref var place = ref target.GetComponent<TracerPlace>();
            ref var wheel = ref target.GetComponent<TracerWheel>();
            var motion = new TracerMotion(place.Route, place.Segment, place.Location, place.LocationBasis)
            {
                MoveFailureOption = wheel.MoveFailureOption,
            };
            var hadPose = target.TryGetComponent<PlanarPose>(out var pose);
            if (hadPose) motion.SetPose(pose.Value.Position, pose.Value.Rotation);

            move.HasMoved = motion.Move(
                ref _network, move.Distance, wheel.ReservedRoutes.AsSpan(), out var remaining);
            move.Remaining = remaining;
            (place.Route, place.Segment, place.Location, place.LocationBasis) = (
                motion.Route, motion.Segment, motion.Location, motion.LocationBasis);
            if (motion.UsedReservations > 0)
                wheel.ReservedRoutes = wheel.ReservedRoutes.AsSpan()[motion.UsedReservations..].ToArray();
            if (!motion.HasPose) return;

            // A component that is new moves the entity to other memory, so the references above end here.
            pose.Value = new Transform2D(motion.Position, motion.Rotation);
            if (hadPose) target.GetComponent<PlanarPose>() = pose;
            else target.AddComponent(pose);
        }

        // Scans
        public override void CollectIds(GeoEntity entity, ICollection<ulong> ids, string kind = null)
        {
            foreach (var (keys, _) in _store.Query<GeoKey>().Chunks)
                foreach (var key in keys.Span)
                    if (key.Entity == entity && (kind == null || key.Kind == kind)) ids.Add(key.Id);
        }

        public override void CollectReferrers(
            ISet<ulong> ids, GeoReferences references, ICollection<ulong> referrers)
        {
            if (ids.Count == 0) return;

            Scan<SegmentEnds>(GeoReferences.SegmentEnds, (in SegmentEnds ends) =>
                ids.Contains(ends.From) || ids.Contains(ends.To));
            Scan<HoldPin>(GeoReferences.Pins, (in HoldPin pin) =>
                ids.Contains(pin.Value.Node) || ids.Contains(pin.Value.Segment));
            Scan<RouteViews>(GeoReferences.Views, (in RouteViews views) =>
            {
                foreach (var view in views.Items.AsSpan())
                    if (ids.Contains(view.Source)) return true;
                return false;
            });
            Scan<ShaperInputs>(GeoReferences.ShaperReferences, (in ShaperInputs inputs) =>
            {
                foreach (var reference in inputs.References.AsSpan())
                    if (ids.Contains(reference.Id)) return true;
                return false;
            });
            Scan<EntryInputs>(GeoReferences.Entries, (in EntryInputs entry) =>
                ((references & GeoReferences.EntryShapers) != 0 && ids.Contains(entry.Shaper))
                || ((references & GeoReferences.EntrySegments) != 0 && ids.Contains(entry.Segment))
                || ((references & GeoReferences.EntryHandles) != 0 && HasAny(entry.Handles)));
            Scan<PathSteps>(GeoReferences.Paths, (in PathSteps steps) =>
                ids.Contains(steps.From) || HasAny(steps.Arrows));
            Scan<TracerPlace>(GeoReferences.Tracers, (in TracerPlace place) =>
                ids.Contains(place.Route) || ids.Contains(place.Segment));
            Scan<GroupMembers>(GeoReferences.Groups, (in GroupMembers group) =>
                group.Value.Lists.Any(list => list.Any(member => ids.Contains(member.Id))));

            void Scan<T>(GeoReferences reference, Match<T> match) where T : struct, IComponent
            {
                if ((references & reference) == 0) return;

                foreach (var (keys, components, _) in _store.Query<GeoKey, T>().Chunks)
                {
                    var candidates = components.Span;
                    for (int i = 0; i < candidates.Length; i++)
                        if (match(candidates[i])) referrers.Add(keys.Span[i].Id);
                }
            }

            bool HasAny(GeoList<ulong> items)
            {
                foreach (var id in items.AsSpan())
                    if (ids.Contains(id)) return true;
                return false;
            }
        }

        private delegate bool Match<T>(in T component);
    }
}
