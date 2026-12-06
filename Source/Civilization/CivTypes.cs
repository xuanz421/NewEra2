namespace NewEra2.Civilization
{
    public enum CivDomain
    {
        Origin = 0,
        Agriculture = 1,
        Metallurgy = 2,
        Civic = 3,
        Knowledge = 4,
        Military = 5,
        Maritime = 6,
        Core = 7
    }

    public enum CivNodeKind
    {
        Root = 0,
        Ordinary = 1,
        Core = 2
    }

    /// <summary>
    /// Four-state visibility and progression model for Civilization Tree nodes.
    /// Completed nodes never regress.
    /// </summary>
    public enum CivNodeVisibility
    {
        Hidden = 0,
        Silhouette = 1,
        Unlockable = 2,
        Completed = 3
    }
}
