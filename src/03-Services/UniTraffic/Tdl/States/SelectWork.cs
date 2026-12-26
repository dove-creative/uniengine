using BlackThunder.GeoSystem.Geometry;
using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Waits for a gesture, and begins what it means at the place where the pointer is. The Brush is ready all the time,
    // so that it is known before a click what would come of it.
    internal class SelectWork : TdlWork
    {
        private readonly DirectTransitioner _jobs;


        // Content
        public SelectWork(DirectTransitioner jobs) => _jobs = jobs;

        public override void Start(object input)
        {
            base.Start(input);
            Brush.Creator.Begin();
        }

        public override OperationInfo Update(object input)
        {
            // What is begun goes on until it ends.
            var job = Manipulator.Step != TdlStep.Select ? TdlJobs.None
                : input is TdlSignal.Click ? FindClicked()
                : input is TdlSignal.Press ? FindPressed() : TdlJobs.None;
            if (job != TdlJobs.None && Manipulator.Jobs.HasFlag(job)) _jobs.SetNext(job.ToString());

            return Running(input);
        }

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
                TdlHandle.Shoulder => TdlJobs.None,
                _ => TdlJobs.Build,
            };
        }

        // A lane, and the place for a new one, are only clicked.
        private TdlJobs FindPressed()
        {
            if (Manipulator.TakesAway) return TdlJobs.None;

            return Manipulator.Handle switch
            {
                TdlHandle.Shoulder => TdlJobs.Modify,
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
