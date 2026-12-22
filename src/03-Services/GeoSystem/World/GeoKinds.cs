namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// The Kinds that GeoSystem has itself. A Kind is the exact type of an entity.
    /// </summary>
    public static class GeoKinds
    {
        // Nodes
        public const string NavNode = "NavNode";
        public const string PlanarNode = "Planar.Node";
        public const string SolidNode = "Solid.Node";
        public const string PlanarHold = "Planar.Hold";

        // Segments
        public const string NavSegment = "NavSegment";
        public const string PlanarLinearSegment = "Planar.LinearSegment";
        public const string SolidLinearSegment = "Solid.LinearSegment";
        public const string PlanarPolySegment = "Planar.PolySegment";
        public const string PlanarRoute = "Planar.Route";

        // Shapes
        public const string PlanarHandle = "Planar.Handle";
        public const string SolidHandle = "Solid.Handle";
        public const string Polyline = "Polyline";
        public const string QuadraticBezier = "QuadraticBezier";
        public const string CubicBezier = "CubicBezier";
        public const string Offset = "Offset";
        public const string Join = "Join";
        public const string ShaperEntry = "ShaperEntry";

        // Others
        public const string Path = "Path";
        public const string PlanarTracer = "Planar.Tracer";
        public const string PlanarPolyTracer = "Planar.PolyTracer";
        public const string Group = "Group";
    }
}
