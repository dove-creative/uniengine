using System;
using System.Numerics;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.CameraSystem
{
    // A view of the center from a distance. Angles are in degrees and the world Y axis points up.
    public class CameraView3D : CameraView<Vector3>, IEquatable<CameraView3D>
    {
        // Front --------------------
        // Pose
        // Zero looks along +Z with +X on the right. Yaw turns right and is kept within half a turn; pitch looks down.
        public float Yaw { get; }
        public float Pitch { get; }
        public float Distance { get; }
        public Vector3 Position => Center - Direction * Distance;
        public Vector3 Right { get; }
        public Vector3 Up { get; }
        public Vector3 Direction { get; }

        // Projection
        public CameraProjection Projection { get; }

        // Depths from the camera along its direction, between which things are visible.
        public float NearDepth { get; }
        public float FarDepth { get; }

        // Perspective shows more of what is farther, so its size is measured at the depth of the center.
        public override Vector2 VisibleSize
        {
            get
            {
                var height = Projection.IsOrthographic ? Projection.Height : Distance * _spread;
                return new Vector2(height * Viewport.Size.X / Viewport.Size.Y, height);
            }
        }

        // Internal
        internal override float ZoomLength => Projection.IsOrthographic ? Projection.Height : Distance;

        // Visible height per unit of depth in perspective.
        private readonly float _spread;


        // Content --------------------
        // Construction
        public CameraView3D(
            Vector3 center, float yaw, float pitch, float distance, CameraProjection projection, Viewport viewport,
            float nearDepth, float farDepth) : base(center, viewport)
        {
            SpatialValidation.Finite(yaw, nameof(yaw));
            SpatialValidation.Finite(pitch, nameof(pitch));
            if (MathF.Abs(pitch) > 90f)
                throw new ArgumentOutOfRangeException(nameof(pitch), "The pitch must be from -90 to 90 degrees.");

            SpatialValidation.Positive(distance, nameof(distance));
            if (projection.Equals(default))
                throw new ArgumentException("A view needs a projection.", nameof(projection));

            SpatialValidation.Positive(nearDepth, nameof(nearDepth));
            SpatialValidation.Finite(farDepth, nameof(farDepth));
            if (farDepth <= nearDepth)
                throw new ArgumentException("The far depth must exceed the near depth.", nameof(farDepth));

            Yaw = MathF.IEEERemainder(yaw, 360f);
            Pitch = pitch;
            Distance = distance;
            Projection = projection;
            (NearDepth, FarDepth) = (nearDepth, farDepth);
            _spread = (float)(2d * Math.Tan(projection.FieldOfView * Math.PI / 360d));

            var (yawSin, yawCos) = SinCos(Yaw);
            var (pitchSin, pitchCos) = SinCos(Pitch);
            Right = new Vector3((float)yawCos, 0f, (float)-yawSin);
            Up = new Vector3((float)(yawSin * pitchSin), (float)pitchCos, (float)(yawCos * pitchSin));
            Direction = new Vector3((float)(yawSin * pitchCos), (float)-pitchSin, (float)(yawCos * pitchCos));
            SpatialValidation.Vector(VisibleSize, nameof(distance));
            SpatialValidation.Vector(Position, nameof(distance));
        }

        private static (double Sin, double Cos) SinCos(float degrees) =>
            (Math.Sin(degrees * Math.PI / 180d), Math.Cos(degrees * Math.PI / 180d));

        internal CameraView3D With(
            Vector3? center = null, float? yaw = null, float? pitch = null, float? distance = null,
            CameraProjection? projection = null, Viewport? viewport = null) =>
            new(center ?? Center, yaw ?? Yaw, pitch ?? Pitch, distance ?? Distance, projection ?? Projection,
                viewport ?? Viewport, NearDepth, FarDepth);

        internal override CameraView<Vector3> WithCenter(Vector3 center) => With(center: center);
        internal override CameraView<Vector3> WithViewport(Viewport viewport) => With(viewport: viewport);
        internal override CameraView<Vector3> WithZoomLength(float length) => Projection.IsOrthographic
            ? With(projection: CameraProjection.Orthographic(length)) : With(distance: length);
        internal override float ToZoomLength(float visibleHeight) =>
            Projection.IsOrthographic ? visibleHeight : visibleHeight / _spread;

        // Screen
        // Finds the world ray behind the screen position, or null outside the viewport. The ray covers the visible
        // depth only.
        public (Vector3 Origin, Vector3 Direction, float MaxDistance)? Project(Vector2 screenPosition)
        {
            if (!Viewport.Contains(screenPosition)) return null;

            var (origin, step) = ToRay(screenPosition);
            return (origin + step * NearDepth, Vector3.Normalize(step), (FarDepth - NearDepth) * step.Length());
        }

        // Every step goes one unit deeper. Also works outside the viewport, where a drag may continue.
        internal (Vector3 Origin, Vector3 Step) ToRay(Vector2 screenPosition)
        {
            var offset = (screenPosition - Viewport.Center) / Viewport.Size.Y;
            return Projection.IsOrthographic
                ? (Position + ToWorld(offset * Projection.Height), Direction)
                : (Position, Direction + ToWorld(offset * _spread));
        }

        // Turns lengths along the screen axes into a world offset.
        internal Vector3 ToWorld(Vector2 amount) => Right * amount.X + Up * amount.Y;

        // Equality
        public bool Equals(CameraView3D other) =>
            other != null && Center == other.Center && Yaw == other.Yaw && Pitch == other.Pitch
            && Distance == other.Distance && Projection.Equals(other.Projection) && Viewport.Equals(other.Viewport)
            && NearDepth == other.NearDepth && FarDepth == other.FarDepth;
        public override bool Equals(object obj) => Equals(obj as CameraView3D);
        public override int GetHashCode() =>
            HashCode.Combine(Center, Yaw, Pitch, Distance, Projection, Viewport, NearDepth, FarDepth);
    }
}
