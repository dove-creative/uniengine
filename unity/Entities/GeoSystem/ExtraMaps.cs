using System;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;

namespace BlackThunder.GeoSystem.World.Unity
{
    /// <summary>
    /// Keeps the data of user Kinds in a component of the user, which has the same fields.
    /// </summary>
    internal abstract class ExtraMap
    {
        public abstract ComponentType Component { get; }
    }

    internal abstract class ExtraMap<TValue> : ExtraMap where TValue : unmanaged
    {
        public abstract GeoList<TValue> Read(EntityManager manager, Entity target);
        public abstract void Write(EntityManager manager, Entity target, GeoList<TValue> values);

        protected void ThrowIfDifferent<TComponent>() where TComponent : unmanaged
        {
            if (UnsafeUtility.SizeOf<TValue>() != UnsafeUtility.SizeOf<TComponent>())
                throw new ArgumentException(
                    $"{typeof(TComponent).Name} does not have the same fields as {typeof(TValue).Name}.");
        }
    }

    internal class ComponentMap<TValue, TComponent> : ExtraMap<TValue>
        where TValue : unmanaged where TComponent : unmanaged, IComponentData
    {
        public override ComponentType Component => ComponentType.ReadWrite<TComponent>();


        public ComponentMap() => ThrowIfDifferent<TComponent>();

        public override GeoList<TValue> Read(EntityManager manager, Entity target)
        {
            var component = manager.GetComponentData<TComponent>(target);
            return new[] { UnsafeUtility.As<TComponent, TValue>(ref component) };
        }

        public override void Write(EntityManager manager, Entity target, GeoList<TValue> values)
        {
            var value = values[0];
            manager.AddComponentData(target, UnsafeUtility.As<TValue, TComponent>(ref value));
        }
    }

    internal class BufferMap<TValue, TElement> : ExtraMap<TValue>
        where TValue : unmanaged where TElement : unmanaged, IBufferElementData
    {
        public override ComponentType Component => ComponentType.ReadWrite<TElement>();


        public BufferMap() => ThrowIfDifferent<TElement>();

        public override GeoList<TValue> Read(EntityManager manager, Entity target) =>
            manager.GetBuffer<TElement>(target, true).Reinterpret<TValue>().AsNativeArray().ToArray();

        public override void Write(EntityManager manager, Entity target, GeoList<TValue> values)
        {
            var buffer = manager.AddBuffer<TElement>(target).Reinterpret<TValue>();
            buffer.Clear();
            foreach (var value in values) buffer.Add(value);
        }
    }
}
