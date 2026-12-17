using BlackThunder.LineCraft;

namespace BlackThunder.UniEngine.Samples.LineCraft
{
    // A window with a thick frame around thin bars. It shows how a Rule of one's own is written: the code runs once, and
    // what it registers for the points runs again for each one that is added later.
    internal class FrameRule : Rule
    {
        // Internal
        private const float FrameWidth = 0.18f;
        private static readonly Section _post = Section.Rectangle(0.2f, FrameWidth);
        private static readonly Section _rail = Section.Rectangle(0.16f, FrameWidth);
        private static readonly Section _thinPost = Section.Rectangle(0.07f, 0.05f);
        private static readonly Section _thinRail = Section.Rectangle(0.05f, 0.05f);


        // Content
        protected override void Build(Blueprint blueprint)
        {
            var (across, up) = (blueprint.BaseLines[0], blueprint.BaseLines[1]);

            blueprint.ForEach(across, point =>
            {
                var isFrame = point.Origin == PointOrigin.End;
                var post = blueprint.AddShape(blueprint.AddLine(up, point), isFrame ? _post : _thinPost);
                // The posts of the frame also fill its corners.
                if (isFrame) post.StartReach = post.EndReach = FrameWidth / 2f;
            });
            blueprint.ForEach(up, point =>
                blueprint.AddShape(
                    blueprint.AddLine(across, point), point.Origin == PointOrigin.End ? _rail : _thinRail));
        }
    }
}
