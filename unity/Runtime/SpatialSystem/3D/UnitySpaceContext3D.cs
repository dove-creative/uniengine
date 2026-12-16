using System.Numerics;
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
        // Front
        public Scene OwnerScene { get; }
        public U.PhysicsScene Scene { get; }
        public CollisionAgency3DUnity Agency { get; private set; }
        public SpatialOwnership Ownership { get; }
        public SpatialSimulationMode SimulationMode { get; }

        // Internal
        private static readonly Dictionary<U.PhysicsScene, UnitySpaceContext3D> Worlds = new();
        private readonly bool _ownsScene;
        private bool _released;
        private readonly Dictionary<int, SpatialOwnership> _ownership = new();
        private long _nextRelationship;
        private readonly List<(UnityObjectReference Other, bool Trigger)> _ended = new();
        private Action<AgencyCollisionNotification<Vector3>> _publish;
        private readonly Dictionary<int, ColliderObject3DUnity> _colliderObjects = new();
        private readonly Dictionary<int, UnityObjectReference> _colliderSources = new();
        private readonly Dictionary<int, U.Object> _retired = new();
        private readonly Dictionary<int, U.GameObject> _createdHosts = new();
        private readonly HashSet<U.Rigidbody> _internalBodies = new(UnityReferenceComparer<U.Rigidbody>.Instance);


        // Content
        public UnitySpaceContext3D()
        {
            if (!U.Application.isPlaying)
                throw new NotSupportedException("Unity agencies require Play Mode.");
            OwnerScene = SceneManager.CreateScene("SpatialSystem 3D " + Guid.NewGuid().ToString("N"),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            Scene = U.PhysicsSceneExtensions.GetPhysicsScene(OwnerScene);
            Ownership = SpatialOwnership.Owned;
            SimulationMode = SpatialSimulationMode.Manual;
            _ownsScene = true;
        }

        public UnitySpaceContext3D(
            U.PhysicsScene scene,
            SpatialOwnership? ownership,
            SpatialSimulationMode simulationMode,
            Scene owner = default)
        {
            if (!U.Application.isPlaying)
                throw new NotSupportedException("Unity agencies require Play Mode.");
            if (!scene.IsValid()) throw new ArgumentException("The physics scene is invalid.", nameof(scene));
            UnitySpatialValidation.EnumValue(simulationMode, nameof(simulationMode));
            var isDefault = scene.Equals(U.Physics.defaultPhysicsScene);
            Ownership = ownership ?? (isDefault ? SpatialOwnership.Borrowed : SpatialOwnership.Owned);
            UnitySpatialValidation.EnumValue(Ownership, nameof(ownership));
            if (isDefault && Ownership == SpatialOwnership.Owned)
                throw new ArgumentException("Unity owns the default physics scene.", nameof(ownership));
            if (isDefault && simulationMode == SpatialSimulationMode.Manual)
                throw new NotSupportedException("The default physics scene must be advanced externally.");
            Scene = scene;
            SimulationMode = simulationMode;
            // The manager already knows its scene during Awake, before loading has completed.
            if (!isDefault && owner.IsValid()) OwnerScene = owner;
            else if (!isDefault)
            {
                for (var index = 0; index < SceneManager.sceneCount; index++)
                {
                    var candidate = SceneManager.GetSceneAt(index);
                    if (candidate.isLoaded && U.PhysicsSceneExtensions.GetPhysicsScene(candidate).Equals(scene))
                    {
                        OwnerScene = candidate;
                        break;
                    }
                }
                if (!OwnerScene.IsValid())
                    throw new ArgumentException("The owning scene must be loaded.", nameof(scene));
            }
            _ownsScene = Ownership == SpatialOwnership.Owned;
        }

        public bool IsValid() => !_released && Scene.IsValid();

        public bool Belongs(U.Component source) =>
            source && U.PhysicsSceneExtensions.GetPhysicsScene(source.gameObject.scene).Equals(Scene);

        public void Attach(CollisionAgency3DUnity agency)
        {
            // Unity may skip OnDestroy for a manager that was never activated.
            if (Worlds.TryGetValue(Scene, out var previous) && !previous.Agency) previous.Agency.Dispose();
            if (Worlds.TryGetValue(Scene, out var existing) && !existing._released)
                throw new InvalidOperationException("This physics scene already has an agency.");
            Agency = agency;
            Worlds[Scene] = this;
            SceneManager.sceneUnloaded += SceneUnloaded;
            U.Physics.ContactEvent += Contacts;
        }

        private void SceneUnloaded(Scene scene)
        {
            if (OwnerScene.IsValid() && scene == OwnerScene) Agency.Dispose();
            else Prune();
        }

        public CollisionAgencyBindings3D CreateBindings() => new(
            IsValid, RaycastAll, OverlapPoint, OverlapBox, OverlapSphere, OverlapCapsule,
            callback => { _publish = callback; return () => _publish = null; },
            CreateWorldBindings(), Release);

        public void Prune()
        {
            if (_released || !Agency.IsValid) return;
            var colliderObjects = new List<ColliderObject3DUnity>();
            colliderObjects.AddRange(_colliderObjects.Values);
            var cleanup = new List<Action>();
            foreach (var colliderObject in colliderObjects) cleanup.Add(() => { _ = colliderObject.IsValid; });
            foreach (var action in cleanup) action();
            foreach (var pair in new List<KeyValuePair<int, U.Object>>(_retired))
            {
                if (!pair.Value) _retired.Remove(pair.Key);
            }
            _internalBodies.RemoveWhere(body => !body);
        }

        private bool Retired(U.Object source) => source && _retired.TryGetValue(
            source.GetInstanceID(),
            out var previous)
            && ReferenceEquals(previous, source);

        public ColliderObject3DUnity CreateColliderObject(U.Collider source, SpatialOwnership ownership)
        {
            RequireSource(source);
            UnitySpatialValidation.EnumValue(ownership, nameof(ownership));

            if (Retired(source)) throw new ObjectDisposedException("Collider");
            ValidateTrigger(source);
            var id = source.GetInstanceID();
            if (_colliderObjects.TryGetValue(id, out var existing))
            {
                if (existing.IsValid)
                    throw new InvalidOperationException("The native collider is already registered.");
                existing.Dispose();
            }
            var created = _createdHosts.ContainsKey(id);
            if (created)
            {
                EnsureDriver(source);
            }
            var reference = new UnityObjectReference(source);
            var colliderObject = source.gameObject.AddComponent<ColliderObject3DUnity>();
            colliderObject.hideFlags = U.HideFlags.HideInInspector;
            colliderObject.Initialize(this, reference);
            _colliderObjects.Add(id, colliderObject);
            _colliderSources.Add(id, reference);
            _ownership.Add(id, ownership);
            try
            {
                reference.Connect(() => UnityBindingUtility.DestroyOwned(colliderObject));
                var providesContacts = source.providesContacts;
                reference.Connect(() => { if (source) source.providesContacts = providesContacts; });
                source.providesContacts = true;
                return colliderObject;
            }
            catch { colliderObject.Dispose(); throw; }
        }

        private void RequireSource(U.Component source)
        {
            if (!Agency.IsValid) throw new ObjectDisposedException(nameof(Agency));
            if (!source) throw new ArgumentNullException(nameof(source));
            if (!Belongs(source))
                throw new ArgumentException("Only colliders in this physics scene can be connected.", nameof(source));
        }

        public void ValidateTrigger(U.Collider source, bool becomingTrigger = false)
        {
            if (!source.isTrigger && !becomingTrigger) return;

            if (source.GetComponents<U.Collider>().Length != 1)
                throw new NotSupportedException(
                    "Automatic trigger delivery requires one collider per trigger GameObject.");

            var body = source.attachedRigidbody;

            if (body && body.gameObject == source.gameObject)
            {
                foreach (var child in body.GetComponentsInChildren<U.Collider>(true))
                {
                    if (child != source && child.attachedRigidbody == body)
                        throw new NotSupportedException(
                            "Place compound-body triggers on separate child GameObjects without the owning Rigidbody.");
                }
            }
        }

        public void Trigger(U.Collider source, U.Collider other, bool entering)
        {
            if (_released || !source || !other || !source.isTrigger || !Belongs(source)) return;
            if (other.isTrigger && source.GetInstanceID() > other.GetInstanceID()) return;
            Report(source, other, true, entering ? CollisionPhase.Enter : CollisionPhase.Exit);
        }


        public void Report(U.Collider first, U.Collider second, bool trigger, CollisionPhase phase,
            IReadOnlyList<ContactPoint<Vector3>> points = null)
        {
            if (_released || !first || !second || first == second) return;
            if (!Belongs(first) || !Belongs(second) || Retired(first) || Retired(second)) return;
            if (!_colliderObjects.TryGetValue(first.GetInstanceID(), out var firstObject)
                || !_colliderObjects.TryGetValue(second.GetInstanceID(), out var secondObject)) return;
            var firstSource = _colliderSources[first.GetInstanceID()];
            var secondSource = _colliderSources[second.GetInstanceID()];
            if (!ReferenceEquals(firstSource.Value, first) || !ReferenceEquals(secondSource.Value, second)) return;
            if (!firstSource.Relations.TryGetValue((secondSource, trigger), out var relationship))
            {
                if (phase != CollisionPhase.Enter) return;
                relationship = ++_nextRelationship;
                firstSource.StartRelation(secondSource, trigger, relationship);
            }
            if (phase == CollisionPhase.Exit) firstSource.EndRelation(secondSource, trigger);
            _publish?.Invoke(new AgencyCollisionNotification<Vector3>(
                firstObject, secondObject, trigger, phase, relationship, points));
        }

        private void PrepareCollider(UnityObjectReference reference)
        {
            var source = (U.Collider)reference.Value;
            ValidateTrigger(source);
            ObserveFilterState(reference);
            var inactive = !source.enabled || !source.gameObject.activeInHierarchy;
            _ended.Clear();
            foreach (var relation in reference.Relations.Keys)
            {
                var other = relation.Other.Value as U.Collider;
                if (inactive || !other || relation.Trigger != (source.isTrigger || other.isTrigger))
                    _ended.Add(relation);
            }
            foreach (var (other, trigger) in _ended) reference.EndRelation(other, trigger);
        }

        private ColliderObject3DUnity FindRegistered(U.Collider source)
        {
            if (!source || Retired(source)) return null;
            var id = source.GetInstanceID();
            if (!_colliderSources.TryGetValue(id, out var reference) || !ReferenceEquals(reference.Value, source))
                return null;
            return _colliderObjects.TryGetValue(id, out var colliderObject) && colliderObject.IsValid
                ? colliderObject : null;
        }

        private void ReleaseCollider(UnityObjectReference reference)
        {
            var source = reference.Value as U.Collider;
            RestoreFilters(reference);
            reference.EndRelations();
            if (_colliderSources.TryGetValue(reference.Id, out var current) && ReferenceEquals(current, reference))
            {
                _colliderSources.Remove(reference.Id);
                _colliderObjects.Remove(reference.Id);
            }
            var cleanup = new List<Action> { reference.Release };
            _ownership.TryGetValue(reference.Id, out var ownership);
            _ownership.Remove(reference.Id);
            if (ownership == SpatialOwnership.Borrowed)
            {
                UnityBindingUtility.RunAll(cleanup);
                return;
            }
            _createdHosts.TryGetValue(reference.Id, out var host);
            _createdHosts.Remove(reference.Id);
            if (source)
            {
                _retired[reference.Id] = source;
                cleanup.Add(() => { if (source) source.enabled = false; });
                if (host && source.attachedRigidbody && source.attachedRigidbody.gameObject == host
                    && _internalBodies.Contains(source.attachedRigidbody))
                    _internalBodies.Remove(source.attachedRigidbody);
            }
            if (host) cleanup.Add(() =>
            {
                if (!host) return;
                host.SetActive(false);
                UnityBindingUtility.DestroyOwned(host);
            });
            else if (source) cleanup.Add(() => UnityBindingUtility.DestroyOwned(source));
            UnityBindingUtility.RunAll(cleanup);
        }

        private void Release()
        {
            if (_released) return;
            _released = true;
            if (Worlds.TryGetValue(Scene, out var registered) && ReferenceEquals(registered, this))
                Worlds.Remove(Scene);
            _publish = null;
            SceneManager.sceneUnloaded -= SceneUnloaded;
            U.Physics.ContactEvent -= Contacts;
            var cleanup = new List<Action>();
            foreach (var reference in _colliderSources.Values) cleanup.Add(reference.Release);
            _colliderObjects.Clear();
            _colliderSources.Clear();
            _createdHosts.Clear();
            _ownership.Clear();
            _internalBodies.Clear();
            _retired.Clear();
            cleanup.Add(() =>
            {
                if (_ownsScene && OwnerScene.IsValid() && OwnerScene.isLoaded)
                    SceneManager.UnloadSceneAsync(OwnerScene);
            });
            UnityBindingUtility.RunAll(cleanup);
        }

        public ColliderBindings3D ColliderBindings(UnityObjectReference reference)
        {
            U.Collider Source() => (U.Collider)reference.Value;
            T Shape<T>() where T : U.Collider => (T)reference.Value;
            var pose = UnityBindingUtility.Property<Transform3D>(
                () => { var source = Source(); return UnityBindingUtility.Pose3D(source.transform); },
                value => { var source = Source(); UnityBindingUtility.SetPose3D(source.transform, value); });
            var enabled = UnityBindingUtility.Property<bool>(() => Source().enabled, value =>
            {
                var source = Source();
                source.enabled = value;
            });
            var trigger = UnityBindingUtility.Property<bool>(() => Source().isTrigger, value =>
            {
                var source = Source();
                if (value) ValidateTrigger(source, true);
                if (source.isTrigger == value) return;
                source.isTrigger = value;
            });
            bool IsValidSource() => IsValid() && Source() && Belongs(Source());
            void Filter(uint layers, uint masks) => SetFilter(reference, layers, masks);
            void Release() => ReleaseCollider(reference);
            bool IsActive() => Source().gameObject.activeInHierarchy;
            void Prepare() => UnityBindingUtility.Engine(() => PrepareCollider(reference));
            SpatialProperty<N.Vector3> Vector<T>(Func<T, U.Vector3> read, Action<T, U.Vector3> write)
                where T : U.Collider =>
                UnityBindingUtility.Property<N.Vector3>(() => UnityBindingUtility.Common(read(Shape<T>())),
                    value => write(Shape<T>(), UnityBindingUtility.Native(value)));

            switch (reference.Value)
            {
                case U.BoxCollider _:
                    return new BoxColliderBindings3D(
                        Vector<U.BoxCollider>(box => box.size, (box, value) => box.size = value),
                        Vector<U.BoxCollider>(box => box.center, (box, value) => box.center = value), pose, enabled,
                        trigger, IsValidSource, Filter, Release, IsActive, Prepare);
                case U.SphereCollider _:
                    return new SphereColliderBindings3D(
                        UnityBindingUtility.Property<float>(() => Shape<U.SphereCollider>().radius,
                            value => Shape<U.SphereCollider>().radius = value),
                        Vector<U.SphereCollider>(sphere => sphere.center, (sphere, value) => sphere.center = value),
                        pose, enabled, trigger, IsValidSource, Filter, Release, IsActive, Prepare);
                case U.CapsuleCollider _:
                    return new CapsuleColliderBindings3D(
                        UnityBindingUtility.Property<float>(() => Shape<U.CapsuleCollider>().radius,
                            value => Shape<U.CapsuleCollider>().radius = value),
                        UnityBindingUtility.Property<float>(() => Shape<U.CapsuleCollider>().height,
                            value => Shape<U.CapsuleCollider>().height = value),
                        Vector<U.CapsuleCollider>(capsule => capsule.center,
                            (capsule, value) => capsule.center = value),
                        UnityBindingUtility.Property<CapsuleDirection3D>(
                            () => (CapsuleDirection3D)Shape<U.CapsuleCollider>().direction,
                            value => Shape<U.CapsuleCollider>().direction = (int)value),
                        pose, enabled, trigger, IsValidSource, Filter, Release, IsActive, Prepare);
                default:
                    return new ColliderBindings3D(pose, enabled, trigger, IsValidSource, Filter, Release, IsActive,
                        Prepare);
            }
        }

        // Restores the pair blocks the logical filter added while the object was connected.
        public void DisconnectFilters(UnityObjectReference reference) => RestoreFilters(reference);

        private IReadOnlyList<AgencyRaycastHit<Vector3>> RaycastAll(
            N.Vector3 origin, N.Vector3 direction, float distance, SpatialQueryFilter filter)
        {
            var native = UnityBindingUtility.QueryAll<U.RaycastHit>(buffer =>
                Scene.Raycast(UnityBindingUtility.Native(origin), UnityBindingUtility.Native(direction),
                    buffer, distance, -1, UnityBindingUtility.TriggerFilter(filter)));
            var result = new List<AgencyRaycastHit<Vector3>>(native.Length);

            foreach (var hit in native)
            {
                var colliderObject = FindRegistered(hit.collider);
                if (colliderObject != null)
                    result.Add(new AgencyRaycastHit<Vector3>(colliderObject,
                        UnityBindingUtility.Common(hit.point), UnityBindingUtility.Common(hit.normal), hit.distance));
            }

            return result;
        }

        private IReadOnlyList<IColliderObject3D> Convert(U.Collider[] sources)
        {
            var result = new List<IColliderObject3D>(sources.Length);

            foreach (var source in sources)
            {
                var colliderObject = FindRegistered(source);
                if (colliderObject != null) result.Add(colliderObject);
            }

            return result;
        }

        // Unity has no point query in 3D; a sphere without a radius finds what contains its center.
        private IReadOnlyList<IColliderObject3D> OverlapPoint(N.Vector3 point, SpatialQueryFilter filter) =>
            OverlapSphere(point, 0f, filter);

        private IReadOnlyList<IColliderObject3D> OverlapBox(
            Transform3D pose,
            N.Vector3 size,
            SpatialQueryFilter filter) =>
            Convert(UnityBindingUtility.QueryAll<U.Collider>(buffer =>
                Scene.OverlapBox(UnityBindingUtility.Native(pose.Position), UnityBindingUtility.Native(size * 0.5f),
                    buffer, UnityBindingUtility.Native(pose.Rotation),
                    -1, UnityBindingUtility.TriggerFilter(filter))));

        private IReadOnlyList<IColliderObject3D> OverlapSphere(
            N.Vector3 center,
            float radius,
            SpatialQueryFilter filter) =>
            Convert(UnityBindingUtility.QueryAll<U.Collider>(buffer =>
                Scene.OverlapSphere(UnityBindingUtility.Native(center), radius, buffer,
                    -1, UnityBindingUtility.TriggerFilter(filter))));

        private IReadOnlyList<IColliderObject3D> OverlapCapsule(
            N.Vector3 firstCenter, N.Vector3 secondCenter, float radius, SpatialQueryFilter filter) =>
            Convert(UnityBindingUtility.QueryAll<U.Collider>(buffer =>
                Scene.OverlapCapsule(UnityBindingUtility.Native(firstCenter), UnityBindingUtility.Native(secondCenter),
                    radius, buffer, -1, UnityBindingUtility.TriggerFilter(filter))));


        private void Contacts(
            U.PhysicsScene scene,
            global::Unity.Collections.NativeArray<U.ContactPairHeader>.ReadOnly headers)
        {
            if (_released || !scene.Equals(Scene)) return;

            var notifications = new List<Action>();

            for (var headerIndex = 0; headerIndex < headers.Length; headerIndex++)
            {
                var header = headers[headerIndex];
#if UNITY_6000_0_OR_NEWER
                var count = header.pairCount;
#else
                var count = header.PairCount;
#endif
                for (var pairIndex = 0; pairIndex < count; pairIndex++)
                {
                    var pair = header.GetContactPair(pairIndex);
#if UNITY_6000_0_OR_NEWER
                    var first = pair.collider;
                    var second = pair.otherCollider;
                    var entering = pair.isCollisionEnter;
                    var exiting = pair.isCollisionExit;
#else
                    var first = pair.Collider;
                    var second = pair.OtherCollider;
                    var entering = pair.IsCollisionEnter;
                    var exiting = pair.IsCollisionExit;
#endif
                    var points = new List<ContactPoint<Vector3>>();
#if UNITY_6000_0_OR_NEWER
                    var pointCount = pair.contactCount;
                    var staying = pair.isCollisionStay;
#else
                    var pointCount = pair.ContactCount;
                    var staying = pair.IsCollisionStay;
#endif
                    if (!exiting)
                    {
                        for (var pointIndex = 0; pointIndex < pointCount; pointIndex++)
                        {
                            var point = pair.GetContactPoint(pointIndex);
#if UNITY_6000_0_OR_NEWER
                            points.Add(new ContactPoint<Vector3>(UnityBindingUtility.Common(point.position),
                                UnityBindingUtility.Common(point.normal), point.separation));
#else
                            points.Add(new ContactPoint<Vector3>(UnityBindingUtility.Common(point.Position),
                                UnityBindingUtility.Common(point.Normal), point.Separation));
#endif
                        }
                    }
                    if (entering) notifications.Add(() => Report(first, second, false, CollisionPhase.Enter, points));
                    else if (staying) notifications.Add(() => Report(first, second, false, CollisionPhase.Stay,
                        points));
                    if (exiting) notifications.Add(() => Report(first, second, false, CollisionPhase.Exit));
                }
            }

            UnityBindingUtility.RunAll(notifications);
        }
    }
}
