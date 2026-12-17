using System;
using System.Numerics;

namespace BlackThunder.LineCraft
{
    // A corner between two legs. Inward points to the inside of the turn, at a right angle to a leg.
    internal class Bend
    {
        // Front
        public Frame Before { get; }
        public Frame After { get; }
        public Vector3 Axis { get; }
        public Vector3 InwardBefore { get; }
        public Vector3 InwardAfter { get; }
        // Where the sides of both legs meet, for each unit inward.
        public Vector3 Tip { get; }
        // The way from the corner to there along a leg, for each unit inward.
        public float Reach { get; }

        // Internal
        // The tip of a sharper turn would reach without end.
        private const float LongestTip = 4f;


        // Content
        public Bend(Frame before, Vector3 along)
        {
            var axis = Vector3.Cross(before.Along, along);
            Axis = axis.LengthSquared() > 1e-8f ? Vector3.Normalize(axis) : before.Y;
            InwardBefore = Vector3.Cross(Axis, before.Along);
            InwardAfter = Vector3.Cross(Axis, along);

            var middle = (InwardBefore + InwardAfter) / 2f;
            var cosine = middle.Length();
            Tip = cosine > 1f / LongestTip
                ? middle / (cosine * cosine)
                : Vector3.Normalize(along - before.Along) * LongestTip;
            Reach = MathF.Sqrt(Math.Max(Tip.LengthSquared() - 1f, 0f));

            Before = before;
            After = new Frame(along,
                Axis * Vector3.Dot(before.X, Axis) + InwardAfter * Vector3.Dot(before.X, InwardBefore));
        }

        public Vector3 ToTip(Vector2 point)
        {
            var offset = Before.To(point);
            return Axis * Vector3.Dot(offset, Axis) + Tip * Vector3.Dot(offset, InwardBefore);
        }

        public (float Min, float Max) GetInwardRange(Section section) => Before.GetRange(section, InwardBefore);

        // Halfway between both legs.
        public Frame GetMiddle(Vector3 along) => new(along,
            Axis * Vector3.Dot(Before.X, Axis) + Vector3.Cross(Axis, along) * Vector3.Dot(Before.X, InwardBefore));
    }

    // How a section lies in space on a straight piece of a bar.
    internal readonly struct Frame
    {
        // Front
        public Vector3 Along { get; }
        public Vector3 X { get; }
        public Vector3 Y { get; }


        // Content
        public Frame(Vector3 along, Vector3 outward)
        {
            Along = along;
            X = Vector3.Normalize(outward - along * Vector3.Dot(outward, along));
            Y = Vector3.Cross(along, X);
        }

        // With the top as near to up as possible. A bar that goes there itself faces the front.
        public static Frame Upright(Vector3 along, Vector3 up)
        {
            var outward = Vector3.Cross(up, along);
            return new Frame(along, outward.LengthSquared() > 1e-6f ? outward : -Vector3.UnitZ);
        }

        public Vector3 To(Vector2 point) => X * point.X + Y * point.Y;

        // Turns X, Y and Z to X, Y and the way along the bar.
        public Quaternion ToRotation() => Quaternion.CreateFromRotationMatrix(new Matrix4x4(
            X.X, X.Y, X.Z, 0f,
            Y.X, Y.Y, Y.Z, 0f,
            Along.X, Along.Y, Along.Z, 0f,
            0f, 0f, 0f, 1f));

        public (float Min, float Max) GetRange(Section section, Vector3 direction) =>
            section.GetRange(new Vector2(Vector3.Dot(X, direction), Vector3.Dot(Y, direction)));
    }
}
