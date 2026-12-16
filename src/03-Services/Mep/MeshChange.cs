namespace BlackThunder.UniEngine.Mep
{
    public readonly struct MeshChange
    {
        public MeshEvents Type { get; }
        /// <summary>
        /// The new object of a Split, the other object of a Merge, or what replaces this one. Null for a Shape.
        /// </summary>
        public MeshObject Other { get; }


        public MeshChange(MeshEvents type, MeshObject other = null)
        {
            Type = type;
            Other = other;
        }

        public override string ToString() => Other == null ? $"{Type}" : $"{Type} ({Other.GetType().Name})";
    }
}
