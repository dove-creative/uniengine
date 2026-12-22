using System.Collections.Generic;
using BlackThunder.UniEngine.Core;

namespace BlackThunder.GeoSystem.Navigation
{
    public interface IReadOnlyNavSegment : IEventSubject<int>, IPropertySubject
    {
        IReadOnlyNavNode From { get; }
        IReadOnlyNavNode To { get; }
        IEnumerable<IReadOnlyNavNode> Nodes { get; }
        bool IsIsolated { get; }
        float Length { get; }
        TraversalOptions TraversalOptions { get; }
        /// <summary>
        /// What a weighted search counts for each unit of Length. It does not change the distance to travel.
        /// </summary>
        float CostPerUnit { get; }
        bool IsFromNode(IReadOnlyNavNode node);
        IReadOnlyNavNode GetCounterNode(IReadOnlyNavNode node);
        string FormatLogMessage(string message);
    }

    public interface INavSegment : IReadOnlyNavSegment
    {
        new TraversalOptions TraversalOptions { get; set; }
        TraversalOptions IReadOnlyNavSegment.TraversalOptions => TraversalOptions;
        new float CostPerUnit { get; set; }
        float IReadOnlyNavSegment.CostPerUnit => CostPerUnit;
        new INavNode From { get; }
        new INavNode To { get; }
        new IEnumerable<INavNode> Nodes { get; }

        void ConnectNode(ConnectionSide side, INavNode node);
        void DisconnectNode(ConnectionSide side);
        void DisconnectNode(INavNode node);
        void ClearNodes();
    }
}
