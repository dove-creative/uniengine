using System;
using System.Linq;
using System.Numerics;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.UniEngine.Samples.Mep
{
    internal record WallData(ElementData Element, int Window);

    // A closed box with a window in its front. Points can be added to the outline of the window.
    internal class Wall
    {
        public const int Material = 0;
        public const int GlassMaterial = 1;
        public Element Element { get; }
        public Poly Window { get; }


        public Wall(Model model, float width, float height, float thickness, float margin)
        {
            Element = model.CreateElement();

            using (Element.Edit())
            {
                var front = CreateCorners(0f, 0f);
                var back = CreateCorners(0f, thickness);
                var window = CreateCorners(margin, 0f);

                for (int i = 0; i < 4; i++)
                {
                    var next = (i + 1) % 4;
                    Element.CreatePoly(front[i], front[next], window[next], window[i]);
                    Element.CreatePoly(front[next], front[i], back[i], back[next]);
                }

                Element.CreatePoly(back.Reverse().ToArray());
                Window = Element.CreatePoly(window);
                Window.Material = GlassMaterial;
            }

            Vertex[] CreateCorners(float inset, float z) => new[]
            {
                Element.CreateVertex(new Vector3(inset, inset, z)),
                Element.CreateVertex(new Vector3(inset, height - inset, z)),
                Element.CreateVertex(new Vector3(width - inset, height - inset, z)),
                Element.CreateVertex(new Vector3(width - inset, inset, z)),
            };
        }

        public Wall(Model model, WallData data)
        {
            Element = model.CreateElement(data.Element);
            Window = Element.Polys[data.Window];
        }

        // An added point has an Edge to either side. A corner of the window also has one to the corner of the wall.
        public static bool IsAddedPoint(Vertex vertex) => vertex.Edges.Count == 2;

        public void AddPoint(Edge edge, float rate) => edge.Split(rate);

        public void RemovePoint(Vertex vertex)
        {
            if (!IsAddedPoint(vertex)) throw new ArgumentException("A corner cannot be removed.", nameof(vertex));
            vertex.Edges[0].Merge(vertex.Edges[1]);
        }

        public WallData Save() => new(Element.Save(), Window.Index);
    }
}
