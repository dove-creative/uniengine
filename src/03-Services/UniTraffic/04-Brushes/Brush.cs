using System;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// Draws straight roads on the ground from point to point. Each click is a text of TDL that runs in its editor, so
    /// it can be read and undone like one that was written. A point on a road splits it there, and a road can also
    /// branch off some lanes of another one.
    /// </summary>
    public class Brush : IDisposable
    {
        // Front --------------------
        /// <summary>
        /// The kind of the next road. Those that are there already stay as they are.
        /// </summary>
        public Template Template
        {
            get => _creator.Template;
            set => _creator.Template = value ?? throw new ArgumentNullException(nameof(value));
        }
        /// <summary>
        /// The lanes from which the next road branches off, or null for a road that starts at a point. That road has
        /// these lanes and not those of the Template, and so do all that go on from its end. It leads vehicles away
        /// when it is drawn toward where they drive, and otherwise brings others to these lanes. Picking some leaves
        /// the last point, and drawing or canceling lets go of them.
        /// </summary>
        public LanePick Lanes
        {
            get => _creator.Lanes;
            set => _creator.Lanes = value;
        }
        /// <summary>
        /// Whether a road that goes on from another one is like that one, instead of having the Template. Where several
        /// roads meet, it is the one that the new road goes on from most nearly straight. It counts with each click,
        /// and not for roads that have branched off some lanes.
        /// </summary>
        public bool KeepsTemplate
        {
            get => _creator.KeepsTemplate;
            set => _creator.KeepsTemplate = value;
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
        public bool CanDraw => _creator.CanDraw;
        /// <summary>
        /// Where the next road would start, and of which kind it would be, if it led to the place that the Creator has
        /// detected last. Null as long as nothing is there to start from.
        /// </summary>
        public (Vector2 Start, Template Template)? Next =>
            _creator.Start is { } start ? (start, _creator.Next) : ((Vector2, Template)?)null;

        // Internal
        private const float EndTolerance = 0.001f;
        private readonly BrushCreator _creator;
        private readonly bool _ownsEditor;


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
            _creator = new BrushCreator(Editor, template, () => Tidy(getCurrentDetection()));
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
            foreach (var end in new INode<Vector2>[] { road.Line.From, road.Line.To })
                if (Vector2.Distance(end.Position, place) <= EndTolerance)
                    return new Detection<Vector2>(end.Position, end);
            return new Detection<Vector2>(place, segment: road.Line);
        }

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
