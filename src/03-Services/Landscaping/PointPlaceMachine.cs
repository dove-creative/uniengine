using System.Collections.Generic;

namespace BlackThunder.UniEngine.Landscaping
{
    public class PointPlaceMachine<P> : PlaceMachine<P>
    {
        public P Point { get; private set; }
        protected override bool CanCommit => true;


        internal PointPlaceMachine(Landscaper<P> landscaper, int seed, bool randomFlip)
            : base(landscaper, seed, randomFlip) { }

        public void SetPoint(P point)
        {
            RequireEditing();
            Geometry.Validate(point);
            Point = point;
            Refresh();
        }

        protected override void OnStart(P point) => Point = point;
        protected override IReadOnlyList<P> GetPositions(bool committing) => new[] { Point };
    }
}
