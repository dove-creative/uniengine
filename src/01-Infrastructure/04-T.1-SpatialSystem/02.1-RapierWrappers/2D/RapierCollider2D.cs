using System;
using System.Collections.Generic;
using System.Linq;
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
            Composite,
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
        // Without cells or parts there is no shape to give to the engine, so a disabled collider holds the place.
        public bool HasShape => Kind switch
        {
            Shape.Tiles => _cells.Count > 0,
            Shape.Composite => _parts.Count > 0,
            _ => true,
        };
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
        public bool IsComposite => Kind == Shape.Composite;
        public IReadOnlyList<CompositePart2D> Parts => _parts;
        // The parts in the local space of the collider.
        public RapierConvex2D[] LocalParts { get; private set; }

        // The filter the engine applies to this collider.
        public R2.InteractionGroups Groups { get; private set; } = Filter(uint.MaxValue, uint.MaxValue);

        // The relations reported as started, by the other collider and kind, with their IDs.
        public Dictionary<(RapierCollider2D Other, bool Trigger), long> Relations { get; } = new();

        // Internal
        private const float CircleStretch = 1e-5f;
        private const float SmallestStretch = 1e-6f;
        private Action _changed;
        private Func<bool> _reshaping;
        private Action _reshaped;
        private R2.ColliderHandle? _physical;
        // The engine keeps the contact points of touching colliders until they move relative to each other, even when
        // a shape changes. Every simple shape looks the same after half a turn, so a new shape gets one, and a
        // composite is made upside down for it. The engine does not keep the points of terrain.
        private bool _flipped;
        private Transform2D _pose;
        private Vector2 _size;
        private Vector2 _offset;
        private float _radius;
        private CapsuleDirection2D _direction;
        private IReadOnlyList<Vector2Int> _cells;
        private HashSet<Vector2Int> _cellSet;
        private IReadOnlyList<CompositePart2D> _parts;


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

        public RapierCollider2D(Transform2D pose, IReadOnlyList<CompositePart2D> parts)
            : this(Shape.Composite, pose) => Fill(parts);

        public RapierCollider2D(RapierBody2D body, IReadOnlyList<CompositePart2D> parts)
            : this(Shape.Composite, body) => Fill(parts);

        private void Fill(IReadOnlyList<CompositePart2D> parts)
        {
            _parts = parts;
            LocalParts = parts.Select(part => new RapierConvex2D(part.Corners.ToArray(), part.Radius)).ToArray();
        }

        private void Fill(IReadOnlyList<Vector2Int> cells)
        {
            _cells = cells;
            _cellSet = new HashSet<Vector2Int>(cells);
        }

        // The native pose places the shape center; the domain pose stays the owner's pose.
        public R2.Pose NativePose => Turned(0f);
        // The frame of the shape without the half turn, which the physical world never needs.
        private R2.Pose Frame => new(Pose.Position + Rotate(_offset, Radians(Pose.Rotation)), Radians(Pose.Rotation));
        public Vector2 NativePivot => _flipped ? _offset : -_offset;
        private float NativeTurn => _flipped ? MathF.PI : 0f;
        // The native pose after turning around the domain pose by the angle in radians.
        public R2.Pose Turned(float angle)
        {
            var pose = Pose;
            var turned = Radians(pose.Rotation) + angle;
            return new R2.Pose(pose.Position + Rotate(_offset, turned), turned + NativeTurn);
        }

        public Vector2 NativeToWorld(Vector2 local) => ToWorld(_flipped ? -local : local);
        public Vector2 ToWorld(Vector2 local) => Frame.Translation.Common + DirectionToWorld(local);
        public Vector2 ToLocal(Vector2 world) => DirectionToLocal(world - Frame.Translation.Common);
        public Vector2 DirectionToLocal(Vector2 world) => Rotate(world, -Frame.Angle);
        public Vector2 DirectionToWorld(Vector2 local) => Rotate(local, Frame.Angle);

        // The convex shapes this collider consists of, turned by the angle and with the inset below their surface.
        public RapierConvex2D[] Shapes(float angle, float inset)
        {
            var half = _size * 0.5f;
            var shapes = Kind switch
            {
                Shape.Box => new[]
                {
                    new RapierConvex2D(new[]
                    {
                        half, new Vector2(-half.X, half.Y), -half, new Vector2(half.X, -half.Y),
                    }, 0f),
                },
                Shape.Circle => new[] { new RapierConvex2D(new[] { Vector2.Zero }, _radius) },
                Shape.Composite => LocalParts,
                _ => new[]
                {
                    new RapierConvex2D(new[] { AxisEnd, -AxisEnd },
                        (_direction == CapsuleDirection2D.Vertical ? _size.X : _size.Y) * 0.5f),
                },
            };
            var turned = Radians(Pose.Rotation) + angle;
            return Array.ConvertAll(shapes, shape =>
            {
                var core = shape.Corners.Length > 2 ? RapierConvex2D.Inset(shape.Corners, inset) : shape.Corners;
                return new RapierConvex2D(
                    Array.ConvertAll(core, corner => Pose.Position + Rotate(_offset + corner, turned)),
                    MathF.Max(0f, shape.Radius - inset));
            });
        }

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
                if (!HasShape) return default;

                var shape = IsComposite ? Composite(0f, false) : CreateShape();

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
            Shape.Composite => Composite(growth, _flipped),
            _ => Capsule(Vector2.Zero, _size + new Vector2(growth * 2f), _direction),
        };

        // The shape of the collider in the physical world.
        private IntPtr CreateBodyShape() => Kind switch
        {
            Shape.Circle => Circle(Vector2.Zero, _radius),
            Shape.Composite => Composite(0f, false),
            _ => CreateShape(),
        };

        // The engine gives points of a compound in the space of the part, so the parts carry their places in their
        // corners instead of a pose.
        private IntPtr Composite(float growth, bool flipped)
        {
            return HasShape ? R2.Compound(LocalParts.Length, index => Part(LocalParts[index])) : R2.Ball(1f);

            IntPtr Part(in RapierConvex2D part)
            {
                var corners = flipped ? Array.ConvertAll(part.Corners, corner => -corner) : part.Corners;
                var radius = part.Radius + growth;
                if (corners.Length == 1) return Circle(corners[0], radius);
                if (corners.Length == 2) return R2.Capsule(corners[0], corners[1], radius);
                var native = Array.ConvertAll(RapierConvex2D.Inset(corners, -radius), corner => new R2.Vector(corner));
                return radius > 0f ? R2.RoundPolygon(native, radius) : R2.Polygon(native);
            }
        }

        // The engine fails in the step after a ball leaves a cell of terrain, so this is a capsule too short to tell
        // from a ball.
        private static IntPtr Circle(Vector2 center, float radius)
        {
            var farthest = MathF.Max(MathF.Abs(center.X), MathF.Abs(center.Y));
            var half = Vector2.UnitY * MathF.Max(radius * CircleStretch, farthest * SmallestStretch);
            return R2.Capsule(center - half, center + half, radius);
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
            Shape.Composite => Thickness * 0.5f,
            _ => (_direction == CapsuleDirection2D.Vertical ? _size.X : _size.Y) * 0.25f,
        });

        // From the center to the nearest side, of the thinnest part. The engine compares it with the motion of a step
        // to find fast bodies.
        public float Thickness => Kind switch
        {
            Shape.Circle => _radius,
            Shape.Composite => HasShape
                ? LocalParts.Min(part => RapierConvex2D.Thickness(part.Corners, part.Radius)) : 1f,
            _ => MathF.Min(_size.X, _size.Y) * 0.5f,
        };

        // The distance from the pose that no point of the shape exceeds.
        public float Reach => Kind == Shape.Composite
            ? LocalParts.Max(part => part.Corners.Max(corner => corner.Length()) + part.Radius)
            : _offset.Length() + (Kind == Shape.Circle ? _radius : _size.Length() * 0.5f);

        // How far the point that a turn moves most is from the pose, not counting round outlines.
        public float TurnRadius => _offset.Length() + Kind switch
        {
            Shape.Box => _size.Length() * 0.5f,
            Shape.Circle => 0f,
            Shape.Composite => LocalParts.Max(part => part.Corners.Max(corner => corner.Length())),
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

            if (Body == null) R2.Check(R2.r2Collider_SetPosition(native, Frame));
            else R2.Check(R2.r2Collider_SetPositionWrtParent(native, new R2.Pose(_offset, 0f)));
            R2.Check(R2.r2Collider_SetDensity(native, 0f));
            R2.Check(R2.r2Collider_SetFriction(native, Friction));
            R2.Check(R2.r2Collider_SetSensor(native, IsTrigger ? RapierInterop.True : RapierInterop.False));
            R2.Check(R2.r2Collider_SetCollisionGroups(native, Groups));
            R2.Check(R2.r2Collider_SetEnabled(native, NativeEnabled));
            if (IsComposite) R2.Check(R2.r2Collider_SetActiveHooks(native, RapierInterop.EditContacts));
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
                R2.Check(R2.r2Collider_SetPosition(Native, NativePose));
                if (_physical.HasValue) R2.Check(R2.r2Collider_SetPosition(_physical.Value, Frame));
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

        public void SetParts(IReadOnlyList<CompositePart2D> value)
        {
            var same = value.Count == _parts.Count && value.Zip(_parts, (first, second) =>
                first.Radius == second.Radius && first.Corners.SequenceEqual(second.Corners)).All(equal => equal);
            if (same) _parts = value;
            else Reshape(() => Fill(value));
        }

        // Called once the collider exists, for a collider that starts without a shape.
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
            var saved = (_size, _offset, _radius, _direction, _flipped, _cells, _cellSet, _parts, LocalParts);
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
                    if (IsTiles || IsComposite) ApplyEmptiness();
                    _reshaped();
                }
                finally { R2.r2FreeSharedShape(shape); }
            }
            catch
            {
                (_size, _offset, _radius, _direction, _flipped, _cells, _cellSet, _parts, LocalParts) = saved;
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
