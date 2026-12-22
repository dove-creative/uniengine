using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem.Planar;
using BlackThunder.LineCraft;

namespace BlackThunder.UniTraffic
{
    // The LineCraft lines that the meshes of one Structure follow. They belong to it, and their segments do not.
    internal class MeshLines : IDisposable
    {
        // Front
        public Line[] All => _lines.ToArray();

        // Internal
        private readonly List<Route> _routes = new();
        private readonly List<Line> _lines = new();


        // Content
        public Line Add(IReadOnlySegment<Vector2, float> segment)
        {
            var line = new Line(segment);
            _lines.Add(line);

            return line;
        }

        // One line of segments that go on into each other.
        public Line AddRoute(IEnumerable<GeoSystem.Geometry.Planar.IReadOnlySegment> segments)
        {
            var route = new Route();
            _routes.Add(route);
            foreach (var segment in segments) route.Append(new SegmentView(segment, true));

            return Add(route);
        }

        public void Dispose()
        {
            foreach (var line in _lines) line.Dispose();
            foreach (var route in _routes) route.Dispose();
        }
    }
}
