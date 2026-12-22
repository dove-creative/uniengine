using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using Way = BlackThunder.UniTraffic.RoadLines.Way;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// The meshes of a road: the pavement, its zones and the painted lines. They follow the lines of the road.
    /// </summary>
    public class RoadMesh : IDisposable
    {
        // Front
        public RoadLines Lines { get; }
        public Road Road => Lines.Road;
        /// <summary>
        /// What LineCraft made. The material of each Shape and Surface is a RoadMaterial. Changes of several Nodes of
        /// the baseline can be grouped by its Edit.
        /// </summary>
        public Structure Structure { get; }

        // Property
        public bool IsDisposed { get; private set; }

        // Internal
        private readonly MeshLines _lines = new();
        private readonly bool _ownsLines;


        // Content --------------------
        // Construction
        /// <summary>
        /// Makes the meshes in a Model.
        /// </summary>
        public RoadMesh(Model model, RoadLines lines)
        {
            CheckModel(model);
            Lines = lines ?? throw new ArgumentNullException(nameof(lines));
            if (lines.IsDisposed) throw new ArgumentException("The lines are disposed.", nameof(lines));

            Structure = new Structure(model, CreateRule(), _lines.All);
            Structure.EventHub.Connect(this).OnDisposing(Dispose);
            lines.Follow(this, Structure);
        }

        /// <summary>
        /// Makes the meshes together with the lines of a road that nothing else needs.
        /// </summary>
        public RoadMesh(Model model, Road road, IReadOnlySegment<Vector2, float> baseline)
            : this(CheckModel(model), new RoadLines(road, baseline)) => _ownsLines = true;

        private static Model CheckModel(Model model)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            return model.IsDisposed ? throw new ObjectDisposedException(nameof(Model)) : model;
        }

        // Lines --------------------
        private RoadRule CreateRule() => new()
        {
            Baseline = _lines.Add(Lines.Axis),
            // Empty pieces lie only at the outsides, so the pavement has one line along each of its sides.
            Pavement = (
                CreateLines(way => way.Border.Left == null, way => way.Edge).Single(),
                CreateLines(way => way.Border.Right == null, way => way.Edge).Single()),
            Outline = (
                CreateLines(way => way.Border.Left == null).Single(),
                CreateLines(way => way.Border.Right == null).Single()),
            Zones = FindZones().Select(zone => (
                CreateLines(way => zone.Contains(way.Border.Right)).Single(),
                CreateLines(way => zone.Contains(way.Border.Left)).Single())).ToArray(),
            Dashed = CreateLines(way => way.Border.Kind == LineKind.Dashed),
            // The center line and what goes along a zone, apart from the outer sides.
            Yellow = CreateLines(way =>
                way.Border.Kind != LineKind.Dashed && way.Border.Left != null && way.Border.Right != null),
            ZoneEnds = Lines.ZoneEnds.Select(_lines.Add).ToArray(),
        };

        // Makes one line of all the ways that go on into each other. Where the line splits, it goes on along the row.
        private Line[] CreateLines(
            Func<Way, bool> isPart, Func<Way, GeoSystem.Geometry.Planar.IReadOnlySegment> getSegment = null)
        {
            var chains = new List<List<Way>>();

            foreach (var way in Lines.Ways.Where(isPart).OrderBy(way => way.From).ThenBy(way => way.IsDiagonal))
            {
                var chain = chains.Where(chain => chain[chain.Count - 1].Segment.To == way.Segment.From)
                    .OrderBy(chain => chain[chain.Count - 1].IsDiagonal != way.IsDiagonal).FirstOrDefault();
                if (chain == null) chains.Add(chain = new List<Way>());
                chain.Add(way);
            }

            return chains.Select(chain => _lines.AddRoute(chain.Select(getSegment ?? (way => way.Segment)))).ToArray();
        }

        // The pieces of each zone, which go on into each other.
        private IEnumerable<HashSet<Piece>> FindZones() => Lines.Ways
            .SelectMany(way => new[] { way.Border.Left, way.Border.Right })
            .Where(piece => piece?.Kind == PieceKind.Zone)
            .Distinct()
            .GroupBy(piece =>
            {
                while (piece.Previous != null) piece = piece.Previous;
                return piece;
            })
            .Select(zone => zone.ToHashSet());

        // Lifetime --------------------
        /// <summary>
        /// Takes the meshes out of the Model. Lines that it was given stay. It also ends together with the lines, the
        /// baseline or the Model.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            Lines.Unfollow(this, Structure);
            Structure.Dispose();
            _lines.Dispose();
            if (_ownsLines) Lines.Dispose();
        }
    }
}
