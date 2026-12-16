using System;
using System.Collections.Generic;

namespace BlackThunder.UniEngine.Landscaping
{
    public class LinearPlaceMachine<P> : PlaceMachine<P>
    {
        public double Gap { get; }
        public double Randomize { get; }
        public P StartPoint { get; private set; }
        public P Endpoint { get; private set; }
        protected override bool CanCommit => true;


        internal LinearPlaceMachine(Landscaper<P> landscaper, int seed, double gap, double randomize)
            : base(landscaper, seed)
        {
            if (double.IsNaN(gap) || double.IsInfinity(gap) || gap <= 0)
                throw new ArgumentOutOfRangeException(nameof(gap));
            if (double.IsNaN(randomize) || randomize < 0 || randomize > 1)
                throw new ArgumentOutOfRangeException(nameof(randomize));
            Gap = gap;
            Randomize = randomize;
        }

        public void SetEndpoint(P point)
        {
            RequireEditing();
            Geometry.Validate(point);
            Endpoint = point;
            Refresh();
        }

        protected override void OnStart(P point) => StartPoint = Endpoint = point;

        protected override IReadOnlyList<P> GetPositions(bool committing)
        {
            var length = Geometry.Distance(StartPoint, Endpoint);
            var steps = Math.Floor(length / Gap);
            if (double.IsNaN(steps) || steps >= int.MaxValue)
                throw new InvalidOperationException("The line contains too many props.");
            var result = new List<P>((int)steps + 1) { StartPoint };
            for (var index = 1; index <= (int)steps; index++)
            {
                var distance = index * Gap;
                var offset = (SlotRandom(index, 2).NextDouble() - 0.5) * Gap * Randomize;
                distance = Math.Max(0, Math.Min(length, distance + offset));
                result.Add(Geometry.Lerp(StartPoint, Endpoint, distance / length));
            }

            return result;
        }
    }
}
