using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using BlackThunder.UniEngine.CameraSystem;
using BlackThunder.UniEngine.Mep;
using SkiaSharp;

namespace BlackThunder.UniEngine.Samples.UniTraffic
{
    // One picture that the graphics card paints, layer over layer in the order in which they were added. That happens
    // on another thread while the mesh can change already, so it keeps copies of all that it needs.
    internal class RoadPicture : ICustomDrawOperation
    {
        // Front
        public Rect Bounds { get; }

        // Internal
        // It is painted larger and made smaller again, so that all edges are soft.
        private const int Sharpness = 2;
        // Three places for each face. Places of the mesh lie on its ground, and all others on the picture already.
        private readonly List<(SKPaint Paint, SKMatrix View, SKPoint[] Places, SKPoint[] UVs)> _layers = new();


        // Content --------------------
        // Construction
        public RoadPicture(Size size) => Bounds = new Rect(size);

        // Each material lies at one height and is only seen from above. They come in the order of their heights, so
        // that no depths have to be compared.
        public void AddMesh(MeshBuffer mesh, CameraView3D view, IReadOnlyDictionary<int, RoadTexture> textures)
        {
            foreach (var (material, indices) in mesh.Indices)
            {
                if (indices.Count == 0) continue;

                var (places, uvs) = (new SKPoint[indices.Count], new SKPoint[indices.Count]);
                for (int i = 0; i < indices.Count; i++)
                {
                    var (position, uv) = (mesh.Positions[indices[i]], mesh.UVs[indices[i]]);
                    (places[i], uvs[i]) = (new SKPoint(position.X, position.Z), new SKPoint(uv.X, uv.Y));
                }

                var height = mesh.Positions[indices[0]].Y;
                var paint = new SKPaint { Shader = textures[material].Shader };
                _layers.Add((paint, GetMatrix(view, height), places, uvs));
            }
        }

        // From a place at that height to the picture. The third row is the distance that the others are divided by.
        private static SKMatrix GetMatrix(CameraView3D view, float height)
        {
            var (size, eye) = (view.Viewport.Size, view.Position - new Vector3(0f, height, 0f));
            var focalLength = size.Y / (2f * MathF.Tan(view.Projection.FieldOfView * MathF.PI / 360f));
            var x = view.Right * focalLength + view.Direction * (size.X / 2f);
            var y = view.Up * -focalLength + view.Direction * (size.Y / 2f);
            var z = view.Direction;

            return new SKMatrix(
                x.X, x.Z, -Vector3.Dot(x, eye),
                y.X, y.Z, -Vector3.Dot(y, eye),
                z.X, z.Z, -Vector3.Dot(z, eye));
        }

        // Each one is a thin face, a little longer than the line, so that there is no gap where two of them meet.
        public void AddLines(Color color, double width, IEnumerable<(Point From, Point To)> lines) =>
            AddFaces(color, lines.Where(line => line.From != line.To).SelectMany(line =>
            {
                var way = (line.To - line.From) * (width / 2d / Point.Distance(line.From, line.To));
                var side = new Point(-way.Y, way.X);
                var (from, to) = (line.From - way / 2d, line.To + way / 2d);
                return new[] { from + side, from - side, to - side, from + side, to - side, to + side };
            }));

        public void AddFaces(Color color, IEnumerable<Point> places)
        {
            var corners = places.Select(place => new SKPoint((float)place.X, (float)place.Y)).ToArray();
            if (corners.Length > 0)
                _layers.Add((new SKPaint { Color = color.ToSKColor() }, SKMatrix.Identity, corners, null));
        }

        // Drawing --------------------
        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature) return;

            using var lease = feature.Lease();
            Draw(lease.SkCanvas, lease.GrContext);
        }

        // Without a graphics card, the processor paints the same.
        public void Draw(SKCanvas canvas, GRContext card = null)
        {
            var scale = canvas.TotalMatrix.ScaleX;
            var size = new SKSizeI(
                (int)MathF.Ceiling((float)Bounds.Width * scale), (int)MathF.Ceiling((float)Bounds.Height * scale));
            if (size.Width < 1 || size.Height < 1) return;

            var info = new SKImageInfo(size.Width * Sharpness, size.Height * Sharpness);
            using var surface = card == null ? SKSurface.Create(info) : SKSurface.Create(card, true, info);
            if (surface == null) return;

            surface.Canvas.Clear(SKColors.Transparent);
            surface.Canvas.Scale(scale * Sharpness);
            foreach (var (paint, view, places, uvs) in _layers)
            {
                using var vertices = SKVertices.CreateCopy(SKVertexMode.Triangles, places, uvs, null);
                surface.Canvas.Save();
                surface.Canvas.Concat(view);
                surface.Canvas.DrawVertices(vertices, SKBlendMode.Modulate, paint);
                surface.Canvas.Restore();
            }

            using var image = surface.Snapshot();
            var area = SKRect.Create(size.Width / scale, size.Height / scale);
            canvas.DrawImage(image, area, new SKSamplingOptions(SKFilterMode.Linear));
        }

        // Others --------------------
        public bool HitTest(Point place) => false;
        public bool Equals(ICustomDrawOperation other) => ReferenceEquals(this, other);

        public void Dispose()
        {
            foreach (var layer in _layers) layer.Paint.Dispose();
            _layers.Clear();
        }
    }
}
