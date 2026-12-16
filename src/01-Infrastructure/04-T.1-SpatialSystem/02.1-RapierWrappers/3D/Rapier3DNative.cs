using System;
using System.Runtime.InteropServices;
using N = System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // Declarations of the 3D single-precision Rapier C ABI used by the collision adapter.
    // R3Bool is uint32_t; it is never marshalled as a C# bool.
    internal static class Rapier3DNative
    {
        private const string Library = "rapier3d_ffi";
        private const int ColliderDescSize = 352;


        [StructLayout(LayoutKind.Sequential)]
        public struct Vector
        {
            public float X, Y, Z;

            public Vector(N.Vector3 value) { X = value.X; Y = value.Y; Z = value.Z; }
            public N.Vector3 Common => new(X, Y, Z);
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Pose
        {
            public Vector Translation;
            public float X, Y, Z, W;

            public Pose(N.Vector3 position, N.Quaternion rotation)
            {
                Translation = new Vector(position);
                X = rotation.X;
                Y = rotation.Y;
                Z = rotation.Z;
                W = rotation.W;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ColliderHandle
        {
            public IntPtr World;
            public uint Index, Generation;

            public (uint Index, uint Generation) Key => (Index, Generation);
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct InteractionGroups
        {
            public uint Memberships, Filter, TestMode;
        }

        // Only the size is declared: descriptions come from native constructors and are passed back unchanged.
        [StructLayout(LayoutKind.Sequential, Size = ColliderDescSize)]
        public struct ColliderDesc { }

        [StructLayout(LayoutKind.Sequential)]
        public struct CollisionEvent
        {
            public ColliderHandle Collider1, Collider2;
            public uint Started, Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ContactPair
        {
            public ColliderHandle Collider1, Collider2;
            public uint HasAnyActiveContact;
            public Vector TotalImpulse;
            public float TotalImpulseMagnitude, MaxImpulse;
            public Vector MaxImpulseDirection;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct OptionalContactPair
        {
            public ContactPair Pair;
            public uint Found;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ContactPoint
        {
            public UIntPtr ManifoldIndex;
            public Vector LocalPoint1, LocalPoint2, Normal;
            public float Distance, Impulse, TangentImpulse1, TangentImpulse2;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RayHit
        {
            public ColliderHandle Collider;
            public float TimeOfImpact;
            public Vector Normal;
            public uint FeatureType, FeatureId;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PodLayout
        {
            public UIntPtr RigidBodyDesc, ColliderDesc, ShapeDesc, JointDesc, SoftBodyMaterial;
            public UIntPtr IntegrationParameters, SoftBodyDesc, SoftMeshBindingDesc, QueryOptions;
            public UIntPtr UrdfLoaderOptions, MjcfLoaderOptions;
        }


        private static readonly Lazy<bool> Abi = new(() =>
        {
            Check(r3CheckAbi(RapierInterop.AbiVersion, 3, (UIntPtr)sizeof(float),
                (UIntPtr)Marshal.SizeOf<Vector>(), (UIntPtr)Marshal.SizeOf<Pose>(), 0));
            if (r3PodLayout().ColliderDesc != (UIntPtr)Marshal.SizeOf<ColliderDesc>())
                throw RapierInterop.Failure("The collider description layout does not match the native library.");
            return true;
        });

        public static void EnsureAbi() => _ = Abi.Value;
        public static void Check(uint status) => RapierInterop.Check(status, r3LastError);
        public static void CheckLast() => Check(r3LastStatus());
        public static T[] Collect<T>(Func<T[], int, int> copy) =>
            RapierInterop.Collect(copy, r3LastStatus, r3LastError);

        // Shared shapes are owned by the caller and released with r3FreeSharedShape.
        public static IntPtr Cuboid(N.Vector3 halfExtents) => Created(r3CuboidSharedShape(new Vector(halfExtents)));
        public static IntPtr Ball(float radius) => Created(r3BallSharedShape(radius));
        public static IntPtr Capsule(N.Vector3 first, N.Vector3 second, float radius) =>
            Created(r3CapsuleSharedShape(new Vector(first), new Vector(second), radius));
        private static IntPtr Created(IntPtr shape) { CheckLast(); return shape; }


        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern uint r3CheckAbi(uint version, uint dimension, UIntPtr realSize, UIntPtr vectorSize,
            UIntPtr poseSize, uint features);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern PodLayout r3PodLayout();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern uint r3LastStatus();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern IntPtr r3LastError();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern IntPtr r3NewWorld();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r3FreeWorld(IntPtr world);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern IntPtr r3NewEventCollector();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r3FreeEventCollector(IntPtr events);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r3EventCollector_Clear(IntPtr events);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern UIntPtr r3EventCollector_CollisionEvents(IntPtr events,
            [Out] CollisionEvent[] buffer, UIntPtr capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r3DetectCollisions(IntPtr world, IntPtr hooks, IntPtr events);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern ColliderDesc r3DefaultColliderDesc();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern ColliderHandle r3InsertColliderWithoutParent(IntPtr world, in ColliderDesc desc);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r3RemoveCollider(ColliderHandle handle, uint wakeUp);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r3Collider_SetPosition(ColliderHandle handle, Pose value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r3Collider_SetShape(ColliderHandle handle, IntPtr shape);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r3Collider_SetEnabled(ColliderHandle handle, uint value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r3Collider_SetSensor(ColliderHandle handle, uint value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r3Collider_SetCollisionGroups(ColliderHandle handle, InteractionGroups value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r3Collider_SetActiveCollisionTypes(ColliderHandle handle, ushort value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r3Collider_SetActiveEvents(ColliderHandle handle, uint value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern IntPtr r3CuboidSharedShape(Vector halfExtents);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern IntPtr r3BallSharedShape(float radius);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern IntPtr r3CapsuleSharedShape(Vector first, Vector second, float radius);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r3FreeSharedShape(IntPtr shape);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern OptionalContactPair r3TryContactPair(ColliderHandle first, ColliderHandle second);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern UIntPtr r3ContactPoints(ColliderHandle first, ColliderHandle second,
            [Out] ContactPoint[] buffer, UIntPtr capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern UIntPtr r3IntersectRay(IntPtr world, IntPtr options, Vector origin, Vector direction,
            float maxDistance, uint solid, [Out] RayHit[] buffer, UIntPtr capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern UIntPtr r3IntersectPoint(IntPtr world, IntPtr options, Vector point,
            [Out] ColliderHandle[] buffer, UIntPtr capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern UIntPtr r3IntersectShape(IntPtr world, IntPtr options, Pose pose, IntPtr shape,
            [Out] ColliderHandle[] buffer, UIntPtr capacity);
    }
}
