using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackThunder.UniTraffic
{
    // Which lanes the vehicles from one end take into the others, when they drive on the right side. Whoever turns
    // right keeps to the right, and whoever turns left to the left, so that no two ways from the same end cross.
    internal class TurnRule
    {
        // Front
        public IReadOnlyList<(Lane From, Lane To)> Turns => _turns;

        // Internal
        // How far an Avenue may lie beside the direction of the vehicles and still be straight ahead, in degrees. As
        // near to the way back it belongs to the same road, which has split before the Junction.
        private const float StraightAngle = 30f;
        private readonly List<(Lane From, Lane To)> _turns = new();
        private readonly AvenueEnd _end;
        private readonly (AvenueEnd From, AvenueEnd To)? _through;
        private readonly IReadOnlyList<Lane> _lanes;
        // Where the vehicles can go, from the right to the left.
        private readonly Goal[] _goals;

        private class Goal
        {
            public AvenueEnd End;
            public float Turn;
            public IReadOnlyList<Lane> Lanes;
        }


        // Content --------------------
        // Construction
        public TurnRule(
            AvenueEnd end,
            IReadOnlyList<AvenueEnd> ends,
            (AvenueEnd From, AvenueEnd To)? through,
            IReadOnlyCollection<(AvenueEnd, AvenueEnd)> narrow = null)
        {
            (_end, _lanes, _through) = (end, end.Inbound, through);
            _goals = FindGoals(ends, narrow);
            if (_lanes.Count == 0 || _goals.Length == 0) return;

            var ahead = FindAhead();
            if (ahead == null) Divide();
            else GoAhead(ahead);
            FollowRight();
        }

        private Goal[] FindGoals(
            IReadOnlyList<AvenueEnd> ends, IReadOnlyCollection<(AvenueEnd, AvenueEnd)> narrow)
        {
            var goals = ends
                .Where(end => end != _end)
                .Select(end => new Goal { End = end, Turn = GetTurn(end), Lanes = end.Outbound })
                .Where(goal => goal.Lanes.Count > 0 && (narrow != null
                    ? !narrow.Contains((_end, goal.End)) : Math.Abs(goal.Turn) < 180f - StraightAngle))
                .OrderBy(goal => goal.Turn).ToArray();

            // What lies behind an Avenue that goes through is on the other side of its center line.
            var last = Array.FindIndex(goals, goal => goal.End == _through?.From || goal.End == _through?.To);
            return last < 0 ? goals : goals.Take(last + 1).ToArray();
        }

        // From the direction of the vehicles to an Avenue, from -180 at the right to 180 at the left.
        private float GetTurn(AvenueEnd end)
        {
            var turn = (end.Angle - _end.Angle) % 360f;
            return turn > 0f ? turn - 180f : turn + 180f;
        }

        private Goal FindAhead()
        {
            var other = _end == _through?.From ? _through?.To : _end == _through?.To ? _through?.From : null;

            return Array.Find(_goals, goal => goal.End == other)
                ?? _goals.Where(goal => Math.Abs(goal.Turn) <= StraightAngle)
                    .OrderBy(goal => Math.Abs(goal.Turn)).FirstOrDefault();
        }

        // Turns --------------------
        // All lanes go straight on as far as there are lanes ahead, and the outer ones also turn.
        private void GoAhead(Goal ahead)
        {
            var index = Array.IndexOf(_goals, ahead);
            foreach (var goal in _goals.Take(index)) Add(0, goal, 0);
            for (int i = 0; i < Math.Min(_lanes.Count, ahead.Lanes.Count); i++) Add(i, ahead, i);
            foreach (var goal in _goals.Skip(index + 1)) Add(_lanes.Count - 1, goal, goal.Lanes.Count - 1);
        }

        // The goals are divided evenly among the lanes, or the lanes among the goals when there are more of them.
        private void Divide()
        {
            var (lanes, goals) = (_lanes.Count, _goals.Length);
            var pairs = goals >= lanes
                ? Enumerable.Range(0, goals).Select(i => (Lane: (2 * i + 1) * lanes / (2 * goals), Goal: _goals[i]))
                : Enumerable.Range(0, lanes).Select(i => (Lane: i, Goal: _goals[(2 * i + 1) * goals / (2 * lanes)]));

            // Lanes that turn side by side also arrive side by side.
            foreach (var group in pairs.GroupBy(pair => pair.Goal, pair => pair.Lane))
            {
                var goal = group.Key;
                var (last, beside) = (goal.Lanes.Count - 1, group.OrderBy(lane => lane).ToArray());
                for (int i = 0; i < beside.Length; i++)
                    if (goal.Turn < 0f) Add(beside[i], goal, Math.Min(i, last));
                    else Add(beside[beside.Length - 1 - i], goal, Math.Max(last - i, 0));
            }
        }

        // A lane that has nowhere to go merges into the way of the one on its right.
        private void FollowRight()
        {
            for (int i = 1; i < _lanes.Count; i++)
                if (!_turns.Any(turn => turn.From == _lanes[i]))
                    _turns.Add((_lanes[i], _turns.Last(turn => turn.From == _lanes[i - 1]).To));
        }

        private void Add(int lane, Goal goal, int to) => _turns.Add((_lanes[lane], goal.Lanes[to]));
    }
}
