using System;
using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem
{
    internal static class SpatialVector<P>
    {
        public static void Validate(P value, string name)
        {
            if (typeof(P) == typeof(Vector2)) SpatialValidation.Vector((Vector2)(object)value, name);
            else if (typeof(P) == typeof(Vector3)) SpatialValidation.Vector((Vector3)(object)value, name);
            else throw new NotSupportedException("Spatial positions must use System.Numerics.Vector2 or Vector3.");
        }

        public static P Direction(P value, string name)
        {
            if (typeof(P) == typeof(Vector2))
                return (P)(object)SpatialValidation.Direction((Vector2)(object)value, name);
            if (typeof(P) == typeof(Vector3))
                return (P)(object)SpatialValidation.Direction((Vector3)(object)value, name);
            throw new NotSupportedException("Spatial positions must use System.Numerics.Vector2 or Vector3.");
        }

        public static P Negate(P value)
        {
            if (typeof(P) == typeof(Vector2)) return (P)(object)(-(Vector2)(object)value);
            if (typeof(P) == typeof(Vector3)) return (P)(object)(-(Vector3)(object)value);
            throw new NotSupportedException("Spatial positions must use System.Numerics.Vector2 or Vector3.");
        }
    }
}
