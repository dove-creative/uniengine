using System;
using System.Linq;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// The meshes of a junction: the pavement between the roads, the outlines at its corners, the stop lines, and what
    /// is painted on for guides and a road through it. They follow the lines of the junction.
    /// </summary>
    public class JunctionMesh : IDisposable
    {
        // Front
        public JunctionLines Lines { get; }
        /// <summary>
        /// What LineCraft made. The material of the Area and of each Shape is a RoadMaterial.
        /// </summary>
        public Structure Structure { get; }

        // Property
        public bool IsDisposed { get; private set; }

        // Internal
        private readonly MeshLines _lines = new();


        // Content
        /// <summary>
        /// Makes the meshes in a Model.
        /// </summary>
        public JunctionMesh(Model model, JunctionLines lines)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (model.IsDisposed) throw new ObjectDisposedException(nameof(Model));
            Lines = lines ?? throw new ArgumentNullException(nameof(lines));
            if (lines.IsDisposed) throw new ArgumentException("The lines are disposed.", nameof(lines));

            var rule = new JunctionRule
            {
                Border = _lines.AddRoute(lines.Edges),
                Outlines = lines.Corners.Select(corner => _lines.Add(corner.Outline)).ToArray(),
                Stops = lines.Stops.Select(_lines.Add).ToArray(),
                Guides = lines.Guides.Select(_lines.Add).ToArray(),
                Dashed = lines.Dashed.Select(_lines.Add).ToArray(),
                Yellow = lines.Yellow.Select(_lines.Add).ToArray(),
            };
            Structure = new Structure(model, rule, _lines.All);
            Structure.EventHub.Connect(this).OnDisposing(Dispose);
            lines.Follow(this, Structure);
        }

        /// <summary>
        /// Takes the meshes out of the Model. The lines stay. It also ends together with the lines or the Model.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;

            Lines.Unfollow(this, Structure);
            Structure.Dispose();
            _lines.Dispose();
        }
    }
}
