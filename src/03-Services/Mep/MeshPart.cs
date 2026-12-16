namespace BlackThunder.UniEngine.Mep
{
    // A Vertex, Edge, or Poly. It can move to another Element and stays the same object there.
    public abstract class MeshPart : MeshObject
    {
        // Front
        public Element Element { get; internal set; }
        /// <summary>
        /// The place in the list of the Element. It is kept by Save, and can change when a part is removed.
        /// </summary>
        public int Index { get; internal set; }

        // Internal
        // The part itself was changed in the running edit.
        internal bool IsMarked { get; set; }
        // The part looks different, because of itself or of what it is made of.
        internal abstract bool HasChanged { get; }


        // Content
        internal MeshPart(Element element) => Element = element;

        private protected override void OnObserved() => Element.Observe(this);
    }
}
