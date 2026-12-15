using System;
using System.Collections.Generic;
using System.Numerics;
using Aura3D.Avalonia;
using Aura3D.Core.Geometries;
using Aura3D.Core.Nodes;
using Aura3D.Core.Resources;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SystemColor = System.Drawing.Color;

namespace BlackThunder.UniEngine.Samples.CameraSystem
{
    // Shows the city with Aura3D. The cameras know nothing about it; only their view is handed over.
    internal class CityViewport : SceneViewport
    {
        // Internal --------------------
        // Scene
        private readonly CityDemoScene _scene;
        private readonly Aura3DView _view;
        private readonly Overlay _overlay;

        // Nodes, which exist once Aura3D has its graphics context
        private readonly BoxGeometry _box = new();
        private readonly List<Mesh> _edges = new();
        private Mesh _world;

        // Style
        private const float EdgeWidth = 0.4f;


        // Content --------------------
        // Construction
        public CityViewport(CityDemoScene scene) : base(scene)
        {
            _scene = scene;

            // Input belongs to this viewport, and a frame is needed only when something changed.
            _view = new Aura3DView
            {
                AutoRequestNextFrameRendering = false,
                EnablePicking = false,
                Focusable = false,
                IsHitTestVisible = false,
            };
            _view.PipelineSettings.AmbientIntensity = 0.35f;
            _view.SceneInitialized += (_, _) => Build();
            _overlay = new Overlay(this);

            var layers = new Panel { Background = new SolidColorBrush(Color.Parse("#0C1522")) };
            layers.Children.Add(_view);
            layers.Children.Add(_overlay);
            Child = layers;
        }

        private void Build()
        {
            _view.Scene.Background = Texture.CreateFromColor(ToLinear(0x0C1522));
            _view.AddNode(new DirectionalLight { RotationDegrees = new Vector3(-52f, 32f, 0f) });

            var length = CityMap.GroundLength;
            AddBox(new Vector3(0f, -0.5f, 0f), new Vector3(length, 1f, length), Paint(0x121E2D));
            _world = AddBox(Vector3.Zero, Vector3.One, Paint(0x24374E));

            var (building, tower, park) = (Paint(0x5D7A9B), Paint(0xA9BDD6), Paint(0x3A856C));
            foreach (var lot in CityMap.Lots)
            {
                AddBox(lot.Center3D, lot.Size3D,
                    lot.Kind switch { LotKind.Park => park, LotKind.Tower => tower, _ => building });
            }

            var edge = Paint(0x64CDE5);
            for (int i = 0; i < 4; i++) _edges.Add(AddBox(Vector3.Zero, Vector3.One, edge));

            ApplyWorld();
            ApplyView();
        }

        private Mesh AddBox(Vector3 center, Vector3 size, Material material)
        {
            var mesh = new Mesh { Geometry = _box, Material = material, Position = Flip(center), Scale = size };
            _view.AddNode(mesh);
            return mesh;
        }

        private static Material Paint(int color)
        {
            var material = new Material();
            material.SetTexture("BaseColor", Texture.CreateFromColor(ToLinear(color)));
            return material;
        }

        // Aura3D brightens the colors it is given when it writes them to the screen.
        private static SystemColor ToLinear(int color)
        {
            return SystemColor.FromArgb(Convert(color >> 16), Convert(color >> 8), Convert(color));

            static int Convert(int channel) => (int)MathF.Round(MathF.Pow((channel & 0xFF) / 255f, 2.2f) * 255f);
        }

        // Update
        public override void Refresh()
        {
            _overlay.InvalidateVisual();
            if (_world == null) return;

            ApplyWorld();
            ApplyView();
            _view.RequestNextFrameRendering();
        }

        // Hands a view over as a camera of an engine would take it. Aura3D is right-handed and looks along -Z.
        private void ApplyView()
        {
            var (view, camera) = (_scene.View, _view.MainCamera);
            camera.Position = Flip(view.Position);
            camera.RotationQuaternion = Quaternion.CreateFromYawPitchRoll(
                ToRadians(-view.Yaw), ToRadians(-view.Pitch), 0f);
            camera.SetClippingPlanes(view.NearDepth, view.FarDepth);
            camera.ProjectionType = view.Projection.IsOrthographic
                ? ProjectionType.Orthographic : ProjectionType.Perspective;
            if (view.Projection.IsOrthographic) camera.OrthographicSize = view.Projection.Height;
            else camera.FieldOfView = view.Projection.FieldOfView;

            static float ToRadians(float degrees) => degrees * MathF.PI / 180f;
        }

        private void ApplyWorld()
        {
            var length = _scene.WorldLength;
            _world.Position = new Vector3(0f, 0.05f, 0f);
            _world.Scale = new Vector3(length, 0.1f, length);
            for (int i = 0; i < _edges.Count; i++)
            {
                var side = (i < 2 ? length : -length) / 2f;
                var alongX = i % 2 == 0;
                _edges[i].Enable = _scene.HasBounds;
                _edges[i].Position = alongX ? new Vector3(0f, 0.2f, side) : new Vector3(side, 0.2f, 0f);
                _edges[i].Scale = alongX
                    ? new Vector3(length + EdgeWidth, EdgeWidth, EdgeWidth)
                    : new Vector3(EdgeWidth, EdgeWidth, length + EdgeWidth);
            }
        }

        private static Vector3 Flip(Vector3 position) => new(position.X, position.Y, -position.Z);

        private void DrawOverlay(DrawingContext context)
        {
            if (_scene.Anchor is { } anchor && _scene.ToScreen(anchor) is { } position)
                DrawAnchor(context, new Point(position.X, Bounds.Height - position.Y));
        }


        // Draws above the 3D picture, which covers what the viewport itself draws.
        private class Overlay : Control
        {
            // Internal
            private readonly CityViewport _owner;


            // Content
            public Overlay(CityViewport owner)
            {
                _owner = owner;
                IsHitTestVisible = false;
            }

            public override void Render(DrawingContext context) => _owner.DrawOverlay(context);
        }
    }
}
