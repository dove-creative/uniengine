using System;
using BlackThunder.GeoSystem.RouteSystem;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// A point where a pin of GeoSystem is. Whoever moves the pin moves the point.
    /// </summary>
    public class PinnedPoint : Point, IDisposable
    {
        // Front
        /// <summary>
        /// Other segments can be connected to it. The line does not own it.
        /// </summary>
        public ISegmentPin Pin { get; }
        public override PointOrigin Origin => PointOrigin.Added;


        // Content
        internal PinnedPoint(Line line, ISegmentPin pin) : base(line)
        {
            const int places = (int)(RouteEvents.Location | RouteEvents.AnyConnection);

            Pin = pin;
            pin.EventHub.Connect(this)
                .OnUpdatedWhere(events => (events & places) != 0, line.Refresh).OnDisposing(Dispose);
        }

        internal override float GetDistance(LinePath path) => path.GetDistance(Pin);

        internal override void Release()
        {
            base.Release();
            Pin.EventHub.Disconnect(this);
        }

        /// <summary>
        /// Takes the point off its line. The pin stays where it is.
        /// </summary>
        public void Dispose()
        {
            if (!IsDisposed) Line.Remove(this);
        }
    }
}
