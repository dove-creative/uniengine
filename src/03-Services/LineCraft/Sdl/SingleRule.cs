using System.Linq;

namespace BlackThunder.LineCraft
{
    // Makes the mesh of a SHAPE along a single line, with the props that are placed on it.
    internal class SingleRule : Rule
    {
        // Internal
        private readonly MeshPlan _plan;


        // Content
        public SingleRule(MeshPlan plan) => _plan = plan;

        protected internal override void Build(Blueprint blueprint)
        {
            var line = blueprint.BaseLines[0];
            var points = new Point[0];
            var shape = blueprint.AddShape(line, _plan.Section);
            var props = blueprint.KeepEach<(PropPlan Plan, Point Point), Prop>(
                key => blueprint.AddProp(key.Plan.ModelPath));
            shape.HasSeamAt = point => points.Contains(point);

            // Comes before the mesh is drawn, so that both know the same points.
            blueprint.OnSettled(() =>
            {
                points = line.Points
                    .Where((point, i) => _plan.HasSeamAt(new Spot(i, line.Points.Count - 1, point.IsCorner))).ToArray();
                var keys = _plan.Props.SelectMany(plan => points
                    .Where((point, i) => plan.IsAt(new Spot(i, points.Length - 1, point.IsCorner)))
                    .Select(point => (Plan: plan, Point: point))).ToArray();

                props.Update(keys);
                foreach (var key in keys) props[key].MoveTo(key.Point, key.Plan.At);
            });
        }
    }
}
