namespace BlackThunder.UniEngine.Mep
{
    // A Poly or something in one. It can move to another Element and stays the same object there.
    public abstract class MeshPart : MeshObject
    {
        // Front
        public abstract Element Element { get; }
        /// <summary>
        /// The place in the list this part belongs to. It is kept by Save, and can change with any edit.
        /// </summary>
        public int Index { get; internal set; }

        // Internal
        // The part itself was changed in the running edit.
        internal bool IsMarked { get; set; }
        // The part looks different, because of itself or of what it is made of.
        internal virtual bool HasChanged => IsMarked;


        // Content
        private protected override void OnObserved()
        {
            Remember();
            Element.Observe(this);
        }

        // Keeps what later edits are compared with.
        internal virtual void Remember() { }
    }
}
