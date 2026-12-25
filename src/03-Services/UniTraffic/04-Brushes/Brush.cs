using System;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Draws straight roads on the ground from point to point. Each click is a text of TDL that runs in its editor, so
    /// it can be read and undone like one that was written. A point on a road splits it there.
    /// </summary>
    public class Brush : IDisposable
    {
        // Front --------------------
        /// <summary>
        /// The kind of the next road. Those that are there already stay as they are.
        /// </summary>
        public Template Template
        {
            get => _template;
            set
            {
                _template = value ?? throw new ArgumentNullException(nameof(value));
                _creator.LineKind = (Editor.Kind, value);
            }
        }
        /// <summary>
        /// Tells of the roads, and knows what they are called.
        /// </summary>
        public TdlEditor Editor { get; }
        /// <summary>
        /// Starts, confirms and cancels the points. It refuses a point to which no road can be drawn, and one on a road
        /// that cannot be split there, but takes every other first one.
        /// </summary>
        public ILinearGeometricNetworkCreator<Vector2> Creator => _creator;
        /// <summary>
        /// Whether a road can be drawn to the place that the Creator has detected last, or can start there.
        /// </summary>
        public bool CanDraw
        {
            get
            {
                if (!Creator.IsCreating) return false;
                var place = Read(Creator.CurrentDetection);
                return Creator.AnchorNode == null
                    ? Editor.Network.CanStart(place)
                    : Editor.Network.CanLay(new RoadNetwork.Place(Creator.AnchorNode), place, Template);
            }
        }

        // Internal
        private const float EndTolerance = 0.001f;
        private readonly LinearGeometricNetworkCreator<Vector2> _creator;
        private readonly bool _ownsEditor;
        private Template _template;


        // Content --------------------
        // Construction
        /// <summary>
        /// The Brush asks for the place that is pointed at now, together with the point that is there already, or with
        /// the line of the road that is there. Without an editor it makes one of its own.
        /// </summary>
        public Brush(Template template, Func<Detection<Vector2>> getCurrentDetection, TdlEditor editor = null)
        {
            if (template == null) throw new ArgumentNullException(nameof(template));
            if (getCurrentDetection == null) throw new ArgumentNullException(nameof(getCurrentDetection));

            (Editor, _ownsEditor) = (editor ?? new TdlEditor(), editor == null);
            _creator = new LinearGeometricNetworkCreator<Vector2>(() => Tidy(getCurrentDetection()), Editor);
            Template = template;
        }

        // Places
        // A place beside the line of a road is meant on the line, or at the point where it ends. Any other line is only
        // ground.
        private Detection<Vector2> Tidy(Detection<Vector2> detection)
        {
            if (detection.Node != null) return detection;
            if (Editor.Network.Find(detection.Segment) is not { } road)
                return new Detection<Vector2>(detection.Position);

            var place = road.GetNearest(detection.Position);
            foreach (var end in new[] { road.From, road.To })
                if (Vector2.Distance(end.Position, place) <= EndTolerance)
                    return new Detection<Vector2>(end.Position, end);
            return new Detection<Vector2>(place, segment: road.Line);
        }

        private RoadNetwork.Place Read(Detection<Vector2> detection) => detection.Node != null
            ? new RoadNetwork.Place(detection.Node)
            : new RoadNetwork.Place(null, detection.Position, Editor.Network.Find(detection.Segment));

        // Lifetime
        /// <summary>
        /// Ends the Creator, and the editor if it is one of its own. The roads stay, and are still joined again when
        /// one of them ends.
        /// </summary>
        public void Dispose()
        {
            Creator.Dispose();
            if (_ownsEditor) Editor.Dispose();
        }
    }
}
