namespace BlackThunder.GeoSystem.Navigation
{
    /// <summary>
    /// An object that can be locked as a whole. As long as it is locked, neither its values nor its connections can be
    /// changed and it cannot be disposed: such calls throw an InvalidOperationException. Values that follow from other
    /// objects still follow them.
    /// </summary>
    public interface IGeoLockable
    {
        bool IsLocked { get; set; }
    }
}
