using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using BlackThunder.UniEngine.SelectionSystem;
using BlackThunder.UniEngine.SpatialSystem;
using BlackThunder.UniEngine.SpatialSystem.Rapier;
using Selection = BlackThunder.UniEngine.SelectionSystem.SelectionSystem;

namespace BlackThunder.UniEngine.Samples.SelectionSystem
{
    // A domain object. Every collider handle of one object carries it as the Subject.
    public sealed class SceneObject
    {
        public string Name { get; }
        public bool IsStructure { get; }


        public SceneObject(string name, bool isStructure = false) => (Name, IsStructure) = (name, isStructure);
    }

    // One selectable handle with the name of the part it stands for.
    public sealed class SceneItem
    {
        public string Name { get; }
        public SceneObject Owner => (SceneObject)Handle.Subject;
        public ColliderHandle2D Handle { get; }


        public SceneItem(string name, ColliderHandle2D handle) => (Name, Handle) = (name, handle);

        public override string ToString() => Name == Owner.Name ? Name : $"{Owner.Name} · {Name}";
    }

    // This scenario owns the collision world and the selection, and has no UI framework dependency.
    public sealed class SelectionDemoScene : IDisposable
    {
        // Front --------------------
        // Scene
        public static Vector2 AreaMin { get; } = new(-8f, -4.6f);
        public static Vector2 AreaMax { get; } = new(8f, 4.2f);
        public SceneView View { get; } = new();
        public IReadOnlyList<SceneItem> Items { get; } // In creation order, which is also the pick order
        public bool IsDisposed { get; private set; }

        // Selection
        public SelectionHub Hub { get; }
        public Selection Selection { get; } = new();
        public ColliderHandle Hovered { get; private set; }
        public IReadOnlyList<string> Events { get; }

        // Drag
        public bool IsDragging => ReferenceEquals(Hub.Selector, _rectangle);
        public Vector2 DragStart => View.ToScreen(_rectangle.Start); // Stays at its place in the world
        public Vector2 DragEnd { get; private set; }
        public IReadOnlyList<ColliderHandle> Candidates { get; private set; } = Array.Empty<ColliderHandle>();

        // Internal --------------------
        // Layers
        private const uint SelectorLayer = 1U << 0;
        private const uint UnitLayer = 1U << 1;
        private const uint StructureLayer = 1U << 2;

        // World
        private const float FirstUpdate = 0.02f;
        private readonly CollisionAgency2DRapier _agency = new();
        private readonly CollisionSpace2D _space = new();
        private readonly List<SceneItem> _items = new();
        private readonly Dictionary<ColliderHandle, SceneItem> _itemsByHandle = new();

        // Selectors
        private readonly Pointer<Vector2> _pointer;
        private readonly SharedRaySelector<Vector2> _focus;
        private readonly SharedRaySelector<Vector2> _click;
        private readonly RectangularSelector2D _rectangle;
        private Vector2? _screenPosition; // Null while the pointer is outside the window
        private object _selectedView;

        // Patrol
        private const float PatrolSpeed = 2.4f;
        private static readonly Vector2 _patrolFrom = new(-6.8f, -3.5f);
        private static readonly Vector2 _patrolTo = new(6.8f, -3.5f);
        private ColliderHandle2D _patrol;
        private float _patrolDistance;

        // Events
        private const int MaxEvents = 12;
        private readonly List<string> _events = new();
        private int _eventNumber;


        // Content --------------------
        // Construction
        public SelectionDemoScene()
        {
            Items = _items.AsReadOnly();
            Events = _events.AsReadOnly();
            _space.Connect(_agency);

            _pointer = new Pointer<Vector2>(_space.QueryManager, "mouse") { Enabled = false };

            // Focus and click read the same query result but keep their own filter and cycling position.
            _focus = new SharedRaySelector<Vector2>(_pointer);
            _click = new SharedRaySelector<Vector2>(_pointer);
            _rectangle = new RectangularSelector2D(_space);
            Hub = new SelectionHub(_click, Selection);
            Selection.Changed += Record;
            CreateObjects();
        }

        // Scene
        public void Reset()
        {
            ThrowIfDisposed();
            CancelDrag();
            foreach (var item in _items) item.Handle.Dispose();
            _items.Clear();
            _itemsByHandle.Clear();
            CreateObjects();
        }

        private void CreateObjects()
        {
            // Overlapping 2D targets prefer the handle created first, so the upper ones come first.
            _patrolDistance = 0f;
            _patrol = Circle(new SceneObject("정찰병"), 0.5f, _patrolFrom);
            Circle(new SceneObject("보병 1"), 0.55f, new Vector2(-5.1f, 2.4f));
            Circle(new SceneObject("보병 2"), 0.55f, new Vector2(-4.5f, 2.1f));
            Circle(new SceneObject("보병 3"), 0.55f, new Vector2(-3.4f, 2.6f));
            Capsule(new SceneObject("드론"), new Vector2(1.6f, 0.9f), new Vector2(0.2f, 2.2f), 25f);

            // Two handles with one Subject are separate targets.
            var tank = new SceneObject("전차");
            Capsule(tank, new Vector2(2.2f, 0.7f), new Vector2(2.1f, -0.75f), 15f, "포탑");
            Box(tank, new Vector2(2.8f, 1.8f), new Vector2(1.6f, -0.9f), 15f, "차체");

            Circle(new SceneObject("감시탑", true), 0.9f, new Vector2(6.2f, 1.2f));
            Box(new SceneObject("창고", true), new Vector2(3f, 2f), new Vector2(4.8f, 2.2f), 20f);
            Box(new SceneObject("지휘소", true), new Vector2(4.4f, 3f), new Vector2(-4.6f, 2.1f), 0f);
            Capsule(new SceneObject("장벽", true), new Vector2(5f, 0.8f), new Vector2(-4.2f, -1.4f), 0f);

            // Queries are accurate only after the update that follows creating or moving a shape.
            _space.Update(FirstUpdate);
            Refresh();

            // Only selectors share a layer with the masks, so the objects do not collide with each other.
            ColliderHandle2D Circle(SceneObject owner, float radius, Vector2 position) =>
                Add(owner.Name, _space.CreateCircleCollider(owner, radius, new Transform2D(position, 0f),
                    layers: LayerOf(owner), masks: SelectorLayer));
            void Box(SceneObject owner, Vector2 size, Vector2 position, float rotation, string part = null) =>
                Add(part ?? owner.Name, _space.CreateBoxCollider(owner, size, new Transform2D(position, rotation),
                    layers: LayerOf(owner), masks: SelectorLayer));
            void Capsule(SceneObject owner, Vector2 size, Vector2 position, float rotation, string part = null) =>
                Add(part ?? owner.Name, _space.CreateCapsuleCollider(owner, size, CapsuleDirection2D.Horizontal,
                    new Transform2D(position, rotation), layers: LayerOf(owner), masks: SelectorLayer));
            uint LayerOf(SceneObject owner) => owner.IsStructure ? StructureLayer : UnitLayer;
            ColliderHandle2D Add(string name, ColliderHandle2D handle)
            {
                var item = new SceneItem(name, handle);
                _items.Add(item);
                _itemsByHandle.Add(handle, item);
                return handle;
            }
        }

        // A handle stays known after its disposal, because the selection reports it as removed afterwards.
        public SceneItem ItemOf(ColliderHandle handle) => _itemsByHandle[handle];

        public void Advance(float seconds)
        {
            ThrowIfDisposed();

            if (_patrol.IsValid)
            {
                var length = Vector2.Distance(_patrolFrom, _patrolTo);
                _patrolDistance = (_patrolDistance + seconds * PatrolSpeed) % (length * 2f);
                var distance = _patrolDistance <= length ? _patrolDistance : length * 2f - _patrolDistance;
                _patrol.Pose = new Transform2D(Vector2.Lerp(_patrolFrom, _patrolTo, distance / length), 0f);
            }

            _space.Update(seconds);
            Refresh();
        }

        private void Refresh()
        {
            // The view also moves under a resting pointer, so its world position is found again every time.
            _pointer.Enabled = _screenPosition is { } screen && View.Contains(screen);
            if (_pointer.Enabled) _pointer.Position = View.ToWorld(_screenPosition.Value);
            if (IsDragging) _rectangle.End = View.ToWorld(DragEnd);

            _space.QueryManager.Update();
            _focus.Select();
            Hovered = _focus.Hit?.Collider;
            Candidates = IsDragging ? _rectangle.Select() : Array.Empty<ColliderHandle>();
        }

        // Pointer
        public void MovePointer(Vector2 screen)
        {
            ThrowIfDisposed();

            // The query runs on the next refresh, however many positions arrive before it.
            _screenPosition = screen;
        }

        public void LeavePointer()
        {
            ThrowIfDisposed();
            _screenPosition = null;
            Refresh();
        }

        public void Click(Vector2 screen, SelectType type = SelectType.Clean)
        {
            MovePointer(screen);
            Refresh();
            _selectedView = View.Identity;
            Hub.Select(type);
        }

        // Selecting through the hub first would restart the order, so only the selector runs here. It restarts at
        // another world position by itself, but a zoom keeps the position under the pointer.
        public void Cycle(Vector2 screen)
        {
            MovePointer(screen);
            Refresh();
            var sameView = Equals(_selectedView, View.Identity);
            _selectedView = View.Identity;
            Hub.Apply(sameView ? _click.SelectNext() : _click.Select());
        }

        // Drag
        public void BeginDrag(Vector2 screen)
        {
            ThrowIfDisposed();
            _rectangle.Start = View.ToWorld(screen);
            DragEnd = screen;
            Hub.Selector = _rectangle;
            Refresh();
        }

        public void Drag(Vector2 screen)
        {
            ThrowIfDisposed();
            if (IsDragging) DragEnd = screen;
        }

        public void EndDrag(Vector2 screen, SelectType type = SelectType.Clean)
        {
            ThrowIfDisposed();
            if (!IsDragging) return;

            DragEnd = screen;
            Refresh();
            Hub.Select(type);
            CancelDrag();
        }

        public void CancelDrag()
        {
            ThrowIfDisposed();
            Hub.Selector = _click;
            Refresh();
        }

        // Selection
        public void SetSelectable(bool units, bool structures)
        {
            ThrowIfDisposed();

            // Focus keeps its own masks, so it still highlights what click and drag skip.
            var masks = (units ? UnitLayer : 0U) | (structures ? StructureLayer : 0U);
            _click.Masks = masks;
            _rectangle.Masks = masks;
            Refresh();
        }

        // The selection drops each disposed handle by itself and reports it through Changed.
        public void DeleteSelected()
        {
            ThrowIfDisposed();

            foreach (var handle in Selection.Selections.ToArray())
            {
                _items.Remove(ItemOf(handle));
                handle.Dispose();
            }

            Refresh();
        }

        private void Record(SelectionChange change)
        {
            if (change.Removed.Count != 0) Add("−", change.Removed);
            if (change.Added.Count != 0) Add("+", change.Added);

            void Add(string sign, IReadOnlyList<ColliderHandle> handles)
            {
                _events.Insert(0, $"{++_eventNumber:000}  {sign}  {string.Join(", ", handles.Select(ItemOf))}");
                if (_events.Count > MaxEvents) _events.RemoveAt(_events.Count - 1);
            }
        }

        private void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(SelectionDemoScene));
        }

        // The space disposes its handles and the pointer; the agency ends the native world.
        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            Selection.Dispose();
            _space.Dispose();
            _agency.Dispose();
        }
    }
}
