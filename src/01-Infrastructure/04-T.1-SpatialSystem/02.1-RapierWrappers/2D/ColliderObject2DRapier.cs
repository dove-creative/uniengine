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
    }
}
