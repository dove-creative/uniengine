using System.Collections.Generic;

namespace BlackThunder.LineCraft
{
    // A flat part of a lattice between two of its lines. Two lines have a single one. Three of them make a box, with one at
    // both ends of every line.
    internal readonly struct LatticeFace
    {
        // Front
        // What every further Blueprint calls horizontal and vertical.
        public int Across { get; }
        public int Up { get; }
        // The line that has the face at one of its ends, or -1.
        public int Side { get; }
        public bool IsLast { get; }


        // Content
        private LatticeFace(int across, int up, int side = -1, bool isLast = false) =>
            (Across, Up, Side, IsLast) = (across, up, side, isLast);

        public static IEnumerable<LatticeFace> GetAll(int lineCount)
        {
            if (lineCount == 2)
            {
                yield return new LatticeFace(0, 1);
                yield break;
            }

            // The second line goes upward on every face that it is on, so that the walls of a box are alike.
            foreach (var isLast in new[] { false, true })
            {
                yield return new LatticeFace(0, 1, 2, isLast);
                yield return new LatticeFace(2, 1, 0, isLast);
                yield return new LatticeFace(0, 2, 1, isLast);
            }
        }

        public int GetOther(int side) => side == Across ? Up : Across;
    }
}
