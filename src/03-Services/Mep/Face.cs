namespace BlackThunder.UniEngine.Mep
{
    // One triangle of a Poly. It is calculated from the Poly when needed and is not a part to hold on to.
    public readonly struct Face
    {
        public Vertex A { get; }
        public Vertex B { get; }
        public Vertex C { get; }


        public Face(Vertex a, Vertex b, Vertex c)
        {
            A = a;
            B = b;
            C = c;
        }
    }
}
