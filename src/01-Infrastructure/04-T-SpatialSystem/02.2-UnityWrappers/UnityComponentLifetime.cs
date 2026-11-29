#if UNITY_2022_3_OR_NEWER
using System;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    internal sealed class UnityComponentLifetime : SpatialHandle
    {
        public new event Action Disposed { add => base.Disposed += value; remove => base.Disposed -= value; }
        public UnityComponentLifetime(Func<bool> isValid, Action release) : base(isValid, release) { }
    }

    internal static class UnitySpatialValidation
    {
        public static T Required<T>(T value, string name) where T : class =>
            value ?? throw new ArgumentNullException(name);

        public static void EnumValue<T>(T value, string name) where T : struct, Enum
        {
            if (!Enum.IsDefined(typeof(T), value)) throw new ArgumentOutOfRangeException(name);
        }

        private static void Finite(float value, string name)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(name);
        }

        public static void Pose(Transform2D value, string name)
        {
            Finite(value.Position.X, name);
            Finite(value.Position.Y, name);
            Finite(value.Rotation, name);
        }

        public static void Pose(Transform3D value, string name)
        {
            Finite(value.Position.X, name);
            Finite(value.Position.Y, name);
            Finite(value.Position.Z, name);
            Finite(value.Rotation.X, name);
            Finite(value.Rotation.Y, name);
            Finite(value.Rotation.Z, name);
            Finite(value.Rotation.W, name);
            if (value.Rotation.LengthSquared() == 0f) throw new ArgumentOutOfRangeException(name);
        }
    }
}
#endif
