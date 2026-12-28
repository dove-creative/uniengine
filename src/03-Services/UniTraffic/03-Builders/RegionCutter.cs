using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.UniTraffic
{
    // Cuts faces at the four sides of a region and collects what lies inside, as the data of one Element. Triangles
    // that had a side in common still do so afterwards, and regions next to each other have the same places at their
    // border.
    internal class RegionCutter
    {
        // Internal --------------------
        // A triangle that covers less has nothing to see.
        private const float MinArea = 1e-7f;
        private readonly Vector2 _min;
        private readonly Vector2 _max;

        // Everything that is inside
        private readonly List<Vector3> _positions = new();
        private readonly List<int> _edges = new();
        private readonly List<int> _corners = new();
        private readonly List<Vector2> _uvs = new();
        private readonly List<int> _materials = new();

        // The face that is cut
        private readonly List<DesignPoint> _points = new();
        // The two points of the face that each point lies between, which are the point itself for one of the face.
        private readonly List<(int From, int To)> _origins = new();
        private int _numberOfPoints;
        private readonly Dictionary<int, int> _numbers = new();
        private readonly Dictionary<(int From, int To, int Side), int> _cuts = new();
        private readonly HashSet<(int From, int To)> _joined = new();
        // What is left of a triangle, before a cut and after it.
        private List<int> _rest = new();
        private List<int> _cut = new();


        // Content --------------------
        public RegionCutter(Vector2 min, Vector2 max) => (_min, _max) = (min, max);

        // The ground inside of the region, with triangles that go counterclockwise in the plane.
        public void AddGround(AreaMesh ground, float height)
        {
            Start(ground.Positions.Select(position => new DesignPoint(position, position)));
            foreach (var (a, b, c) in ground.Triangles) AddTriangle((int)RoadMaterial.Pavement, height, a, c, b);
        }

        public void Add(RoadFace face, float height)
        {
            if (IsOutside(face.Min, face.Max)) return;
            Start(face.Points);

            for (int triangle = 0; triangle < face.Triangles.Count; triangle++)
            {
                var (a, b, c) = face.Triangles[triangle];
                var (low, high) = (
                    Vector2.Min(Get(a), Vector2.Min(Get(b), Get(c))), Vector2.Max(Get(a), Vector2.Max(Get(b), Get(c))));
                if (IsOutside(low, high)) continue;

                _rest.Clear();
                _rest.Add(a);
                _rest.Add(b);
                _rest.Add(c);
                if (low.X < _min.X) Cut(0);
                if (high.X > _max.X) Cut(1);
                if (low.Y < _min.Y) Cut(2);
                if (high.Y > _max.Y) Cut(3);
                for (int i = 2; i < _rest.Count; i++)
                    AddTriangle((int)face.Material, height, _rest[0], _rest[i - 1], _rest[i]);
            }
        }

        private bool IsOutside(Vector2 low, Vector2 high) =>
            low.X >= _max.X || low.Y >= _max.Y || high.X <= _min.X || high.Y <= _min.Y;

        private void Start(IEnumerable<DesignPoint> points)
        {
            _points.Clear();
            _points.AddRange(points);
            _numberOfPoints = _points.Count;
            _origins.Clear();
            for (int i = 0; i < _points.Count; i++) _origins.Add((i, i));
            _numbers.Clear();
            _cuts.Clear();
            _joined.Clear();
        }

        // Null when nothing is inside.
        public ElementData Complete()
        {
            if (_materials.Count == 0) return null;
            var smooth = new bool[_edges.Count / 2];
            Array.Fill(smooth, true);

            return new ElementData
            {
                Positions = _positions.ToArray(),
                EdgeVertices = _edges.ToArray(),
                SmoothEdges = smooth,
                FaceVertices = _corners.ToArray(),
                FaceUVs = _uvs.ToArray(),
                Materials = _materials.ToArray(),
            };
        }

        private Vector2 Get(int point) => _points[point].Position;

        // Cuts --------------------
        // Leaves what lies on the inner side of one border.
        private void Cut(int side)
        {
            _cut.Clear();

            for (int i = 0; i < _rest.Count; i++)
            {
                var (from, to) = (_rest[i], _rest[(i + 1) % _rest.Count]);
                var (start, end) = (GetDepth(from, side), GetDepth(to, side));
                if (start >= 0f) _cut.Add(from);
                if (start > 0f && end < 0f || start < 0f && end > 0f) _cut.Add(FindCut(from, to, side));
            }

            (_rest, _cut) = (_cut, _rest);
        }

        // How far a point lies inside.
        private float GetDepth(int point, int side)
        {
            var position = Get(point);
            return side switch
            {
                0 => position.X - _min.X,
                1 => _max.X - position.X,
                2 => position.Y - _min.Y,
                _ => _max.Y - position.Y,
            };
        }

        // Both triangles beside an edge ask for it, and so does the next region. All of them have to get the same one,
        // so it is always found on the whole edge.
        private int FindCut(int from, int to, int side)
        {
            var edge = GetEdge(from, to);
            (from, to) = edge ?? (Math.Min(from, to), Math.Max(from, to));
            if (_cuts.TryGetValue((from, to, side), out var known)) return known;

            var (start, end) = (_points[from], _points[to]);
            var isAcross = side < 2;
            var border = side switch { 0 => _min.X, 1 => _max.X, 2 => _min.Y, _ => _max.Y };
            var (low, high) = isAcross ? (start.Position.X, end.Position.X) : (start.Position.Y, end.Position.Y);
            var rate = (border - low) / (high - low);
            var position = Vector2.Lerp(start.Position, end.Position, rate);
            _points.Add(new DesignPoint(
                isAcross ? new Vector2(border, position.Y) : new Vector2(position.X, border),
                Vector2.Lerp(start.Pattern, end.Pattern, rate)));
            _origins.Add(edge ?? (_points.Count - 1, _points.Count - 1));

            return _cuts[(from, to, side)] = _points.Count - 1;
        }

        // The edge of the face that both points lie on.
        private (int From, int To)? GetEdge(int one, int other)
        {
            var ((from, to), (start, end)) = (_origins[one], _origins[other]);
            if (from == to && start == end)
                return one < _numberOfPoints && other < _numberOfPoints
                    ? (Math.Min(one, other), Math.Max(one, other)) : null;
            if (from == to) return from == start || from == end ? (start, end) : null;
            if (start == end) return start == from || start == to ? (from, to) : null;
            return from == start && to == end ? (from, to) : null;
        }

        // Triangles --------------------
        private void AddTriangle(int material, float height, int a, int b, int c)
        {
            var (one, other) = (Get(b) - Get(a), Get(c) - Get(a));
            // What lies on its back only comes from ways that bend too much, and other triangles lie there.
            if (one.Y * other.X - one.X * other.Y <= MinArea * 2f) return;

            AddCorner(a);
            AddCorner(b);
            AddCorner(c);
            _materials.Add(material);
            AddEdge(a, b);
            AddEdge(b, c);
            AddEdge(c, a);

            void AddCorner(int point)
            {
                _corners.Add(GetNumber(point));
                _uvs.Add(_points[point].Pattern);
            }

            void AddEdge(int from, int to)
            {
                if (!_joined.Add((Math.Min(from, to), Math.Max(from, to)))) return;
                _edges.Add(GetNumber(from));
                _edges.Add(GetNumber(to));
            }

            int GetNumber(int point)
            {
                if (_numbers.TryGetValue(point, out var number)) return number;
                var position = Get(point);
                _positions.Add(new Vector3(position.X, height, position.Y));
                return _numbers[point] = _positions.Count - 1;
            }
        }
    }
}
