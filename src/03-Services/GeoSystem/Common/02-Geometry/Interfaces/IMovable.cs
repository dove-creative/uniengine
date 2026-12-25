namespace BlackThunder.GeoSystem.Geometry
{
    // What can be put somewhere else. A pin only follows what it is pinned to.
    internal interface IMovable<TPosition>
    {
        TPosition Position { get; set; }
    }
}
