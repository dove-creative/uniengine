using System;
using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    internal static class SpatialVector<TPosition>
    {
        public static Vector3 ToVector3(TPosition value)
        {
            if (typeof(TPosition) == typeof(Vector2)) return new Vector3((Vector2)(object)value, 0f);
            if (typeof(TPosition) == typeof(Vector3)) return (Vector3)(object)value;
            throw new NotSupportedException("Spatial positions must use System.Numerics.Vector2 or Vector3.");
        }

        public static TPosition FromVector3(Vector3 value)
        {
            if (typeof(TPosition) == typeof(Vector2)) return (TPosition)(object)new Vector2(value.X, value.Y);
            if (typeof(TPosition) == typeof(Vector3)) return (TPosition)(object)value;
            throw new NotSupportedException("Spatial positions must use System.Numerics.Vector2 or Vector3.");
        }

        public static void Validate(TPosition value, string name)
        {
            if (typeof(TPosition) == typeof(Vector2)) SpatialValidation.Vector((Vector2)(object)value, name);
            else if (typeof(TPosition) == typeof(Vector3)) SpatialValidation.Vector((Vector3)(object)value, name);
            else throw new NotSupportedException("Spatial positions must use System.Numerics.Vector2 or Vector3.");
        }

        public static TPosition Direction(TPosition value, string name)
        {
            if (typeof(TPosition) == typeof(Vector2))
                return (TPosition)(object)SpatialValidation.Direction((Vector2)(object)value, name);
            if (typeof(TPosition) == typeof(Vector3))
                return (TPosition)(object)SpatialValidation.Direction((Vector3)(object)value, name);
            throw new NotSupportedException("Spatial positions must use System.Numerics.Vector2 or Vector3.");
        }

        public static TPosition Negate(TPosition value)
        {
            if (typeof(TPosition) == typeof(Vector2)) return (TPosition)(object)(-(Vector2)(object)value);
            if (typeof(TPosition) == typeof(Vector3)) return (TPosition)(object)(-(Vector3)(object)value);
            throw new NotSupportedException("Spatial positions must use System.Numerics.Vector2 or Vector3.");
        }
    }
}
