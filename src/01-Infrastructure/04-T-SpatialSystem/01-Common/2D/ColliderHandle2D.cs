using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class ColliderHandle2D : ColliderHandle<Vector2>
    {
        public Transform2D Pose
        {
            get { ThrowIfInvalid(); return ReadBinding(((ColliderBindings2D)Component.Bindings).Pose.Read); }
            set
            {
                ThrowIfInvalid();
                SpatialValidation.Pose(value, nameof(value));
                WriteBinding(() => ((ColliderBindings2D)Component.Bindings).Pose.Write(value));
            }
        }

        public ColliderHandle2D(
            CollisionSpace<Vector2> space,
            IColliderComponent2D component,
            object subject,
            ColliderCallbacks<Vector2> callbacks = null,
            uint layers = 1U,
            uint masks = uint.MaxValue)
            : base(space, component, subject, callbacks, layers, masks) { }
    }
}
