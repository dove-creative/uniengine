using System;
using System.Numerics;
using BlackThunder.UniEngine.Mep;

namespace BlackThunder.UniEngine.Samples.Mep
{
    internal record RingData(int Edge, float Rate);

    // Hangs on one Edge and knows nothing else of the mesh the Edge belongs to.
    internal class Ring : IDisposable
    {
        // Front
        public const int Material = 3;
        public Element Element { get; }

        // Internal
        private const int Steps = 20;
        private const int Sides = 8;
        private const float Radius = 0.2f;
        private const float Thickness = 0.03f;
        private readonly EdgePin _pin;
        private readonly Vertex[,] _vertices = new Vertex[Steps, Sides];


        // Content
        public Ring(Edge edge, float rate = 0.5f)
        {
            _pin = new EdgePin(edge, rate);
            Element = edge.Element.Model.CreateElement();

            using (Element.Edit())
            {
                for (int i = 0; i < Steps; i++)
                    for (int j = 0; j < Sides; j++)
                        _vertices[i, j] = Element.CreateVertex(_pin.Transform.Position);

                for (int i = 0; i < Steps; i++)
                {
                    for (int j = 0; j < Sides; j++)
                    {
                        var (nextI, nextJ) = ((i + 1) % Steps, (j + 1) % Sides);
                        var poly = Element.CreatePoly(
                            _vertices[i, j], _vertices[i, nextJ], _vertices[nextI, nextJ], _vertices[nextI, j]);
                        poly.Material = Material;
                    }
                }

                Place();
                Element.Smooth(180f);
            }

            _pin.EventHub.Connect(this).OnUpdated(Place).OnDisposing(Dispose);
        }

        public RingData Save() => new(_pin.Edge.Index, _pin.Rate);

        private void Place()
        {
            using (Element.Edit())
            {
                for (int i = 0; i < Steps; i++)
                    for (int j = 0; j < Sides; j++)
                        _vertices[i, j].Position = GetPosition(i, j);
            }
        }

        private Vector3 GetPosition(int step, int side)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * step / Steps);
            var (sideSin, sideCos) = MathF.SinCos(MathF.Tau * side / Sides);
            var distance = Radius + Thickness * sideCos;
            var local = new Vector3(distance * cos, Thickness * sideSin, Radius + distance * sin);

            return _pin.Transform.Position + Vector3.Transform(local, _pin.Transform.Rotation);
        }

        public void Dispose()
        {
            _pin.Dispose();
            Element.Dispose();
        }
    }
}
