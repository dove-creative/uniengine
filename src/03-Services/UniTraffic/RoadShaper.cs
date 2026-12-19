using System.Collections.Generic;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.UniTraffic
{
    // The OffsetShaper that all lines of one road share. They hear of a change of the baseline one after another, and
    // the meshes wait until the last of them has followed.
    internal class RoadShaper : IShaper<Vector2>, IEventSubject<int>
    {
        // Front
        // The meshes that follow the lines, as soon as there are any.
        public Structure Structure { get; set; }
        public bool MovesEnds => _shaper.MovesEnds;

        // Property
        public bool IsDisposed { get; private set; }
        public IEventHub<int> EventHub => _eventHub;

        // Internal
        private readonly EventHub<int> _eventHub;
        private readonly OffsetShaper _shaper;


        // Content
        public RoadShaper(ISegment<Vector2, float> baseline)
        {
            _eventHub = new EventHub<int>(this);
            _shaper = new OffsetShaper(baseline);
            _shaper.EventHub.Connect(this).OnUpdated(Tell).OnDisposing(Dispose);
        }

        private void Tell(int events)
        {
            using (Structure?.Edit()) _eventHub.Update(events);
        }

        public bool TryShape(
            Vector2 from,
            Vector2 to,
            IReadOnlyDictionary<string, float> values,
            IReadOnlyList<Vector2> handles,
            ICollection<Vector2> positions) => _shaper.TryShape(from, to, values, handles, positions);

        public void Dispose()
        {
            if (IsDisposed) return;

            IsDisposed = true;
            _shaper.Dispose();
            _eventHub.Dispose();
        }
    }
}
