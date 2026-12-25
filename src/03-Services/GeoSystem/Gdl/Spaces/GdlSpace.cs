using System;
using System.Collections.Generic;
using System.Linq;
using BlackThunder.GeoSystem.Geometry;
using BlackThunder.GeoSystem.Navigation;
using BlackThunder.UniEngine.Sentences;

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
        /// <summary>
        /// What a domain can name and make besides points and lines. None of these words may be point, points or line.
        /// </summary>
        public virtual IReadOnlyList<GdlValueKind> ValueKinds { get; } = Array.Empty<GdlValueKind>();
        public virtual IReadOnlyList<GdlLineKind<TPosition>> LineKinds { get; } =
            Array.Empty<GdlLineKind<TPosition>>();
        /// <summary>
        /// Whether a point can also lie beside the line that it is attached to, as in ON a AT 3 SIDE 1. SIDE is only a
        /// word of the language then.
        /// </summary>
        public virtual bool HasSides => false;

        // Internal
        internal SentenceLanguage Language => _language ??= GdlParser<TPosition>.CreateLanguage(this);
        private SentenceLanguage _language;


        // Content --------------------
        // Positions
        public abstract TPosition CreatePosition(IReadOnlyList<float> numbers);
        public abstract IReadOnlyList<float> GetNumbers(TPosition position);

        /// <summary>
        /// Writes a position as it stands in a sentence, so that reading it gives exactly the same one.
        /// </summary>
        public string Write(TPosition position) =>
            $"({string.Join(", ", GetNumbers(position).Select(SentenceNumber.Write))})";

        internal TPosition Add(TPosition position, TPosition way) => CreatePosition(
            GetNumbers(position).Zip(GetNumbers(way), (one, other) => one + other).ToArray());

        // Kinds --------------------
        // Null for what is no value, and for a line without a kind of its own.
        internal GdlValueKind FindValueKind(object thing) => ValueKinds.FirstOrDefault(kind => kind.Includes(thing));
        internal GdlLineKind<TPosition> FindLineKind(IReadOnlySegment<TPosition> line) =>
            LineKinds.FirstOrDefault(kind => kind.Includes(line));

        // The word that a sentence would make such a thing with.
        internal string GetKindName(object thing) => thing switch
        {
            INode<TPosition> => "point",
            IReadOnlySegment<TPosition> line => FindLineKind(line)?.Name ?? "line",
            _ => FindValueKind(thing)?.Name ?? "handle",
        };

        // Points and lines --------------------
        public abstract bool TryCreatePoint(TPosition position, out INode<TPosition> point);

        /// <summary>
        /// Makes a point that stays at a location of a line.
        /// </summary>
        public abstract bool TryAttachPoint(
            IReadOnlySegment<TPosition> line, Location location, out INode<TPosition> point);

        /// <summary>
        /// Makes a point that stays beside a location of a line. What the side means is up to a space that has sides.
        /// </summary>
        public virtual bool TryAttachPoint(
            IReadOnlySegment<TPosition> line, Location location, float side, out INode<TPosition> point)
        {
            point = null;
            return false;
        }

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
