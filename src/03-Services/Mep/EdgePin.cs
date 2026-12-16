using System;
using System.Numerics;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.Mep
{
    // Holds a place on an Edge and knows nothing else of the mesh. When the Edge is split or merged,
    // the pin goes on with the Edge that has its place.
    public class EdgePin : IEventSubject<MeshChange>
    {
        // Front
        public Edge Edge { get; private set; }
        /// <summary>
        /// The place between From, which is 0, and To, which is 1.
        /// </summary>
        public float Rate { get; private set; }
        /// <summary>
        /// X runs along the Edge and Z points the way the surface faces there.
        /// </summary>
        public Transform3D Transform { get; private set; } = Transform3D.Identity;

        // Property
        public bool IsDisposed => _eventHub.IsDisposed;
        public IEventHub<MeshChange> EventHub => _eventHub;

        // Internal
        private readonly EventHub<MeshChange> _eventHub;
        // The ends Rate refers to. A Split or Merge changes those of the Edge before the pin hears of it.
        private Vertex _from;
        private Vertex _to;


        // Content
        public EdgePin(Edge edge, float rate = 0.5f)
        {
            if (edge == null) throw new ArgumentNullException(nameof(edge));
            if (!(rate >= 0f && rate <= 1f)) throw new ArgumentOutOfRangeException(nameof(rate));
            edge.ThrowIfDisposed();

            _eventHub = new EventHub<MeshChange>(this);
            Rate = rate;
            Attach(edge);
            Transform = GetTransform();
        }

        private void Attach(Edge edge)
        {
            if (Edge != edge)
            {
                Edge?.EventHub.Disconnect(this);
                Edge = edge;
                edge.EventHub.Connect(this).OnUpdated(Follow).OnDisposing(Dispose);
            }

            (_from, _to) = (edge.From, edge.To);
        }

        private void Follow(MeshChange change)
        {
            if (change.Type == MeshEvents.Shape) (_from, _to) = (Edge.From, Edge.To);
            else Reattach((Edge)change.Other);

            var transform = GetTransform();
            if (transform.Is(Transform)) return;

            Transform = transform;
            _eventHub.Update(new MeshChange(MeshEvents.Shape));
        }

        // Stays where it is when both Edges have its place, such as on the side of a gap that keeps the Edge.
        private void Reattach(Edge other)
        {
            var position = Vector3.Lerp(_from.Position, _to.Position, Rate);
            var isOther = Edge.IsDisposed || (!other.IsDisposed && GetDistance(other) < GetDistance(Edge));

            Attach(isOther ? other : Edge);
            Rate = Edge.GetRate(position);

            float GetDistance(Edge edge) => Vector3.Distance(
                position, Vector3.Lerp(edge.From.Position, edge.To.Position, edge.GetRate(position)));
        }

        private Transform3D GetTransform()
        {
            var (start, end) = (Edge.From.Position, Edge.To.Position);
            var position = Vector3.Lerp(start, end, Rate);
            if (start == end) return new Transform3D(position, Transform.Rotation);

            // An Edge whose Faces face opposite ways has no direction of its own, so the last one is kept.
            var along = Vector3.Normalize(end - start);
            var outward = Edge.Normal - along * Vector3.Dot(Edge.Normal, along);
            if (outward.LengthSquared() < 1e-12f) return new Transform3D(position, Transform.Rotation);

            outward = Vector3.Normalize(outward);
            var up = Vector3.Cross(outward, along);
            var rotation = Quaternion.CreateFromRotationMatrix(new Matrix4x4(
                along.X, along.Y, along.Z, 0f,
                up.X, up.Y, up.Z, 0f,
                outward.X, outward.Y, outward.Z, 0f,
                0f, 0f, 0f, 1f));

            return new Transform3D(position, rotation);
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            Edge.EventHub.Disconnect(this);
            _eventHub.Dispose();
        }
    }
}
