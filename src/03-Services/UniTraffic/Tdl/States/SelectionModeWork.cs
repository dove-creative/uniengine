using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Selects whole roads and Junctions, moves the roads together, and deletes all of them. No road gets another shape.
    internal class SelectionModeWork : ModeWork
    {
        public SelectionModeWork(DirectTransitioner jobs) : base(jobs) { }

        protected override TdlJobs FindJob(object input) => input switch
        {
            TdlSignal.Click when Manipulator.IsDeleting =>
                Manipulator.Marked != null ? TdlJobs.Delete : TdlJobs.None,
            TdlSignal.Click => TdlJobs.SelectRoads,
            // A rectangle that deletes begins on the roads as well.
            TdlSignal.Press when Manipulator.IsDeleting =>
                Manipulator.Jobs.HasFlag(TdlJobs.Delete) ? TdlJobs.SelectRoads : TdlJobs.None,
            TdlSignal.Press => Manipulator.HeldRoad != null ? TdlJobs.Move : TdlJobs.SelectRoads,
            TdlSignal.Drop when Manipulator.Selected.Count + Manipulator.SelectedJunctions.Count > 0 => TdlJobs.Delete,
            _ => TdlJobs.None,
        };
    }
}
