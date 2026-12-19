using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// A mesh without a thickness, which lies on one or more lines and is seen from above. It is drawn again whenever
    /// one of the lines or of its settings changes.
    /// </summary>
    public abstract class Sheet : IDrawing
    {
        // Front --------------------
        // Mesh
        /// <summary>
        /// The mesh, which belongs to the sheet. It has no Polys as long as the lines leave nothing to fill, and other
        /// changes of it last until the sheet is drawn again.
        /// </summary>
        public Element Element => _patch.Element;

        // Settings
        /// <summary>
        /// How far the sheet lies above the lines.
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
        private protected Structure Structure { get; }
        private Patch _patch;
        private float _height;
        private int _material;


        // Content --------------------
        // Construction
        private protected Sheet(Structure structure)
        {
            Structure = structure;
            _patch = new Patch(structure.Model.CreateElement());
        }

        private protected void Follow(Line line, object listener) => line.EventHub.Connect(listener)
            .OnUpdatedWhen(LineEvents.Points, () => Structure.Redraw(this)).OnDisposing(Dispose);

        // Settings
        private void Set<T>(ref T field, T value)
        {
            ThrowIfDisposed();
            if (EqualityComparer<T>.Default.Equals(field, value)) return;

            field = value;
            Structure.Redraw(this);
        }

        // Mesh
        private protected abstract PatchShape GetShape();

        void IDrawing.Draw()
        {
            if (Element.IsDisposed) _patch = new Patch(Structure.Model.CreateElement());
            _patch.Update(GetShape(), Material);
        }

        // Lifetime
        private protected void ThrowIfDisposed()
        {
            if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
        }

        // Leaves the lines and the Blueprint.
        private protected abstract void OnDisposing();

        public void Dispose()
        {
            if (IsDisposed) return;

            IsDisposed = true;
            OnDisposing();
            Structure.Remove(Element);
        }
    }
}
