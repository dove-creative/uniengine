using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    public class ColliderHandle3D : ColliderHandle<Vector3>
    {
        public Transform3D Pose
        {
            get { ThrowIfInvalid(); return ReadBinding(((ColliderBindings3D)ColliderObject.Bindings).Pose.Read); }
            set
            {
                RequireMutable();
                SpatialValidation.Pose(value, nameof(value));
                WriteBinding(() => ((ColliderBindings3D)ColliderObject.Bindings).Pose.Write(value));
            }
        }

        public ColliderHandle3D(
            CollisionSpace<Vector3> space,
            IColliderObject3D colliderObject,
            object subject,
            ColliderCallbacks<Vector3> callbacks = null,
            uint layers = 1U,
            uint masks = uint.MaxValue)
            : base(space, colliderObject, subject, callbacks, layers, masks) { }
    }
}
