namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Ground that no vehicle drives on, between two ways that go beside each other. It lies on the pavement, and its
    /// pattern goes on from one side to the other.
    /// </summary>
    public class DesignHatching
    {
        // Front
        public RoadMaterial Material { get; }
        public DesignPath Left { get; }
        public DesignPath Right { get; }


        // Content
        internal DesignHatching(RoadMaterial material, DesignPath left, DesignPath right) =>
            (Material, Left, Right) = (material, left, right);
    }
}
