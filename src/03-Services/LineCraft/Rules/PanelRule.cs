using System;
using System.Numerics;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// A flat panel between two Base Lines, such as the glass of a window. It goes along the first line and is as high as
    /// the second one, which has to be straight and at a right angle to the first. Both lines run through the middle of
    /// its thickness.
    /// </summary>
    public class PanelRule : Rule
    {
        // Front
        public float Thickness { get; }
        public int Material { get; }


        // Content
        public PanelRule(float thickness, int material = 0)
        {
            Thickness = thickness > 0f && !float.IsInfinity(thickness)
                ? thickness
                : throw new ArgumentOutOfRangeException(nameof(thickness));
            Material = material >= 0 ? material : throw new ArgumentOutOfRangeException(nameof(material));
        }

        protected internal override void Build(Blueprint blueprint)
        {
            if (blueprint.BaseLines.Count != 2)
                throw new ArgumentException("A panel lies between two Base Lines.", nameof(blueprint));

            var up = blueprint.BaseLines[1];
            var line = blueprint.AddLine(blueprint.BaseLines[0]);
            // There is no panel while the second line has no length.
            var panels = blueprint.KeepEach<Line, Shape>(_ =>
            {
                var panel = blueprint.AddShape(line, CreateSection(up.Length));
                (panel.Material, panel.HasSeamAt) = (Material, _ => false);

                return panel;
            });

            blueprint.OnSettled(() =>
            {
                var hasHeight = up.Length > LinePath.MinGap;
                panels.Update(hasHeight ? new[] { up } : Array.Empty<Line>());
                if (hasHeight && GetHeight(panels[up].Section) != up.Length)
                    panels[up].Section = CreateSection(up.Length);
            });
        }

        private float GetHeight(Section section) => section.GetRange(Vector2.UnitY).Max;

        // X goes through the panel, and Y along the second line.
        private Section CreateSection(float height)
        {
            var half = Thickness / 2f;
            return new Section(
                new Vector2(-half, 0f), new Vector2(half, 0f), new Vector2(half, height), new Vector2(-half, height));
        }
    }
}
