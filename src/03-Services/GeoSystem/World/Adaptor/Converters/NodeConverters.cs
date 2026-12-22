using System;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.GeoSystem.RouteSystem;
using Planar = BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.GeoSystem.World
{
    /// <summary>
    /// Converts a Node. A Kind of the user derives from the converter that suits its base type.
    /// </summary>
    public class NodeConverter<TNode> : GeoConverter<TNode, NodeData> where TNode : NavNode
    {
        private readonly Func<TNode> _create;


        public NodeConverter(string kind, Func<TNode> create) : base(kind, GeoEntity.Node) =>
            _create = create ?? throw new ArgumentNullException(nameof(create));

        protected override TNode Create(GeoObjectReader reader, ulong id, NodeData data) => _create();
        protected override NodeData Write(GeoObjectWriter writer, ulong id, TNode node) =>
            new() { Kind = Kind, Segments = writer.GetIds(node.Segments) };
    }

    public class PlanarNodeConverter<TNode> : NodeConverter<TNode> where TNode : Planar.Node
    {
        public PlanarNodeConverter(string kind, Func<TNode> create) : base(kind, create) { }

        protected override TNode Create(GeoObjectReader reader, ulong id, NodeData data)
        {
            var node = base.Create(reader, id, data);
            node.Position = data.PlanarPosition ?? default;
            return node;
        }
        protected override NodeData Write(GeoObjectWriter writer, ulong id, TNode node) =>
            base.Write(writer, id, node) with { PlanarPosition = node.Position };
    }

    public class SolidNodeConverter<TNode> : NodeConverter<TNode> where TNode : Node<Vector3>
    {
        public SolidNodeConverter(string kind, Func<TNode> create) : base(kind, create) { }

        protected override TNode Create(GeoObjectReader reader, ulong id, NodeData data)
        {
            var node = base.Create(reader, id, data);
            node.Position = data.SolidPosition ?? default;
            return node;
        }
        protected override NodeData Write(GeoObjectWriter writer, ulong id, TNode node) =>
            base.Write(writer, id, node) with { SolidPosition = node.Position };
    }

    public class PlanarHoldConverter<THold> : NodeConverter<THold> where THold : Hold<Vector2, float>
    {
        // Content
        public PlanarHoldConverter(string kind, Func<THold> create) : base(kind, create) { }

        protected override THold Create(GeoObjectReader reader, ulong id, NodeData data)
        {
            var hold = base.Create(reader, id, data);
            var pin = data.Pin ?? default;
            if (pin.Node != 0) hold.MoveTo(reader.Get<INode<Vector2>>(pin.Node));
            else if (pin.Segment != 0)
                hold.MoveTo(reader.Get<IReadOnlySegment<Vector2, float>>(pin.Segment), pin.Location);
            hold.RestorePosition(data.PlanarPosition ?? default);
            return hold;
        }

        protected override NodeData Write(GeoObjectWriter writer, ulong id, THold hold)
        {
            if (hold.Anchor is INavNode { IsIsolated: false })
                throw new NotSupportedException("A Segment has to end at a Hold and not at its pin.");

            return base.Write(writer, id, hold) with
            {
                PlanarPosition = hold.Position, Pin = GetPin(writer, hold.Anchor),
            };
        }

        private PinData GetPin(GeoObjectWriter writer, RouteSystem.IPin anchor) => anchor switch
        {
            null => default,
            INodePin pin => new PinData(writer.GetId(pin.AnchorNode)),
            ISegmentPin { AnchorSegment: null } => default,
            ISegmentPin pin => new PinData(writer.GetId(pin.AnchorSegment), pin.Location),
            _ => throw new NotSupportedException($"A Hold cannot be written with a {anchor.GetType().Name}."),
        };
    }
}
