using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Waits for a gesture, and begins what it means at the place where the pointer is.
    internal abstract class ModeWork : TdlWork
    {
        private readonly DirectTransitioner _jobs;


        // Content
        protected ModeWork(DirectTransitioner jobs) => _jobs = jobs;

        public override OperationInfo Update(object input)
        {
            // What is begun goes on until it ends.
            var job = Manipulator.Step == TdlStep.Idle ? FindJob(input) : TdlJobs.None;
            if (job != TdlJobs.None && Manipulator.Jobs.HasFlag(job))
                _jobs.SetNext(job == TdlJobs.SelectRoads ? TdlManipulator.SelectRoads : job.ToString());

            return Running(input);
        }

        // None for a gesture that means nothing there.
        protected abstract TdlJobs FindJob(object input);
    }
}
