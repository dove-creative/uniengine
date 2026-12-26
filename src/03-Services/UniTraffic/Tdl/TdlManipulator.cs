using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// What a TdlManipulator can do. Whoever only wants some of it leaves out the rest.
    /// </summary>
    [Flags]
    public enum TdlJobs
    {
        None = 0,
        Build = 1 << 0,
        Modify = 1 << 1,
        Move = 1 << 2,
        Delete = 1 << 3,
        All = Build | Modify | Move | Delete,
    }

    /// <summary>
    /// What the hand has begun, or Select as long as it has not. Construct is only there while a click draws a road.
    /// </summary>
    public enum TdlStep { Select, SelectLanes, DrawSpine, Construct, ModifyShoulder, Move }

    /// <summary>
    /// What has come of a click. A road that is Drawn goes on from its end with the next click, and one that is Joined
    /// has come to another road and ends there. Selected means that other lanes are selected than before, Added that a
    /// road has got one lane more, and Dropped that a lane, a road or a Junction is gone.
    /// </summary>
    public enum TdlClick { None, Refused, Selected, Started, Drawn, Joined, Added, Dropped }

    /// <summary>
    /// The hand that works on the roads of an editor. It has no tools: what is taken hold of, and whether it is clicked
    /// or dragged, decides what is done. A click draws a road from the ground, from another road or from some lanes of
    /// it, or gives a road another lane. A drag moves a point or a road, or makes shoulders wider. While IsDeleting is
    /// on, a click takes away. What is begun is a state of one machine, so that nothing else begins before it has
    /// ended. The hand knows neither the mouse nor the screen, and is told what lies under the pointer.
    /// </summary>
    public class TdlManipulator : IDisposable
    {
        // Front --------------------
        // State
        public TdlStep Step => _construct.IsActive ? TdlStep.Construct
            : _drawSpine.IsActive ? TdlStep.DrawSpine
            : _selectLanes.IsActive ? TdlStep.SelectLanes
            : _modifyShoulder.IsActive ? TdlStep.ModifyShoulder
            : _move.IsActive ? TdlStep.Move : TdlStep.Select;
        /// <summary>
        /// What would be taken hold of where the pointer is. None as long as something is begun.
        /// </summary>
        public TdlHandle Handle => Step != TdlStep.Select ? TdlHandle.None
            : Pointed?.Kind ?? (IsOnRoad ? TdlHandle.Spine : TdlHandle.Ground);

        // Next road
        /// <summary>
        /// The kind of the next road. Those that are there already stay as they are, and one that is drawn from some
        /// lanes has these.
        /// </summary>
        public Template Template
        {
            get => Brush.Template;
            set => Brush.Template = value;
        }
        /// <summary>
        /// Whether a road that goes on from another one is like that one, instead of having the Template. It counts
        /// with each click, so it can be a key that is held down.
        /// </summary>
        public bool KeepsTemplate
        {
            get => Brush.KeepsTemplate;
            set => Brush.KeepsTemplate = value;
        }
        /// <summary>
        /// The lanes from which the next road branches off, or null.
        /// </summary>
        public LanePick Lanes => Brush.Lanes;
        /// <summary>
        /// The lane that a click would select or let go of. Null when none is meant, or when it is not there any more.
        /// </summary>
        public LanePick PointedLane =>
            Step == TdlStep.SelectLanes || Handle == TdlHandle.Lanes ? Pointed?.Lane : null;
        /// <summary>
        /// Where the next road would start, and of which kind it would be, if it led to where the pointer is. Null as
        /// long as nothing is there to start from.
        /// </summary>
        public (Vector2 Start, Template Template)? Next => Brush.Next;

        // Roads that are there
        /// <summary>
        /// The road that a click or the end of the drag would change, and the kind that it would have then: with one
        /// lane more or less, or with other shoulders. Null when none is meant, and when it has as many lanes as it
        /// can.
        /// </summary>
        public (Avenue Road, Template Template)? Change
        {
            get
            {
                if (Step == TdlStep.ModifyShoulder && Editor.Network.FindRoad(_shoulder.Road) is { } dragged)
                    return (_shoulder.Road, dragged.Line.GetTemplate().WithShoulder(_shoulder.Width));
                if (Step != TdlStep.Select || Pointed is not { } pointed) return null;

                var road = Editor.Network.FindRoad(pointed.Avenue);
                var template = road.Line.GetTemplate();
                // A road whose lanes do not all go through is refused with any Template.
                if (TakesAway) return Marked is not Lane lane ? null : (road.Avenue, !road.IsPlain ? template
                    : template.WithoutLane(road.Avenue.Lanes.ToList().IndexOf(lane), IsClosing));
                return pointed.Kind != TdlHandle.NewLane || template.Lanes.Count >= MostLanes ? null
                    : (road.Avenue, template.WithLane(pointed.IsRight));
            }
        }
        /// <summary>
        /// Whether the road could be like that, and still go on into the others.
        /// </summary>
        public bool CanChange => Change is { } change
            && Editor.Network.CanApply(Editor.Network.FindRoad(change.Road), change.Template);
        /// <summary>
        /// The Lane, the Avenue or the Junction that a click would take away while IsDeleting is on, or the Lane while
        /// IsClosing is. The last lane of a road stands for all of it. Null when none is there.
        /// </summary>
        public object Marked
        {
            get
            {
                if (!TakesAway) return null;
                object thing = Pointed is { } pointed
                    ? pointed.Lane == null ? null
                        : pointed.Avenue.Lanes.Count > 1 ? pointed.Lane.Lanes[0] : (object)pointed.Avenue
                    : _pointed.Node is { } point
                        ? Editor.Junctions.FirstOrDefault(junction => Editor.FindPoints(junction).Contains(point))
                        : Editor.Network.Find(_pointed.Segment)?.Avenue;

                return Jobs.HasFlag(thing is Lane ? TdlJobs.Modify : TdlJobs.Delete) ? thing : null;
            }
        }

        /// <summary>
        /// Whether a click where the pointer is would do something. A shoulder is dragged and not clicked.
        /// </summary>
        public bool CanClick => Step switch
        {
            TdlStep.SelectLanes => PointedLane != null || Lanes != null && Brush.CanDraw,
            TdlStep.DrawSpine => Brush.CanDraw,
            TdlStep.Select when TakesAway => Marked is Lane ? CanChange : Marked != null,
            TdlStep.Select => Handle switch
            {
                TdlHandle.Ground or TdlHandle.Spine => Jobs.HasFlag(TdlJobs.Build) && Brush.CanDraw,
                TdlHandle.Lanes => Jobs.HasFlag(TdlJobs.Build),
                TdlHandle.NewLane => Jobs.HasFlag(TdlJobs.Modify) && CanChange,
                _ => false,
            },
            _ => false,
        };
        /// <summary>
        /// Why the last click, or the last drag of a shoulder, could not be done. Null when nothing was wrong, and also
        /// when a road could not be drawn, which CanClick tells before.
        /// </summary>
        public string Refusal { get; internal set; }

        // Moving
        /// <summary>
        /// Knows what is selected and what is dragged, and where to. Give the gestures to the Manipulator, so that they
        /// only count while nothing else is begun.
        /// </summary>
        public TdlMover Mover { get; }

        // Property
        public bool IsDisposed { get; private set; }

        // Control
        /// <summary>
        /// What can be begun. What is begun already goes on.
        /// </summary>
        public TdlJobs Jobs { get; set; } = TdlJobs.All;
        /// <summary>
        /// Whether a click takes away what is there. Nothing else can be begun then, and what is begun goes on. Like
        /// KeepsTemplate it can be a key that is held down.
        /// </summary>
        public bool IsDeleting { get; set; }
        /// <summary>
        /// Whether a click at a lane takes it away together with its place, so that the lanes outside of it close up.
        /// With IsDeleting they stay, and a gap is left. Everything else is as usual.
        /// </summary>
        public bool IsClosing { get; set; }
        /// <summary>
        /// How far along the road from the selected lanes another one is still selected together with them. Farther
        /// away a new selection begins.
        /// </summary>
        public float SelectDistance
        {
            get => _selectDistance;
            set => _selectDistance = value >= 0f ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }
        /// <summary>
        /// How many lanes a road can get. One that has more keeps them.
        /// </summary>
        public int MostLanes
        {
            get => _mostLanes;
            set => _mostLanes = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }
        /// <summary>
        /// How wide a shoulder can be dragged, and by how much at a time. A step of 0 goes everywhere.
        /// </summary>
        public float MostShoulder
        {
            get => _mostShoulder;
            set => _mostShoulder = value >= 0f ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }
        public float ShoulderStep
        {
            get => _shoulderStep;
            set => _shoulderStep = value >= 0f ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }

        // Internal --------------------
        // What the states work with
        internal TdlEditor Editor { get; }
        internal Brush Brush { get; }
        // Where the pointer is while something is held, and what was there at first.
        internal Vector2 Position { get; private set; }
        internal Detection<Vector2> Held { get; private set; }
        // As long as it is there.
        internal RoadHandle Pointed => _pointedHandle is { } handle && Editor.Network.Has(handle.Avenue)
            && (handle.Lane == null || Editor.Network.Has(handle.Lane)) ? handle : null;
        // Whether a click would not begin anything, but only take away.
        internal bool TakesAway => Step == TdlStep.Select && (IsDeleting || IsClosing && Pointed?.Lane != null);
        // Whether the next road would start or end at another one.
        internal bool IsOnRoad => Brush.Creator.CurrentDetection is var place
            && (Editor.Network.Find(place.Segment) != null
                || place.Node != null && Editor.Network.HasRoadAt(place.Node));
        private Detection<Vector2> _pointed;
        private RoadHandle _pointedHandle;
        private float _selectDistance = 10f;
        private int _mostLanes = 10;
        private float _mostShoulder = 5f;
        private float _shoulderStep = 0.25f;

        // The machine. Its nodes have the names that they have in the diagram.
        internal Node Root { get; }
        private readonly DirectTransitioner _jobs = new();
        private readonly Node _move;
        private readonly Node _selectLanes;
        private readonly Node _drawSpine;
        private readonly Node _construct;
        private readonly Node _modifyShoulder;
        private readonly ModifyShoulderWork _shoulder = new();
        private const string SelectLanes = "Select Lanes";
        private const string Create = "Create";
        private const string DrawSpine = "Draw Spine";
        private const string Construct = "Construct";
        private bool _isUpdating;


        // Content --------------------
        // Construction
        /// <summary>
        /// The editor stays the caller's.
        /// </summary>
        public TdlManipulator(TdlEditor editor, Template template)
        {
            Editor = editor ?? throw new ArgumentNullException(nameof(editor));
            Brush = new Brush(template, () => _pointed, editor);
            Mover = new TdlMover(editor);

            _drawSpine = new Node(DrawSpine, new DrawSpineWork());
            _construct = new Node(Construct, transitioner: new Selector(), children: new[]
            {
                new Node("Joint", new JointWork(), abortPolicies: AbortPolicies.StopOnFailure),
                new Node("Normal", new NormalWork(), abortPolicies: AbortPolicies.StopOnFailure),
            });

            // A road that has come to another one ends there, and one whose start is gone cannot be drawn. Any other
            // goes on from its end.
            var create = new Node(Create, transitioner: new MatrixTransitioner(new DecisionMatrixBuilder()
                .FromEntry().GoTo(DrawSpine)
                .From(DrawSpine).When(DetailedOperationStatus.Success).GoTo(Construct)
                .From(Construct).When(DetailedOperationStatus.ChildCompleted).With(TdlClick.Joined).GoTo(null)
                .From(Construct).When(DetailedOperationStatus.ChildCompleted).GoTo(DrawSpine)
                .From(Construct).When(DetailedOperationStatus.ChildFailed).GoTo(DrawSpine)
                .Build()), children: new[] { _drawSpine, _construct });

            // They only differ in how they come to a start, and share the rest.
            var draw = new DecisionMatrixBuilder().FromEntry().GoTo(Create).Build();
            _selectLanes = new Node(SelectLanes, new SelectLanesWork());
            // One that has failed ends its parent as well, because no other one waits for what has come of it.
            const AbortPolicies next = AbortPolicies.StopOnFailure;
            _modifyShoulder = new Node("Modify Shoulder", _shoulder, abortPolicies: next);
            var build = new Node(nameof(TdlJobs.Build), transitioner: new Selector(), children: new[]
            {
                CreateFrom(TdlHandle.Ground, draw, create), CreateFrom(TdlHandle.Spine, draw, create),
                CreateFrom(TdlHandle.Lanes, new DecisionMatrixBuilder()
                    .FromEntry().GoTo(SelectLanes)
                    .From(SelectLanes).When(DetailedOperationStatus.Success).GoTo(Create)
                    .Build(), _selectLanes, create),
            });
            var modify = new Node(nameof(TdlJobs.Modify), transitioner: new Selector(), children: new[]
            {
                new Node("Add Lane", new AddLaneWork(), abortPolicies: next),
                new Node("Delete Lane", new DeleteLaneWork(), abortPolicies: next),
                _modifyShoulder,
            });

            // It ends together with what was begun, and begins again at once.
            _move = new Node(nameof(TdlJobs.Move), new MoveWork());
            Root = new Node(nameof(TdlStep.Select), new SelectWork(_jobs), _jobs, new[]
            {
                build, modify, _move, new Node(nameof(TdlJobs.Delete), new DeleteWork()),
            });

            Root.Initialize(this);
            Editor.Changed += Follow;
            Update(TdlSignal.Follow);

            static Node CreateFrom(TdlHandle handle, DecisionMatrix ways, params Node[] children) => new(
                $"From {handle}", new FromWork(handle), new MatrixTransitioner(ways), children, next);
        }

        // Gestures --------------------
        /// <summary>
        /// Ends what is begun. What was not finished is taken back: a drag, the selected lanes, and a first point that
        /// no road has come from.
        /// </summary>
        public void Cancel()
        {
            ThrowIfNotReady();
            _isUpdating = true;
            try
            {
                try { Root.Stop(); }
                finally { Root.Update(TdlSignal.Follow); }
            }
            finally { _isUpdating = false; }
        }

        /// <summary>
        /// Tells what the pointer is at.
        /// </summary>
        /// <param name="detection">
        /// The place, together with the point that is there already, or with the line of the road that is there.
        /// </param>
        /// <param name="handle">
        /// What can be taken hold of there besides that. Lanes are also selected with it, and it has no meaning while a
        /// road is drawn, which can end everywhere.
        /// </param>
        public void Point(Detection<Vector2> detection, RoadHandle handle = null)
        {
            ThrowIfNotReady();
            (_pointed, _pointedHandle) = (detection, handle);
            Look();
        }

        /// <summary>
        /// Clicks where the pointer is. While lanes are selected, a click at one selects it, and one anywhere else
        /// draws from there. A click only does nothing or all of what it is for.
        /// </summary>
        public TdlClick Click()
        {
            ThrowIfNotReady();
            Refusal = null;
            Look();
            // No state waits for a place from which no road can be drawn.
            var isStart = !TakesAway && Handle is TdlHandle.Ground or TdlHandle.Spine;
            if (isStart && Jobs.HasFlag(TdlJobs.Build) && !CanClick) return TdlClick.Refused;
            return Update(TdlSignal.Click) is TdlClick click ? click : TdlClick.None;
        }

        /// <summary>
        /// Finds the place nearest to another one where the slope of a road that is there is kept: where the next road
        /// goes straight on from the one before it, or where a road that is dragged, or whose end is, still lies on its
        /// line. Of several roads it is the nearest one. Null when there is none, such as in the middle of a road, from
        /// where no other one can go straight on. A Snap of the Mover can use it as well.
        /// </summary>
        public Vector2? Align(Vector2 place)
        {
            if (Step == TdlStep.Move)
            {
                var (origin, held) = (Mover.Origin, Mover.Dragged.Count == 1 ? Mover.Dragged.First() : null);
                return held switch
                {
                    INode<Vector2> point =>
                        Find(origin, Editor.Network.FindNeighbors(point).Select(far => origin - far)),
                    IReadOnlySegment<Vector2> { From: INode<Vector2> from, To: INode<Vector2> to } =>
                        Find(origin, new[] { to.Position - from.Position }),
                    _ => null,
                };
            }

            if (Lanes is { Side: { } side } lanes)
            {
                var way = lanes.Avenue.Spine.GetDirection(lanes.Along);
                return Find(lanes.Position, new[] { side == SpineSide.End ? way : -way }, least: 0f);
            }

            return Step == TdlStep.DrawSpine && Brush.Creator.AnchorNode is { } anchor
                ? Find(anchor.Position, Editor.Network.FindWaysOn(anchor), least: 0f) : null;

            Vector2? Find(Vector2 start, IEnumerable<Vector2> ways, float least = float.NegativeInfinity) => ways
                .Where(way => way != default).Select(Vector2.Normalize)
                .Select(way => (Vector2?)(start + way * MathF.Max(Vector2.Dot(place - start, way), least)))
                .OrderBy(each => Vector2.Distance(each.Value, place)).FirstOrDefault();
        }

        // What was there can be gone without a text.
        private void Look()
        {
            Brush.Creator.Update();
            Update(TdlSignal.Point);
        }

        /// <summary>
        /// Takes hold of what Point has told of last, to drag it: a point, the line of a road, or the edge of a
        /// shoulder. Returns false when nothing is held. When the pointer lets go of it without a drag, a Click can
        /// follow.
        /// </summary>
        /// <param name="position">Where the pointer is, without any snapping.</param>
        public bool Press(Vector2 position)
        {
            ThrowIfNotReady();
            Refusal = null;
            (Position, Held) = (position, _pointed);
            return Update(TdlSignal.Press) is true;
        }

        /// <summary>
        /// Follows the pointer with what is held. The roads at a point come along. A road itself only moves or gets its
        /// shoulders in the end, and the Mover or Change tells before how it would be then.
        /// </summary>
        public void Drag(Vector2 position)
        {
            ThrowIfNotReady();
            Position = position;
            Update(TdlSignal.Drag);
        }

        /// <summary>
        /// Lets go of what is held, where the pointer was last. It is Clicked when nothing was dragged.
        /// </summary>
        public ManipulatorResult Release()
        {
            ThrowIfNotReady();
            return Update(TdlSignal.Release) is ManipulatorResult result ? result : ManipulatorResult.None;
        }

        // Texts of the states --------------------
        // Returns false when it cannot be done, and nothing of it is.
        internal bool TryRun(string text)
        {
            try
            {
                Editor.Run(text);
                return true;
            }
            catch (GdlException refusal)
            {
                Refusal = refusal.Message;
                return false;
            }
        }

        // DEFINE template t2 AS (-1.5b, 1.5f, 4.5f) WIDTH 3 SHOULDER 1
        // APPLY t2 TO r1
        internal bool TryApply(Avenue road, Template template)
        {
            var sentences = new List<string>();
            var name = Editor.NameTemplate(template, sentences);
            sentences.Add($"APPLY {name} TO {Editor.GetName(Editor.Network.FindRoad(road).Line)}");

            return TryRun(string.Join("\n", sentences));
        }

        // Machine --------------------
        // The signal goes down to the state that waits for it, and what has come of it comes back.
        private object Update(TdlSignal signal)
        {
            _isUpdating = true;
            try
            {
                // Select is there again as soon as something has ended, also when somebody has thrown an error.
                try { return Root.Update(signal).Result; }
                finally
                {
                    if (!Root.IsActive) Root.Update(TdlSignal.Follow);
                }
            }
            finally { _isUpdating = false; }
        }

        // After each text and each Undo that comes from somewhere else, which can have taken the start away.
        private void Follow()
        {
            if (!_isUpdating) Update(TdlSignal.Follow);
        }

        private void ThrowIfNotReady()
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
            if (_isUpdating) throw new InvalidOperationException("The hand cannot be used from its own calls.");
        }

        // Lifetime
        /// <summary>
        /// Ends what is begun. The roads and the editor stay.
        /// </summary>
        public void Dispose()
        {
            if (IsDisposed) return;
            ThrowIfNotReady();

            _isUpdating = true;
            try { Root.Stop(); }
            finally
            {
                (IsDisposed, _isUpdating) = (true, false);
                Editor.Changed -= Follow;
                Mover.Dispose();
                Brush.Dispose();
            }
        }
    }
}
