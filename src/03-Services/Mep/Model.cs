using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Core;
using BlackThunder.UniEngine.Mathematics;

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
        private PartSpace _space;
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
        /// Restores a saved Element. Its Polys and their parts get the same Index they had when it was saved.
        /// </summary>
        public Element CreateElement(ElementData data)
        {
            ThrowIfBusy();
            var element = new Element(this, data);

            BeginEdit();
            _elements.Add(element);
            _space?.Follow(element);
            MarkChanged();
            EndEdit();

            return element;
        }

        internal void Remove(Element element)
        {
            _elements.Remove(element);
            _space?.Follow(element);
            MarkChanged();
        }

        // Search
        /// <summary>
        /// Finds every Vertex no farther away than the radius, the nearest first. Searches see an edit at once, even
        /// while it is still grouped with others.
        /// </summary>
        public IReadOnlyList<Vertex> FindVertices(Vector3 position, float radius) => Find<Vertex>(position, radius);
        public IReadOnlyList<Edge> FindEdges(Vector3 position, float radius) => Find<Edge>(position, radius);
        public IReadOnlyList<Face> FindFaces(Vector3 position, float radius) => Find<Face>(position, radius);

        private T[] Find<T>(Vector3 position, float radius) where T : PolyPart
        {
            if (!UniMath.IsFinite(position)) throw new ArgumentOutOfRangeException(nameof(position));
            if (!(radius >= 0f) || float.IsInfinity(radius)) throw new ArgumentOutOfRangeException(nameof(radius));

            return GetSpace().Find<T>(position, radius);
        }

        /// <summary>
        /// Finds every two Faces that pass through each other, in one Element or in two. What only touches or lies in
        /// the same plane is left out.
        /// </summary>
        public IReadOnlyList<FaceCollision> FindCollisions() =>
            FindCollisions(_elements.SelectMany(element => element.Polys).SelectMany(poly => poly.Faces), _ => true);

        internal IReadOnlyList<FaceCollision> FindCollisions(IEnumerable<Face> faces, Predicate<Face> isWanted) =>
            GetSpace().FindCollisions(faces, isWanted);

        // A Model that is never searched has none.
        private PartSpace GetSpace()
        {
            ThrowIfDisposed();
            return _space ??= new PartSpace(this);
        }

        internal void Follow(MeshPart part) => _space?.Follow(part);

        // Edit
        /// <summary>
        /// Groups edits of any number of Elements until the returned scope is disposed, so that the Model reports them
        /// once. Elements can also be created and disposed in between. Each Element still reports its own changes as
        /// soon as its edit ends.
        /// </summary>
        public IDisposable Edit()
        {
            ThrowIfBusy();
            BeginEdit();
            return new Handle(EndEdit);
        }

        internal void BeginEdit() => _depth++;

        internal void EndEdit()
        {
            if (--_depth > 0 || !_hasChanged) return;

            _hasChanged = false;
            IsReporting = true;
            try { Report(new MeshChange(MeshEvents.Shape)); }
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
        /// Adds every Element to a buffer.
        /// </summary>
        public void WriteTo(MeshBuffer buffer) => MeshWriter.Write(_elements, buffer);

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
            _space?.Dispose();
            ReleaseListeners();
        }
    }
}
