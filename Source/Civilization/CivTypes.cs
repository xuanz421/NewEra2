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
        Core = 2,
        Specialization = 3
    }

    /// <summary>
    /// Four-state visibility and progression model for Civilization Tree nodes.
    /// Completed nodes never regress (except child culture creation via culture_divide).
    /// </summary>
    public enum CivNodeVisibility
    {
        Hidden = 0,
        Silhouette = 1,
        Unlockable = 2,
        Completed = 3
    }

    public static class CivContinuousModKey
    {
        public const string BuildSpeed = "build_speed";
        public const string ProfFarmer = "prof_farmer";
        public const string ProfFisher = "prof_fisher";
        public const string ProfMiner = "prof_miner";
        public const string ProfSmith = "prof_smith";
        public const string ProfSoldier = "prof_soldier";
        public const string ProfScholar = "prof_scholar";
        public const string WheatYield = "wheat_yield";
        public const string FishYield = "fish_yield";
        public const string MetalYield = "metal_yield";
        public const string CopySpeed = "copy_speed";
        public const string CultureSpread = "culture_spread";
    }

    public struct CivContinuousModifier
    {
        public string Key;
        public string TagId;
        public float Value;

        public CivContinuousModifier(string key, string tagId, float value)
        {
            Key = key;
            TagId = tagId;
            Value = value;
        }
    }
}
