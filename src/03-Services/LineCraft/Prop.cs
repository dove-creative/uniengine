using System;
using System.Numerics;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// A model that stands somewhere on the structure. LineCraft only decides about its place, and whoever shows the
    /// structure loads the model and puts it there.
    /// </summary>
    public class Prop : IDisposable
    {
        // Front
        /// <summary>
        /// What tells the model apart from others. LineCraft does not read it.
        /// </summary>
        public string ModelPath { get; }
        public Vector3 Position { get; private set; }
        public Quaternion Rotation { get; private set; } = Quaternion.Identity;

        // Property
        public bool IsDisposed { get; private set; }

        // Internal
        private readonly Structure _structure;
        private readonly Blueprint _blueprint;


        // Content
        internal Prop(Structure structure, Blueprint blueprint, string modelPath)
        {
            if (string.IsNullOrWhiteSpace(modelPath))
                throw new ArgumentException("A model needs a path.", nameof(modelPath));
            (_structure, _blueprint, ModelPath) = (structure, blueprint, modelPath);
        }

        public void MoveTo(Vector3 position, Quaternion rotation)
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(Prop));
            if (Position == position && Rotation == rotation) return;

            (Position, Rotation) = (position, rotation);
            _structure.ReportProps();
        }

        /// <summary>
        /// Puts the model beside a point, where a Section of a bar along the line has the given place. X and Y of the
        /// model are those of the Section, and Z follows the line. It does not go along when the point moves.
        /// </summary>
        public void MoveTo(Point point, Vector2 at)
        {
            if (point == null) throw new ArgumentNullException(nameof(point));
            if (!point.IsActive) throw new ArgumentException("The line does not have the point now.", nameof(point));

            var (position, rotation) = point.Line.Path.GetPose(point.Place, at);
            MoveTo(position, rotation);
        }

        public void Dispose()
        {
            if (IsDisposed) return;

            IsDisposed = true;
            _blueprint.Remove(this);
            _structure.Remove(this);
        }
    }
}
