using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniTraffic
{
    // Shapes all lanes of an Avenue along its Spine. An entry has the places of both ends, and the lane goes exactly
    // from Node to Node.
    internal class LaneShaper : IShaper<Vector2>, IEventSubject<int>, IDisposable
    {
        // Front
        public bool MovesEnds => false;
        public bool IsDisposed { get; private set; }
        public IEventHub<int> EventHub => _eventHub;

        // Internal
        private const string StartAlong = nameof(StartAlong);
        private const string StartSide = nameof(StartSide);
        private const string EndAlong = nameof(EndAlong);
        private const string EndSide = nameof(EndSide);
        private readonly Spine _spine;
        private readonly EventHub<int> _eventHub;


        // Content --------------------
        public LaneShaper(Spine spine)
        {
            _spine = spine;
            _eventHub = new EventHub<int>(this);
        }

        public static void Write(ShaperEntry<Vector2> entry, SpinePoint start, SpinePoint end)
        {
            Set(StartAlong, start.Along);
            Set(StartSide, start.Side);
            Set(EndAlong, end.Along);
            Set(EndSide, end.Side);

            void Set(string key, float value)
            {
                if (!entry.Values.TryGetValue(key, out var before) || before != value) entry.Values[key] = value;
            }
        }

        public bool TryShape(
            Vector2 from,
            Vector2 to,
            IReadOnlyDictionary<string, float> values,
            IReadOnlyList<Vector2> handles,
            ICollection<Vector2> positions)
        {
            if (IsDisposed || !_spine.IsFit) return false;
            if (!values.TryGetValue(StartAlong, out var startAlong) || !values.TryGetValue(StartSide, out var startSide)
                || !values.TryGetValue(EndAlong, out var endAlong) || !values.TryGetValue(EndSide, out var endSide))
                return false;
            // The places can still be those of a longer line.
            if (startAlong == endAlong || Math.Max(startAlong, endAlong) > _spine.Length) return false;

            var way = new LaneWay((startAlong, startSide), (endAlong, endSide), 0f);
            var found = new SpineFrame(_spine).GetPositions(way.GetPlaces().ToArray());
            if (startAlong > endAlong) Array.Reverse(found);
            (found[0], found[found.Length - 1]) = (from, to);
            foreach (var position in found) positions.Add(position);

            return true;
        }

        // The Spine has another shape.
        public void Update() => _eventHub.Update((int)GeoEvents.Shape);

        public void Dispose()
        {
            if (IsDisposed) return;

            IsDisposed = true;
            _eventHub.Dispose();
        }
    }
}
