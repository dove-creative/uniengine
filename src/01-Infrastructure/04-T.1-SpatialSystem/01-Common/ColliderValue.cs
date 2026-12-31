using System;

namespace BlackThunder.UniEngine.SpatialSystem
{
    internal interface IColliderValue
    {
        void Apply();
        void Unbind();
    }

    // A handle value that follows its collider or rigidbody object, or is reserved until the object applies it.
    internal sealed class ColliderValue<T> : IColliderValue
    {
        public SpatialProperty<T> Binding { get; set; }
        public bool IsReserved { get; private set; }
        public T Reserved { get; private set; }


        public void Reserve(T value)
        {
            Reserved = value;
            IsReserved = true;
        }

        // Consumes the reservation, for an object created from the reserved value.
        public T Take()
        {
            if (!IsReserved) throw new InvalidOperationException("The value has not been reserved.");

            var value = Reserved;
            Clear();
            return value;
        }

        public void Clear()
        {
            Reserved = default;
            IsReserved = false;
        }

        public void Apply()
        {
            if (!IsReserved || Binding == null) return;

            var value = Reserved;
            Binding.Write(value);
            Clear();
        }

        public void Unbind() => Binding = null;
    }
}
