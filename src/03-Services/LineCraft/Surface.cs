using System;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// The sheet between two lines. The V of its texture goes along a line, and the U is the way from there to the
    /// right, both as long as they are.
    /// </summary>
    public class Surface : Sheet
    {
        // Front
        public Line Left { get; }
        public Line Right { get; }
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
                Structure.Redraw(this);
            }
        }

        // Internal
        private readonly Blueprint _blueprint;
        private readonly object _alongListener = new();
        private Line _along;


        // Content
        internal Surface(Structure structure, Blueprint blueprint, Line left, Line right) : base(structure)
        {
            (_blueprint, Left, Right) = (blueprint, left, right);
            foreach (var line in new[] { left, right }) Follow(line, this);
            FollowAlong(left);
        }

        private void FollowAlong(Line line)
        {
            _along = line;
            Structure.Watch(line);
            Follow(line, _alongListener);
        }

        private protected override PatchShape GetShape() =>
            Left.Path.IsEmpty || Right.Path.IsEmpty || Along.Path.IsEmpty
                ? PatchShape.Empty
                : new SurfaceShape(Left, Right, Along, Height);

        private protected override void OnDisposing()
        {
            Left.EventHub.Disconnect(this);
            Right.EventHub.Disconnect(this);
            _along.EventHub.Disconnect(_alongListener);
            _blueprint.Remove(this);
        }
    }
}
