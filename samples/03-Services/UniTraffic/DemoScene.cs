using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Geometry.Planar;
using BlackThunder.GeoSystem.RouteSystem.Planar;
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
        public virtual bool CanTurn => true;
        // The lanes to show, with a letter for each group of them that has its own color.
        public abstract IReadOnlyList<(char Group, Lane Lane)> Lanes { get; }
        // Points that are held by a line, and lines without lanes.
        public virtual IReadOnlyList<Vector2> Marks => Array.Empty<Vector2>();
        public virtual IReadOnlyList<Segment> Guides => Array.Empty<Segment>();
        // Names of places on the ground.
        public virtual IReadOnlyList<(string Text, Vector2 Place)> Labels => Array.Empty<(string, Vector2)>();
        // The corners of a green area between the roads, if there is one.
        public virtual IReadOnlyList<Vector2> Lawn => Array.Empty<Vector2>();

        // Traffic
        public virtual IReadOnlyList<Avenue> Avenues => _avenues;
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

        protected Avenue Add(Avenue avenue, float shoulder = Shoulder)
        {
            avenue.Shoulder = shoulder;
            _avenues.Add(avenue);
            Designs.Add(avenue);
            return avenue;
        }

        // The whole one, also when the Spine only follows a part of it.
        protected static Segment GetLine(Avenue avenue) => (Segment)(
            avenue.Spine.Line is Clip clip ? clip.SegmentSource : avenue.Spine.Line);

        // With its line, and with the ends of it that no other line uses.
        protected void Remove(Avenue avenue)
        {
            var line = GetLine(avenue);
            var (nodes, handles) = (
                new[] { line.From, line.To }.OfType<Node>().ToArray(), line.ShaperEntry?.Handles.ToArray());
            _avenues.Remove(avenue);
            avenue.Dispose();
            line.Dispose();
            foreach (var handle in handles ?? Array.Empty<ControlHandle<Vector2>>()) handle.Dispose();
            foreach (var node in nodes)
                if (!node.IsDisposed && node.IsIsolated) node.Dispose();
        }

        // It is still there, but not on the ground any more.
        protected void Hide(Avenue avenue)
        {
            _avenues.Remove(avenue);
            Designs.Remove(avenue);
        }

        // Edit
        // The pointer takes hold of an end somewhere near its middle.
        public virtual void Press(Node end, Vector2 place) { }

        public void Turn(Node end, Vector2 position)
        {
            Move(end, position);
            Refresh();
        }

        // The end is let go.
        public virtual void EndTurn() { }
        public virtual void CancelTurn() { }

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
            while (_avenues.Count > 0) Remove(_avenues[^1]);
        }
    }
}
