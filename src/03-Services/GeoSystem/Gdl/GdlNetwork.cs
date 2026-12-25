using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.GeoSystem.Gdl
{
    // What an editor knows: what the names mean, what was dropped, and which points are attached to a line.
    internal class GdlNetwork<TPosition>
    {
        // Front --------------------
        // Null for a Creator that has factories of its own. Nobody writes a text there, so nothing gets a name.
        public GdlSpace<TPosition> Space { get; }
        public NetworkNodeFactory<TPosition> NodeFactory { get; }
        public NetworkSegmentFactory<TPosition> SegmentFactory { get; }

        // Control
        public Func<IEnumerable<object>> Selection { get; set; }
        public Func<IEnumerable<object>> Others { get; set; }

        // Internal
        private readonly Dictionary<string, IReadOnlyList<object>> _names = new();
        // For each kind of name that comes by itself, the first number that can be free.
        private readonly Dictionary<string, int> _numbers = new();
        // They are not disposed as long as they can come back.
        private readonly HashSet<object> _dropped = new();
        private readonly HashSet<object> _attached = new();


        // Content --------------------
        // Construction
        public GdlNetwork(
            GdlSpace<TPosition> space,
            NetworkNodeFactory<TPosition> nodeFactory,
            NetworkSegmentFactory<TPosition> segmentFactory) =>
            (Space, NodeFactory, SegmentFactory) = (space, nodeFactory, segmentFactory);

        // Things --------------------
        public bool IsGone(object thing) => thing is GdlHandle<TPosition> handle
            ? IsGone(handle.Line) || handle.Find() == null
            : thing is ILifecycleSubject { IsDisposed: true } || _dropped.Contains(thing);

        public void SetDropped(object thing, bool isDropped)
        {
            if (isDropped) _dropped.Add(thing);
            else _dropped.Remove(thing);
        }

        // Names --------------------
        public IEnumerable<string> Names => _names.Keys.Where(name => Find(name).Count > 0);

        // Leaves out what is gone.
        public IReadOnlyList<object> Find(string name) =>
            GetMeaning(name)?.Where(thing => !IsGone(thing)).ToArray() ?? Array.Empty<object>();

        // Null when the name was never given to anything.
        public IReadOnlyList<object> GetMeaning(string name) =>
            _names.TryGetValue(name, out var things) ? things : null;

        public void SetMeaning(string name, IReadOnlyList<object> things)
        {
            if (things != null)
            {
                _names[name] = things;
                return;
            }

            _names.Remove(name);
            _numbers.Clear();
        }

        // The name of a single thing, or null. A bundle that it belongs to does not count.
        public string GetName(object thing) =>
            _names.FirstOrDefault(each => each.Value.Count == 1 && Equals(each.Value[0], thing)).Key;

        public IEnumerable<string> FindNames(object thing) =>
            _names.Where(each => each.Value.Contains(thing)).Select(each => each.Key);

        // The lines that a name means, each in the direction in which it goes on from the one before. It is empty when
        // they do not follow each other.
        public IReadOnlyList<ISegmentView> FindWay(string name)
        {
            var things = Find(name);
            var lines = things.OfType<IReadOnlySegment<TPosition>>().ToArray();
            if (lines.Length == 0 || lines.Length < things.Count) return Array.Empty<ISegmentView>();

            return Walk(true) ?? Walk(false) ?? Array.Empty<ISegmentView>();

            ISegmentView[] Walk(bool isForward)
            {
                var way = new ISegmentView[lines.Length];
                way[0] = new SegmentView(lines[0], isForward);

                for (int i = 1; i < lines.Length; i++)
                {
                    var place = way[i - 1].IsForward ? lines[i - 1].To : lines[i - 1].From;
                    if (place == null || !lines[i].Nodes.Contains(place)) return null;
                    way[i] = new SegmentView(lines[i], lines[i].From == place);
                }

                return way;
            }
        }

        public string CreateName(object thing) => FindFreeNames(Space.GetKindName(thing).Substring(0, 1)).First();

        // Those that were never given to anything, with rising numbers behind a letter.
        public IEnumerable<string> FindFreeNames(string letter)
        {
            var number = _numbers.TryGetValue(letter, out var first) ? first : 1;
            while (_names.ContainsKey(letter + number)) number++;
            _numbers[letter] = number;

            for (; ; number++)
                if (!_names.ContainsKey(letter + number)) yield return letter + number;
        }

        // Attached points --------------------
        // The pin that holds a point on a line. A Hold has one of its own. Null for every other point.
        public static ISegmentPin GetPin(object point) =>
            point as ISegmentPin ?? (point as IHold)?.Anchor as ISegmentPin;

        public void AddAttached(object point) => _attached.Add(point);

        // A line does not know its own, so only those can be found that were made here, have a name, or that Others
        // tells of.
        public IEnumerable<INode<TPosition>> FindAttached()
        {
            _attached.RemoveWhere(point => point is ILifecycleSubject { IsDisposed: true });
            return _attached.Concat(_names.Values.SelectMany(things => things))
                .Concat(Others?.Invoke() ?? Array.Empty<object>()).OfType<INode<TPosition>>().Distinct()
                .Where(point => !IsGone(point) && GetPin(point) is { AnchorSegment: not null });
        }

        public INode<TPosition>[] FindAttached(object line) =>
            FindAttached().Where(point => ReferenceEquals(GetPin(point).AnchorSegment, line)).ToArray();
    }
}
