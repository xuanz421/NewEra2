namespace NewEra2.KingdomManagement
{
    public enum KingdomDevAcquisition
    {
        InitialGrant = 0,
        ConditionGrant = 1,
        Research = 2
    }

    public enum KingdomDevPathKind
    {
        Regular = 0,
        Mastery = 1
    }

    /// <summary>
    /// Kingdom Direction Policy (Civil Affairs).
    /// Locked to Balanced until the kingdom reaches the city-count threshold.
    /// </summary>
    public enum KingdomDirectionPolicy
    {
        Balanced = 0,
        Science = 1,
        Industry = 2,
        Governance = 3,
        Military = 4
    }

    /// <summary>
    /// Wartime Mobilization mode (Civil Affairs).
    /// Automatically activates when the kingdom enters war and resets to None at peace.
    /// </summary>
    public enum WartimeMobilizationMode
    {
        None = 0,
        StandardLevy = 1,
        TotalWar = 2,
        WarEconomy = 3,
        HomeDefense = 4
    }

    /// <summary>
    /// Noble Politics appointment route governing chief officer candidate pools and fixed global modifiers.
    /// </summary>
    public enum AppointmentRoute
    {
        RoyalFirst = 0,
        ClanRecommendation = 1,
        MeritExam = 2
    }

    /// <summary>
    /// Noble Politics rule determining whether/when a commoner appointed as chief founds a new clan (executed in Plan 2.2).
    /// </summary>
    public enum EnnoblementRule
    {
        None = 0,
        OnAppointment = 1,
        OnTenure = 2
    }

    public enum KingdomChiefRole
    {
        ChiefScientist = 0,
        ChiefCulturalOfficer = 1
    }

    public static class KingdomAdminLocalization
    {
        public static string GetPolicyKey(KingdomDirectionPolicy policy)
        {
            switch (policy)
            {
                case KingdomDirectionPolicy.Science: return "ne2.policy.science";
                case KingdomDirectionPolicy.Industry: return "ne2.policy.industry";
                case KingdomDirectionPolicy.Governance: return "ne2.policy.governance";
                case KingdomDirectionPolicy.Military: return "ne2.policy.military";
                default: return "ne2.policy.balanced";
            }
        }

        public static string GetPolicyShortKey(KingdomDirectionPolicy policy)
        {
            switch (policy)
            {
                case KingdomDirectionPolicy.Science: return "ne2.policy.short_science";
                case KingdomDirectionPolicy.Industry: return "ne2.policy.short_industry";
                case KingdomDirectionPolicy.Governance: return "ne2.policy.short_governance";
                case KingdomDirectionPolicy.Military: return "ne2.policy.short_military";
                default: return "ne2.policy.short_balanced";
            }
        }

        public static string GetMobilizationKey(WartimeMobilizationMode mode)
        {
            switch (mode)
            {
                case WartimeMobilizationMode.StandardLevy: return "ne2.mob.active_default";
                case WartimeMobilizationMode.TotalWar: return "ne2.mob.total_war";
                case WartimeMobilizationMode.WarEconomy: return "ne2.mob.war_economy";
                case WartimeMobilizationMode.HomeDefense: return "ne2.mob.home_defense";
                default: return "ne2.mob.peacetime";
            }
        }

        public static string GetMobilizationShortKey(WartimeMobilizationMode mode)
        {
            switch (mode)
            {
                case WartimeMobilizationMode.StandardLevy: return "ne2.mob.short_standard";
                case WartimeMobilizationMode.TotalWar: return "ne2.mob.short_total_war";
                case WartimeMobilizationMode.WarEconomy: return "ne2.mob.short_war_economy";
                case WartimeMobilizationMode.HomeDefense: return "ne2.mob.short_home_defense";
                default: return "ne2.mob.peacetime";
            }
        }

        public static string GetAppointmentKey(AppointmentRoute route)
        {
            switch (route)
            {
                case AppointmentRoute.ClanRecommendation: return "ne2.appoint.clan_recommend";
                case AppointmentRoute.MeritExam: return "ne2.appoint.merit_exam";
                default: return "ne2.appoint.royal_first";
            }
        }

        public static string GetEnnoblementKey(EnnoblementRule rule)
        {
            switch (rule)
            {
                case EnnoblementRule.None: return "ne2.ennoble.none";
                case EnnoblementRule.OnAppointment: return "ne2.ennoble.on_appoint";
                default: return "ne2.ennoble.on_tenure";
            }
        }
    }
}
