using System.Collections.Generic;
using U = UnityEngine;

namespace BlackThunder.UniEngine.SpatialSystem.Unity
{
    internal partial class UnitySpaceContext3D
    {
        // Unity clamps 3D priorities to 64, but a collider with 64 does not even win over the default 0.
        private const int HighestPriority = 63;
        private readonly Dictionary<UnityObjectReference, (uint Layers, uint Masks)> _filters = new();
        // The overrides each source had before its filter was applied.
        private readonly Dictionary<UnityObjectReference, (int Include, int Exclude, int Priority)> _overrides = new();


        // Unity decides every pair from the layer and the overrides of its colliders, so each collider is set once.
        private void SetFilter(UnityObjectReference reference, uint layers, uint masks)
        {
            var source = (U.Collider)reference.Value;
            if (!_overrides.TryGetValue(reference, out var original))
            {
                original = (source.includeLayers, source.excludeLayers, source.layerOverridePriority);
                _overrides.Add(reference, original);
            }

            _filters[reference] = (layers, masks);
            var meetsEveryLayer = layers == uint.MaxValue;
            if (!meetsEveryLayer) UnityBindingUtility.SetLayer(source.gameObject, layers);

            // The highest priority makes the choice of a wall, or of a collider without masks, win every pair.
            SetOverrides(source, meetsEveryLayer ? ~0 : original.Include, original.Exclude | (int)~masks,
                meetsEveryLayer || masks == 0U ? HighestPriority : original.Priority);
        }

        // Writes only what differs, so an unchanged filter cannot disturb the current contacts.
        private void SetOverrides(U.Collider source, int include, int exclude, int priority)
        {
            if (source.includeLayers != include) source.includeLayers = include;
            if (source.excludeLayers != exclude) source.excludeLayers = exclude;
            if (source.layerOverridePriority != priority) source.layerOverridePriority = priority;
        }

        private bool Allows(UnityObjectReference first, UnityObjectReference second)
        {
            if (!_filters.TryGetValue(first, out var firstFilter)
                || !_filters.TryGetValue(second, out var secondFilter))
                return true;

            return (LayersOf(first, firstFilter.Layers) & secondFilter.Masks) != 0U
                && (LayersOf(second, secondFilter.Layers) & firstFilter.Masks) != 0U;
        }

        // Colliders on one GameObject share its layer, so the object knows the layer in use.
        private uint LayersOf(UnityObjectReference reference, uint layers) =>
            layers != uint.MaxValue && reference.Value is U.Collider source && source
                ? UnityBindingUtility.Layers(source.gameObject) : layers;

        // Restores the overrides; the layer stays, like every value the consumer set through the handle.
        public void RestoreFilter(UnityObjectReference reference)
        {
            _filters.Remove(reference);
            if (!_overrides.TryGetValue(reference, out var original)) return;

            _overrides.Remove(reference);
            if (reference.Value is U.Collider source && source)
                SetOverrides(source, original.Include, original.Exclude, original.Priority);
        }
    }
}
