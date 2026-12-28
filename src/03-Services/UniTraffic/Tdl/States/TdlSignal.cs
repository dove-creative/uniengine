namespace BlackThunder.UniTraffic
{
    // What a TdlManipulator tells its states. Follow means that the roads have changed, or that Select begins.
    internal enum TdlSignal { Follow, Point, Click, Press, Drag, Release, Drop }
}
