using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Draws and changes roads one by one. The Brush is ready all the time, so that it is known before a click what
    // would come of it.
    internal class CraftModeWork : ModeWork
    {
        public CraftModeWork(DirectTransitioner jobs) : base(jobs) { }

        public override void Start(object input)
        {
            base.Start(input);
            Brush.Creator.Begin();
        }

        protected override TdlJobs FindJob(object input) => input switch
        {
            TdlSignal.Click => FindClicked(),
            TdlSignal.Press => FindPressed(),
            _ => TdlJobs.None,
        };

        private TdlJobs FindClicked()
        {
            if (Manipulator.TakesAway) return Manipulator.Marked switch
            {
                null => TdlJobs.None,
                Lane => TdlJobs.Modify,
                _ => TdlJobs.Delete,
            };

            return Manipulator.Handle switch
            {
                TdlHandle.NewLane => TdlJobs.Modify,
                TdlHandle.Shoulder or TdlHandle.Bend => TdlJobs.None,
                _ => TdlJobs.Create,
            };
        }

        // A lane, and the place for a new one, are only clicked.
        private TdlJobs FindPressed()
        {
            if (Manipulator.TakesAway) return TdlJobs.None;

            return Manipulator.Handle switch
            {
                TdlHandle.Shoulder or TdlHandle.Bend => TdlJobs.Modify,
                TdlHandle.Spine when Manipulator.IsBending && Manipulator.HeldRoad != null => TdlJobs.Modify,
                TdlHandle.Ground or TdlHandle.Spine =>
                    Manipulator.Held is { Node: null, Segment: null } ? TdlJobs.None : TdlJobs.Move,
                _ => TdlJobs.None,
            };
        }

        public override void Stop(DetailedOperationStatus reason)
        {
            base.Stop(reason);
            Brush.Creator.Finish();
        }
    }
}
