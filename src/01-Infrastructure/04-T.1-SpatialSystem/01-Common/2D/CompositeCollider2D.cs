using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    // Several shapes that act as one collider: they share its subject, settings and callbacks, others touch and hit it
    // once, and nothing catches on the seams between them. The shapes may overlap or lie apart.
    public class CompositeCollider2D : ColliderHandle2D
    {
        // Front
        // Setting them replaces the whole shape at once. Without any parts the collider touches nothing.
        public IReadOnlyList<CompositePart2D> Parts
        {
            get => ReadValue(_parts);
            set
            {
                RequireMutable();
                WriteValue(_parts, Copy(value, nameof(value)));
            }
        }

        // Internal
        private readonly ColliderValue<IReadOnlyList<CompositePart2D>> _parts;


        // Content
        public CompositeCollider2D(
            CollisionSpace<Vector2> space,
            object subject,
            ColliderCallbacks<Vector2> callbacks = null,
            uint? layers = null,
            uint masks = uint.MaxValue)
            : base(space, subject, callbacks, layers, masks) => _parts = AddValue<IReadOnlyList<CompositePart2D>>();

        internal override bool Accepts(ColliderBindings bindings) => bindings is CompositeColliderBindings2D;
        internal override void Bind(ColliderBindings bindings)
        {
            base.Bind(bindings);
            _parts.Binding = ((CompositeColliderBindings2D)bindings).Parts;
        }

        // Reserves the values the space creates the object from.
        internal void Reserve(Transform2D pose, IReadOnlyList<CompositePart2D> parts)
        {
            ReservePose(pose);
            _parts.Reserve(parts);
        }

        internal IColliderObject2D Create(CollisionAgencyWorldBindings2D world)
        {
            RequireSupport(world);
            if (AttachedRigidbody == null) return world.CreateComposite(TakePose(), _parts.Take());

            var create = AttachedRigidbody.RequireBindings().CreateComposite ?? throw NotSupported();
            return create(_parts.Take());
        }

        internal static void RequireSupport(CollisionAgencyWorldBindings2D world)
        {
            if (world.CreateComposite == null) throw NotSupported();
        }

        private static NotSupportedException NotSupported() =>
            new("The connected engine does not support composite colliders.");

        internal static IReadOnlyList<CompositePart2D> Copy(IEnumerable<CompositePart2D> parts, string name)
        {
            var copy = new List<CompositePart2D>(parts ?? throw new ArgumentNullException(name));
            if (copy.Contains(null)) throw new ArgumentException("A part is missing.", name);
            return copy.AsReadOnly();
        }
    }
}
