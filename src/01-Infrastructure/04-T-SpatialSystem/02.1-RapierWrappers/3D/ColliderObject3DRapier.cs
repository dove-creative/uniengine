using System.Numerics;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    public sealed class ColliderObject3DRapier : ColliderObject3D
    {
        internal RapierCollider3D Source { get; }


        internal ColliderObject3DRapier(RapierSpaceContext3D context, RapierCollider3D source)
            : base(context.Agency, context.ColliderBindings(source))
        {
            Source = source;
            source.ColliderObject = this;
        }

        public override ColliderHandle<Vector3> CreateHandle(CollisionSpace<Vector3> space, object subject,
            ColliderCallbacks<Vector3> callbacks, uint layers, uint masks)
        {
            var source = Source;
            var center = new SpatialProperty<Vector3>(() => source.Center, source.SetCenter);
            var radius = new SpatialProperty<float>(() => source.Radius, source.SetRadius);

            switch (source.Kind)
            {
                case RapierCollider3D.Shape.Box:
                    return new BoxCollider3D(space, this,
                        new SpatialProperty<Vector3>(() => source.Size, source.SetSize), center, subject, callbacks,
                            layers, masks);
                case RapierCollider3D.Shape.Sphere:
                    return new SphereCollider3D(space, this, radius, center, subject, callbacks, layers, masks);
                default:
                    return new CapsuleCollider3D(space, this, radius,
                        new SpatialProperty<float>(() => source.Height, source.SetHeight), center,
                        new SpatialProperty<CapsuleDirection3D>(() => source.Direction, source.SetDirection), subject,
                            callbacks, layers, masks);
            }
        }
    }
}
