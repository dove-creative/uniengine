using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.LineCraft;
using BlackThunder.UniEngine.Mep;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // Roads on the ground that can be turned by their ends. Only tables and the Nodes of the baselines are changed, and
    // the meshes are made by UniTraffic.
    internal abstract class DemoScene : IDisposable
    {
        // Front --------------------
        // How much of the ground there is to see, in meters.
        public abstract Vector2 Size { get; }
        public abstract IReadOnlyList<IReadOnlySegment<Vector2, float>> Baselines { get; }
        // The ends that can be dragged.
        public abstract IReadOnlyList<Node> Nodes { get; }
        // The ways of the vehicles through a junction, with the name of the road that each one comes from.
        public virtual IReadOnlyList<(char Road, Segment Path)> Ways => Array.Empty<(char, Segment)>();

        // Mesh
        public Model Model { get; } = new();
        public MeshBuffer Mesh { get; } = new();
        public abstract IReadOnlyList<Structure> Structures { get; }

        // Internal
        protected const float LaneWidth = 3f;


        // Content --------------------
        // Edit
        public void Turn(Node end, Vector2 position)
        {
            // The Nodes and handles move one after another, and the meshes follow at the end.
            var edits = Structures.Select(structure => structure.Edit()).ToArray();
            TurnBaseline(end, position);
            foreach (var edit in edits) edit.Dispose();

            Refresh();
        }

        protected abstract void TurnBaseline(Node end, Vector2 position);

        protected void Refresh()
        {
            Mesh.Clear();
            Model.WriteTo(Mesh);
        }

        // Lifetime
        public abstract void Dispose();
    }
}
