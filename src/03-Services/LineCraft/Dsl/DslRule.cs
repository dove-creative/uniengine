using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.LineCraft
{
    /// <summary>
    /// A Rule that is written as text, with sentences such as SHAPE beam FROM baseline.
    /// </summary>
    public class DslRule : Rule
    {
        // Front
        public string Text { get; }

        // Internal
        private readonly IReadOnlyList<MeshPlan> _meshes;
        private readonly IReadOnlyDictionary<string, Rule> _blueprints;


        // Content --------------------
        // Construction
        /// <summary>
        /// Reads the whole text. The names of lines and blueprints are only looked up when a Blueprint uses the Rule, so
        /// Rules that fill each other can be put into the same dictionary one after another.
        /// </summary>
        /// <param name="text">The Rule text to read.</param>
        /// <param name="blueprints">The Rules that the text finds as blueprints['name'].</param>
        /// <exception cref="DslException">The text has a mistake.</exception>
        public DslRule(string text, IReadOnlyDictionary<string, Rule> blueprints = null)
        {
            Text = text ?? throw new ArgumentNullException(nameof(text));
            _meshes = RuleParser.Read(text);
            _blueprints = blueprints ?? new Dictionary<string, Rule>();
        }

        // Build
        protected internal override void Build(Blueprint blueprint)
        {
            CheckFills(new List<DslRule>());
            var lines = _meshes.Select(mesh => mesh.Lines.Select(line => line.FindIn(blueprint)).ToArray()).ToArray();

            // Each mesh has a Blueprint of its own, because the first line of a lattice decides about its place.
            for (int i = 0; i < lines.Length; i++)
            {
                var mesh = _meshes[i];
                var rule = mesh.IsLattice
                    ? new LatticeRule(mesh, mesh.Fills.ToDictionary(fill => fill, FindRule))
                    : (Rule)new SingleRule(mesh);
                blueprint.AddChild(rule, lines[i]);
            }
        }

        private Rule FindRule(FillPlan fill) =>
            _blueprints.TryGetValue(fill.Rule.Name, out var rule) && rule != null
                ? rule
                : throw fill.Rule.Token.Fail($"There is no blueprint '{fill.Rule.Name}'.");

        // Finds now what would only fail when there is something to fill. Blueprints that fill each other in a circle would
        // never come to an end.
        private void CheckFills(List<DslRule> outer)
        {
            outer.Add(this);

            foreach (var fill in _meshes.SelectMany(mesh => mesh.Fills))
            {
                if (FindRule(fill) is not DslRule rule) continue;
                if (outer.Contains(rule)) throw fill.Rule.Token.Fail($"The blueprint '{fill.Rule.Name}' fills itself.");

                var missing = rule._meshes.SelectMany(mesh => mesh.Lines)
                    .FirstOrDefault(line => line.Name != Lattice.Horizontal && line.Name != Lattice.Vertical);
                if (missing != null)
                {
                    throw fill.Rule.Token.Fail(
                        $"The blueprint '{fill.Rule.Name}' uses {missing}, but only gets "
                        + $"'{Lattice.Horizontal}' and '{Lattice.Vertical}'.");
                }

                rule.CheckFills(outer);
            }

            outer.RemoveAt(outer.Count - 1);
        }
    }
}
