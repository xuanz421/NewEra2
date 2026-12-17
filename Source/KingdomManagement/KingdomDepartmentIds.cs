namespace NewEra2.KingdomManagement
{
    public static class KingdomDepartmentIds
    {
        public const string AdminCenter = "admin_center";
        public const string CapitalAcademy = "capital_academy";
        public const string RoyalLibrary = "royal_library";

        // Reserved extension slot IDs for future modules (not registered until implemented)
        public const string CapitalCommand = "capital_command";
        public const string CapitalEconomics = "capital_economics";
    }

    public enum AdminSubPanel
    {
        PolicyAndOfficials = 1,
        History = 2,
        Affairs = 3
    }

    public sealed class KingdomDepartmentDescriptor
    {
        public string Id;
        public string TitleKey;
        public string DescKey;
        public string IconPath;
        public int SortOrder;
        public bool IsExtensionSlot;
    }
}
