using System;
using System.Numerics;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.GeoSystem.Geometry.Spatial
{
    public class Node : Node<Vector3>
    {
        // Content
        public Node() { }
        public Node(Vector3 position) : base(position) { }
        public static implicit operator Vector3(Node node) => node.Position;

        protected override void ValidatePosition(Vector3 position)
        {
            if (!UniMath.IsFinite(position)) throw new ArgumentOutOfRangeException(nameof(position));
        }
    }
}
