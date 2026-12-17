using System;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// One bar along each Base Line.
    /// </summary>
    public class BeamRule : Rule
    {
        // Front
        public Section Section { get; }
        public Corner Corner { get; }
        public int Material { get; }


        // Content
        public BeamRule(Section section, Corner corner = null, int material = 0)
        {
            Section = section ?? throw new ArgumentNullException(nameof(section));
            Corner = corner ?? Corner.Mitered;
            Material = material >= 0 ? material : throw new ArgumentOutOfRangeException(nameof(material));
        }

        protected internal override void Build(Blueprint blueprint)
        {
            foreach (var line in blueprint.BaseLines)
            {
                var shape = blueprint.AddShape(line, Section);
                (shape.Corner, shape.Material) = (Corner, Material);
            }
        }
    }
}
