#if UNITY_2022_3_OR_NEWER
using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.Objects;
using UnityEngine.SceneManagement;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    internal partial class UnitySpaceContext2D
    {
        // Content
        private CollisionAgencyWorldBindings2D CreateWorldBindings() => new(
            Update,
            (pose, size) => Create<U.BoxCollider2D>(pose,
                source => source.size = UnityBindingUtility.Native(size)),
            (pose, radius) => Create<U.CircleCollider2D>(pose,
                source => source.radius = radius),
            (pose, size, direction) => Create<U.CapsuleCollider2D>(pose, source =>
            {
                source.size = UnityBindingUtility.Native(size);
                source.direction = UnityBindingUtility.Native(direction);
            }));

        private static void DisableNativeGravity(U.Rigidbody2D body)
        {
            body.gravityScale = 0f;
            body.includeLayers = 0;
            body.excludeLayers = 0;
        }

        private void EnsureDriver(U.Collider2D source)
        {
            var body = source.attachedRigidbody;

            if (body)
            {
                if (!_internalBodies.Contains(body))
                {
                    if (body.gameObject != source.gameObject)
                        throw new InvalidOperationException(
                            "Only internal collision drivers may be shared by child colliders.");

                    _internalBodies.Add(body);
                    ConfigureDriver(body);
                }

                return;
            }


            body = source.gameObject.AddComponent<U.Rigidbody2D>();
            _internalBodies.Add(body);
            ConfigureDriver(body);
        }

        private static void ConfigureDriver(U.Rigidbody2D body)
        {
            DisableNativeGravity(body);
            body.bodyType = U.RigidbodyType2D.Dynamic;
            body.constraints = U.RigidbodyConstraints2D.FreezeAll;
            body.sleepMode = U.RigidbodySleepMode2D.NeverSleep;
        }

        public ColliderObject2DUnity CreateUnityCollider<T>(Transform2D pose) where T : U.Collider2D
        {
            // It has no shape of its own, and this system offers no way to add the colliders it merges.
            if (typeof(T) == typeof(U.CompositeCollider2D))
                throw new NotSupportedException("CompositeCollider2D is not supported.");

            return Create<T>(pose, null);
        }

        private ColliderObject2DUnity Create<T>(Transform2D pose, Action<T> configure) where T : U.Collider2D
        {
            if (!Agency.IsValid) throw new ObjectDisposedException(nameof(Agency));
            var host = NewObject(typeof(T).Name);

            try
            {
                UnityBindingUtility.SetPose2D(host.transform, pose);
                var source = host.AddComponent<T>();
                configure?.Invoke(source);
                _createdHosts[source.GetInstanceID()] = host;
                return CreateColliderObject(source, SpatialOwnership.Owned);
            }
            catch
            {
                foreach (var component in host.GetComponents<U.Collider2D>())
                    _createdHosts.Remove(component.GetInstanceID());

                host.SetActive(false);
                UnityBindingUtility.DestroyOwned(host);
                throw;
            }
        }

        private U.GameObject NewObject(string name)
        {
            var host = new U.GameObject(name);
            var target = OwnerScene;
            if (!target.IsValid() || !target.isLoaded)
            {
                target = SceneManager.GetActiveScene();
                if (!target.IsValid() || !U.PhysicsSceneExtensions2D.GetPhysicsScene2D(target).Equals(Scene))
                {
                    target = default;
                    for (var index = 0; index < SceneManager.sceneCount; index++)
                    {
                        var candidate = SceneManager.GetSceneAt(index);
                        if (candidate.isLoaded && U.PhysicsSceneExtensions2D.GetPhysicsScene2D(candidate).Equals(Scene))
                        {
                            target = candidate;
                            break;
                        }
                    }
                }
            }
            if (!target.IsValid())
            {
                UnityBindingUtility.DestroyOwned(host);
                throw new InvalidOperationException("No loaded scene belongs to this physics scene.");
            }
            SceneManager.MoveGameObjectToScene(host, target);
            return host;
        }

        private void Update(float deltaTime)
        {
            if (!Agency.IsValid) throw new ObjectDisposedException(nameof(Agency));

            if (!UnityBindingUtility.Engine(() => Scene.Simulate(deltaTime)))
                throw new SpatialEngineException("Unity did not advance the local 2D physics world.",
                    new InvalidOperationException("PhysicsScene2D.Simulate returned false."));
        }
    }
}
#endif
