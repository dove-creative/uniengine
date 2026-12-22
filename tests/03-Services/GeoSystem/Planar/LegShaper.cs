using System;
using System.Collections.Generic;
using System.Numerics;
using BlackThunder.GeoSystem.Geometry.Planar;

namespace BlackThunder.UniEngine.Tests
{
    /// <summary>
    /// Leads straight from handle to handle, with hinges at most a target length apart. It makes known corners, and is
    /// a shaper as a user would write one.
    /// </summary>
    internal class LegShaper : Shaper
    {
        protected override int RequiredHandleCount => -1;


        protected override bool TryCreatePositions(
            Vector2 from,
            Vector2 to,
            IReadOnlyList<Vector2> handles,
            float targetLength,
            List<Vector2> positions)
        {
            var start = from;
            for (int i = 0; i <= handles.Count; i++)
            {
                var end = i == handles.Count ? to : handles[i];
                var count = Math.Max(1d, Math.Ceiling(Vector2.Distance(start, end) / targetLength));
                if (count > MaximumPositionCount - positions.Count) return false;

                for (int step = 1; step < (int)count; step++)
                    positions.Add(Vector2.Lerp(start, end, (float)(step / count)));
                positions.Add(start = end);
            }

            return true;
        }
    }
}
