using System;
using System.Runtime.InteropServices;
using N = System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // Declarations of the 2D single-precision Rapier C ABI used by the collision adapter.
    // R2Bool is uint32_t; it is never marshalled as a C# bool.
    internal static class Rapier2DNative
    {
        private const string Library = "rapier2d_ffi";
        private const int ColliderDescSize = 288;
        private const int RigidBodyDescSize = 136;
        private const int ShapeDescSize = 160;
        private const int ShapeDescOffset = 16;


        [StructLayout(LayoutKind.Sequential)]
        public struct Vector
        {
            public float X, Y;

            public Vector(N.Vector2 value) { X = value.X; Y = value.Y; }
            public N.Vector2 Common => new(X, Y);
        }

        // The rotation is an angle in radians.
        [StructLayout(LayoutKind.Sequential)]
        public struct Pose
        {
            public Vector Translation;
            public float Angle;

            public Pose(N.Vector2 position, float angle)
            {
                Translation = new Vector(position);
                Angle = angle;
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
        public struct VectorView
        {
            public IntPtr Data;
            public UIntPtr Count;
        }

        // One shape of a compound; the description of a shared shape needs no other fields.
        [StructLayout(LayoutKind.Explicit, Size = ShapeDescOffset + ShapeDescSize)]
        public struct CompoundShapeDesc
        {
            [FieldOffset(0)] public Pose Pose;
            [FieldOffset(ShapeDescOffset)] public uint Kind;
            [FieldOffset(ShapeDescOffset + 128)] public Vector Scale;
            [FieldOffset(ShapeDescOffset + 136)] public IntPtr SharedShape;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct CompoundShapeView
        {
            public IntPtr Data;
            public UIntPtr Count;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct InteractionGroups
        {
            public uint Memberships, Filter, TestMode;
        }

        // Only the size is declared: descriptions come from native constructors and are passed back unchanged.
        [StructLayout(LayoutKind.Sequential, Size = ColliderDescSize)]
        public struct ColliderDesc { }

        [StructLayout(LayoutKind.Sequential, Size = RigidBodyDescSize)]
        public struct RigidBodyDesc { }

        // The center of mass is in the local space of the body or shape.
        [StructLayout(LayoutKind.Sequential)]
        public struct MassProperties
        {
            public Vector Center;
            public float Mass, Inertia;
        }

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
            public float Distance, Impulse, TangentImpulse;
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
        public struct RigidBodyHandle
        {
            public IntPtr World;
            public uint Index, Generation;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct QueryFilter
        {
            public uint Flags, UseGroups;
            public InteractionGroups Groups;
            public ColliderHandle ExcludeCollider;
            public RigidBodyHandle ExcludeRigidBody;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct QueryOptions
        {
            public QueryFilter Filter;
            public IntPtr Predicate, UserData;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ShapeCastOptions
        {
            public float MaxTimeOfImpact, TargetDistance;
            public uint StopAtPenetration, ComputeImpactGeometryOnPenetration;
        }

        // The first witness and normal are in world space, on the collider that was hit.
        [StructLayout(LayoutKind.Sequential)]
        public struct ShapeCastHit
        {
            public ColliderHandle Collider;
            public float TimeOfImpact;
            public Vector Witness1, Witness2, Normal1, Normal2;
            public uint Status;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct OptionalShapeCastHit
        {
            public ShapeCastHit Hit;
            public uint Found;
        }

        // The center is in the local space of the shape and the velocities are in world space.
        [StructLayout(LayoutKind.Sequential)]
        public struct NonlinearRigidMotion
        {
            public Pose Start;
            public Vector LocalCenter, LinearVelocity;
            public float AngularVelocity;
        }

        // The points are in world space; every point is on the body of its own collider.
        [StructLayout(LayoutKind.Sequential)]
        public struct SolverContact
        {
            public Vector Point1, Point2;
            public float Distance;
            public Vector TangentVelocity;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ContactModification
        {
            public Vector Normal;
            public float Friction, Restitution;
            public uint UserData, Enabled;
        }

        // The callbacks run within a step, which cannot pass an exception on.
        [StructLayout(LayoutKind.Sequential)]
        public struct PhysicsHooks
        {
            public IntPtr UserData, FilterContactPair, FilterIntersectionPair;
            public ModifyContacts ModifyContacts;
            public ModifyContactContext ModifyContactContext;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void ModifyContacts(IntPtr userData, IntPtr read, ColliderHandle collider1,
            ColliderHandle collider2, ref ContactModification contact);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void ModifyContactContext(IntPtr userData, IntPtr read, ColliderHandle collider1,
            ColliderHandle collider2, IntPtr context);

        [StructLayout(LayoutKind.Sequential)]
        public struct PodLayout
        {
            public UIntPtr RigidBodyDesc, ColliderDesc, ShapeDesc, JointDesc, SoftBodyMaterial;
            public UIntPtr IntegrationParameters, SoftBodyDesc, SoftMeshBindingDesc, QueryOptions;
            public UIntPtr UrdfLoaderOptions, MjcfLoaderOptions;
        }


        private static readonly Lazy<bool> Abi = new(() =>
        {
            Check(r2CheckAbi(RapierInterop.AbiVersion, 2, (UIntPtr)sizeof(float),
                (UIntPtr)Marshal.SizeOf<Vector>(), (UIntPtr)Marshal.SizeOf<Pose>(), 0));
            var layout = r2PodLayout();
            if (layout.ColliderDesc != (UIntPtr)Marshal.SizeOf<ColliderDesc>())
                throw RapierInterop.Failure("The collider description layout does not match the native library.");
            if (layout.RigidBodyDesc != (UIntPtr)Marshal.SizeOf<RigidBodyDesc>())
                throw RapierInterop.Failure("The rigidbody description layout does not match the native library.");
            if (layout.ShapeDesc != (UIntPtr)ShapeDescSize)
                throw RapierInterop.Failure("The shape description layout does not match the native library.");
            if (layout.QueryOptions != (UIntPtr)Marshal.SizeOf<QueryOptions>())
                throw RapierInterop.Failure("The query options layout does not match the native library.");
            return true;
        });

        private static readonly Lazy<QueryOptions> DefaultOptions = new(r2DefaultQueryOptions);

        public static QueryOptions DefaultQuery => DefaultOptions.Value;
        public static void EnsureAbi() => _ = Abi.Value;
        public static void Check(uint status) => RapierInterop.Check(status, r2LastError);
        public static void CheckLast() => Check(r2LastStatus());
        public static T[] Collect<T>(Func<T[], int, int> copy) =>
            RapierInterop.Collect(copy, r2LastStatus, r2LastError);

        // Shared shapes are owned by the caller and released with r2FreeSharedShape.
        public static IntPtr Cuboid(N.Vector2 halfExtents) => Created(r2CuboidSharedShape(new Vector(halfExtents)));
        public static IntPtr RoundCuboid(N.Vector2 halfExtents, float border) =>
            Created(r2RoundCuboidSharedShape(new Vector(halfExtents), border));
        // Every point fills the cell of the grid that contains it.
        public static IntPtr Voxels(N.Vector2 cellSize, Vector[] points) => Pinned(points, (data, count) =>
            r2VoxelsSharedShapeFromPoints(new Vector(cellSize), new VectorView { Data = data, Count = count }));

        // The corners go counterclockwise.
        public static IntPtr Polygon(Vector[] corners) => Pinned(corners, (data, count) =>
            r2ConvexPolylineSharedShape(new VectorView { Data = data, Count = count }));
        public static IntPtr RoundPolygon(Vector[] corners, float border) => Pinned(corners, (data, count) =>
            r2RoundConvexHullSharedShape(new VectorView { Data = data, Count = count }, border));

        // Joins shapes that are created in place, and releases them.
        public static IntPtr Compound(int count, Func<int, IntPtr> create)
        {
            var children = new CompoundShapeDesc[count];

            try
            {
                for (var index = 0; index < count; index++)
                {
                    children[index] = new CompoundShapeDesc
                    {
                        Kind = RapierInterop.SharedShape,
                        Scale = new Vector(N.Vector2.One),
                        SharedShape = create(index),
                    };
                }

                return Pinned(children, (data, size) =>
                    r2CompoundSharedShape(new CompoundShapeView { Data = data, Count = size }));
            }
            finally
            {
                foreach (var child in children)
                {
                    if (child.SharedShape != IntPtr.Zero) r2FreeSharedShape(child.SharedShape);
                }
            }
        }

        private static IntPtr Pinned<T>(T[] values, Func<IntPtr, UIntPtr, IntPtr> create) where T : struct
        {
            var pinned = GCHandle.Alloc(values, GCHandleType.Pinned);
            try { return Created(create(pinned.AddrOfPinnedObject(), (UIntPtr)values.Length)); }
            finally { pinned.Free(); }
        }

        public static IntPtr Ball(float radius) => Created(r2BallSharedShape(radius));
        public static IntPtr Capsule(N.Vector2 first, N.Vector2 second, float radius) =>
            Created(r2CapsuleSharedShape(new Vector(first), new Vector(second), radius));
        private static IntPtr Created(IntPtr shape) { CheckLast(); return shape; }


        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern uint r2CheckAbi(uint version, uint dimension, UIntPtr realSize, UIntPtr vectorSize,
            UIntPtr poseSize, uint features);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern PodLayout r2PodLayout();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern uint r2LastStatus();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern IntPtr r2LastError();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern IntPtr r2NewWorld();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2FreeWorld(IntPtr world);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern IntPtr r2NewEventCollector();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2FreeEventCollector(IntPtr events);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2EventCollector_Clear(IntPtr events);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern UIntPtr r2EventCollector_CollisionEvents(IntPtr events,
            [Out] CollisionEvent[] buffer, UIntPtr capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2DetectCollisions(IntPtr world, IntPtr hooks, IntPtr events);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern ColliderDesc r2DefaultColliderDesc();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern ColliderDesc r2BallColliderDesc(float radius);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern ColliderHandle r2InsertColliderWithoutParent(IntPtr world, in ColliderDesc desc);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RemoveCollider(ColliderHandle handle, uint wakeUp);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2Collider_SetPosition(ColliderHandle handle, Pose value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2Collider_SetShape(ColliderHandle handle, IntPtr shape);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2Collider_SetEnabled(ColliderHandle handle, uint value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2Collider_SetSensor(ColliderHandle handle, uint value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2Collider_SetCollisionGroups(ColliderHandle handle, InteractionGroups value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2Collider_SetActiveCollisionTypes(ColliderHandle handle, ushort value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2Collider_SetActiveEvents(ColliderHandle handle, uint value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2Collider_SetActiveHooks(ColliderHandle handle, uint value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern UIntPtr r2ContactModificationContext_SolverContactCount(IntPtr context);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern SolverContact r2ContactModificationContext_SolverContact(IntPtr context, UIntPtr index);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2ContactModificationContext_RemoveSolverContact(IntPtr context, UIntPtr index);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern IntPtr r2CuboidSharedShape(Vector halfExtents);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern IntPtr r2RoundCuboidSharedShape(Vector halfExtents, float borderRadius);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern IntPtr r2VoxelsSharedShapeFromPoints(Vector voxelSize, VectorView points);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern IntPtr r2ConvexPolylineSharedShape(VectorView corners);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern IntPtr r2RoundConvexHullSharedShape(VectorView corners, float borderRadius);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern IntPtr r2CompoundSharedShape(CompoundShapeView children);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern IntPtr r2BallSharedShape(float radius);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern IntPtr r2CapsuleSharedShape(Vector first, Vector second, float radius);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2FreeSharedShape(IntPtr shape);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern OptionalContactPair r2TryContactPair(ColliderHandle first, ColliderHandle second);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern UIntPtr r2ContactPoints(ColliderHandle first, ColliderHandle second,
            [Out] ContactPoint[] buffer, UIntPtr capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern UIntPtr r2IntersectRay(IntPtr world, IntPtr options, Vector origin, Vector direction,
            float maxDistance, uint solid, [Out] RayHit[] buffer, UIntPtr capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern UIntPtr r2IntersectPoint(IntPtr world, IntPtr options, Vector point,
            [Out] ColliderHandle[] buffer, UIntPtr capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern UIntPtr r2IntersectShape(IntPtr world, IntPtr options, Pose pose, IntPtr shape,
            [Out] ColliderHandle[] buffer, UIntPtr capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern UIntPtr r2IntersectShape(IntPtr world, in QueryOptions options, Pose pose, IntPtr shape,
            [Out] ColliderHandle[] buffer, UIntPtr capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        private static extern QueryOptions r2DefaultQueryOptions();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern OptionalShapeCastHit r2TryCastShape(IntPtr world, in QueryOptions options, Pose pose,
            Vector velocity, IntPtr shape, ShapeCastOptions castOptions);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern OptionalShapeCastHit r2TryCastShapeNonlinear(IntPtr world, in QueryOptions options,
            in NonlinearRigidMotion motion, IntPtr shape, float startTime, float endTime, uint stopAtPenetration);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern RigidBodyDesc r2DynamicRigidBodyDesc();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern RigidBodyHandle r2InsertRigidBody(IntPtr world, in RigidBodyDesc desc);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RemoveRigidBody(RigidBodyHandle handle, uint removeAttachedColliders);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern ColliderHandle r2InsertCollider(RigidBodyHandle parent, in ColliderDesc desc);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2Collider_SetPositionWrtParent(ColliderHandle handle, Pose value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2Collider_SetDensity(ColliderHandle handle, float value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2Collider_SetFriction(ColliderHandle handle, float value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern MassProperties r2SharedShape_MassProperties(IntPtr shape, float density);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_SetPosition(RigidBodyHandle handle, Pose value, uint wakeUp);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern Pose r2RigidBody_Position(RigidBodyHandle handle);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_SetBodyType(RigidBodyHandle handle, uint value, uint wakeUp);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_SetEnabled(RigidBodyHandle handle, uint value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_SetGravityScale(RigidBodyHandle handle, float value, uint wakeUp);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_SetRotationsLocked(RigidBodyHandle handle, uint value, uint wakeUp);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_SetCcdEnabled(RigidBodyHandle handle, uint value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_SetLinvel(RigidBodyHandle handle, Vector value, uint wakeUp);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern Vector r2RigidBody_Linvel(RigidBodyHandle handle);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_SetAngvel(RigidBodyHandle handle, float value, uint wakeUp);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern float r2RigidBody_Angvel(RigidBodyHandle handle);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_SetAdditionalMassProperties(RigidBodyHandle handle, MassProperties value,
            uint wakeUp);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_RecomputeMassPropertiesFromColliders(RigidBodyHandle handle);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_AddForce(RigidBodyHandle handle, Vector value, uint wakeUp);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_ResetForces(RigidBodyHandle handle, uint wakeUp);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_ApplyImpulse(RigidBodyHandle handle, Vector value, uint wakeUp);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_WakeUp(RigidBodyHandle handle, uint strong);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2RigidBody_IsSleeping(RigidBodyHandle handle);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern Vector r2Gravity(IntPtr world);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2SetGravity(IntPtr world, Vector value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2SetTimeStep(IntPtr world, float value);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern UIntPtr r2QuarantinedRigidBodies(IntPtr world, [Out] RigidBodyHandle[] buffer,
            UIntPtr capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        public static extern uint r2Step(IntPtr world, in PhysicsHooks hooks, IntPtr events);
    }
}
