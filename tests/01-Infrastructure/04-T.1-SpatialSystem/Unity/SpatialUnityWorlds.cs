#if UNITY_2022_3_OR_NEWER && UNITY_INCLUDE_TESTS
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Unity;
using UnityEngine.SceneManagement;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.Tests
{
    // Tests create the agency and the space separately, connect them once and dispose each one themselves.
    internal static class SpatialUnityWorlds
    {
        public static CollisionSpace3D Connect(CollisionAgency3DUnity agency)
        {
            var space = new CollisionSpace3D();
            try { space.Connect(agency); }
            catch
            {
                space.Dispose();
                throw;
            }
            return space;
        }

        public static CollisionSpace2D Connect(CollisionAgency2DUnity agency)
        {
            var space = new CollisionSpace2D();
            try { space.Connect(agency); }
            catch
            {
                space.Dispose();
                throw;
            }
            return space;
        }

        public static CollisionAgency3DUnity UnityAgency(this CollisionSpace3D space) =>
            (CollisionAgency3DUnity)space.Agency;

        public static CollisionAgency2DUnity UnityAgency(this CollisionSpace2D space) =>
            (CollisionAgency2DUnity)space.Agency;

        public static Scene UnityScene(this CollisionSpace3D space) => space.UnityAgency().gameObject.scene;
        public static Scene UnityScene(this CollisionSpace2D space) => space.UnityAgency().gameObject.scene;

        public static U.Collider Source(this ColliderHandle<N.Vector3> handle) =>
            ((ColliderObject3DUnity)handle.ColliderObject).Source;

        public static U.Collider2D Source(this ColliderHandle<N.Vector2> handle) =>
            ((ColliderObject2DUnity)handle.ColliderObject).Source;

        // The created object stays registered with the agency after its handle is disposed.
        public static ColliderHandle<N.Vector3> BindSource(this CollisionSpace3D space, U.Collider source,
            object subject, SpatialOwnership ownership = SpatialOwnership.Owned,
            ColliderCallbacks<N.Vector3> callbacks = null, uint? layers = null, uint masks = uint.MaxValue) =>
            space.BindCollider(space.UnityAgency().CreateColliderObject(source, ownership), subject, callbacks,
                layers, masks);

        public static ColliderHandle<N.Vector2> BindSource(this CollisionSpace2D space, U.Collider2D source,
            object subject, SpatialOwnership ownership = SpatialOwnership.Owned,
            ColliderCallbacks<N.Vector2> callbacks = null, uint? layers = null, uint masks = uint.MaxValue) =>
            space.BindCollider(space.UnityAgency().CreateColliderObject(source, ownership), subject, callbacks,
                layers, masks);

        public static ColliderHandle<N.Vector3> BindUnityCollider<T>(this CollisionSpace3D space, object subject,
            Transform3D? pose = null, ColliderCallbacks<N.Vector3> callbacks = null) where T : U.Collider =>
            space.BindCollider(space.UnityAgency().CreateUnityCollider<T>(pose), subject, callbacks);

        public static ColliderHandle<N.Vector2> BindUnityCollider<T>(this CollisionSpace2D space, object subject,
            Transform2D? pose = null, ColliderCallbacks<N.Vector2> callbacks = null) where T : U.Collider2D =>
            space.BindCollider(space.UnityAgency().CreateUnityCollider<T>(pose), subject, callbacks);
    }
}
#endif
