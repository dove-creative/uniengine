using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.GeoSystem.Gdl;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.RouteSystem;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.StateMachines.Usm;
using Selector = BlackThunder.UniEngine.StateMachines.Usm.Selector;

namespace BlackThunder.UniTraffic
{
    /// <summary>
    /// What the gestures are for. In Selection only whole roads and Junctions are meant, and none gets another shape.
    /// In Craft roads are drawn and changed one by one.
    /// </summary>
    public enum TdlMode { Selection, Craft }

    /// <summary>
    /// What a TdlManipulator can do. Whoever only wants some of it leaves out the rest.
    /// </summary>
    [Flags]
    public enum TdlJobs
    {
        None = 0,
        Create = 1 << 0,
        Modify = 1 << 1,
        Move = 1 << 2,
        Delete = 1 << 3,
        SelectRoads = 1 << 4,
        All = Create | Modify | Move | Delete | SelectRoads,
    }

    /// <summary>
    /// What the hand has begun, or Idle as long as it has not. Construct is only there while a click draws a road.
    /// </summary>
    public enum TdlStep
    {
        Idle, SelectLanes, DrawSpine, Construct, ModifyShoulder, ModifySpine, Move, SelectRoads,
    }

    /// <summary>
    /// What has come of a click. A road that is Drawn goes on from its end with the next click, and one that is Joined
    /// has come to another road and ends there. Bent means that the next road is a curve that is pulled there, Selected
    /// that other lanes, roads or Junctions are selected than before, Added that a road has got one lane more, and Dropped that a
    /// lane, a road or a Junction is gone.
    /// </summary>
    public enum TdlClick { None, Refused, Selected, Started, Bent, Drawn, Joined, Added, Dropped }

    /// <summary>
    /// The hand that works on the roads of an editor. Besides its two modes it has no tools: what is taken hold of, and
    /// whether it is clicked or dragged, decides what is done. In Craft a click draws a road from the ground, from
    /// another road or from some lanes of it, or gives a road another lane, and a drag moves a point or a road, bends a
    /// road, or makes shoulders wider. In Selection a click and a rectangle select roads, and a drag moves all of them.
    /// While IsDeleting is on, the same gestures take away. What is begun is a state of one machine, so that nothing
    /// else begins before it has ended. The hand knows neither the mouse nor the screen, and is told what lies under
    /// the pointer.
    /// </summary>
    public class TdlManipulator : IDisposable
    {
        // Front --------------------
        // State
        /// <summary>
        /// What is begun ends when the mode changes, as with a Cancel. Nothing is selected in Craft. Selection needs
        /// the colliders of the roads.
        /// </summary>
        public TdlMode Mode
        {
            get => _mode;
            set
            {
                ThrowIfNotReady();
                if (!Enum.IsDefined(typeof(TdlMode), value)) throw new ArgumentOutOfRangeException(nameof(value));
                if (value == TdlMode.Selection && Selector == null)
                    throw new InvalidOperationException("Roads are only selected where they have colliders.");
                if (value == _mode) return;

                Restart(() =>
                {
                    _mode = value;
                    if (value == TdlMode.Craft) ClearSelected();
                });
            }
        }
        public TdlStep Step => _construct.IsActive ? TdlStep.Construct
            : _drawSpine.IsActive ? TdlStep.DrawSpine
            : _selectLanes.IsActive ? TdlStep.SelectLanes
            : _modifyShoulder.IsActive ? TdlStep.ModifyShoulder
            : _modifySpine.IsActive ? TdlStep.ModifySpine
            : _move.IsActive ? TdlStep.Move
            : _selectRoads.IsActive ? TdlStep.SelectRoads : TdlStep.Idle;
        /// <summary>
        /// What would be taken hold of where the pointer is. None as long as something is begun. In Selection it is
        /// only the Spine for all of a road, or the Ground. A Junction is Ground there, because it cannot be dragged.
        /// </summary>
        public TdlHandle Handle => Step != TdlStep.Idle ? TdlHandle.None
            : Mode == TdlMode.Selection ? PointedRoad != null ? TdlHandle.Spine : TdlHandle.Ground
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
        /// Whether the next road is straight or a curve. A curve needs one click more, which tells where it is pulled
        /// to before the one at its end. It can be changed on the way there, and a road that gets straight again lets
        /// go of that place.
        /// </summary>
        public SpineType SpineType
        {
            get => _spineType;
            set
            {
                if (!Enum.IsDefined(typeof(SpineType), value)) throw new ArgumentOutOfRangeException(nameof(value));
                _spineType = value;
                if (value == SpineType.Straight) Brush.Bend = null;
            }
        }
        /// <summary>
        /// Where the next road is pulled to. Null for a straight one, and as long as nobody has clicked there.
        /// </summary>
        public Vector2? Bend => Brush.Bend;
        /// <summary>
        /// Whether the next click tells where the next road is pulled to, and not where it ends.
        /// </summary>
        public bool AwaitsBend => SpineType == SpineType.Quadratic && Next != null && Bend == null;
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
        /// <summary>
        /// The way of its Spine to there, which is straight between two of the places. Empty when there is no Next.
        /// </summary>
        public IReadOnlyList<Vector2> NextSpine => Brush.NextSpine;

        // Roads that are there
        /// <summary>
        /// The road that a click or a drag would change, and the kind that it would have then: with one lane more or
        /// less, or with other shoulders. Null when none is meant, and when it has as many lanes as it can.
        /// </summary>
        public (Avenue Road, Template Template)? Change
        {
            get
            {
                if (Step == TdlStep.ModifyShoulder && Editor.Network.FindRoad(_shoulder.Road) is { } dragged)
                    return (_shoulder.Road, dragged.Line.GetTemplate().WithShoulder(_shoulder.Width));
                if (Mode != TdlMode.Craft || Step != TdlStep.Idle || Pointed is not { } pointed) return null;

                var road = Editor.Network.FindRoad(pointed.Avenue);
                var template = road.Line.GetTemplate();
                // A road whose lanes do not all go through is refused with any Template.
                if (TakesAway) return Marked is not Lane lane ? null : (road.Avenue, !road.IsPlain ? template
                    : template.WithoutLane(road.Avenue.Rows.ToList().FindIndex(row => row.Contains(lane)), IsClosing));
                return pointed.Kind != TdlHandle.NewLane || template.Lanes.Count >= MostLanes ? null
                    : (road.Avenue, template.WithLane(pointed.IsRight));
            }
        }
        /// <summary>
        /// The road that is bent, the way that its Spine would take where the pointer is, and the place that it would
        /// be pulled to. Null when none is.
        /// </summary>
        public (Avenue Road, IReadOnlyList<Vector2> Spine, Vector2 Bend)? Bending =>
            Step == TdlStep.ModifySpine && _spine.Shape is { IsStraight: false } shape
                ? (_spine.Road, shape.Positions, shape.Handles[_spine.Index]) : null;
        /// <summary>
        /// Whether the road of Change or of Bending could be like that, and still go on into the others. While it is
        /// dragged it is like that already then, and otherwise as it could be the last time.
        /// </summary>
        public bool CanChange => Bending is { } bending
            ? Editor.Network.FindRoad(bending.Road) is { } road && Editor.Network.CanBend(road, _spine.Shape)
            : Change is { } change
                && Editor.Network.CanApply(Editor.Network.FindRoad(change.Road), change.Template);
        /// <summary>
        /// The Lane, the Avenue or the Junction that a click would take away while IsDeleting is on, or the Lane while
        /// IsClosing is. The last lane of a road stands for all of it. In Selection it is never a Lane. Null when none
        /// is there.
        /// </summary>
        public object Marked
        {
            get
            {
                if (!TakesAway) return null;
                object thing = Mode == TdlMode.Selection ? ThingThere : Pointed is { } pointed
                    ? pointed.Lane == null ? null
                        : pointed.Avenue.Rows.Count > 1 ? pointed.Lane.Lanes[0] : (object)pointed.Avenue
                    : _pointed.Node != null ? JunctionThere
                        : Editor.Network.Find(_pointed.Segment)?.Avenue;

                return Jobs.HasFlag(thing is Lane ? TdlJobs.Modify : TdlJobs.Delete) ? thing : null;
            }
        }
        /// <summary>
        /// All roads that would go together: that of Marked, or all that are selected when Marked is selected as well,
        /// or those in the rectangle that is dragged while IsDeleting is on.
        /// </summary>
        public IReadOnlyList<Avenue> MarkedRoads
        {
            get
            {
                if (IsDeleting && Area is { } area) return area.Roads;
                return MarksSelected ? Selected
                    : Marked is Avenue road ? new[] { road } : Array.Empty<Avenue>();
            }
        }
        /// <summary>
        /// All Junctions that would go together with MarkedRoads, in the same way. A rectangle only finds roads.
        /// </summary>
        public IReadOnlyList<Junction> MarkedJunctions => IsDeleting && Area != null ? Array.Empty<Junction>()
            : MarksSelected ? SelectedJunctions
            : Marked is Junction junction ? new[] { junction } : Array.Empty<Junction>();

        /// <summary>
        /// Whether a click where the pointer is would do something. A shoulder and a bend are dragged and not clicked.
        /// </summary>
        public bool CanClick => Step switch
        {
            TdlStep.SelectLanes => PointedLane != null || Lanes != null && CanGoOn,
            TdlStep.DrawSpine => CanGoOn,
            TdlStep.Idle when TakesAway => Marked is Lane ? CanChange : Marked != null,
            TdlStep.Idle when Mode == TdlMode.Selection => Jobs.HasFlag(TdlJobs.SelectRoads) && ChangesSelected,
            TdlStep.Idle => Handle switch
            {
                TdlHandle.Ground or TdlHandle.Spine => Jobs.HasFlag(TdlJobs.Create) && Brush.CanDraw,
                TdlHandle.Lanes => Jobs.HasFlag(TdlJobs.Create),
                TdlHandle.NewLane => Jobs.HasFlag(TdlJobs.Modify) && CanChange,
                _ => false,
            },
            _ => false,
        };
        /// <summary>
        /// Why the last click, or the last drag of a shoulder, of a bend or of a rectangle, could not be done. Null
        /// when nothing was wrong, and also when a road could not be drawn, which CanClick tells before.
        /// </summary>
        public string Refusal { get; internal set; }

        // Moving
        /// <summary>
        /// Knows what is dragged, and where to. Give the gestures to the Manipulator, so that they only count while
        /// nothing else is begun. Before each drag it learns which roads go together, whatever it had selected.
        /// </summary>
        public TdlMover Mover { get; }

        // Selecting
        /// <summary>
        /// Finds the roads in the rectangle of a drag. Without colliders for the roads it is null, and no drag selects
        /// anything.
        /// </summary>
        public RoadSelector Selector { get; }
        /// <summary>
        /// The colliders of the roads that are selected. Someone else can select some as well.
        /// </summary>
        public SelectionSystem Selection { get; } = new();
        /// <summary>
        /// The roads that are selected, in the order in which they were drawn. In Selection they move together when one
        /// of them is dragged, and go together when one of them is deleted.
        /// </summary>
        public IReadOnlyList<Avenue> Selected => FindRoads(Selection.Selections);
        /// <summary>
        /// The Junctions that are selected by a click, such as the corner between two roads. They are only deleted
        /// together with the roads, and stay selected when the roads there move or change.
        /// </summary>
        public IReadOnlyList<Junction> SelectedJunctions => _junctionPoints.Count == 0 ? Array.Empty<Junction>()
            : Editor.Junctions.Where(junction => _junctionPoints.Contains(Editor.FindPoints(junction)[0])).ToArray();
        /// <summary>
        /// The road that a click or a drag in Selection would mean. Null when none is there.
        /// </summary>
        public Avenue PointedRoad => Mode == TdlMode.Selection && Step == TdlStep.Idle ? RoadThere : null;
        /// <summary>
        /// The Junction that a click in Selection would mean. Null when none is there.
        /// </summary>
        public Junction PointedJunction =>
            Mode == TdlMode.Selection && Step == TdlStep.Idle ? ThingThere as Junction : null;
        /// <summary>
        /// The corners of the rectangle that is dragged, one after another, and the roads that it has caught. Null when
        /// none is dragged.
        /// </summary>
        public (IReadOnlyList<Vector2> Corners, IReadOnlyList<Avenue> Roads)? Area =>
            Step == TdlStep.SelectRoads && _area.IsDragged ? (Selector.Corners, FindRoads(_area.Found)) : null;

        // Property
        public bool IsDisposed { get; private set; }

        // Control
        /// <summary>
        /// What can be begun. What is begun already goes on.
        /// </summary>
        public TdlJobs Jobs { get; set; } = TdlJobs.All;
        /// <summary>
        /// Whether a click takes away what is there, and a drag in Selection everything in a rectangle. Nothing else
        /// can be begun then, and what is begun goes on. Like KeepsTemplate it can be a key that is held down.
        /// </summary>
        public bool IsDeleting { get; set; }
        /// <summary>
        /// Whether a click at a lane takes it away together with its place, so that the lanes outside of it close up.
        /// With IsDeleting they stay, and a gap is left. Everything else is as usual.
        /// </summary>
        public bool IsClosing { get; set; }
        /// <summary>
        /// Whether a drag at the Spine of a road bends it there, instead of moving the road. A straight one gets a
        /// quadratic curve. A click is as usual, so that it can be the same key as KeepsTemplate.
        /// </summary>
        public bool IsBending { get; set; }
        /// <summary>
        /// Whether the road that is clicked, or those in a rectangle, are selected instead of the ones before, together
        /// with them, or not any more. It counts with the click and when the drag ends.
        /// </summary>
        public SelectType SelectType
        {
            get => _selectType;
            set => _selectType = Enum.IsDefined(typeof(SelectType), value)
                ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }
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
        internal SelectionHub Hub { get; }
        internal RoadPreview Preview { get; }
        // Where the pointer is while something is held, and what was there at first.
        internal Vector2 Position { get; private set; }
        internal Detection<Vector2> Held { get; private set; }
        // As long as it is there.
        internal RoadHandle Pointed => _pointedHandle is { } handle
            && Editor.Network.FindRoad(handle.Avenue) is { } road
            && (handle.Lane == null || Editor.Network.Has(handle.Lane))
            && (handle.Kind != TdlHandle.Bend || handle.Index < road.Line.Shape.Handles.Count) ? handle : null;
        // The road that is bent now, and by which handle.
        internal (Avenue Road, int Index, RoadShape Before) Bent => (_spine.Road, _spine.Index, _spine.Before);
        // The road whose Spine was there when the pointer was pressed. Null at a point.
        internal BrushRoad HeldRoad => Held.Node == null ? Editor.Network.Find(Held.Segment) : null;
        // Whether that is a selected one.
        internal bool HoldsSelected =>
            Mode == TdlMode.Selection && HeldRoad is { } road && Selected.Contains(road.Avenue);
        // The one where the pointer is, unless it has no colliders. A point is not a part of any road.
        internal Avenue RoadThere => (Pointed?.Avenue
                ?? (_pointed.Node == null ? Editor.Network.Find(_pointed.Segment)?.Avenue : null)) is { } road
            && Selector.Roads.Find(road).Count > 0 ? road : null;
        // The one at whose point the pointer is.
        private Junction JunctionThere => _pointed.Node is { } point
            ? Editor.Junctions.FirstOrDefault(junction => Editor.FindPoints(junction).Contains(point)) : null;
        // What a click in Selection means: an Avenue, a Junction, or null.
        internal object ThingThere => (object)RoadThere ?? JunctionThere;
        // Whether all that is selected would go.
        private bool MarksSelected => Mode == TdlMode.Selection && Marked is { } thing && IsSelected(thing);
        // Whether a click there, or beside all roads, would select others than now.
        internal bool ChangesSelected
        {
            get
            {
                var (count, thing) = (Selected.Count + SelectedJunctions.Count, ThingThere);
                if (thing == null) return SelectType == SelectType.Clean && count > 0;
                var isSelected = IsSelected(thing);
                return SelectType == SelectType.Subtractive ? isSelected
                    : !isSelected || SelectType == SelectType.Clean && count > 1;
            }
        }
        // Whether the next road can go on to where the pointer is, to its bend or to its end.
        internal bool CanGoOn => AwaitsBend ? Brush.CanBend : Brush.CanDraw;
        // Whether a click would not begin anything, but only take away.
        internal bool TakesAway => Step == TdlStep.Idle
            && (IsDeleting || Mode == TdlMode.Craft && IsClosing && Pointed?.Lane != null);
        // Whether the next road would start or end at another one.
        internal bool IsOnRoad => Brush.Creator.CurrentDetection is var place
            && (Editor.Network.Find(place.Segment) != null
                || place.Node != null && Editor.Network.HasRoadAt(place.Node));
        // Where the selected Junctions lie. The point stays when the Junction is made anew.
        private readonly HashSet<INode<Vector2>> _junctionPoints = new();
        private TdlMode _mode = TdlMode.Craft;
        private Detection<Vector2> _pointed;
        private RoadHandle _pointedHandle;
        private SpineType _spineType;
        private SelectType _selectType;
        private float _selectDistance = 10f;
        private int _mostLanes = 10;
        private float _mostShoulder = 5f;
        private float _shoulderStep = 0.25f;

        // The machine. Its nodes have the names that they have in the diagram.
        internal Node Root { get; }
        private readonly Node _move;
        private readonly Node _selectLanes;
        private readonly Node _drawSpine;
        private readonly Node _construct;
        private readonly Node _modifyShoulder;
        private readonly Node _modifySpine;
        private readonly Node _selectRoads;
        private readonly ModifyShoulderWork _shoulder = new();
        private readonly ModifySpineWork _spine = new();
        private readonly SelectRoadsWork _area = new();
        private readonly SlopeFinder _slopes;
        internal const string SelectRoads = "Select Roads";
        internal const string SelectionMode = "Selection Mode";
        internal const string CraftMode = "Craft Mode";
        private const string SelectLanes = "Select Lanes";
        private const string Build = "Build";
        private const string DrawSpine = "Draw Spine";
        private const string Construct = "Construct";
        private bool _isUpdating;


        // Content --------------------
        // Construction
        /// <summary>
        /// The editor and the colliders stay the caller's.
        /// </summary>
        /// <param name="editor">Draws and changes the roads.</param>
        /// <param name="template">The kind of the next road.</param>
        /// <param name="roads">
        /// Where the roads are found that a rectangle selects. Update the space after a text and before the next drag.
        /// Without them there is only Craft.
        /// </param>
        public TdlManipulator(TdlEditor editor, Template template, RoadColliders roads = null)
        {
            Editor = editor ?? throw new ArgumentNullException(nameof(editor));
            Brush = new Brush(template, () => _pointed, editor);
            Mover = new TdlMover(editor);
            Preview = new RoadPreview(editor);
            if (roads != null)
            {
                Selector = new RoadSelector(roads);
                Hub = new SelectionHub(Selector, Selection);
            }

            _slopes = new SlopeFinder(this);

            _drawSpine = new Node(DrawSpine, new DrawSpineWork());
            _construct = new Node(Construct, transitioner: new Selector(), children: new[]
            {
                new Node("Joint", new JointWork(), abortPolicies: AbortPolicies.StopOnFailure),
                new Node("Normal", new NormalWork(), abortPolicies: AbortPolicies.StopOnFailure),
            });

            // A road that has come to another one ends there, and one whose start is gone cannot be drawn. Any other
            // goes on from its end.
            var build = new Node(Build, transitioner: new MatrixTransitioner(new DecisionMatrixBuilder()
                .FromEntry().GoTo(DrawSpine)
                .From(DrawSpine).When(DetailedOperationStatus.Success).GoTo(Construct)
                .From(Construct).When(DetailedOperationStatus.ChildCompleted).With(TdlClick.Joined).GoTo(null)
                .From(Construct).When(DetailedOperationStatus.ChildCompleted).GoTo(DrawSpine)
                .From(Construct).When(DetailedOperationStatus.ChildFailed).GoTo(DrawSpine)
                .Build()), children: new[] { _drawSpine, _construct });

            // They only differ in how they come to a start, and share the rest.
            var draw = new DecisionMatrixBuilder().FromEntry().GoTo(Build).Build();
            _selectLanes = new Node(SelectLanes, new SelectLanesWork());
            // One that has failed ends its parent as well, because no other one waits for what has come of it.
            const AbortPolicies next = AbortPolicies.StopOnFailure;
            _modifyShoulder = new Node("Modify Shoulder", _shoulder, abortPolicies: next);
            _modifySpine = new Node("Modify Spine", _spine, abortPolicies: next);
            var create = new Node(nameof(TdlJobs.Create), transitioner: new Selector(), children: new[]
            {
                CreateFrom(TdlHandle.Ground, draw, build), CreateFrom(TdlHandle.Spine, draw, build),
                CreateFrom(TdlHandle.Lanes, new DecisionMatrixBuilder()
                    .FromEntry().GoTo(SelectLanes)
                    .From(SelectLanes).When(DetailedOperationStatus.Success).GoTo(Build)
                    .Build(), _selectLanes, build),
            });
            var modify = new Node(nameof(TdlJobs.Modify), transitioner: new Selector(), children: new[]
            {
                new Node("Add Lane", new AddLaneWork(), abortPolicies: next),
                new Node("Empty Lane", new DeleteLaneWork(isClosing: false), abortPolicies: next),
                new Node("Delete Lane", new DeleteLaneWork(isClosing: true), abortPolicies: next),
                _modifyShoulder,
                _modifySpine,
            });

            // Both modes move and delete in the same way.
            _move = new Node(nameof(TdlJobs.Move), new MoveWork());
            var delete = new Node(nameof(TdlJobs.Delete), new DeleteWork());
            _selectRoads = new Node(SelectRoads, _area);
            var (modes, selectionJobs, craftJobs) = (
                new DirectTransitioner(), new DirectTransitioner(), new DirectTransitioner());
            // A mode ends together with what was begun, and begins again at once.
            Root = new Node("Mode Selector", new ModeSelectorWork(modes), modes, new[]
            {
                new Node(SelectionMode, new SelectionModeWork(selectionJobs), selectionJobs,
                    new[] { _selectRoads, _move, delete }),
                new Node(CraftMode, new CraftModeWork(craftJobs), craftJobs, new[] { create, modify, _move, delete }),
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
        /// no road has come from. When nothing is begun, nothing is selected any more. The mode stays.
        /// </summary>
        public void Cancel()
        {
            ThrowIfNotReady();
            var isIdle = Step == TdlStep.Idle;
            Restart(() =>
            {
                if (isIdle) ClearSelected();
            });
        }

        // Ends what is begun, and waits again.
        private void Restart(Action change)
        {
            _isUpdating = true;
            try
            {
                try
                {
                    // Also when somebody has thrown an error.
                    try { Root.Stop(); }
                    finally { change(); }
                }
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
        /// draws from there. In Selection it selects the road or the Junction there. A click only does nothing or all
        /// of what it is for.
        /// </summary>
        public TdlClick Click()
        {
            ThrowIfNotReady();
            Refusal = null;
            Look();
            // No state waits for a place from which no road can be drawn.
            var isStart = Mode == TdlMode.Craft && !TakesAway && Handle is TdlHandle.Ground or TdlHandle.Spine;
            if (isStart && Jobs.HasFlag(TdlJobs.Create) && !CanClick) return TdlClick.Refused;
            return Update(TdlSignal.Click) is TdlClick click ? click : TdlClick.None;
        }

        /// <summary>
        /// Takes away all that is selected, as a click at one of them does while IsDeleting is on. It does
        /// nothing in Craft, when none is selected, or when something is begun.
        /// </summary>
        public TdlClick DropSelected()
        {
            ThrowIfNotReady();
            Refusal = null;
            return Update(TdlSignal.Drop) is TdlClick click ? click : TdlClick.None;
        }

        /// <summary>
        /// Finds the place nearest to another one where a road keeps the slope of one that is there, or turns from it
        /// by 45 degrees or a multiple of that: the next road from the one before it, or a road that is dragged, or
        /// whose end or bend is, from its own line and from the roads that it goes on from. No way leads back over a
        /// road.
        /// Null when nothing is there to keep to. A Snap of the Mover can use it as well.
        /// </summary>
        public Vector2? Align(Vector2 place) => _slopes.Find(place);

        // What was there can be gone without a text.
        private void Look()
        {
            Brush.Creator.Update();
            Update(TdlSignal.Point);
        }

        /// <summary>
        /// Takes hold of what Point has told of last, to drag it. In Craft that is a point, the line of a road, its
        /// bend, or the edge of a shoulder. In Selection it is a road, or a rectangle that begins beside the roads, and
        /// everywhere while IsDeleting is on. Returns false when nothing is held. When the pointer lets go of it
        /// without a drag, a Click can follow.
        /// </summary>
        /// <param name="position">Where the pointer is, without any snapping.</param>
        public bool Press(Vector2 position)
        {
            ThrowIfNotReady();
            Refusal = null;
            Position = position;
            // The press of another button takes nothing, and what is held stays.
            if (Step == TdlStep.Idle) Held = FindHeld();
            return Update(TdlSignal.Press) is true;
        }

        // All of a road is meant in Selection, and no point.
        private Detection<Vector2> FindHeld()
        {
            if (Mode == TdlMode.Craft) return _pointed;
            if (PointedRoad == null) return new Detection<Vector2>(_pointed.Position);
            var road = Editor.Network.FindRoad(PointedRoad);
            return new Detection<Vector2>(road.GetNearest(_pointed.Position), segment: road.Line);
        }

        /// <summary>
        /// Follows the pointer with what is held. The roads follow at once, as far as they fit, and there is one text
        /// for all of it in the end. Area tells which roads are in a rectangle.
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

        // Roads --------------------
        internal IReadOnlyList<Avenue> FindRoads(IReadOnlyList<ColliderHandle> handles)
        {
            if (handles.Count == 0) return Array.Empty<Avenue>();
            var subjects = new HashSet<object>(handles.Select(handle => handle.Subject));
            return Editor.Roads.Where(subjects.Contains).ToArray();
        }

        // An Avenue or a Junction. Without one nothing is meant, so that a clean selection is empty then.
        internal void Select(object thing, SelectType type = SelectType.Clean)
        {
            Hub.Apply(thing is Avenue road ? Selector.Roads.Find(road) : Array.Empty<ColliderHandle>(), type);
            if (type == SelectType.Clean) _junctionPoints.Clear();
            if (thing is not Junction junction) return;

            var point = Editor.FindPoints(junction)[0];
            if (type == SelectType.Subtractive) _junctionPoints.Remove(point);
            else _junctionPoints.Add(point);
        }

        // Those in the rectangle, which only finds roads.
        internal void SelectArea()
        {
            Hub.Select(SelectType);
            if (SelectType == SelectType.Clean) _junctionPoints.Clear();
        }

        private bool IsSelected(object thing) => thing is Junction junction
            ? SelectedJunctions.Contains(junction) : Selected.Contains(thing);

        private void ClearSelected()
        {
            Selection.Clear();
            _junctionPoints.Clear();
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

        // DROP r1, r2, p1
        // SINGLE DROP p2
        // They go with the points that no other line needs. Those that have branched off them stay. A Junction goes
        // alone, and its roads end where it has begun.
        internal bool TryDrop(IReadOnlyList<Avenue> roads, IReadOnlyList<Junction> junctions)
        {
            var sentences = new List<string>();
            var dropped = new HashSet<object>();
            if (roads.Count > 0) sentences.Add(WriteDrop(roads, dropped));
            // Where no more than one road is left, nothing lies between roads any more.
            var points = junctions.Select(Editor.FindPoints)
                .Where(each => roads.Count == 0 || each.SelectMany(point => point.Segments).OfType<RoadLine>().Distinct()
                    .Count(line => !dropped.Contains(line)) > 1)
                .SelectMany(each => each).Where(point => !dropped.Contains(point)).ToArray();
            if (points.Length > 0) sentences.Add($"SINGLE DROP {string.Join(", ", points.Select(Editor.GetName))}");

            return TryRun(string.Join("\n", sentences));
        }

        private string WriteDrop(IReadOnlyList<Avenue> roads, HashSet<object> dropped)
        {
            var lines = roads.Select(road => Editor.Network.FindRoad(road).Line).ToArray();
            var ends = lines.SelectMany(line => new INode<Vector2>[] { line.From, line.To })
                .Where(point => point is not ISegmentPin { AnchorSegment: not RoadLine });
            var attached = lines.SelectMany(Editor.FindAttached).ToArray();
            var things = lines.Concat<object>(ends.Concat(attached).Distinct().Where(IsAlone)).ToArray();
            var isSingle = !attached.All(IsAlone);

            dropped.UnionWith(things);
            return $"{(isSingle ? "SINGLE " : "")}DROP {string.Join(", ", things.Select(Editor.GetName))}";

            bool IsAlone(INode<Vector2> point) => point.Segments.All(line => lines.Contains(line));
        }

        // Machine --------------------
        // The signal goes down to the state that waits for it, and what has come of it comes back.
        private object Update(TdlSignal signal)
        {
            _isUpdating = true;
            try
            {
                // It waits again as soon as something has ended, also when somebody has thrown an error.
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
            // One that an Undo brings back is not selected any more, like a road.
            if (_junctionPoints.Count > 0) _junctionPoints.IntersectWith(
                Editor.Junctions.Select(junction => Editor.FindPoints(junction)[0]));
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
                Selection.Dispose();
                Preview.Dispose();
                Mover.Dispose();
                Brush.Dispose();
            }
        }
    }
}
