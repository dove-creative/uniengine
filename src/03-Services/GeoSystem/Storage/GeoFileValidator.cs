using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.World;

namespace BlackThunder.GeoSystem.Storage
{
    /// <summary>
    /// Checks that the entities of a file fit together. What an ECS World can have, it lets pass, even when it is of
    /// no use, such as a Route over a Segment that lost an end.
    /// </summary>
    internal class GeoFileValidator
    {
        // Internal --------------------
        private readonly GeoSaveSystem _system;
        private readonly GeoFile _file;
        private readonly Dictionary<ulong, ulong> _entries = new();

        // The names that the Shapers of GeoSystem have
        private static readonly Dictionary<string, (string[] References, string[] Values)> ShaperInputs = new()
        {
            [GeoKinds.QuadraticBezier] = (Array.Empty<string>(), Array.Empty<string>()),
            [GeoKinds.CubicBezier] = (Array.Empty<string>(), Array.Empty<string>()),
            [GeoKinds.Offset] = (new[] { "Source" }, Array.Empty<string>()),
            [GeoKinds.Join] = (new[] { "Source", "Target" }, new[] { "SourceSide", "TargetSide" }),
        };


        // Content --------------------
        // Construction
        public GeoFileValidator(GeoSaveSystem system, GeoFile file) => (_system, _file) = (system, file);

        public void Validate()
        {
            if (Find(_file.Group) is not GroupData) throw new JsonException($"There is no group {_file.Group}.");

            foreach (var (id, data) in _file.Entities.Entities)
                if (data is ShaperEntryData input && !_entries.TryAdd(input.Segment, id))
                    throw Broken(id, "is a second entry for its Segment");
            foreach (var (id, data) in _file.Entities.Entities)
            {
                switch (data)
                {
                    case NodeData node: Validate(id, node); break;
                    case SegmentData segment: Validate(id, segment); break;
                    case ShaperData shaper: Validate(id, shaper); break;
                    case ShaperEntryData entry: Validate(id, entry); break;
                    case PathData path: Validate(id, path); break;
                    case TracerData tracer: Validate(id, tracer); break;
                    case GroupData group: Validate(id, group); break;
                }

                ValidateOwnReferences(id, data);
            }

            ValidateOrder();
        }

        // Nodes and Segments --------------------
        private void Validate(ulong id, NodeData node)
        {
            if (node.Segments.Distinct().Count() != node.Segments.Count) throw Broken(id, "has a Segment twice");
            foreach (var each in node.Segments)
            {
                var segment = Get<SegmentData>(id, each);
                if (segment.Views != null || (segment.From != id && segment.To != id))
                    throw Broken(id, $"has the Segment {each}, which does not end there");
            }

            if (node.Pin is not { } pin) return;
            if (pin.Node != 0) ValidateDimension(id, node.Kind, Get<NodeData>(id, pin.Node));
            if (pin.Segment != 0) ValidateDimension(id, node.Kind, Get<SegmentData>(id, pin.Segment));
        }

        private void Validate(ulong id, SegmentData segment)
        {
            if (segment.Length < 0f) throw Broken(id, "has a negative Length");
            if ((segment.TraversalOptions & ~TraversalOptions.Both) != 0)
                throw Broken(id, "has unknown TraversalOptions");
            if (segment.CostPerUnit < 0f) throw Broken(id, "has a negative CostPerUnit");
            if (segment.Epsilon < 0f) throw Broken(id, "has a negative Epsilon");
            if (segment.Up == Vector3.Zero) throw Broken(id, "has an Up without a direction");
            if (segment.Hinges is { } hinges && !AreInOrder(hinges.Select(hinge => hinge.Distance)))
                throw Broken(id, "has Hinges out of order");
            if (segment.Kind == GeoKinds.PlanarSegment && segment.Hinges.HasValue != _entries.ContainsKey(id))
                throw Broken(id, segment.Hinges.HasValue
                    ? "has Hinges without an entry of a Shaper" : "has an entry of a Shaper without Hinges");

            ValidateEnd(id, segment, segment.From);
            ValidateEnd(id, segment, segment.To);
            if (segment.Views is { } views) ValidateViews(id, segment, views);
            else if (segment.From != 0 && segment.From == segment.To)
                throw Broken(id, "has the same Node at both ends");
        }

        private bool AreInOrder(IEnumerable<float> distances)
        {
            var previous = 0f;
            foreach (var (distance, index) in distances.Select((distance, index) => (distance, index)))
            {
                if (index == 0 ? distance != 0f : distance < previous) return false;
                previous = distance;
            }

            return true;
        }

        private void ValidateEnd(ulong id, SegmentData segment, ulong end)
        {
            if (end == 0) return;

            var node = Get<NodeData>(id, end);
            ValidateDimension(id, segment.Kind, node);
            if (segment.Views == null && !node.Segments.Contains(id))
                throw Broken(id, $"ends at the Node {end}, which does not have it");
        }

        private void ValidateViews(ulong id, SegmentData route, GeoList<ViewData> views)
        {
            foreach (var view in views) ValidateDimension(id, route.Kind, Get<SegmentData>(id, view.Source));
            if (views.Count == 0) return;

            var (first, last) = (views[0], views[views.Count - 1]);
            if (route.From != GetEnd(first, first.IsForward) || route.To != GetEnd(last, !last.IsForward))
                throw Broken(id, "does not end where its Views do");
        }

        // A clip ends at no Node.
        private ulong GetEnd(ViewData view, bool isFrom)
        {
            var source = (SegmentData)Find(view.Source);
            return view.IsClip ? 0 : isFrom ? source.From : source.To;
        }

        // Shapes --------------------
        private void Validate(ulong id, ShaperData shaper)
        {
            foreach (var (_, reference) in shaper.References) Get<GeoData>(id, reference);
            if (!ShaperInputs.TryGetValue(shaper.Kind, out var inputs)) return;

            if (!shaper.References.Select(each => each.Name).SequenceEqual(inputs.References)
                || !shaper.Values.Select(each => each.Name).SequenceEqual(inputs.Values))
                throw Broken(id, "does not have the inputs of its Kind");
            foreach (var (_, reference) in shaper.References)
                ValidateDimension(id, GeoKinds.PlanarSegment, Get<SegmentData>(id, reference));
            // Both values of a Join are sides.
            if (shaper.Values.Any(each => each.Value != 0f && each.Value != 1f))
                throw Broken(id, "has an unknown side");
        }

        private void Validate(ulong id, ShaperEntryData entry)
        {
            Get<ShaperData>(id, entry.Shaper);
            var segment = Get<SegmentData>(id, entry.Segment);
            if (_system.TryGetFormat(segment.Kind, out var format) && format.IsBuiltIn
                && segment.Kind != GeoKinds.PlanarSegment)
                throw Broken(id, $"is for a {segment.Kind}, which has no Shaper");
            foreach (var handle in entry.Handles) ValidateDimension(id, segment.Kind, Get<HandleData>(id, handle));
        }

        // Paths, Tracers and groups --------------------
        private void Validate(ulong id, PathData path)
        {
            Get<NodeData>(id, path.From);
            foreach (var each in path.Arrows) Get<SegmentData>(id, each);
            if (!path.IsContinuous(Find)) throw Broken(id, "leads on into nothing");
        }

        private void Validate(ulong id, TracerData tracer)
        {
            var values = _file.Values[id];
            var (isTracking, isRolling) = (tracer.Route != 0, tracer.Segment != 0);
            if (isTracking && isRolling) throw Broken(id, "is on a Route and on a Segment");
            if (values.ContainsKey(nameof(TracerData.Location)) != (isTracking || isRolling)
                || values.ContainsKey(nameof(TracerData.LocationBasis)) != isTracking)
                throw Broken(id, "does not have exactly the values of its place");

            if (!isTracking && !isRolling) return;
            var track = Get<SegmentData>(id, isTracking ? tracer.Route : tracer.Segment);
            if (track.Views.HasValue != isTracking) throw Broken(id, "is on a track of another sort");
            ValidateDimension(id, tracer.Kind, track);
        }

        private void Validate(ulong id, GroupData group)
        {
            foreach (var list in group.Lists)
            {
                if (list.Any(member => member.Index < 0)) throw Broken(id, "has a member with a negative index");
                if (list.Select(member => member.Id).Distinct().Count() != list.Count)
                    throw Broken(id, "has a member twice");
            }

            Check<NodeData>(group.Nodes, node => node.Pin == null);
            Check<NodeData>(group.Holds, node => node.Pin != null);
            Check<SegmentData>(group.Segments, segment => segment.Views == null);
            Check<SegmentData>(group.Routes, segment => segment.Views != null);
            Check<HandleData>(group.Handles, _ => true);
            Check<ShaperData>(group.Shapers, _ => true);
            Check<PathData>(group.Paths, _ => true);
            Check<TracerData>(group.Tracers, _ => true);
            Check<GroupData>(group.ChildGroups, _ => true);

            void Check<T>(GeoList<(ulong Id, int Index)> members, Func<T, bool> fits) where T : GeoData
            {
                foreach (var (member, _) in members)
                    if (!fits(Get<T>(id, member))) throw Broken(id, $"has the entity {member} in the wrong list");
            }
        }

        // Order --------------------
        /// <summary>
        /// Checks that nothing is made from itself, on whatever way. What user Kinds point to may go around.
        /// </summary>
        private void ValidateOrder()
        {
            var isDone = new Dictionary<ulong, bool>();
            var open = new Stack<ulong>();
            foreach (var (start, _) in _file.Entities.Entities)
            {
                open.Push(start);
                while (open.Count > 0)
                {
                    var id = open.Peek();
                    if (!isDone.TryAdd(id, false))
                    {
                        isDone[id] = true;
                        open.Pop();
                        continue;
                    }

                    foreach (var source in GetSources(id).Where(source => source != 0))
                    {
                        if (!isDone.TryGetValue(source, out var isSourceDone)) open.Push(source);
                        else if (!isSourceDone) throw Broken(source, "is made from itself");
                    }
                }
            }
        }

        private IEnumerable<ulong> GetSources(ulong id)
        {
            var data = Find(id);
            if (data is GroupData group) return group.ChildGroups.Select(child => child.Id);

            return _entries.TryGetValue(id, out var entry) ? data.Sources.Append(entry) : data.Sources;
        }

        // References --------------------
        private void ValidateOwnReferences(ulong id, GeoData data)
        {
            var references = new List<ulong>();
            _system.TryGetFormat(data.Kind, out var format);
            foreach (var serializer in format.Own) serializer.CollectReferences(_file.Entities, id, references);
            foreach (var reference in references)
                if (reference != 0) Get<GeoData>(id, reference);
        }

        private GeoData Find(ulong id) => _file.Entities.TryGet<GeoData>(id, out var data) ? data : null;

        private T Get<T>(ulong id, ulong reference) where T : GeoData => Find(reference) as T
            ?? throw Broken(id, $"points to the entity {reference}, which is no {typeof(T).Name} of the file");

        // Kinds of the user can have either dimension.
        private void ValidateDimension(ulong id, string kind, GeoData other)
        {
            if (!IsBuiltIn(kind) || !IsBuiltIn(other.Kind) || GetDimension(kind) == GetDimension(other.Kind)) return;
            throw Broken(id, $"points to a {other.Kind}, which is of another dimension");

            bool IsBuiltIn(string each) => _system.TryGetFormat(each, out var format) && format.IsBuiltIn;
            string GetDimension(string each) => each.Contains('.') ? each[..each.IndexOf('.')] : "";
        }

        private JsonException Broken(ulong id, string reason) => new($"The entity {id} {reason}.");
    }
}
