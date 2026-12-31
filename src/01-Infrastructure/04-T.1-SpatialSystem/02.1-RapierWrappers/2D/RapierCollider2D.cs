using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.UniEngine.Objects;
using R2 = BlackThunder.UniEngine.SpatialSystem.Rapier.Rapier2DNative;

namespace BlackThunder.UniEngine.SpatialSystem.Rapier
{
    // One native collider, fixed in its world or attached to a body, and its copy in the physical world if any,
    // with the values the adapter exposes and its relations.
    internal sealed class RapierCollider2D
    {
        public enum Shape
        {
            Box,
            Circle,
            Capsule,
            Tiles,
        }

        // Front
        public Shape Kind { get; }
        public R2.ColliderHandle Native { get; private set; }
        public ColliderObject2DRapier ColliderObject { get; set; }
        public bool IsReleased { get; private set; }
        // The body that carries this collider; null when it stands alone.
        public RapierBody2D Body { get; }
        public Transform2D Pose => Body?.Pose ?? _pose;
        public bool Enabled { get; private set; } = true;
        // Terrain without cells has no shape to give to the engine, so its place is held by a disabled collider.
        public bool HasShape => !IsTiles || _cells.Count > 0;
        public bool Active => Enabled && HasShape && (Body?.Enabled ?? true);
        private uint NativeEnabled => Enabled && HasShape ? RapierInterop.True : RapierInterop.False;
        public bool IsTrigger { get; private set; }
        public float Friction { get; private set; } = RapierInterop.DefaultFriction;
        public Vector2 Size => _size;
        public Vector2 Offset => _offset;
        public float Radius => _radius;
        public CapsuleDirection2D Direction => _direction;
        public bool IsTiles => Kind == Shape.Tiles;
        public Vector2 CellSize => _size;
        public IReadOnlyList<Vector2Int> Cells => _cells;

        // The filter the engine applies to this collider.
        public R2.InteractionGroups Groups { get; private set; } = Filter(uint.MaxValue, uint.MaxValue);

        // The relations reported as started, by the other collider and kind, with their IDs.
        public Dictionary<(RapierCollider2D Other, bool Trigger), long> Relations { get; } = new();

        // Internal
        private const float CircleStretch = 1e-5f;
        private Action _changed;
        private Func<bool> _reshaping;
        private Action _reshaped;
        private R2.ColliderHandle? _physical;
        // The engine keeps the contact points of touching colliders until they move relative to each other, even when
        // a shape changes. Every shape but terrain looks the same after half a turn, so a new shape gets one. The
        // engine does not keep the points of terrain.
        private bool _flipped;
        private Transform2D _pose;
        private Vector2 _size;
        private Vector2 _offset;
        private float _radius;
        private CapsuleDirection2D _direction;
        private IReadOnlyList<Vector2Int> _cells;
        private HashSet<Vector2Int> _cellSet;


        // Content
        public RapierCollider2D(Shape kind, Transform2D pose, Vector2 size = default, float radius = 0f,
            CapsuleDirection2D direction = CapsuleDirection2D.Vertical)
        {
            Kind = kind;
            _pose = pose;
            _size = size;
            _radius = radius;
            _direction = direction;
        }

        public RapierCollider2D(Shape kind, RapierBody2D body, Vector2 size = default, float radius = 0f,
            CapsuleDirection2D direction = CapsuleDirection2D.Vertical)
            : this(kind, default(Transform2D), size, radius, direction) => Body = body;

        public RapierCollider2D(Transform2D pose, Vector2 cellSize, IReadOnlyList<Vector2Int> cells)
            : this(Shape.Tiles, pose, cellSize) => Fill(cells);

        private void Fill(IReadOnlyList<Vector2Int> cells)
        {
            _cells = cells;
            _cellSet = new HashSet<Vector2Int>(cells);
        }

        // The native pose places the shape center; the domain pose stays the owner's pose.
        public R2.Pose NativePose => Turned(0f);
        public Vector2 NativePivot => _flipped ? _offset : -_offset;
        private float NativeTurn => _flipped ? MathF.PI : 0f;
        // The native pose after turning around the domain pose by the angle in radians.
        public R2.Pose Turned(float angle)
        {
            var pose = Pose;
            var turned = Radians(pose.Rotation) + angle;
            return new R2.Pose(pose.Position + Rotate(_offset, turned), turned + NativeTurn);
        }

        public Vector2 ToWorld(Vector2 local)
        {
            var frame = NativePose;
            return frame.Translation.Common + Rotate(local, frame.Angle);
        }

        public Vector2 ToLocal(Vector2 world)
        {
            var frame = NativePose;
            return Rotate(world - frame.Translation.Common, -frame.Angle);
        }

        public Vector2 DirectionToLocal(Vector2 world) => Rotate(world, -NativePose.Angle);
        public Vector2 DirectionToWorld(Vector2 local) => Rotate(local, NativePose.Angle);

        // The corners, axis ends or center of the shape turned by the angle, the inset below its surface.
        public Vector2[] Core(float angle, float inset)
        {
            var frame = Turned(angle);
            var half = _size * 0.5f;
            var local = Kind switch
            {
                Shape.Box => Corners(half - new Vector2(inset)),
                Shape.Circle => new[] { Vector2.Zero },
                _ => new[] { AxisEnd, -AxisEnd },
            };

            return Array.ConvertAll(local, point => frame.Translation.Common + Rotate(point, frame.Angle));

            static Vector2[] Corners(Vector2 half) => new[]
            {
                half, new Vector2(-half.X, half.Y), -half, new Vector2(half.X, -half.Y),
            };
        }

        // How far the outline of a round shape lies outside its core.
        public float CoreRadius => Kind switch
        {
            Shape.Box => 0f,
            Shape.Circle => _radius,
            _ => MathF.Min(_size.X, _size.Y) * 0.5f,
        };

        private Vector2 AxisEnd => _direction == CapsuleDirection2D.Vertical
            ? new Vector2(0f, MathF.Max(0f, _size.Y - _size.X) * 0.5f)
            : new Vector2(MathF.Max(0f, _size.X - _size.Y) * 0.5f, 0f);

        // The filled cells of terrain that touch the local bounds.
        public IEnumerable<Vector2Int> CellsWithin(Vector2 minimum, Vector2 maximum)
        {
            // No cell lies beyond the limit, and a number of a cell must fit into an integer.
            var limit = new Vector2(TileCollider2D.FarthestCell + 2f);
            var low = Vector2.Clamp(minimum / _size, -limit, limit);
            var high = Vector2.Clamp(maximum / _size, -limit, limit);
            bool Within(Vector2Int cell) =>
                cell.X + 1 >= low.X && cell.X <= high.X && cell.Y + 1 >= low.Y && cell.Y <= high.Y;

            var span = high - low + new Vector2(2f);
            if (span.X * span.Y >= _cells.Count)
            {
                foreach (var cell in _cells)
                {
                    if (Within(cell)) yield return cell;
                }

                yield break;
            }

            for (var x = (int)MathF.Floor(low.X); x <= high.X; x++)
            {
                for (var y = (int)MathF.Floor(low.Y); y <= high.Y; y++)
                {
                    var cell = new Vector2Int(x, y);
                    if (_cellSet.Contains(cell)) yield return cell;
                }
            }
        }

        // Of the shape around its own center, for a density of one.
        public R2.MassProperties MassProperties
        {
            get
            {
                var shape = CreateShape();

                try
                {
                    var properties = R2.r2SharedShape_MassProperties(shape, 1f);
                    R2.CheckLast();
                    return properties;
                }
                finally { R2.r2FreeSharedShape(shape); }
            }
        }

        // Moves the surface outward by the growth, or inward by a negative one.
        public IntPtr CreateShape(float growth = 0f) => Kind switch
        {
            Shape.Box when growth > 0f => R2.RoundCuboid(_size * 0.5f, growth),
            Shape.Box => R2.Cuboid(_size * 0.5f + new Vector2(growth)),
            Shape.Circle => R2.Ball(_radius + growth),
            Shape.Tiles => Tiles(),
            _ => Capsule(Vector2.Zero, _size + new Vector2(growth * 2f), _direction),
        };

        // The shape of the collider in a world. The engine fails in the step after a ball leaves a cell of terrain, so
        // a circle is a capsule too short to tell from one.
        private IntPtr CreateBodyShape()
        {
            if (Kind != Shape.Circle) return CreateShape();
            var half = Vector2.UnitY * (_radius * CircleStretch);
            return R2.Capsule(-half, half, _radius);
        }

        private IntPtr Tiles()
        {
            var points = new R2.Vector[Math.Max(1, _cells.Count)];
            for (var index = 0; index < _cells.Count; index++)
                points[index] = new R2.Vector(new Vector2(_cells[index].X + 0.5f, _cells[index].Y + 0.5f) * _size);
            return R2.Voxels(_size, points);
        }

        // Limits a margin so that a small shape keeps at least half of its thickness.
        public float Shrinkable(float margin) => MathF.Min(margin, Kind switch
        {
            Shape.Box => MathF.Min(_size.X, _size.Y) * 0.25f,
            Shape.Circle => _radius * 0.5f,
            _ => (_direction == CapsuleDirection2D.Vertical ? _size.X : _size.Y) * 0.25f,
        });

        // From the center to the nearest side. The engine compares it with the motion of a step to find fast bodies.
        public float Thickness => Kind == Shape.Circle ? _radius : MathF.Min(_size.X, _size.Y) * 0.5f;

        // The distance from the pose that no point of the shape exceeds.
        public float Reach => _offset.Length() + (Kind == Shape.Circle ? _radius : _size.Length() * 0.5f);

        // How far the point that a turn moves most is from the pose, not counting round outlines.
        public float TurnRadius => _offset.Length() + Kind switch
        {
            Shape.Box => _size.Length() * 0.5f,
            Shape.Circle => 0f,
            _ => AxisEnd.Length(),
        };

        // Matches a capsule of the given full size: the shorter side is the diameter along the axis.
        public static IntPtr Capsule(Vector2 center, Vector2 size, CapsuleDirection2D direction)
        {
            var vertical = direction == CapsuleDirection2D.Vertical;
            var radius = (vertical ? size.X : size.Y) * 0.5f;
            var half = Math.Max(0f, (vertical ? size.Y : size.X) * 0.5f - radius);
            var axis = vertical ? Vector2.UnitY : Vector2.UnitX;
            return R2.Capsule(center - axis * half, center + axis * half, radius);
        }

        public static float Radians(float degrees) => degrees * (MathF.PI / 180f);

        // The second callback tells whether a new shape needs another half turn, and the last one follows it.
        public void Attach(R2.ColliderHandle native, Action changed, Func<bool> reshaping, Action reshaped)
        {
            Native = native;
            _changed = changed;
            _reshaping = reshaping;
            _reshaped = reshaped;
        }

        // The copy never reports contacts, and its body has a mass of its own.
        public void AttachPhysical(R2.ColliderHandle native)
        {
            var shape = CreateBodyShape();
            try { R2.Check(R2.r2Collider_SetShape(native, shape)); }
            finally { R2.r2FreeSharedShape(shape); }

            if (Body == null) R2.Check(R2.r2Collider_SetPosition(native, NativePose));
            else R2.Check(R2.r2Collider_SetPositionWrtParent(native, new R2.Pose(_offset, 0f)));
            R2.Check(R2.r2Collider_SetDensity(native, 0f));
            R2.Check(R2.r2Collider_SetFriction(native, Friction));
            R2.Check(R2.r2Collider_SetSensor(native, IsTrigger ? RapierInterop.True : RapierInterop.False));
            R2.Check(R2.r2Collider_SetCollisionGroups(native, Groups));
            R2.Check(R2.r2Collider_SetEnabled(native, NativeEnabled));
            _physical = native;
        }

        public R2.ColliderHandle? DetachPhysical()
        {
            var native = _physical;
            _physical = null;
            return native;
        }

        // Writes a setting to both worlds.
        private void Write(Func<R2.ColliderHandle, uint> write)
        {
            R2.Check(write(Native));
            if (_physical.HasValue) R2.Check(write(_physical.Value));
        }

        public R2.ColliderHandle Release()
        {
            IsReleased = true;
            return Native;
        }

        public void SetPose(Transform2D value)
        {
            if (Body != null) throw new InvalidOperationException("The body moves its colliders.");
            if (value == _pose) return;
            var previous = _pose;
            _pose = value;

            try
            {
                var native = NativePose;
                Write(handle => R2.r2Collider_SetPosition(handle, native));
            }
            catch
            {
                _pose = previous;
                throw;
            }

            _changed();
        }

        public void SetEnabled(bool value)
        {
            if (value == Enabled) return;
            Enabled = value;
            var native = NativeEnabled;

            try { Write(handle => R2.r2Collider_SetEnabled(handle, native)); }
            catch
            {
                Enabled = !value;
                throw;
            }

            _changed();
        }

        public void SetTrigger(bool value)
        {
            if (value == IsTrigger) return;
            Write(handle => R2.r2Collider_SetSensor(handle, value ? RapierInterop.True : RapierInterop.False));
            IsTrigger = value;
            _changed();
        }

        public void SetFriction(float value)
        {
            if (value == Friction) return;
            if (_physical.HasValue) R2.Check(R2.r2Collider_SetFriction(_physical.Value, value));
            Friction = value;
        }

        // Memberships carry Layers and the filter carries Masks; mode 0 requires both directions.
        public void SetFilter(uint layers, uint masks)
        {
            if (layers == Groups.Memberships && masks == Groups.Filter) return;
            var groups = Filter(layers, masks);
            Write(handle => R2.r2Collider_SetCollisionGroups(handle, groups));
            Groups = groups;
            _changed();
        }

        private static R2.InteractionGroups Filter(uint layers, uint masks) =>
            new() { Memberships = layers, Filter = masks, TestMode = 0 };

        public void SetSize(Vector2 value) { if (value != _size) Reshape(() => _size = value); }
        public void SetOffset(Vector2 value) { if (value != _offset) Reshape(() => _offset = value); }
        public void SetRadius(float value) { if (value != _radius) Reshape(() => _radius = value); }
        public void SetDirection(CapsuleDirection2D value)
        {
            if (value != _direction) Reshape(() => _direction = value);
        }

        public void SetCells(IReadOnlyList<Vector2Int> value)
        {
            if (_cellSet.SetEquals(value)) _cells = value;
            else Reshape(() => Fill(value));
        }

        // Called once the collider exists, for terrain that starts without cells.
        public void ApplyEmptiness() => R2.Check(R2.r2Collider_SetEnabled(Native, NativeEnabled));

        public void StartRelation(RapierCollider2D other, bool trigger, long id)
        {
            Relations.Add((other, trigger), id);
            other.Relations.Add((this, trigger), id);
        }

        public void EndRelation(RapierCollider2D other, bool trigger)
        {
            Relations.Remove((other, trigger));
            other.Relations.Remove((this, trigger));
        }

        public void EndRelations()
        {
            foreach (var (other, trigger) in Relations.Keys) other.Relations.Remove((this, trigger));
            Relations.Clear();
        }

        private void Reshape(Action change)
        {
            var saved = (_size, _offset, _radius, _direction, _flipped, _cells, _cellSet);
            if (!IsTiles) _flipped ^= _reshaping();
            change();

            try
            {
                var shape = CreateShape();

                try
                {
                    _changed();
                    R2.Check(R2.r2Collider_SetShape(Native, shape));
                    if (Body == null) R2.Check(R2.r2Collider_SetPosition(Native, NativePose));
                    else R2.Check(R2.r2Collider_SetPositionWrtParent(Native, new R2.Pose(_offset, NativeTurn)));
                    if (IsTiles) ApplyEmptiness();
                    _reshaped();
                }
                finally { R2.r2FreeSharedShape(shape); }
            }
            catch
            {
                (_size, _offset, _radius, _direction, _flipped, _cells, _cellSet) = saved;
                throw;
            }
        }

        private static Vector2 Rotate(Vector2 value, float angle)
        {
            var (sin, cos) = (MathF.Sin(angle), MathF.Cos(angle));
            return new Vector2(value.X * cos - value.Y * sin, value.X * sin + value.Y * cos);
        }
    }
}
