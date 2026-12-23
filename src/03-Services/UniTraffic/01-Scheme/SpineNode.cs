using BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniTraffic
{
    // A Node that a Spine keeps in its place. When the Avenue ends, another one that still uses it takes it over.
    internal class SpineNode : Node
    {
        // Front
        // Null when no Avenue is left that uses the Node.
        public Spine Spine { get; set; }


        // Content
        public SpineNode(Spine spine) => Spine = spine;

        // Something else can still start or end here, such as the line of another Avenue.
        public void DisposeWhenIsolated()
        {
            if (IsIsolated) Dispose();
            else EventHub.Connect(this).OnUpdated(() =>
            {
                if (IsIsolated) Dispose();
            });
        }
    }
}
