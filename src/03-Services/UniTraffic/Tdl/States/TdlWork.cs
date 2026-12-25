using BlackThunder.UniEngine.StateMachines.Usm;

namespace BlackThunder.UniTraffic
{
    // A state of a TdlManipulator. It gets a signal, or what the state before it has made of one, and hands on what has
    // come of it.
    internal abstract class TdlWork : Work
    {
        protected TdlManipulator Manipulator => (TdlManipulator)Owner;
        protected Brush Brush => Manipulator.Brush;


        protected static OperationInfo Running(object result) => new(DetailedOperationStatus.Running, result);
        protected static OperationInfo Success(object result) => new(DetailedOperationStatus.Success, result);
        protected static OperationInfo Failure(object result) => new(DetailedOperationStatus.Failure, result);
    }
}
