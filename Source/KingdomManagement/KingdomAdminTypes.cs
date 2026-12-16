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
    /// Civil Affairs group 1: Direction Policy (mgt_dir_*).
    /// Non-balanced options require dev_civil_office and city-count threshold.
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
    /// Civil Affairs group 2: Tax Regime (mgt_tax_*).
    /// Low (20%, loyalty +4) and High (70%, loyalty -5) require dev_tax_census.
    /// </summary>
    public enum TaxRegime
    {
        Standard = 0,
        Low = 1,
        High = 2
    }

    /// <summary>
    /// Civil Affairs group 3: Conscription Rule (mgt_con_*).
    /// MaleOnly / FemaleOnly require dev_muster_roll; Universal requires dev_legal_code.
    /// </summary>
    public enum ConscriptionRule
    {
        Tradition = 0,
        MaleOnly = 1,
        FemaleOnly = 2,
        Universal = 3
    }

    /// <summary>
    /// Civil Affairs group 4: Wartime Mobilization (mgt_mob_*).
    /// Automatically activates when the kingdom enters war and resets to None at peace.
    /// </summary>
    public enum WartimeMobilizationMode
    {
        None = 0,
        StandardLevy = 1,
        TotalWar = 2,      // mgt_mob_levy_65 (65% national levy, requires dev_royal_chancery)
        WarEconomy = 3,    // mgt_mob_war_economy (requires dev_civil_office)
        HomeDefense = 4,   // mgt_mob_home_defense (requires dev_muster_roll)
        Levy40 = 5         // mgt_mob_levy_40 (40% wartime levy, requires dev_legal_code)
    }

    /// <summary>
    /// Noble Politics group 5: Appointment Route (mgt_app_*).
    /// </summary>
    public enum AppointmentRoute
    {
        RoyalFirst = 0,
        ClanRecommendation = 1,
        MeritExam = 2
    }

    /// <summary>
    /// Noble Politics group 6: Ennoblement Rule (mgt_enn_*).
    /// </summary>
    public enum EnnoblementRule
    {
        None = 0,
        OnAppointment = 1,
        OnTenure = 2
    }

    /// <summary>
    /// Noble Politics group 7: Succession Law (mgt_suc_*).
    /// Oldest / Youngest require dev_royal_genealogy; Martial / Merit require dev_legal_code.
    /// </summary>
    public enum SuccessionLaw
    {
        Tradition = 0,
        Oldest = 1,
        Youngest = 2,
        Martial = 3,
        Merit = 4
    }

    /// <summary>
    /// Noble Politics group 8: Provincial Edict (mgt_prov_*).
    /// Liaison / Harmony require dev_diplomacy_envoy; Inspection requires dev_royal_chancery.
    /// </summary>
    public enum ProvincialEdict
    {
        None = 0,
        Liaison = 1,
        Harmony = 2,
        Inspection = 3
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

        public static string GetTaxKey(TaxRegime tax)
        {
            switch (tax)
            {
                case TaxRegime.Low: return "ne2_mgt_mgt_tax_low_name";
                case TaxRegime.High: return "ne2_mgt_mgt_tax_high_name";
                default: return "ne2_mgt_mgt_tax_standard_name";
            }
        }

        public static string GetConscriptionKey(ConscriptionRule rule)
        {
            switch (rule)
            {
                case ConscriptionRule.MaleOnly: return "ne2_mgt_mgt_con_male_name";
                case ConscriptionRule.FemaleOnly: return "ne2_mgt_mgt_con_female_name";
                case ConscriptionRule.Universal: return "ne2_mgt_mgt_con_universal_name";
                default: return "ne2_mgt_mgt_con_tradition_name";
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
                case WartimeMobilizationMode.Levy40: return "ne2_mgt_mgt_mob_levy_40_name";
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
                case WartimeMobilizationMode.Levy40: return "ne2.mob.short_levy_40";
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

        public static string GetSuccessionKey(SuccessionLaw law)
        {
            switch (law)
            {
                case SuccessionLaw.Oldest: return "ne2_mgt_mgt_suc_oldest_name";
                case SuccessionLaw.Youngest: return "ne2_mgt_mgt_suc_youngest_name";
                case SuccessionLaw.Martial: return "ne2_mgt_mgt_suc_martial_name";
                case SuccessionLaw.Merit: return "ne2_mgt_mgt_suc_merit_name";
                default: return "ne2_mgt_mgt_suc_tradition_name";
            }
        }

        public static string GetProvincialEdictKey(ProvincialEdict edict)
        {
            switch (edict)
            {
                case ProvincialEdict.Liaison: return "ne2_mgt_mgt_prov_liaison_name";
                case ProvincialEdict.Harmony: return "ne2_mgt_mgt_prov_harmony_name";
                case ProvincialEdict.Inspection: return "ne2_mgt_mgt_prov_inspect_name";
                default: return "ne2_mgt_mgt_prov_none_name";
            }
        }
    }
}
