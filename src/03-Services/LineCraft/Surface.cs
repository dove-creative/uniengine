using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// The area between two lines, which is seen from above. It is drawn again whenever one of the lines or of its
    /// settings changes. The V of its texture goes along a line, and the U is the way from there to the right, both as
    /// long as they are.
    /// </summary>
    public class Surface : IDrawing
    {
        // Front --------------------
        // Mesh
        public Line Left { get; }
        public Line Right { get; }
        /// <summary>
        /// The mesh, which belongs to the Surface. It has no Polys as long as one of the lines has no length, and other
        /// changes of it last until the Surface is drawn again.
        /// </summary>
        public Element Element => _patch.Element;

        // Settings
        /// <summary>
        /// The line that the texture follows. Both sides are connected where they lie beside the same place of it, so
        /// they have to go along with it. Without another one it is the left line, which then must not wind much more
        /// than the right one.
        /// </summary>
        public Line Along
        {
            get => _along;
            set
            {
                ThrowIfDisposed();
                if (value == null) throw new ArgumentNullException(nameof(value));
                if (value.IsDisposed) throw new ArgumentException("The line is disposed.", nameof(value));
                if (value == _along) return;

                _along.EventHub.Disconnect(_alongListener);
                FollowAlong(value);
                _structure.Redraw(this);
            }
        }
        /// <summary>
        /// How far the surface lies above the lines.
        /// </summary>
        public float Height
        {
            get => _height;
            set
            {
                if (float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
                Set(ref _height, value);
            }
        }
        /// <summary>
        /// The material number of all Faces.
        /// </summary>
        public int Material
        {
            get => _material;
            set => Set(ref _material, value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)));
        }

        // Property
        public bool IsDisposed { get; private set; }

        // Internal
        private readonly Structure _structure;
        private readonly Blueprint _blueprint;
        private readonly object _alongListener = new();
        private Patch _patch;
        private Line _along;
        private float _height;
        private int _material;


        // Content --------------------
        // Construction
        internal Surface(Structure structure, Blueprint blueprint, Line left, Line right)
        {
            (_structure, _blueprint, Left, Right) = (structure, blueprint, left, right);
            _patch = new Patch(structure.Model.CreateElement());

            foreach (var line in new[] { left, right }) Follow(line, this);
            FollowAlong(left);
        }

        private void FollowAlong(Line line)
        {
            _along = line;
            _structure.Watch(line);
            Follow(line, _alongListener);
        }

        private void Follow(Line line, object listener) => line.EventHub.Connect(listener)
            .OnUpdatedWhen(LineEvents.Points, () => _structure.Redraw(this)).OnDisposing(Dispose);

        // Settings
        private void Set<T>(ref T field, T value)
        {
            ThrowIfDisposed();
            if (EqualityComparer<T>.Default.Equals(field, value)) return;

            field = value;
            _structure.Redraw(this);
        }

        // Mesh
        void IDrawing.Draw()
        {
            if (Element.IsDisposed) _patch = new Patch(_structure.Model.CreateElement());

            var isEmpty = Left.Path.IsEmpty || Right.Path.IsEmpty || Along.Path.IsEmpty;
            _patch.Update(isEmpty ? SurfaceShape.Empty : new SurfaceShape(Left, Right, Along, Height), Material);
        }

        // Lifetime
        private void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(Surface));
        }

        public void Dispose()
        {
            if (IsDisposed) return;

            IsDisposed = true;
            Left.EventHub.Disconnect(this);
            Right.EventHub.Disconnect(this);
            _along.EventHub.Disconnect(_alongListener);
            _blueprint.Remove(this);
            _structure.Remove(Element);
        }
    }
}
