using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    public sealed class ColliderObject2DRapier : ColliderObject2D
    {
        internal RapierCollider2D Source { get; }


        internal ColliderObject2DRapier(RapierSpaceContext2D context, RapierCollider2D source)
            : base(context.Agency, context.ColliderBindings(source))
        {
            Source = source;
            source.ColliderObject = this;
        }

        public override ColliderHandle<Vector2> CreateHandle(CollisionSpace<Vector2> space, object subject,
            ColliderCallbacks<Vector2> callbacks, uint layers, uint masks)
        {
            var source = Source;
            var size = new SpatialProperty<Vector2>(() => source.Size, source.SetSize);
            var offset = new SpatialProperty<Vector2>(() => source.Offset, source.SetOffset);

            switch (source.Kind)
            {
                case RapierCollider2D.Shape.Box:
                    return new BoxCollider2D(space, this, size, offset, subject, callbacks, layers, masks);
                case RapierCollider2D.Shape.Circle:
                    return new CircleCollider2D(space, this,
                        new SpatialProperty<float>(() => source.Radius, source.SetRadius), offset, subject, callbacks,
                            layers, masks);
                default:
                    return new CapsuleCollider2D(space, this, size, offset,
                        new SpatialProperty<CapsuleDirection2D>(() => source.Direction, source.SetDirection), subject,
                            callbacks, layers, masks);
            }
        }
    }
}
