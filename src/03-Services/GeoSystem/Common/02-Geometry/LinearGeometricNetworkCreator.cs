using System;
using System.Collections.Generic;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.UniEngine.Mathematics;

namespace BlackThunder.GeoSystem.Geometry
{
    public enum LinearNetworkCreatorState { Idle, PutFirstNode, SelectFirstNode, PutNextNode, SelectNextNode }

    /// <summary>
    /// Puts points and connects each one with the one before. A confirmation becomes sentences of GDL, which are run as
    /// one text.
    /// </summary>
    public class LinearGeometricNetworkCreator<TPosition> : ILinearGeometricNetworkCreator<TPosition>
    {
        // Front
        public INode<TPosition> AnchorNode { get; private set; }
        public Detection<TPosition> CurrentDetection { get; private set; }
        public LinearNetworkCreatorState State => (IsCreating, AnchorNode, CurrentDetection.Node) switch
        {
            (false, _, _) => LinearNetworkCreatorState.Idle,
            (_, null, null) => LinearNetworkCreatorState.PutFirstNode,
            (_, null, _) => LinearNetworkCreatorState.SelectFirstNode,
            (_, _, null) => LinearNetworkCreatorState.PutNextNode,
            _ => LinearNetworkCreatorState.SelectNextNode,
        };
        public bool IsCreating { get; private set; }

        // Property
        public bool IsDisposed { get; private set; }
        /// <inheritdoc />
        public event Action<NetworkCreation<TPosition>> Created;

        // Control
        public NetworkNodeFactory<TPosition> NodeFactory { get; }
        public NetworkSegmentFactory<TPosition> SegmentFactory { get; }
        public Func<Detection<TPosition>> GetCurrentDetections { get; }
        /// <summary>
        /// Whether a new point in the middle of a line is only attached to it. Otherwise the line is split there. When
        /// the creator has factories of its own, the node factory decides what happens on a line, and not this.
        /// </summary>
        public bool IsAttaching { get; set; }
        /// <summary>
        /// The kind of the lines that it draws, which is one of the space of its editor, and the value that they are
        /// made WITH. Without a kind they are ordinary lines.
        /// </summary>
        public (GdlLineKind<TPosition> Kind, object Value) LineKind { get; set; }
        /// <summary>
        /// The curve of the lines that it draws, which is one of the space of its editor, and where its handles are.
        /// Null for straight lines. The handles stay when a point is put, so change them for the next line.
        /// </summary>
        public (string Name, IReadOnlyList<TPosition> Handles)? Curve { get; set; }

        // Internal
        private readonly GdlEditor<TPosition> _editor;
        private bool _editing;


        // Content --------------------
        // Construction
        /// <summary>
        /// Makes the points and lines with factories. Nothing can be undone.
        /// </summary>
        public LinearGeometricNetworkCreator(
            Func<Detection<TPosition>> getCurrentDetections,
            NetworkNodeFactory<TPosition> nodeFactory,
            NetworkSegmentFactory<TPosition> segmentFactory)
        {
            GetCurrentDetections = getCurrentDetections
                ?? throw new ArgumentNullException(nameof(getCurrentDetections));
            NodeFactory = nodeFactory ?? throw new ArgumentNullException(nameof(nodeFactory));
            SegmentFactory = segmentFactory ?? throw new ArgumentNullException(nameof(segmentFactory));
            _editor = new GdlEditor<TPosition>(CreateNode, segmentFactory);
        }

        /// <summary>
        /// Draws in an editor, which writes down every confirmation and can undo it.
        /// </summary>
        public LinearGeometricNetworkCreator(
            Func<Detection<TPosition>> getCurrentDetections, GdlEditor<TPosition> editor)
        {
            GetCurrentDetections = getCurrentDetections
                ?? throw new ArgumentNullException(nameof(getCurrentDetections));
            _editor = editor ?? throw new ArgumentNullException(nameof(editor));
            (NodeFactory, SegmentFactory) = (editor.NodeFactory, editor.SegmentFactory);
        }

        // Editing
        public void Begin()
        {
            EnterEdit();
            try
            {
                if (IsCreating) return;
                CurrentDetection = GetCurrentDetections();
                IsCreating = true;
            }
            finally { _editing = false; }
        }

        public void Update()
        {
            EnterEdit();
            try
            {
                if (IsCreating) RefreshDetection();
            }
            finally { _editing = false; }
        }

        public bool TryConfirm(out NetworkCreation<TPosition> creation)
        {
            if (!TryCreate(out creation)) return false;
            Created?.Invoke(creation);

            return true;
        }

        private bool TryCreate(out NetworkCreation<TPosition> creation)
        {
            creation = default;
            EnterEdit();
            try
            {
                if (!IsCreating) return false;
                RefreshDetection();
                return TryDraw(CurrentDetection, out creation);
            }
            finally { _editing = false; }
        }

        public void Cancel()
        {
            EnterEdit();
            if (AnchorNode != null) AnchorNode = null;
            else (IsCreating, CurrentDetection) = (false, default);
            _editing = false;
        }

        public void Finish()
        {
            EnterEdit();
            Reset();
            _editing = false;
        }

        // Drawing --------------------
        // Says in sentences what is new: the point, the parts of a line that it splits, and the line that leads to it.
        private bool TryDraw(Detection<TPosition> detection, out NetworkCreation<TPosition> creation)
        {
            creation = default;
            var (anchor, node, line) = (AnchorNode, detection.Node, detection.Segment);
            if (_editor.IsGone(node ?? (object)line)) return false;

            var sentences = new List<GdlSentence<TPosition>>();
            Func<INode<TPosition>> getNode = () => node;
            if (node == null && (line == null || _editor.Space == null))
            {
                var point = new PointSentence<TPosition>(default, null, detection);
                sentences.Add(point);
                getNode = () => point.Point;
            }
            else if (node == null)
            {
                // The detection has decided that the place is on the line, so it does not have to be exactly there.
                if (!line.TryGetLocation(detection.Position, out var location, epsilon: line.Length / 2f)) return false;
                node = FindEnd(line, location);
                if (node == null) getNode = Put(line, location);
            }

            if (anchor != null && anchor == node) return false;
            var ends = new[]
            {
                new GdlEnd<TPosition>(new GdlTerm(() => anchor)), new GdlEnd<TPosition>(new GdlTerm(getNode)),
            };
            var (kind, value) = LineKind;
            var curve = Curve is { } bent ? new GdlCurve<TPosition>(bent.Name, bent.Handles) : null;
            var way = anchor == null ? null
                : kind == null ? new LineSentence<TPosition>(default, null, ends, curve)
                : new LineSentence<TPosition>(default, null, ends, kind, new GdlTerm(() => value), curve);
            if (way != null) sentences.Add(way);

            var made = default(NetworkCreation<TPosition>);
            if (sentences.Count == 0) Complete();
            else if (!_editor.TryRun(sentences, Complete, TakeBack)) return false;
            creation = made;
            return true;

            Func<INode<TPosition>> Put(IReadOnlySegment<TPosition> target, Location location)
            {
                var point = new AttachSentence<TPosition>(default, null, new GdlTerm(() => target), location);
                sentences.Add(point);
                if (IsAttaching) return () => point.Point;

                var split = new SplitSentence<TPosition>(
                    default, new GdlTerm(() => target), new GdlTerm(() => point.Point));
                sentences.Add(split);
                return () => split.Point;
            }

            void Complete()
            {
                made = new NetworkCreation<TPosition>(getNode(), way?.Lines[0], node == null);
                AnchorNode = made.Node;
            }

            void TakeBack()
            {
                if (AnchorNode == made.Node) AnchorNode = anchor;
            }
        }

        // There is a point already at each end of a line.
        private static INode<TPosition> FindEnd(IReadOnlySegment<TPosition> line, Location location) =>
            (location.Value <= UniMath.Epsilon ? line.From
                : line.Length - location.Value <= UniMath.Epsilon ? line.To
                : null) as INode<TPosition>;

        // The anchor is not new, so it must not be cleaned up like something that was made for this confirmation.
        private bool CreateNode(Detection<TPosition> detection, out INode<TPosition> node)
        {
            node = null;
            var isMade = false;
            var isAnchor = false;
            try
            {
                isMade = NodeFactory(detection, out node);
            }
            finally
            {
                isAnchor = node != null && node == AnchorNode;
                if (isAnchor) node = null;
            }

            return !isMade || !isAnchor
                ? isMade
                : throw new InvalidOperationException("The node factory must not return the existing anchor.");
        }

        // State and lifetime --------------------
        private void RefreshDetection()
        {
            CurrentDetection = GetCurrentDetections();
            if (_editor.IsGone(AnchorNode)) AnchorNode = null;
        }

        private void Reset() => (IsCreating, AnchorNode, CurrentDetection) = (false, null, default);

        private void EnterEdit()
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
            if (_editing) throw new InvalidOperationException("Creator edits cannot be reentered from a callback.");
            _editing = true;
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            EnterEdit();
            Reset();
            (IsDisposed, _editing) = (true, false);
        }
    }
}
