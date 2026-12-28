using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.Sentences;

namespace BlackThunder.UniTraffic
{
    // Puts the points of a Brush. Without picked lanes it is an ordinary Creator. A road that branches off some lanes
    // is written here as one text, together with the point for which the other road is split.
    internal class BrushCreator : ILinearGeometricNetworkCreator<Vector2>
    {
        // Front --------------------
        // The lanes from which the next road branches off. They only count as long as they are there.
        public LanePick Lanes
        {
            get => _editor.Network.Has(_lanes) ? _lanes : null;
            set
            {
                _bend = null;
                if (value != null && AnchorNode != null) Cancel();
                _lanes = value;
            }
        }
        // Where the next road is pulled to, which is a curve then. It goes with the start of that road.
        public Vector2? Bend
        {
            get => Start == null ? null : _bend;
            set => _bend = value;
        }
        public Template Template
        {
            get => _template;
            set => (_template, _branch) = (value, null);
        }
        // Whether the next road is like the one that it goes on from.
        public bool KeepsTemplate { get; set; }
        // The kind of the next road, which is that of the picked lanes as long as it goes on from there.
        public Template Next => Lanes != null ? FindFork()?.Template
            : AnchorNode == null ? Template
            : _branch ?? (KeepsTemplate ? _editor.Network.FindTemplate(AnchorNode, Heading) : null) ?? Template;
        // Where the next road starts, or would do so.
        public Vector2? Start => Lanes != null ? FindFork()?.Start : AnchorNode?.Position;
        // How the next road would go to where the pointer is, or null.
        public RoadShape Shape =>
            Start is { } start ? new RoadShape(start, CurrentDetection.Position, Bend) : null;
        // Whether the next road can be pulled to there.
        public bool CanBend => IsCreating && (Lanes != null
            ? FindFork() is { } fork && _editor.Network.CanHead(fork, CurrentDetection.Position)
            : AnchorNode != null && _editor.Network.CanHead(
                new RoadNetwork.Place(AnchorNode), CurrentDetection.Position, Next));
        public bool CanDraw
        {
            get
            {
                if (!IsCreating) return false;
                var (network, place) = (_editor.Network, Read(CurrentDetection));
                if (Lanes != null) return FindFork() is { } fork && network.CanLay(fork, place, Bend);
                return AnchorNode == null ? network.CanStart(place)
                    : network.CanLay(new RoadNetwork.Place(AnchorNode), place, Next, Bend);
            }
        }

        // Creator
        public INode<Vector2> AnchorNode => _creator.AnchorNode;
        public Detection<Vector2> CurrentDetection => _creator.CurrentDetection;
        public LinearNetworkCreatorState State => !IsCreating || Lanes == null ? _creator.State
            : CurrentDetection.Node == null
                ? LinearNetworkCreatorState.PutNextNode : LinearNetworkCreatorState.SelectNextNode;
        public bool IsCreating => _creator.IsCreating;
        public bool IsDisposed => _creator.IsDisposed;
        public NetworkNodeFactory<Vector2> NodeFactory => _creator.NodeFactory;
        public NetworkSegmentFactory<Vector2> SegmentFactory => _creator.SegmentFactory;
        public Func<Detection<Vector2>> GetCurrentDetections { get; }
        public event Action<NetworkCreation<Vector2>> Created;

        // Internal
        private readonly TdlEditor _editor;
        private readonly LinearGeometricNetworkCreator<Vector2> _creator;
        private LanePick _lanes;
        private Vector2? _bend;
        private Template _template;
        // The kind of the roads since they have branched off.
        private Template _branch;
        // What counts instead of the detection, while the end of a branch gets the point to go on from.
        private INode<Vector2> _end;
        // The place that the next road leads to first.
        private Vector2 Heading => _bend ?? CurrentDetection.Position;


        // Content --------------------
        public BrushCreator(TdlEditor editor, Template template, Func<Detection<Vector2>> getCurrentDetection)
        {
            (_editor, _template, GetCurrentDetections) = (editor, template, getCurrentDetection);
            _creator = new LinearGeometricNetworkCreator<Vector2>(
                () => _end == null ? GetCurrentDetections() : new Detection<Vector2>(_end.Position, _end), editor);
            _editor.Removed += LetGo;
        }

        // Places
        private RoadNetwork.Fork? FindFork() => _editor.Network.FindFork(Lanes, Heading);

        private RoadNetwork.Place Read(Detection<Vector2> detection) => detection.Node != null
            ? new RoadNetwork.Place(detection.Node)
            : new RoadNetwork.Place(null, detection.Position, _editor.Network.Find(detection.Segment));

        // Drawing --------------------
        public void Begin() => _creator.Begin();
        public void Update() => _creator.Update();

        public bool TryConfirm(out NetworkCreation<Vector2> creation)
        {
            if (Lanes == null)
            {
                Update();
                if (AnchorNode == null) _branch = null;
                _creator.LineKind = (_editor.Kind, KeepsTemplate ? _editor.FindLike(Next) : Next);
                _creator.Curve = Bend is { } bend ? (TdlSpace.Quadratic, new[] { bend }) : null;
                if (!_creator.TryConfirm(out creation)) return false;
            }
            else if (!TryBranch(out creation)) return false;

            _bend = null;
            Created?.Invoke(creation);
            return true;
        }

        private bool TryBranch(out NetworkCreation<Vector2> creation)
        {
            creation = default;
            if (!IsCreating) return false;
            Update();
            if (!CanDraw || FindFork() is not { } fork) return false;

            var text = Write(fork, out var name);
            try { _editor.Run(text); }
            catch (GdlException) { return false; }

            var line = (RoadLine)_editor.Find(name).Single();
            var isNew = CurrentDetection.Node == null;
            _lanes = null;
            _end = line.To;
            try { _creator.TryConfirm(out _); }
            finally { _end = null; }

            _branch = line.Template;
            creation = new NetworkCreation<Vector2>(line.To, line, isNew);
            return true;
        }

        // DEFINE point p3 ON r1 AT 30
        // SPLIT r1 AT p3 INTO r1, r2
        // DEFINE point p4 ON r1 AT 0 FROM last SIDE 4.5
        // DEFINE template t1 AS (0f) WIDTH 3 SHOULDER 1
        // DEFINE road r3 FROM p4, (60, -20) WITH t1, quadratic((40, 0))
        private string Write(RoadNetwork.Fork fork, out string name)
        {
            // One of each for a road that is split, and one more.
            var (points, roads) = (
                new Queue<string>(_editor.FindFreeNames("p", 3)), new Queue<string>(_editor.FindFreeNames("r", 3)));
            var sentences = new List<string>();
            var source = _editor.GetName(fork.Source.Line);
            if (fork.Place.Road != null)
            {
                var (_, back) = Split(fork.Place);
                if (fork.Side == SpineSide.Start) source = back;
            }

            var start = points.Dequeue();
            sentences.Add($"DEFINE point {start} ON {source} AT 0{(fork.Side == SpineSide.End ? " FROM last" : "")} "
                + $"SIDE {SentenceNumber.Write(fork.Beside)}");

            var place = Read(CurrentDetection);
            var end = place.Point != null ? _editor.GetName(place.Point)
                : place.Road != null ? Split(place).Point : _editor.Space.Write(place.Position);

            var kind = _editor.NameTemplate(fork.Template, sentences);
            name = roads.Dequeue();
            var curve = Bend is { } bend ? $", {TdlSpace.Quadratic}({_editor.Space.Write(bend)})" : "";
            sentences.Add($"DEFINE road {name} FROM {start}, {end} WITH {kind}{curve}");
            return string.Join("\n", sentences);

            (string Point, string Back) Split(RoadNetwork.Place place)
            {
                var (point, road, back) = (points.Dequeue(), _editor.GetName(place.Road.Line), roads.Dequeue());
                // A place on a curve lies a little beside the straight steps that its length is measured by.
                var along = MathF.Round(place.Road.Measure(place.Position), place.Road.Shape.IsStraight ? 4 : 3);
                sentences.Add($"DEFINE point {point} ON {road} AT {SentenceNumber.Write(along)}");
                sentences.Add($"SPLIT {road} AT {point} INTO {road}, {back}");
                return (point, back);
            }
        }

        // State --------------------
        // First only what was done last: the bend, the picked lanes, or the point from which the next road would go on.
        public void Cancel()
        {
            var hadBend = Bend != null;
            _bend = null;
            if (hadBend) return;

            var hadLanes = Lanes != null;
            (_lanes, _branch) = (null, null);
            if (!hadLanes) _creator.Cancel();
        }

        public void Finish()
        {
            (_lanes, _branch, _bend) = (null, null, null);
            _creator.Finish();
        }

        // The last point is not there any more.
        private void LetGo(object thing)
        {
            if (thing != AnchorNode) return;
            _bend = null;
            _creator.Cancel();
        }

        public void Dispose()
        {
            _editor.Removed -= LetGo;
            _creator.Dispose();
        }
    }
}
