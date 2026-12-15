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
    }
}
