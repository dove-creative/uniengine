#if UNITY_2022_3_OR_NEWER
using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.Objects;
using UnityEngine.SceneManagement;
using N = System.Numerics;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    internal partial class UnitySpaceContext3D
    {
        // Content
        private CollisionAgencyWorldBindings3D CreateWorldBindings() => new(
            Update,
            (pose, size) => Create<U.BoxCollider>(pose,
                source => source.size = UnityBindingUtility.Native(size)),
            (pose, radius) => Create<U.SphereCollider>(pose,
                source => source.radius = radius),
            (pose, radius, height, direction) => Create<U.CapsuleCollider>(pose, source =>
            {
                source.radius = radius;
                source.height = height;
                source.direction = (int)direction;
            }));

        private static void DisableNativeGravity(U.Rigidbody body)
        {
            body.useGravity = false;
            body.includeLayers = 0;
            body.excludeLayers = 0;
        }

        private void EnsureDriver(U.Collider source)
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

            // Complex static geometry keeps Unity's native contact restrictions.
            if (!(source is U.BoxCollider) && !(source is U.SphereCollider) && !(source is U.CapsuleCollider)) return;
            body = source.gameObject.AddComponent<U.Rigidbody>();
            _internalBodies.Add(body);
            ConfigureDriver(body);
        }

        private static void ConfigureDriver(U.Rigidbody body)
        {
            DisableNativeGravity(body);
            body.isKinematic = false;
            body.constraints = U.RigidbodyConstraints.FreezeAll;
            body.sleepThreshold = 0f;
        }

        public ColliderObject3DUnity CreateUnityCollider<T>(Transform3D pose) where T : U.Collider
        {
            return Create<T>(pose, null);
        }

        private ColliderObject3DUnity Create<T>(Transform3D pose, Action<T> configure) where T : U.Collider
        {
            if (!Agency.IsValid) throw new ObjectDisposedException(nameof(Agency));
            var host = NewObject(typeof(T).Name);

            try
            {
                UnityBindingUtility.SetPose3D(host.transform, pose);
                var source = host.AddComponent<T>();
                configure?.Invoke(source);
                _createdHosts[source.GetInstanceID()] = host;
                return CreateColliderObject(source, SpatialOwnership.Owned);
            }
            catch
            {
                foreach (var component in host.GetComponents<U.Collider>())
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
                if (!target.IsValid() || !U.PhysicsSceneExtensions.GetPhysicsScene(target).Equals(Scene))
                {
                    target = default;
                    for (var index = 0; index < SceneManager.sceneCount; index++)
                    {
                        var candidate = SceneManager.GetSceneAt(index);
                        if (candidate.isLoaded && U.PhysicsSceneExtensions.GetPhysicsScene(candidate).Equals(Scene))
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

            UnityBindingUtility.Engine(() => Scene.Simulate(deltaTime));
        }
    }
}
#endif
