using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// An ECS World that keeps its entities as plain objects and needs no other library.
    /// </summary>
    public class GeoAgencyBasic : GeoAgency
    {
        // Front
        public override int Count => _entities.Count;

        // Internal
        private protected IReadOnlyDictionary<ulong, GeoData> All => _entities;
        private readonly Dictionary<ulong, GeoData> _entities = new();
        private readonly Dictionary<ulong, Dictionary<(Type Type, bool IsBuffer), object>> _extras = new();
        private GeoTracerNetwork _network;


        // Content --------------------
        // Construction
        public GeoAgencyBasic() =>
            _network = new GeoTracerNetwork(id => _entities.TryGetValue(id, out var data) ? data : null);

        // Entities
        public override bool TryGetKind(ulong id, out GeoEntity entity, out string kind)
        {
            var exists = _entities.TryGetValue(id, out var data);
            (entity, kind) = exists ? (data.Entity, data.Kind) : default;
            return exists;
        }

        public override bool TryGet<T>(ulong id, out T data)
        {
            data = _entities.TryGetValue(id, out var found) ? found as T : null;
            return data != null;
        }

        protected override void Write(ulong id, GeoData data, bool isNew)
        {
            _entities[id] = data;
            if (data is NodeData or SegmentData) _network.Clear();
        }

        protected override void Remove(ulong id)
        {
            _entities.Remove(id, out var data);
            _extras.Remove(id);
            if (data is NodeData or SegmentData) _network.Clear();
        }

        // Data of user Kinds
        public override bool HasExtra(ulong id) => _extras.ContainsKey(id);

        protected override bool TryReadExtra<T>(ulong id, bool isBuffer, out GeoList<T> values)
        {
            values = default;
            if (!_extras.TryGetValue(id, out var extras)) return false;
            if (!extras.TryGetValue((typeof(T), isBuffer), out var found)) return false;

            values = (GeoList<T>)found;
            return true;
        }

        protected override void WriteExtra<T>(ulong id, bool isBuffer, GeoList<T> values)
        {
            if (!_extras.TryGetValue(id, out var extras)) _extras.Add(id, extras = new());
            extras[(typeof(T), isBuffer)] = values;
        }

        // Scans
        public override void CollectIds(GeoEntity entity, ICollection<ulong> ids, string kind = null)
        {
            foreach (var (id, data) in _entities)
                if (data.Entity == entity && (kind == null || data.Kind == kind)) ids.Add(id);
        }

        public override void CollectReferrers(
            ISet<ulong> ids, GeoReferences references, ICollection<ulong> referrers)
        {
            if (ids.Count == 0) return;

            foreach (var (id, data) in _entities)
                if (IsReferrer(data)) referrers.Add(id);

            bool IsReferrer(GeoData data) =>
                data switch
                {
                    NodeData { Pin: { } pin } =>
                        Asks(GeoReferences.Pins) && (ids.Contains(pin.Node) || ids.Contains(pin.Segment)),
                    SegmentData segment =>
                        (Asks(GeoReferences.SegmentEnds) && (ids.Contains(segment.From) || ids.Contains(segment.To)))
                        || (Asks(GeoReferences.Views) && segment.Views is { } views && HasSource(views)),
                    ShaperData shaper => Asks(GeoReferences.ShaperReferences) && HasReference(shaper.References),
                    ShaperEntryData entry =>
                        (Asks(GeoReferences.EntryShapers) && ids.Contains(entry.Shaper))
                        || (Asks(GeoReferences.EntrySegments) && ids.Contains(entry.Segment))
                        || (Asks(GeoReferences.EntryHandles) && HasAny(entry.Handles)),
                    PathData path => Asks(GeoReferences.Paths) && (ids.Contains(path.From) || HasAny(path.Arrows)),
                    TracerData tracer =>
                        Asks(GeoReferences.Tracers) && (ids.Contains(tracer.Route) || ids.Contains(tracer.Segment)),
                    GroupData group => Asks(GeoReferences.Groups) && group.Lists.Any(HasMember),
                    _ => false,
                };

            bool Asks(GeoReferences reference) => (references & reference) != 0;

            bool HasAny(GeoList<ulong> items)
            {
                foreach (var id in items.AsSpan())
                    if (ids.Contains(id)) return true;
                return false;
            }

            bool HasSource(GeoList<ViewData> views)
            {
                foreach (var view in views.AsSpan())
                    if (ids.Contains(view.Source)) return true;
                return false;
            }

            bool HasReference(GeoList<(string Name, ulong Id)> items)
            {
                foreach (var item in items.AsSpan())
                    if (ids.Contains(item.Id)) return true;
                return false;
            }

            bool HasMember(GeoList<(ulong Id, int Index)> members)
            {
                foreach (var member in members.AsSpan())
                    if (ids.Contains(member.Id)) return true;
                return false;
            }
        }

        // Tracers
        protected override void Move(Span<TracerMove> moves)
        {
            foreach (var move in moves)
                if (!TryGet<TracerData>(move.Tracer, out _)) throw CreateNoTracerException(move.Tracer);

            foreach (ref var move in moves)
            {
                var canMove = !IsCheckedOut(move.Tracer);
                (move.HasMoved, move.Remaining) = (canMove, move.Distance);
                if (canMove) _entities[move.Tracer] = Move((TracerData)_entities[move.Tracer], ref move);
            }
        }

        private TracerData Move(TracerData tracer, ref TracerMove move)
        {
            var motion = new TracerMotion(tracer.Route, tracer.Segment, tracer.Location, tracer.LocationBasis)
            {
                MoveFailureOption = tracer.MoveFailureOption,
            };

            if (tracer.Transform is { } pose) motion.SetPose(pose.Position, pose.Rotation);
            move.HasMoved = motion.Move(
                ref _network, move.Distance, tracer.ReservedRoutes.AsSpan(), out var remaining);
            move.Remaining = remaining;

            return tracer with
            {
                Route = motion.Route,
                Segment = motion.Segment,
                Location = motion.Location,
                LocationBasis = motion.LocationBasis,
                ReservedRoutes = motion.UsedReservations == 0
                    ? tracer.ReservedRoutes : tracer.ReservedRoutes.AsSpan()[motion.UsedReservations..].ToArray(),
                Transform = motion.HasPose ? new Transform2D(motion.Position, motion.Rotation) : tracer.Transform,
            };
        }
    }
}
