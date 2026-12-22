using System.Numerics;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.GeoSystem.Geometry.Solid
{
    /// <summary>
    /// A segment between two nodes in space. X of its rotation points along the way, and Y as near to Up as it can.
    /// </summary>
    public class Segment : Segment<Vector3, Quaternion>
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
            }
        }

        // Internal
        private readonly SegmentSpace _space;


        // Content
        public Segment(ShaperEntry<Vector3> shaperEntry = null) : this(null, null, shaperEntry) { }
        public Segment(INode<Vector3> from, INode<Vector3> to, ShaperEntry<Vector3> shaperEntry = null)
            : this(new SegmentSpace(), from, to, shaperEntry) { }
        private Segment(SegmentSpace space, INode<Vector3> from, INode<Vector3> to, ShaperEntry<Vector3> shaperEntry)
            : base(space, from, to, shaperEntry) => _space = space;

        public bool TryGetTransform(Location location, out Transform3D transform, float? epsilon = null)
        {
            var success = TryGetTransform(location, out var position, out var rotation, epsilon);
            transform = success ? new Transform3D(position, rotation) : default;
            return success;
        }
    }
}
