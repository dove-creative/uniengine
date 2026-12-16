namespace BlackThunder.UniEngine.Mep
{
    // A Vertex, Edge, Segment, or Face. It belongs to the Poly that holds everything attached to it.
    public abstract class PolyPart : MeshPart
    {
        public Poly Poly { get; internal set; }
        public override Element Element => Poly.Element;


        internal PolyPart() { }
    }
}
