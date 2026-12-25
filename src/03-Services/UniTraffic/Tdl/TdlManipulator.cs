using System;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    public enum TdlTool { Idle, Create, Extend, Move }

    /// <summary>
    /// What a tool that draws waits for. Construct is only there while a click draws a road.
    /// </summary>
    public enum TdlStep { None, SelectLanes, DrawSpine, Construct }

    /// <summary>
    /// What has come of a click. A road that is Drawn goes on from its end with the next click, and one that is Joined
    /// has come to another road and ends there. Selected means that other lanes are selected than before.
    /// </summary>
    public enum TdlClick { None, Refused, Selected, Started, Drawn, Joined }

    /// <summary>
    /// The hand that works on the roads of an editor with one tool at a time. Create draws roads from point to point,
    /// Extend draws them from the lanes of one that is there, and Move selects and drags. Which tool it is and how far
    /// it has come are the states of one machine, so that another tool always ends what the last one has begun. It
    /// knows neither the mouse nor the screen, and is told what lies under the pointer.
    /// </summary>
    public class TdlManipulator : IDisposable
    {
        // Front --------------------
        // State
        public TdlTool Tool => _create.IsActive ? TdlTool.Create
            : _extend.IsActive ? TdlTool.Extend
            : _move.IsActive ? TdlTool.Move : TdlTool.Idle;
        public TdlStep Step => _construct.IsActive ? TdlStep.Construct
            : _drawSpine.IsActive ? TdlStep.DrawSpine
            : _selectLanes.IsActive ? TdlStep.SelectLanes : TdlStep.None;

        // Roads
        /// <summary>
        /// The kind of the next road that Create draws. Those that are there already stay as they are.
        /// </summary>
        public Template Template
        {
            get => Brush.Template;
            set => Brush.Template = value;
        }
        /// <summary>
        /// The lanes from which the next road branches off. Null as long as Extend has none.
        /// </summary>
        public LanePick Lanes => Brush.Lanes;
        /// <summary>
        /// The lane that a click would select or let go of. Null when none is meant, or when it is not there any more.
        /// </summary>
        public LanePick PointedLane =>
            Step == TdlStep.SelectLanes && Editor.Network.Has(_pointedLane) ? _pointedLane : null;
        /// <summary>
        /// Where the next road would start, and of which kind it would be, if it led to where the pointer is. Null as
        /// long as nothing is there to start from.
        /// </summary>
        public (Vector2 Start, Template Template)? Next => Brush.Next;
        /// <summary>
        /// Whether a click where the pointer is would do something.
        /// </summary>
        public bool CanClick => Step switch
        {
            TdlStep.SelectLanes => PointedLane != null || Lanes != null && Brush.CanDraw,
            TdlStep.DrawSpine => Brush.CanDraw,
            _ => false,
        };

        // Moving
        /// <summary>
        /// Knows what is selected and what is dragged. Give the gestures to the Manipulator, so that they only count
        /// while Move is the tool.
        /// </summary>
        public TdlMover Mover { get; }

        // Property
        public bool IsDisposed { get; private set; }

        // Control
        /// <summary>
        /// How far along the road from the selected lanes another one is still selected together with them. Farther
        /// away a new selection begins.
        /// </summary>
        public float SelectDistance
        {
            get => _selectDistance;
            set => _selectDistance = value >= 0f ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }

        // Internal --------------------
        // What the states work with
        internal TdlEditor Editor { get; }
        internal Brush Brush { get; }
        // Where the pointer is while something is held, and what was there at first.
        internal Vector2 Position { get; private set; }
        internal Detection<Vector2> Held { get; private set; }
        private Detection<Vector2> _pointed;
        private LanePick _pointedLane;
        private float _selectDistance = 10f;

        // The machine. Its nodes have the names that they have in the diagram.
        internal Node Root { get; }
        private readonly DirectTransitioner _tools = new();
        private readonly Node _create;
        private readonly Node _extend;
        private readonly Node _move;
        private readonly Node _selectLanes;
        private readonly Node _drawSpine;
        private readonly Node _construct;
        private const string SelectLanes = "Select Lanes";
        private const string DrawSpine = "Draw Spine";
        private const string Construct = "Construct";
        private bool _isUpdating;


        // Content --------------------
        // Construction
        /// <summary>
        /// Begins without a tool. The editor stays the caller's.
        /// </summary>
        public TdlManipulator(TdlEditor editor, Template template)
        {
            Editor = editor ?? throw new ArgumentNullException(nameof(editor));
            Brush = new Brush(template, () => _pointed, editor);
            Mover = new TdlMover(editor);

            // Create and Extend only differ in how they come to a start, and share the rest.
            _selectLanes = new Node(SelectLanes, new SelectLanesWork());
            _drawSpine = new Node(DrawSpine, new DrawSpineWork());
            _construct = new Node(Construct, transitioner: new Selector(), children: new[]
            {
                new Node("Joint", new JointWork(), abortPolicies: AbortPolicies.StopOnFailure),
                new Node("Normal", new NormalWork(), abortPolicies: AbortPolicies.StopOnFailure),
            });

            _create = new Node(nameof(TdlTool.Create), new DrawWork(),
                new MatrixTransitioner(CreateWays(DrawSpine)), new[] { _drawSpine, _construct });
            _extend = new Node(nameof(TdlTool.Extend), new DrawWork(),
                new MatrixTransitioner(CreateWays(SelectLanes)), new[] { _selectLanes, _drawSpine, _construct });
            _move = new Node(nameof(TdlTool.Move), new MoveWork());
            Root = new Node("Manipulator", transitioner: _tools, children: new[]
            {
                new Node(nameof(TdlTool.Idle)), _create, _extend, _move,
            });

            Root.Initialize(this);
            Editor.Changed += Follow;
            Go(TdlTool.Idle);
        }

        // A road that has come to another one ends there, and the next one needs a new start. So does one whose start
        // is gone. Any other goes on from its end.
        private static DecisionMatrix CreateWays(string start)
        {
            var ways = new DecisionMatrixBuilder()
                .FromEntry().GoTo(start)
                .From(DrawSpine).When(DetailedOperationStatus.Success).GoTo(Construct)
                .From(DrawSpine).When(DetailedOperationStatus.Failure).GoTo(start)
                .From(Construct).When(DetailedOperationStatus.ChildCompleted).With(TdlClick.Joined).GoTo(start)
                .From(Construct).When(DetailedOperationStatus.ChildCompleted).GoTo(DrawSpine)
                .From(Construct).When(DetailedOperationStatus.ChildFailed).GoTo(DrawSpine);
            if (start == SelectLanes)
                ways = ways.From(SelectLanes).When(DetailedOperationStatus.Success).GoTo(DrawSpine);

            return ways.Build();
        }

        // Tools --------------------
        /// <summary>
        /// Takes a tool, which begins from its start, also when it is the one that is there already. What was not
        /// finished is taken back: a drag, the selected lanes, and a first point that no road has come from.
        /// </summary>
        public void Take(TdlTool tool)
        {
            if (!Enum.IsDefined(typeof(TdlTool), tool)) throw new ArgumentOutOfRangeException(nameof(tool));

            Go(TdlTool.Idle);
            if (tool != TdlTool.Idle) Go(tool);
        }

        /// <summary>
        /// Ends what the tool has begun and puts it away.
        /// </summary>
        public void Cancel() => Go(TdlTool.Idle);

        private void Go(TdlTool tool)
        {
            ThrowIfNotReady();
            _tools.SetNext(tool.ToString());
            Update(TdlSignal.Follow);
        }

        // Drawing --------------------
        /// <summary>
        /// Tells what the pointer is at while Create or Extend is the tool.
        /// </summary>
        /// <param name="detection">
        /// The place, together with the point that is there already, or with the line of the road that is there.
        /// </param>
        /// <param name="lane">The lane that is there, and where along its road.</param>
        public void Point(Detection<Vector2> detection, LanePick lane = null)
        {
            ThrowIfNotReady();
            (_pointed, _pointedLane) = (detection, lane);
            Look();
        }

        /// <summary>
        /// Clicks where the pointer is. While lanes are selected, a click at one selects it, and one anywhere else
        /// draws from there. A click only does nothing or all of what it is for.
        /// </summary>
        public TdlClick Click()
        {
            ThrowIfNotReady();
            Look();
            return Update(TdlSignal.Click) is TdlClick click ? click : TdlClick.None;
        }

        // What was there can be gone without a text.
        private void Look()
        {
            Brush.Creator.Update();
            Update(TdlSignal.Point);
        }

        // Moving --------------------
        /// <summary>
        /// Takes hold of what is there while Move is the tool. Returns false when nothing is held.
        /// </summary>
        /// <param name="position">Where the pointer is, without any snapping.</param>
        /// <param name="detection">What is there.</param>
        public bool Press(Vector2 position, Detection<Vector2> detection)
        {
            ThrowIfNotReady();
            (Position, Held) = (position, detection);
            return Update(TdlSignal.Press) is true;
        }

        /// <summary>
        /// Follows the pointer with what is held.
        /// </summary>
        public void Drag(Vector2 position)
        {
            ThrowIfNotReady();
            Position = position;
            Update(TdlSignal.Drag);
        }

        /// <summary>
        /// Lets go of what is held, where the pointer was last.
        /// </summary>
        public ManipulatorResult Release()
        {
            ThrowIfNotReady();
            return Update(TdlSignal.Release) is ManipulatorResult result ? result : ManipulatorResult.None;
        }

        // Machine --------------------
        // The signal goes down to the state that waits for it, and what has come of it comes back.
        private object Update(TdlSignal signal)
        {
            _isUpdating = true;
            try { return Root.Update(signal).Result; }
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
            if (_isUpdating) throw new InvalidOperationException("A tool cannot be used from its own calls.");
        }

        // Lifetime
        /// <summary>
        /// Ends what the tool has begun. The roads and the editor stay.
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
