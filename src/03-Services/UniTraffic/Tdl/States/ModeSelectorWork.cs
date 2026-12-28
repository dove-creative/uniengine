using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // Runs the mode that is chosen. Another one comes with a new start.
    internal class ModeSelectorWork : TdlWork
    {
        private readonly DirectTransitioner _modes;


        // Content
        public ModeSelectorWork(DirectTransitioner modes) => _modes = modes;

        public override void Start(object input)
        {
            base.Start(input);
            _modes.SetNext(Manipulator.Mode == TdlMode.Craft
                ? TdlManipulator.CraftMode : TdlManipulator.SelectionMode);
        }

        public override OperationInfo Update(object input) => Running(input);
    }
}
