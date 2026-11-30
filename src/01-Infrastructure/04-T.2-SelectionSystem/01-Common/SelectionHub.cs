using System;
using System.Collections.Generic;
using BlackThunder.UniEngine.SpatialSystem;

namespace BlackThunder.UniEngine.SelectionSystem
{
    public class SelectionHub
    {
        public ISelector Selector { get; }
        public SelectionSystem System { get; }


        public SelectionHub(ISelector selector, SelectionSystem system)
        {
            Selector = selector ?? throw new ArgumentNullException(nameof(selector));
            System = system ?? throw new ArgumentNullException(nameof(system));
        }

        public void Select(SelectType type = SelectType.Clean) => Apply(Selector.Select(), type);

        public void Apply(IEnumerable<ColliderHandle> candidates, SelectType type = SelectType.Clean) =>
            System.Select(candidates, type);
    }
}
