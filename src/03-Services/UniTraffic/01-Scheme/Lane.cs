using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// The way of vehicles from one Node to another. Lanes go on into each other where they have a Node in common.
    /// Each lane belongs to an Avenue, which gives it its shape, or to a Junction.
    /// </summary>
    public class Lane
    {
        // Front --------------------
        /// <summary>
        /// Where the vehicles come in.
        /// </summary>
        public Node Start => (Node)Path.From;
        /// <summary>
        /// Where the vehicles leave.
        /// </summary>
        public Node End => (Node)Path.To;
        public float Width { get; }
        /// <summary>
        /// The middle of the lane on the ground, which goes from Start to End. It has no shape as long as the line of
        /// its Avenue is too short.
        /// </summary>
        public Segment Path => _path;

        // Owner
        /// <summary>
        /// Null for a lane of a Junction.
        /// </summary>
        public Avenue Avenue { get; }
        /// <summary>
        /// Null for a lane of an Avenue.
        /// </summary>
        public Junction Junction { get; }

        // Connections
        /// <summary>
        /// The lanes that start where this one ends.
        /// </summary>
        public IReadOnlyList<Lane> Next =>
            IsRemoved ? Array.Empty<Lane>() : FindAt(End).Where(lane => lane.Start == End).ToArray();
        /// <summary>
        /// The lanes that end where this one starts.
        /// </summary>
        public IReadOnlyList<Lane> Previous =>
            IsRemoved ? Array.Empty<Lane>() : FindAt(Start).Where(lane => lane.End == Start).ToArray();

        // Internal
        internal bool IsRemoved => _path.IsDisposed;
        private readonly LanePath _path;
        private bool _isMoving;

        private class LanePath : Segment
        {
            public Lane Lane { get; }


            public LanePath(Lane lane, Node start, Node end, ShaperEntry<Vector2> entry) : base(start, end, entry) =>
                Lane = lane;
        }


        // Content
        internal Lane(Avenue avenue, Node start, Node end, float width, ShaperEntry<Vector2> entry) :
            this(start, end, width, entry) => Avenue = avenue;
        internal Lane(Junction junction, Node start, Node end, float width, ShaperEntry<Vector2> entry) :
            this(start, end, width, entry) => Junction = junction;
        private Lane(Node start, Node end, float width, ShaperEntry<Vector2> entry)
        {
            (Width, _path) = (width, new LanePath(this, start, end, entry));
            _path.EventHub.Connect(this).OnUpdated(Follow).OnDisposing(Leave);
        }

        internal static IEnumerable<Lane> FindAt(Node node) => node == null
            ? Array.Empty<Lane>()
            : node.Segments.OfType<LanePath>().Select(path => path.Lane);

        // From now on it ends somewhere else.
        internal void EndAt(Node node) => Exchange(ConnectionSide.To, node);

        // From now on it starts or ends at another Node.
        internal void Exchange(ConnectionSide side, Node node)
        {
            _isMoving = true;
            _path.DisconnectNode(side);
            _path.ConnectNode(side, node);
            _isMoving = false;
        }

        // Without one of its Nodes there is no lane.
        private void Follow()
        {
            if (!_isMoving && (Start == null || End == null)) Leave();
        }

        // Lifetime
        private void Leave()
        {
            if (Avenue != null) Avenue.Drop(this);
            else Junction.Drop(this);
        }

        internal void Dispose()
        {
            _path.EventHub.Disconnect(this);
            _path.Dispose();
        }
    }
}
