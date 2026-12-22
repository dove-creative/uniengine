using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Turns the entities of one Kind into objects of the domain, and those objects back into entities.
    /// </summary>
    public abstract class GeoConverter
    {
        // Front
        public string Kind { get; }
        public GeoEntity Entity { get; }
        /// <summary>
        /// The exact type of the objects.
        /// </summary>
        public Type Type { get; }
        /// <summary>
        /// Whether a Shaper of this Kind decides where its Segments start and end.
        /// </summary>
        public virtual bool MovesEnds => false;
        /// <summary>
        /// Whether the Kind points to entities with data of its own, which CollectReferences then has to tell.
        /// </summary>
        public virtual bool HasOwnReferences => false;


        // Content
        protected GeoConverter(string kind, GeoEntity entity, Type type)
        {
            Kind = string.IsNullOrEmpty(kind) ? throw new ArgumentException("A Kind is required.", nameof(kind)) : kind;
            Entity = entity;
            Type = type ?? throw new ArgumentNullException(nameof(type));
        }

        /// <summary>
        /// Makes the object of an entity. The ends of a Segment are connected later, in the order of its Nodes.
        /// </summary>
        public abstract object Create(GeoObjectReader reader, ulong id);
        public abstract void Write(GeoObjectWriter writer, ulong id, object target);
        public virtual void CollectReferences(IGeoEcsWorld world, ulong id, ICollection<ulong> references) { }

        /// <summary>
        /// Whether the object came to its end while it was edited, so that its entity has to go too.
        /// </summary>
        public virtual bool IsGone(object target) => target is ILifecycleSubject { IsDisposed: true };
    }

    public abstract class GeoConverter<TObject, TData> : GeoConverter where TObject : class where TData : GeoData
    {
        protected GeoConverter(string kind, GeoEntity entity) : base(kind, entity, typeof(TObject)) { }

        public override object Create(GeoObjectReader reader, ulong id) =>
            Create(reader, id, reader.World.TryGet<TData>(id, out var data) ? data
                : throw new InvalidOperationException($"Entity {id} has no {typeof(TData).Name}."));

        public override void Write(GeoObjectWriter writer, ulong id, object target) =>
            writer.Set(id, Write(writer, id, (TObject)target));

        protected abstract TObject Create(GeoObjectReader reader, ulong id, TData data);
        /// <summary>
        /// Reads the values of the object. Data that is not in them goes to the writer.
        /// </summary>
        protected abstract TData Write(GeoObjectWriter writer, ulong id, TObject target);
    }
}
