namespace BlackThunder.UniTraffic
{
    // What a TdlManipulator tells its states. Follow means that a tool was taken or that the roads have changed.
    internal enum TdlSignal { Follow, Point, Click, Press, Drag, Release }
}
