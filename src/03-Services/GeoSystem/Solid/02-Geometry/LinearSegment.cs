using System.Numerics;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.GeoSystem.Geometry.Solid
{
    /// <summary>
    /// A straight line between two nodes. X of its rotation points along the line, and Y as near to Up as it can.
    /// </summary>
    public class LinearSegment : LinearSegment<Vector3, Quaternion>
    {
        // Control
        public Vector3 Up
        {
            get => _space.Up;
            set
            {
                ThrowIfNotEditable();
                if (_space.Up == value) return;

                _space.Up = value;
                UpdateShape();
                OnUpdated((int)GeoEvents.Shape);
            }
        }

        // Internal
        private readonly SegmentSpace _space;


        // Content
        public LinearSegment() : this(new SegmentSpace()) { }
        private LinearSegment(SegmentSpace space) : base(space) => _space = space;
        public LinearSegment(INode<Vector3> from, INode<Vector3> to) : this()
        {
            try
            {
                if (from != null) ConnectNode(ConnectionSide.From, from);
                if (to != null) ConnectNode(ConnectionSide.To, to);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public bool TryGetTransform(Location location, out Transform3D transform, float? epsilon = null)
        {
            var success = TryGetTransform(location, out var position, out var rotation, epsilon);
            transform = success ? new Transform3D(position, rotation) : default;
            return success;
        }
    }
}
