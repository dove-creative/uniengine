#if UNITY_2022_3_OR_NEWER
using System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    internal static class UnityColliderFactory2D
    {
        public static ColliderHandle2D Create(CollisionSpace<Vector2> space, ColliderObject2DUnity colliderObject,
            object subject, ColliderCallbacks<Vector2> callbacks, uint layers, uint masks) =>
            colliderObject.Reference.Value switch
            {
                U.BoxCollider2D _ =>
                    new BoxCollider2DUnity(space, colliderObject, subject, callbacks, layers, masks),
                U.CircleCollider2D _ =>
                    new CircleCollider2DUnity(space, colliderObject, subject, callbacks, layers, masks),
                U.CapsuleCollider2D _ =>
                    new CapsuleCollider2DUnity(space, colliderObject, subject, callbacks, layers, masks),
                U.PolygonCollider2D _ =>
                    new PolygonCollider2DUnity(space, colliderObject, subject, callbacks, layers, masks),
                U.EdgeCollider2D _ =>
                    new EdgeCollider2DUnity(space, colliderObject, subject, callbacks, layers, masks),
                _ => new Collider2DUnity(space, colliderObject, subject, callbacks, layers, masks),
            };
    }
}
#endif
