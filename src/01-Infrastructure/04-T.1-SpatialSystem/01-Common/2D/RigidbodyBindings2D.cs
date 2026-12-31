using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem
{
    // Angles are degrees and times are seconds. Every write takes effect at once.
    public class RigidbodyBindings2D
    {
        public Func<bool> IsValid { get; }
        public SpatialProperty<Transform2D> Pose { get; }
        public SpatialProperty<BodyType2D> BodyType { get; }
        public SpatialProperty<bool> Enabled { get; }
        public SpatialProperty<float> Mass { get; }
        public SpatialProperty<float> GravityScale { get; }
        public SpatialProperty<bool> FreezeRotation { get; }
        public SpatialProperty<bool> ContinuousDetection { get; }
        public SpatialProperty<Vector2> LinearVelocity { get; }
        public SpatialProperty<float> AngularVelocity { get; }
        public Action<Vector2, ForceMode2D> AddForce { get; }
        public Action WakeUp { get; }

        // The new collider follows the body for its whole life.
        public Func<Vector2, IColliderObject2D> CreateBox { get; }
        public Func<float, IColliderObject2D> CreateCircle { get; }
        public Func<Vector2, CapsuleDirection2D, IColliderObject2D> CreateCapsule { get; }
        // Null when the engine has no composite colliders.
        public Func<IReadOnlyList<CompositePart2D>, IColliderObject2D> CreateComposite { get; }

        // Check all solid colliders of the body together; the last argument is the contact margin.
        public Func<Vector2, float, AgencyMoveHit2D?> CastMove { get; }
        public Func<float, float, AgencyMoveHit2D?> CastRotate { get; }
        public Action Release { get; }


        public RigidbodyBindings2D(
            Func<bool> isValid,
            SpatialProperty<Transform2D> pose,
            SpatialProperty<BodyType2D> bodyType,
            SpatialProperty<bool> enabled,
            SpatialProperty<float> mass,
            SpatialProperty<float> gravityScale,
            SpatialProperty<bool> freezeRotation,
            SpatialProperty<bool> continuousDetection,
            SpatialProperty<Vector2> linearVelocity,
            SpatialProperty<float> angularVelocity,
            Action<Vector2, ForceMode2D> addForce,
            Action wakeUp,
            Func<Vector2, IColliderObject2D> createBox,
            Func<float, IColliderObject2D> createCircle,
            Func<Vector2, CapsuleDirection2D, IColliderObject2D> createCapsule,
            Func<Vector2, float, AgencyMoveHit2D?> castMove,
            Func<float, float, AgencyMoveHit2D?> castRotate,
            Action release = null,
            Func<IReadOnlyList<CompositePart2D>, IColliderObject2D> createComposite = null)
        {
            IsValid = SpatialValidation.Required(isValid, nameof(isValid));
            Pose = SpatialValidation.Required(pose, nameof(pose));
            BodyType = SpatialValidation.Required(bodyType, nameof(bodyType));
            Enabled = SpatialValidation.Required(enabled, nameof(enabled));
            Mass = SpatialValidation.Required(mass, nameof(mass));
            GravityScale = SpatialValidation.Required(gravityScale, nameof(gravityScale));
            FreezeRotation = SpatialValidation.Required(freezeRotation, nameof(freezeRotation));
            ContinuousDetection = SpatialValidation.Required(continuousDetection, nameof(continuousDetection));
            LinearVelocity = SpatialValidation.Required(linearVelocity, nameof(linearVelocity));
            AngularVelocity = SpatialValidation.Required(angularVelocity, nameof(angularVelocity));
            AddForce = SpatialValidation.Required(addForce, nameof(addForce));
            WakeUp = SpatialValidation.Required(wakeUp, nameof(wakeUp));
            CreateBox = SpatialValidation.Required(createBox, nameof(createBox));
            CreateCircle = SpatialValidation.Required(createCircle, nameof(createCircle));
            CreateCapsule = SpatialValidation.Required(createCapsule, nameof(createCapsule));
            CastMove = SpatialValidation.Required(castMove, nameof(castMove));
            CastRotate = SpatialValidation.Required(castRotate, nameof(castRotate));
            Release = release;
            CreateComposite = createComposite;
        }
    }
}
