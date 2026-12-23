using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.UniEngine.Mep;
using BlackThunder.UniTraffic;
using Segment = BlackThunder.GeoSystem.Geometry.Planar.Segment;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // Avenues on the ground that can be turned by the ends of their lines. Only Nodes and handles are moved, and
    // UniTraffic draws what follows from that.
    internal abstract class DemoScene : IDisposable
    {
        // Front --------------------
        // How much of the ground there is to see, in meters.
        public abstract Vector2 Size { get; }
        // The ends that can be dragged.
        public abstract IReadOnlyList<Node> Nodes { get; }
        // The lanes to show, with a letter for each group of them that has its own color.
        public abstract IReadOnlyList<(char Group, Lane Lane)> Lanes { get; }

        // Traffic
        public IReadOnlyList<Avenue> Avenues => _avenues;
        public DesignManager Designs { get; } = new();
        public BuilderManager Builders { get; }
        // The squares of the ground that were built the last time.
        public IReadOnlyList<RoadBuilder> Changed { get; private set; }

        // Mesh
        public Model Model { get; } = new();
        public MeshBuffer Mesh { get; } = new();

        // Internal
        protected const float LaneWidth = 3f;
        protected const float Shoulder = 1f;
        protected const LaneDirection Forward = LaneDirection.Forward;
        protected const LaneDirection Backward = LaneDirection.Backward;
        private const float RegionSize = 10f;
        private readonly List<Avenue> _avenues = new();


        // Content --------------------
        // Construction
        protected DemoScene() => Builders = new BuilderManager(Model, Designs, RegionSize);

        protected Avenue Add(Avenue avenue)
        {
            avenue.Shoulder = Shoulder;
            _avenues.Add(avenue);
            Designs.Add(avenue);
            return avenue;
        }

        // Edit
        public void Turn(Node end, Vector2 position)
        {
            Move(end, position);
            Refresh();
        }

        protected abstract void Move(Node end, Vector2 position);

        // The lanes follow at once, and the designs and meshes when they are asked to.
        protected void Refresh()
        {
            Designs.Update();
            Changed = Builders.Update();
            Mesh.Clear();
            Model.WriteTo(Mesh);
        }

        // Lifetime
        public virtual void Dispose()
        {
            Builders.Dispose();
            Designs.Dispose();
            Model.Dispose();
            // An Avenue that goes on from another one ends first.
            foreach (var avenue in Enumerable.Reverse(_avenues))
            {
                var line = (Segment)avenue.Spine.Line;
                var (nodes, handles) = (
                    new[] { (Node)line.From, (Node)line.To }, line.ShaperEntry?.Handles.ToArray());
                avenue.Dispose();
                line.Dispose();
                foreach (var handle in handles ?? Array.Empty<ControlHandle<Vector2>>()) handle.Dispose();
                foreach (var node in nodes)
                    if (!node.IsDisposed) node.Dispose();
            }
        }
    }
}
