using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;

namespace BlackThunder.GeoSystem.Gdl
{
    /// <summary>
    /// What GDL has to know about a space: how its positions are written, and how points, lines and curves are made
    /// there. Whoever has types of their own for them derives from the space and makes those instead. The methods that
    /// make something return false when it cannot be made there, and the sentence fails.
    /// </summary>
    public abstract class GdlSpace<TPosition>
    {
        // Front
        /// <summary>
        /// How many numbers a position has.
        /// </summary>
        public abstract int Dimension { get; }
        /// <summary>
        /// The curves that can stand behind WITH, by their names, with the number of places that each one needs.
        /// </summary>
        public virtual IReadOnlyDictionary<string, (IShaper<TPosition> Shaper, int HandleCount)> Curves { get; } =
            new Dictionary<string, (IShaper<TPosition> Shaper, int HandleCount)>();


        // Content --------------------
        // Positions
        public abstract TPosition CreatePosition(IReadOnlyList<float> numbers);
        public abstract IReadOnlyList<float> GetNumbers(TPosition position);

        /// <summary>
        /// Writes a position as it stands in a sentence, so that reading it gives exactly the same one.
        /// </summary>
        public string Write(TPosition position) => $"({string.Join(", ", GetNumbers(position).Select(GdlText.Write))})";

        internal TPosition Add(TPosition position, TPosition way) => CreatePosition(
            GetNumbers(position).Zip(GetNumbers(way), (one, other) => one + other).ToArray());

        // Points and lines --------------------
        public abstract bool TryCreatePoint(TPosition position, out INode<TPosition> point);

        /// <summary>
        /// Makes a point that stays at a location of a line.
        /// </summary>
        public abstract bool TryAttachPoint(
            IReadOnlySegment<TPosition> line, Location location, out INode<TPosition> point);

        public abstract bool TryCreateLine(
            INode<TPosition> from, INode<TPosition> to, out IReadOnlySegment<TPosition> line);

        public abstract ControlHandle<TPosition> CreateHandle(TPosition position);

        /// <summary>
        /// Gives a line what another one has besides its ends and its shape. The second part of a line that is split
        /// gets it from the first one.
        /// </summary>
        public virtual void CopySettings(IReadOnlySegment<TPosition> source, IReadOnlySegment<TPosition> target)
        {
            if (target is not INavSegment line) return;
            line.TraversalOptions = source.TraversalOptions;
            line.CostPerUnit = source.CostPerUnit;
        }
    }
}
