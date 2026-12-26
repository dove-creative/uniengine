using System.Collections.Generic;

namespace BlackThunder.UniEngine.Landscaping
{
    public interface ILandscapeGeometry<P>
    {
        void Validate(P point);
        double Distance(P first, P second);
        P Lerp(P first, P second, double amount);

        // Gives the unit direction from the first point to the second, or false when they are the same.
        bool TryGetDirection(P first, P second, out P direction);
        bool TryCreatePolygon(IReadOnlyList<P> points, out LandscapePolygon<P> polygon);
    }

    public abstract class LandscapePolygon<P>
    {
        public abstract double Area { get; }

        // Each argument is an independent uniform value in [0, 1).
        public abstract P Sample(double triangle, double first, double second);
    }
}
