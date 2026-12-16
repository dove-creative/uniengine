using System;
using System.Numerics;
using BlackThunder.UniEngine.CameraSystem;

namespace BlackThunder.UniEngine.Tests
{
    internal readonly struct Point3
    {
        public readonly double X, Y, Z;


        public Point3(double x, double y, double z) => (X, Y, Z) = (x, y, z);
        public Point3(Vector3 value) => (X, Y, Z) = (value.X, value.Y, value.Z);

        public static Point3 operator +(Point3 a, Point3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Point3 operator -(Point3 a, Point3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Point3 operator *(Point3 a, double b) => new(a.X * b, a.Y * b, a.Z * b);
        public double Dot(Point3 b) => X * b.X + Y * b.Y + Z * b.Z;
        public double Length => Math.Sqrt(Dot(this));
        public Vector3 ToVector3() => new((float)X, (float)Y, (float)Z);
    }

    // A camera in doubles that only knows where a world point appears, and solves for points that appear somewhere.
    internal class CameraModel3D
    {
        public Point3 Center;
        public double Yaw, Pitch, Distance;
        public bool IsOrthographic;

        // Field of view in degrees, or the visible height when orthographic.
        public double Lens;
        public Viewport Viewport;

        public Point3 Right => Turn(1, 0, 0);
        public Point3 Up => Turn(0, 1, 0);
        public Point3 Direction => Turn(0, 0, 1);
        public Point3 Ahead => new(-Right.Z, 0, Right.X);
        public Point3 Position => Center - Direction * Distance;
        public double VisibleHeight => HeightAt(Distance);


        public CameraModel3D(CameraView3D view)
        {
            Center = new Point3(view.Center);
            (Yaw, Pitch, Distance, Viewport) = (view.Yaw, view.Pitch, view.Distance, view.Viewport);
            IsOrthographic = view.Projection.IsOrthographic;
            Lens = IsOrthographic ? view.Projection.Height : view.Projection.FieldOfView;
        }

        // Tilts an axis of a camera that looks along +Z down first, and turns it to the right after that.
        private Point3 Turn(double x, double y, double z)
        {
            var (yaw, pitch) = (Yaw * Math.PI / 180, Pitch * Math.PI / 180);
            (y, z) = (y * Math.Cos(pitch) - z * Math.Sin(pitch), y * Math.Sin(pitch) + z * Math.Cos(pitch));
            return new Point3(x * Math.Cos(yaw) + z * Math.Sin(yaw), y, z * Math.Cos(yaw) - x * Math.Sin(yaw));
        }

        public double DepthOf(Point3 point) => (point - Position).Dot(Direction);

        // World length that the height of the screen covers at the depth of the point.
        public double HeightOf(Point3 point) => HeightAt(DepthOf(point));

        public Vector2 ToScreen(Vector3 point) => ToScreen(new Point3(point));
        public Vector2 ToScreen(Point3 point)
        {
            var offset = point - Position;
            var scale = Viewport.Size.Y / HeightAt(offset.Dot(Direction));
            return new Vector2(
                (float)(Viewport.Center.X + offset.Dot(Right) * scale),
                (float)(Viewport.Center.Y + offset.Dot(Up) * scale));
        }

        private double HeightAt(double depth) =>
            IsOrthographic ? Lens : 2 * depth * Math.Tan(Lens * Math.PI / 360);

        // Point that appears at the screen position, at a depth.
        public Point3 PointAt(Vector2 screen, double depth)
        {
            var scale = HeightAt(depth) / Viewport.Size.Y;
            return Position + Direction * depth
                + Right * ((screen.X - Viewport.Center.X) * scale) + Up * ((screen.Y - Viewport.Center.Y) * scale);
        }

        // Slides a point along two axes until it appears at the screen position; both conditions are linear.
        public Point3 Slide(Point3 point, Point3 first, Point3 second, Vector2 screen)
        {
            var origin = point - Position;
            var x = Condition(Right, (screen.X - Viewport.Center.X) / Viewport.Size.Y);
            var y = Condition(Up, (screen.Y - Viewport.Center.Y) / Viewport.Size.Y);
            var determinant = x.First * y.Second - x.Second * y.First;
            var a = (x.Value * y.Second - x.Second * y.Value) / determinant;
            var b = (x.First * y.Value - x.Value * y.First) / determinant;
            return point + first * a + second * b;

            (double First, double Second, double Value) Condition(Point3 axis, double part)
            {
                if (IsOrthographic) return (first.Dot(axis), second.Dot(axis), part * Lens - origin.Dot(axis));

                // Along the axis minus the part of the height that is visible at the depth of the point.
                var skewed = axis - Direction * (part * HeightAt(1));
                return (first.Dot(skewed), second.Dot(skewed), -origin.Dot(skewed));
            }
        }
    }
}
