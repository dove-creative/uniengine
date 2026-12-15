using System.Numerics;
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
        // Front
        public Scene OwnerScene { get; }
        public U.PhysicsScene2D Scene { get; }
        public CollisionAgency2DUnity Agency { get; private set; }
        public SpatialOwnership Ownership { get; }
        public SpatialSimulationMode SimulationMode { get; }

        // Internal
        private static readonly Dictionary<U.PhysicsScene2D, UnitySpaceContext2D> Worlds = new();
        private readonly bool _ownsScene;
        private bool _released;
        private readonly Dictionary<int, SpatialOwnership> _ownership = new();
        private long _nextRelationship;
        private readonly List<(UnityObjectReference Other, bool Trigger)> _ended = new();
        private Action<AgencyCollisionNotification<Vector2>> _publish;
        private readonly Dictionary<int, ColliderObject2DUnity> _colliderObjects = new();
        private readonly Dictionary<int, UnityObjectReference> _colliderSources = new();
        private readonly Dictionary<int, U.Object> _retired = new();
        private readonly Dictionary<int, U.GameObject> _createdHosts = new();
        private readonly HashSet<U.Rigidbody2D> _internalBodies = new(UnityReferenceComparer<U.Rigidbody2D>.Instance);


        // Content
        public UnitySpaceContext2D()
        {
            if (!U.Application.isPlaying)
                throw new NotSupportedException("Unity agencies require Play Mode.");
            OwnerScene = SceneManager.CreateScene("SpatialSystem 2D " + Guid.NewGuid().ToString("N"),
                new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            Scene = U.PhysicsSceneExtensions2D.GetPhysicsScene2D(OwnerScene);
            Ownership = SpatialOwnership.Owned;
            SimulationMode = SpatialSimulationMode.Manual;
            _ownsScene = true;
        }

        public UnitySpaceContext2D(
            U.PhysicsScene2D scene,
            SpatialOwnership? ownership,
            SpatialSimulationMode simulationMode,
            Scene owner = default)
        {
            if (!U.Application.isPlaying)
                throw new NotSupportedException("Unity agencies require Play Mode.");
            if (!scene.IsValid()) throw new ArgumentException("The physics scene is invalid.", nameof(scene));
            UnitySpatialValidation.EnumValue(simulationMode, nameof(simulationMode));
            var isDefault = scene.Equals(U.Physics2D.defaultPhysicsScene);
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
                    if (candidate.isLoaded && U.PhysicsSceneExtensions2D.GetPhysicsScene2D(candidate).Equals(scene))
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
            source && U.PhysicsSceneExtensions2D.GetPhysicsScene2D(source.gameObject.scene).Equals(Scene);

        public void Attach(CollisionAgency2DUnity agency)
        {
            // Unity may skip OnDestroy for a manager that was never activated.
            if (Worlds.TryGetValue(Scene, out var previous) && !previous.Agency) previous.Agency.Dispose();
            if (Worlds.TryGetValue(Scene, out var existing) && !existing._released)
                throw new InvalidOperationException("This physics scene already has an agency.");
            Agency = agency;
            Worlds[Scene] = this;
            SceneManager.sceneUnloaded += SceneUnloaded;

        }

        private void SceneUnloaded(Scene scene)
        {
            if (OwnerScene.IsValid() && scene == OwnerScene) Agency.Dispose();
            else Prune();
        }

        public CollisionAgencyBindings2D CreateBindings() => new(
            IsValid, RaycastAll, OverlapBox, OverlapCircle, OverlapCapsule,
            callback => { _publish = callback; return () => _publish = null; },
            CreateWorldBindings(), Release);

        public void Prune()
        {
            if (_released || !Agency.IsValid) return;
            var colliderObjects = new List<ColliderObject2DUnity>();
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

        public ColliderObject2DUnity CreateColliderObject(U.Collider2D source, SpatialOwnership ownership)
        {
            RequireSource(source);
            UnitySpatialValidation.EnumValue(ownership, nameof(ownership));
            if (source is U.CompositeCollider2D)
                throw new NotSupportedException("CompositeCollider2D is not supported.");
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
            var colliderObject = source.gameObject.AddComponent<ColliderObject2DUnity>();
            colliderObject.hideFlags = U.HideFlags.HideInInspector;
            colliderObject.Initialize(this, reference);
            _colliderObjects.Add(id, colliderObject);
            _colliderSources.Add(id, reference);
            _ownership.Add(id, ownership);
            try
            {
                reference.Connect(() => UnityBindingUtility.DestroyOwned(colliderObject));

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

        public void ValidateTrigger(U.Collider2D source, bool becomingTrigger = false)
        {
            if (!source.isTrigger && !becomingTrigger) return;

            if (source.GetComponents<U.Collider2D>().Length != 1)
                throw new NotSupportedException(
                    "Automatic trigger delivery requires one collider per trigger GameObject.");

            var body = source.attachedRigidbody;

            if (body && body.gameObject == source.gameObject)
            {
                foreach (var child in body.GetComponentsInChildren<U.Collider2D>(true))
                {
                    if (child != source && child.attachedRigidbody == body)
                        throw new NotSupportedException(
                            "Place compound-body triggers on separate child GameObjects without the owning Rigidbody.");
                }
            }
        }

        public void Trigger(U.Collider2D source, U.Collider2D other, bool entering)
        {
            if (_released || !source || !other || !source.isTrigger || !Belongs(source)) return;
            if (other.isTrigger && source.GetInstanceID() > other.GetInstanceID()) return;
            Report(source, other, true, entering ? CollisionPhase.Enter : CollisionPhase.Exit);
        }

        public void Contact(U.Collider2D source, U.Collision2D collision, CollisionPhase phase)
        {
            var first = collision.collider;
            var second = collision.otherCollider;
            if (!first || !second || source != second || second.GetInstanceID() > first.GetInstanceID()) return;
            var points = new List<ContactPoint<Vector2>>();
            if (phase != CollisionPhase.Exit)
            {
                for (var index = 0; index < collision.contactCount; index++)
                {
                    var point = collision.GetContact(index);
                    // Unity reports the normal toward the receiver (otherCollider).
                    points.Add(new ContactPoint<Vector2>(UnityBindingUtility.Common(point.point),
                        UnityBindingUtility.Common(point.normal), point.separation));
                }
            }
            Report(second, first, false, phase, points);
        }

        public void Report(U.Collider2D first, U.Collider2D second, bool trigger, CollisionPhase phase,
            IReadOnlyList<ContactPoint<Vector2>> points = null)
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
            _publish?.Invoke(new AgencyCollisionNotification<Vector2>(
                firstObject, secondObject, trigger, phase, relationship, points));
        }

        private void PrepareCollider(UnityObjectReference reference)
        {
            var source = (U.Collider2D)reference.Value;
            ValidateTrigger(source);
            ObserveFilterState(reference);
            var inactive = !source.enabled || !source.gameObject.activeInHierarchy
                || (source.attachedRigidbody && !source.attachedRigidbody.simulated);
            _ended.Clear();
            foreach (var relation in reference.Relations.Keys)
            {
                var other = relation.Other.Value as U.Collider2D;
                if (inactive || !other || relation.Trigger != (source.isTrigger || other.isTrigger))
                    _ended.Add(relation);
            }
            foreach (var (other, trigger) in _ended) reference.EndRelation(other, trigger);
        }

        private ColliderObject2DUnity FindRegistered(U.Collider2D source)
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
            var source = reference.Value as U.Collider2D;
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

        public ColliderBindings2D ColliderBindings(UnityObjectReference reference)
        {
            U.Collider2D Source() => (U.Collider2D)reference.Value;
            T Shape<T>() where T : U.Collider2D => (T)reference.Value;
            var pose = UnityBindingUtility.Property<Transform2D>(
                () => { var source = Source(); return UnityBindingUtility.Pose2D(source.transform); },
                value => { var source = Source(); UnityBindingUtility.SetPose2D(source.transform, value); });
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
            bool IsActive() => Source().gameObject.activeInHierarchy
                && (!Source().attachedRigidbody || Source().attachedRigidbody.simulated);
            void Prepare() => UnityBindingUtility.Engine(() => PrepareCollider(reference));
            SpatialProperty<N.Vector2> Vector<T>(Func<T, U.Vector2> read, Action<T, U.Vector2> write)
                where T : U.Collider2D =>
                UnityBindingUtility.Property<N.Vector2>(() => UnityBindingUtility.Common(read(Shape<T>())),
                    value => write(Shape<T>(), UnityBindingUtility.Native(value)));

            switch (reference.Value)
            {
                case U.BoxCollider2D _:
                    return new BoxColliderBindings2D(
                        Vector<U.BoxCollider2D>(box => box.size, (box, value) => box.size = value),
                        Vector<U.BoxCollider2D>(box => box.offset, (box, value) => box.offset = value), pose, enabled,
                        trigger, IsValidSource, Filter, Release, IsActive, Prepare);
                case U.CircleCollider2D _:
                    return new CircleColliderBindings2D(
                        UnityBindingUtility.Property<float>(() => Shape<U.CircleCollider2D>().radius,
                            value => Shape<U.CircleCollider2D>().radius = value),
                        Vector<U.CircleCollider2D>(circle => circle.offset, (circle, value) => circle.offset = value),
                        pose, enabled, trigger, IsValidSource, Filter, Release, IsActive, Prepare);
                case U.CapsuleCollider2D _:
                    return new CapsuleColliderBindings2D(
                        Vector<U.CapsuleCollider2D>(capsule => capsule.size, (capsule, value) => capsule.size = value),
                        Vector<U.CapsuleCollider2D>(capsule => capsule.offset,
                            (capsule, value) => capsule.offset = value),
                        UnityBindingUtility.Property<CapsuleDirection2D>(
                            () => UnityBindingUtility.Common(Shape<U.CapsuleCollider2D>().direction),
                            value => Shape<U.CapsuleCollider2D>().direction = UnityBindingUtility.Native(value)),
                        pose, enabled, trigger, IsValidSource, Filter, Release, IsActive, Prepare);
                default:
                    return new ColliderBindings2D(pose, enabled, trigger, IsValidSource, Filter, Release, IsActive,
                        Prepare);
            }
        }

        // Restores the pair blocks the logical filter added while the object was connected.
        public void DisconnectFilters(UnityObjectReference reference) => RestoreFilters(reference);

        public IReadOnlyList<AgencyRaycastHit<Vector2>> RaycastScreen(ScreenRayProjection projection)
        {
            var ray = new U.Ray(UnityBindingUtility.Native(projection.Origin), UnityBindingUtility.Native(projection.Direction));
            return Convert(UnityBindingUtility.QueryAll<U.RaycastHit2D>(buffer =>
                Scene.GetRayIntersection(ray, projection.MaxDistance, buffer, ~0)));
        }

        private IReadOnlyList<AgencyRaycastHit<Vector2>> RaycastAll(
            N.Vector2 origin, N.Vector2 direction, float distance, SpatialQueryFilter filter)
        {
            var native = UnityBindingUtility.QueryAll<U.RaycastHit2D>(buffer =>
                Scene.Raycast(UnityBindingUtility.Native(origin), UnityBindingUtility.Native(direction),
                    distance, UnityBindingUtility.Filter(filter), buffer));
            return Convert(native);
        }

        private IReadOnlyList<AgencyRaycastHit<Vector2>> Convert(U.RaycastHit2D[] native)
        {
            var result = new List<AgencyRaycastHit<Vector2>>(native.Length);

            foreach (var hit in native)
            {
                var colliderObject = FindRegistered(hit.collider);
                if (colliderObject != null)
                    result.Add(new AgencyRaycastHit<Vector2>(colliderObject,
                        UnityBindingUtility.Common(hit.point), UnityBindingUtility.Common(hit.normal), hit.distance));
            }

            return result;
        }

        private IReadOnlyList<IColliderObject2D> Convert(U.Collider2D[] sources)
        {
            var result = new List<IColliderObject2D>(sources.Length);

            foreach (var source in sources)
            {
                var colliderObject = FindRegistered(source);
                if (colliderObject != null) result.Add(colliderObject);
            }

            return result;
        }

        private IReadOnlyList<IColliderObject2D> OverlapBox(
            Transform2D pose,
            N.Vector2 size,
            SpatialQueryFilter filter) =>
            Convert(UnityBindingUtility.QueryAll<U.Collider2D>(buffer =>
                Scene.OverlapBox(UnityBindingUtility.Native(pose.Position), UnityBindingUtility.Native(size),
                    pose.Rotation, UnityBindingUtility.Filter(filter), buffer)));

        private IReadOnlyList<IColliderObject2D> OverlapCircle(
            N.Vector2 center,
            float radius,
            SpatialQueryFilter filter) =>
            Convert(UnityBindingUtility.QueryAll<U.Collider2D>(buffer =>
                Scene.OverlapCircle(
                    UnityBindingUtility.Native(center),
                    radius,
                    UnityBindingUtility.Filter(filter),
                    buffer)));

        private IReadOnlyList<IColliderObject2D> OverlapCapsule(
            Transform2D pose, N.Vector2 size, CapsuleDirection2D direction, SpatialQueryFilter filter) =>
            Convert(UnityBindingUtility.QueryAll<U.Collider2D>(buffer =>
                Scene.OverlapCapsule(UnityBindingUtility.Native(pose.Position), UnityBindingUtility.Native(size),
                    UnityBindingUtility.Native(direction), pose.Rotation, UnityBindingUtility.Filter(filter), buffer)));

    }
}
