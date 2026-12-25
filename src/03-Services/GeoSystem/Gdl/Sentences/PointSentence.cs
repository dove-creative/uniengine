using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.GeoSystem.Gdl
{
    // DEFINE point p AS (1, 2)
    internal class PointSentence<TPosition> : GdlSentence<TPosition>
    {
        // Front
        public INode<TPosition> Point { get; private set; }

        // Internal
        private readonly Detection<TPosition> _detection;
        private string _name;


        // Content
        public PointSentence(SentenceToken token, string name, Detection<TPosition> detection) : base(token) =>
            (_name, _detection) = (name, detection);

        public override void Run(GdlChange<TPosition> change)
        {
            Point = change.CreatePoint(_detection);
            _name = change.SetName(_name, Point);
        }

        public override string Write(GdlSpace<TPosition> space) =>
            $"DEFINE point {_name} AS {space.Write(_detection.Position)}";
    }
}
