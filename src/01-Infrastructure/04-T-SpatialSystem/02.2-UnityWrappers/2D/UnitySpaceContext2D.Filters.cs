#if UNITY_2022_3_OR_NEWER
using System;
using System.Collections.Generic;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    internal partial class UnitySpaceContext2D
    {
        private readonly Dictionary<UnityObjectReference, (uint Layers, uint Masks)> _filters = new();
        private readonly HashSet<UnityObjectReference> _dirtyFilters = new();
        private readonly Dictionary<UnityObjectReference, bool> _filterActive = new();
        private readonly Dictionary<UnityObjectReference, HashSet<UnityObjectReference>> _nativeIgnoredPairs = new();
        private readonly Dictionary<UnityObjectReference, HashSet<UnityObjectReference>> _overriddenPairs = new();


        private void SetFilter(UnityObjectReference reference, uint layers, uint masks)
        {
            _filters[reference] = (layers, masks);
            MarkFilterDirty(reference);
        }

        public void MarkFilterDirty(UnityObjectReference reference)
        {
            if (!_released) _dirtyFilters.Add(reference);
        }

        private bool IsActive(U.Collider2D source) => source && source.enabled && source.gameObject.activeInHierarchy
            && (!source.attachedRigidbody || source.attachedRigidbody.simulated);

        private void ObserveFilterState(UnityObjectReference reference)
        {
            var active = IsActive(reference.Value as U.Collider2D);
            if (!_filterActive.TryGetValue(reference, out var previous) || previous != active)
                MarkFilterDirty(reference);
            _filterActive[reference] = active;
        }

        public void ApplyDirtyFilters()
        {
            var dirty = new List<UnityObjectReference>(_dirtyFilters);
            _dirtyFilters.Clear();
            var processed = new HashSet<(int, int)>();
            foreach (var reference in dirty)
            {
                if (!(reference.Value is U.Collider2D first) || !first
                    || !_colliders.TryGetValue(reference.Id, out var firstComponent) || firstComponent.Handle == null)
                    continue;
                foreach (var other in _colliderSources.Values)
                {
                    if (ReferenceEquals(reference, other) || !(other.Value is U.Collider2D second) || !second
                        || !_colliders.TryGetValue(other.Id, out var secondComponent) || secondComponent.Handle == null)
                        continue;
                    var key = reference.Id < other.Id ? (reference.Id, other.Id) : (other.Id, reference.Id);
                    if (!processed.Add(key)) continue;
                    if (!_filters.TryGetValue(reference, out var firstFilter)
                        || !_filters.TryGetValue(other, out var secondFilter)) continue;
                    var allowed = (firstFilter.Layers & secondFilter.Masks) != 0
                        && (secondFilter.Layers & firstFilter.Masks) != 0;
                    var overridden = _overriddenPairs.TryGetValue(reference, out var pairs) && pairs.Contains(other);
                    var nativeIgnored = _nativeIgnoredPairs.TryGetValue(reference, out var nativePairs)
                        && nativePairs.Contains(other);
                    if (!overridden && !nativeIgnored && U.Physics2D.GetIgnoreCollision(first, second))
                    {
                        RememberNativeIgnore(reference, other);
                        nativeIgnored = true;
                    }
                    if (nativeIgnored)
                    {
                        if (IsActive(first) && IsActive(second) && !U.Physics2D.GetIgnoreCollision(first, second))
                            U.Physics2D.IgnoreCollision(first, second, true);
                        continue;
                    }
                    if (!allowed)
                    {
                        // Remember only pairs we changed from allowed to ignored; native ignores remain independent.
                        if (!overridden && !U.Physics2D.GetIgnoreCollision(first, second))
                        {
                            TrackOverride(reference, other);
                            overridden = true;
                        }
                        if (overridden && IsActive(first) && IsActive(second)
                            && !U.Physics2D.GetIgnoreCollision(first, second))
                            U.Physics2D.IgnoreCollision(first, second, true);
                        reference.EndRelation(other, false);
                        reference.EndRelation(other, true);
                    }
                    else if (overridden && IsActive(first) && IsActive(second))
                    {
                        if (U.Physics2D.GetIgnoreCollision(first, second)) U.Physics2D.IgnoreCollision(first,
                            second, false);
                        ForgetOverride(reference, other);
                    }
                }
            }
        }

        private void RememberNativeIgnore(UnityObjectReference first, UnityObjectReference second)
        {
            if (!_nativeIgnoredPairs.TryGetValue(first, out var firstPairs))
                _nativeIgnoredPairs.Add(first, firstPairs = new HashSet<UnityObjectReference>());
            if (!_nativeIgnoredPairs.TryGetValue(second, out var secondPairs))
                _nativeIgnoredPairs.Add(second, secondPairs = new HashSet<UnityObjectReference>());
            firstPairs.Add(second);
            secondPairs.Add(first);
        }

        private void TrackOverride(UnityObjectReference first, UnityObjectReference second)
        {
            if (!_overriddenPairs.TryGetValue(first, out var firstPairs))
                _overriddenPairs.Add(first, firstPairs = new HashSet<UnityObjectReference>());
            if (!_overriddenPairs.TryGetValue(second, out var secondPairs))
                _overriddenPairs.Add(second, secondPairs = new HashSet<UnityObjectReference>());
            firstPairs.Add(second);
            secondPairs.Add(first);
        }

        private void ForgetOverride(UnityObjectReference first, UnityObjectReference second)
        {
            if (_overriddenPairs.TryGetValue(first, out var firstPairs))
            {
                firstPairs.Remove(second);
                if (firstPairs.Count == 0) _overriddenPairs.Remove(first);
            }
            if (_overriddenPairs.TryGetValue(second, out var secondPairs))
            {
                secondPairs.Remove(first);
                if (secondPairs.Count == 0) _overriddenPairs.Remove(second);
            }
        }

        private void RestoreFilters(UnityObjectReference reference)
        {
            _dirtyFilters.Remove(reference);
            _filterActive.Remove(reference);
            _filters.Remove(reference);
            if (_nativeIgnoredPairs.TryGetValue(reference, out var nativePairs))
            {
                foreach (var other in nativePairs)
                    if (_nativeIgnoredPairs.TryGetValue(other, out var partners)) partners.Remove(reference);
                _nativeIgnoredPairs.Remove(reference);
            }
            if (!_overriddenPairs.TryGetValue(reference, out var pairs)) return;
            var cleanup = new List<Action>();
            foreach (var other in new List<UnityObjectReference>(pairs))
            {
                var first = reference.Value as U.Collider2D;
                var second = other.Value as U.Collider2D;
                ForgetOverride(reference, other);
                if (first && second) cleanup.Add(() => U.Physics2D.IgnoreCollision(first, second, false));
            }
            UnityBindingUtility.RunAll(cleanup);
        }
    }
}
#endif
