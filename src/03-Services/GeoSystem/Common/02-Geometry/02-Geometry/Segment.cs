using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.GeoSystem.Geometry.Planar
{
    public class Segment : Geometry.Segment<Vector2, float>, IReadOnlySegment
    {
        // Front
        public new INode From => (INode)base.From;
        public new INode To => (INode)base.To;
        public new IEnumerable<INode> Nodes => base.Nodes.Cast<INode>();
        IReadOnlyNode IReadOnlySegment.From => From;
        IReadOnlyNode IReadOnlySegment.To => To;
        IEnumerable<IReadOnlyNode> IReadOnlySegment.Nodes => Nodes;


        // Content
        public Segment(ShaperEntry<Vector2> shaperEntry = null) : base(SegmentSpace.Instance, shaperEntry) { }
        public Segment(INode from, INode to, ShaperEntry<Vector2> shaperEntry = null)
            : base(SegmentSpace.Instance, from, to, shaperEntry) { }

        protected override void OnNodeConnecting(ConnectionSide side, INavNode node)
        {
            if (node is not INode)
                throw new ArgumentException("A planar segment requires a planar node.", nameof(node));
            base.OnNodeConnecting(side, node);
        }

        private protected override bool CanMove(INode<Vector2> node) => node is Node { IsLocked: false };
        private protected override void Move(INode<Vector2> node, Vector2 position) => ((Node)node).Position = position;

        public bool TryGetTransform(Location location, out Transform2D transform, float? epsilon = null)
        {
            var success = TryGetTransform(location, out var position, out var rotation, epsilon);
            transform = success ? new Transform2D(position, rotation) : default;
            return success;
        }
    }
}
