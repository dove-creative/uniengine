using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniEngine.Mep
{
    // Elements that share one coordinate space. However many of them follow an edit, the Model reports it once.
    public class Model : MeshObject
    {
        // Front
        public IReadOnlyList<Element> Elements => _elements;

        // Internal
        internal bool IsReporting { get; private set; }
        private readonly List<Element> _elements = new();
        private bool _hasChanged;
        private int _depth;


        // Content --------------------
        // Elements
        public Element CreateElement()
        {
            ThrowIfBusy();
            var element = new Element(this);
            _elements.Add(element);

            return element;
        }
        /// <summary>
        /// Restores a saved Element. Its Vertices, Edges, and Polys get the same Index they had when it was saved.
        /// </summary>
        public Element CreateElement(ElementData data)
        {
            ThrowIfBusy();
            var element = new Element(this, data);

            BeginEdit();
            _elements.Add(element);
            MarkChanged();
            EndEdit();

            return element;
        }

        internal void Remove(Element element)
        {
            _elements.Remove(element);
            MarkChanged();
        }

        // Edit
        internal void BeginEdit() => _depth++;

        internal void EndEdit()
        {
            if (--_depth > 0 || !_hasChanged) return;

            _hasChanged = false;
            IsReporting = true;
            try { Report(MeshEvents.Shape); }
            finally { IsReporting = false; }
        }

        internal void MarkChanged() => _hasChanged = true;

        internal void ThrowIfBusy()
        {
            ThrowIfDisposed();
            if (IsReporting)
                throw new InvalidOperationException("A Model cannot be edited while it is reporting a change.");
        }

        // Output
        /// <summary>
        /// Adds every Element to a buffer. Fails without touching the buffer when a Poly cannot be split into faces.
        /// </summary>
        public bool TryWriteTo(MeshBuffer buffer) => MeshWriter.TryWrite(_elements, buffer);

        // Lifetime
        public override void Dispose()
        {
            if (IsDisposed) return;
            if (_depth > 0 || IsReporting)
                throw new InvalidOperationException("A Model cannot be disposed during an edit.");

            // Disposing an Element can dispose the ones that follow it.
            BeginEdit();
            try { foreach (var element in _elements.ToArray()) element.Dispose(); }
            finally { _depth--; }

            IsDisposed = true;
            ReleaseListeners();
        }
    }
}
