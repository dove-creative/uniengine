using System;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.CameraSystem
{
    // How a 3D view turns the world into a picture. It belongs to the view, not to the kind of camera.
    public readonly struct CameraProjection : IEquatable<CameraProjection>
    {
        public bool IsOrthographic { get; }

        // Vertical angle in degrees, or zero when orthographic.
        public float FieldOfView { get; }

        // World length from the bottom to the top, or zero in perspective, where the distance decides it.
        public float Height { get; }


        private CameraProjection(bool isOrthographic, float fieldOfView, float height) =>
            (IsOrthographic, FieldOfView, Height) = (isOrthographic, fieldOfView, height);

        public static CameraProjection Perspective(float fieldOfView)
        {
            SpatialValidation.Positive(fieldOfView, nameof(fieldOfView));
            if (fieldOfView >= 180f)
                throw new ArgumentOutOfRangeException(nameof(fieldOfView), "The angle must be less than 180 degrees.");

            return new CameraProjection(false, fieldOfView, 0f);
        }

        public static CameraProjection Orthographic(float height)
        {
            SpatialValidation.Positive(height, nameof(height));
            return new CameraProjection(true, 0f, height);
        }

        public bool Equals(CameraProjection other) =>
            IsOrthographic == other.IsOrthographic && FieldOfView == other.FieldOfView && Height == other.Height;
        public override bool Equals(object obj) => obj is CameraProjection other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(IsOrthographic, FieldOfView, Height);
    }
}
