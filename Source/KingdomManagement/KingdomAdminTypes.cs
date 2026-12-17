namespace NewEra2.KingdomManagement
{
    public enum KingdomDevAcquisition
    {
        InitialGrant = 0,
        ConditionGrant = 1,
        Research = 2,
        LegacyOnly = 3
    }

    public enum KingdomDevPathKind
    {
        Regular = 0,
        Mastery = 1
    }

    /// <summary>
    /// Direction Policy (mgt_dir_*).
    /// Non-balanced options require civil administration and the city-count threshold.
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
    /// Appointment Route (mgt_app_*).
    /// </summary>
    public enum AppointmentRoute
    {
        RoyalFirst = 0,
        ClanRecommendation = 1,
        MeritExam = 2
    }

    /// <summary>
    /// Ennoblement Rule (mgt_enn_*).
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
