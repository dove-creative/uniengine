using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Objects;

namespace BlackThunder.GeoSystem.Geometry.Planar
{
    public class PolySegment : Geometry.PolySegment<Vector2, float>, IPolySegment
    {
        // Front
        public new INode From => (INode)base.From;
        public new INode To => (INode)base.To;
        public new IEnumerable<INode> Nodes => base.Nodes.Cast<INode>();


        // Content --------------------
        // Construction
        public PolySegment() : this(new PolylineShaper()) { }
        public PolySegment(IShaper<Vector2> shaper) : base(SegmentSpace.Instance, shaper) { }
        public PolySegment(INode from, INode to, IShaper<Vector2> shaper = null) : this(shaper ?? new PolylineShaper())
        {
            try
            {
                if (from != null) ConnectNode(ConnectionSide.From, from);
                if (to != null) ConnectNode(ConnectionSide.To, to);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        protected override void OnNodeConnecting(ConnectionSide side, INavNode node)
        {
            if (node is not INode)
                throw new ArgumentException("A planar segment requires a planar node.", nameof(node));
            base.OnNodeConnecting(side, node);
        }

        protected override void ValidateHandle(ControlHandle<Vector2> handle)
        {
            base.ValidateHandle(handle);
            if (!UniMath.IsFinite(handle.Position))
                throw new ArgumentException("The handle position must be finite.", nameof(handle));
        }

        // Shape
        private protected override bool CanMove(INode<Vector2> node) => node is Node { IsLocked: false };
        private protected override void Move(INode<Vector2> node, Vector2 position) => ((Node)node).Position = position;

        // Places
        public bool TryGetTransform(Location location, out Transform2D transform, float? epsilon = null)
        {
            var success = TryGetTransform(location, out var position, out var rotation, epsilon);
            transform = success ? new Transform2D(position, rotation) : default;
            return success;
        }
    }
}
