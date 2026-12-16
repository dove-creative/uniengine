using System;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// How the bars along an axis get around its corners.
    /// </summary>
    public class Corner
    {
        // Front
        /// <summary>
        /// The bar goes on around the corner and keeps its width.
        /// </summary>
        public static Corner Mitered { get; } = new(false, 0f);
        public bool IsBlock { get; }
        /// <summary>
        /// How far a block stands out from the bars on every side.
        /// </summary>
        public float Margin { get; }


        // Content
        private Corner(bool isBlock, float margin) => (IsBlock, Margin) = (isBlock, margin);

        /// <summary>
        /// The bar ends before the corner and goes on behind it. A block fills the place between.
        /// </summary>
        public static Corner Block(float margin = 0f) =>
            margin >= 0f && !float.IsInfinity(margin)
                ? new Corner(true, margin)
                : throw new ArgumentOutOfRangeException(nameof(margin));
    }
}
