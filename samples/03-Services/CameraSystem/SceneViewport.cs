using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Vector2 = System.Numerics.Vector2;

namespace BlackThunder.UniEngine.Samples.CameraSystem
{
    // Hands the input of the window over to a scene. How the scene looks is up to the viewports.
    internal abstract class SceneViewport : Decorator
    {
        // Internal --------------------
        // Scene
        private readonly IDemoScene _scene;

        // Input
        private readonly HashSet<Key> _keys = new();

        // Style
        private static readonly IBrush _anchor = new SolidColorBrush(Color.Parse("#FFD166"));


        // Content --------------------
        // Construction
        protected SceneViewport(IDemoScene scene)
        {
            _scene = scene;
            ClipToBounds = true;
            Focusable = true;
            MinWidth = 440;
            MinHeight = 320;
            SizeChanged += (_, _) =>
            {
                // A minimized window has no size to show a view in.
                if (Bounds.Width >= 1d && Bounds.Height >= 1d)
                    _scene.Resize(new Vector2((float)Bounds.Width, (float)Bounds.Height));
            };
            LostFocus += (_, _) =>
            {
                _keys.Clear();
                UpdateMovement();
            };
        }

        // Shows the present state of the scene.
        public abstract void Refresh();

        // Screen positions of the cameras start at the lower left corner, those of Avalonia at the upper left.
        private Vector2 ToScreen(Point position) => new((float)position.X, (float)(Bounds.Height - position.Y));

        // Drawing
        protected static void DrawAnchor(DrawingContext context, Point position)
        {
            var pen = new Pen(_anchor, 2d);
            context.DrawLine(pen, position - new Vector(13d, 0d), position + new Vector(13d, 0d));
            context.DrawLine(pen, position - new Vector(0d, 13d), position + new Vector(0d, 13d));
            context.DrawEllipse(null, pen, position, 7d, 7d);
        }

        // Pointer
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            Focus();
            var point = e.GetCurrentPoint(this);
            var isSecondary = point.Properties.IsRightButtonPressed;
            if (!isSecondary && !point.Properties.IsLeftButtonPressed) return;

            _scene.Press(ToScreen(point.Position), isSecondary);
            e.Pointer.Capture(this);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            _scene.MovePointer(ToScreen(e.GetPosition(this)));
        }

        // Losing the capture ends the control, whether the button was released or the window took it away.
        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            e.Pointer.Capture(null);
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            _scene.Release();
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);
            _scene.Zoom((float)e.Delta.Y, ToScreen(e.GetPosition(this)));
            e.Handled = true;
        }

        // Keys
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Key == Key.F) _scene.ShowWorld();
            else if (GetDirection(e.Key) != Vector2.Zero || GetTurn(e.Key) != 0f) _keys.Add(e.Key);
            else return;

            UpdateMovement();
            e.Handled = true;
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (!_keys.Remove(e.Key)) return;

            UpdateMovement();
            e.Handled = true;
        }

        private void UpdateMovement()
        {
            var direction = Vector2.Zero;
            var turn = 0f;
            foreach (var key in _keys)
            {
                direction += GetDirection(key);
                turn += GetTurn(key);
            }

            _scene.Direction = direction;
            _scene.Turn = turn;
        }

        private static Vector2 GetDirection(Key key) => key switch
        {
            Key.Left or Key.A => -Vector2.UnitX,
            Key.Right or Key.D => Vector2.UnitX,
            Key.Down or Key.S => -Vector2.UnitY,
            Key.Up or Key.W => Vector2.UnitY,
            _ => Vector2.Zero,
        };

        private static float GetTurn(Key key) => key switch
        {
            Key.Q => -1f,
            Key.E => 1f,
            _ => 0f,
        };
    }
}
