using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Create and Extend. The Brush only draws while one of them is there.
    internal class DrawWork : TdlWork
    {
        public override void Start(object input)
        {
            base.Start(input);
            Brush.Creator.Begin();
        }

        public override void Stop(DetailedOperationStatus reason)
        {
            base.Stop(reason);
            Brush.Creator.Finish();
        }
    }
}
