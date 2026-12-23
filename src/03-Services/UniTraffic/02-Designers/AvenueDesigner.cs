namespace BlackThunder.UniTraffic
{
    // Designs one Avenue, without looking at any other one.
    internal class AvenueDesigner
    {
        // Front
        public Avenue Avenue { get; }
        // Both are null as long as the Avenue has no lanes or does not fit on its line.
        public AvenueShape Shape { get; private set; }
        public Design Design { get; private set; }

        // Internal
        private int? _version;


        // Content
        public AvenueDesigner(Avenue avenue) => Avenue = avenue;

        // Returns whether there is another Design.
        public bool Draw()
        {
            if (_version == Avenue.Spine.Version) return false;
            _version = Avenue.Spine.Version;
            Shape = Avenue.Spine.IsFit && Avenue.Lanes.Count > 0 ? new AvenueShape(Avenue) : null;
            Design = Shape?.CreateDesign();
            return true;
        }
    }
}
