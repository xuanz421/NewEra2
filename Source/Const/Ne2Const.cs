namespace NewEra2.Const
{
    public static class Ne2Const
    {
        public const string HarmonyId = "newera2";

        // All 2.0 persistence keys use the ne2_ prefix to stay isolated from 1.x saves.
        public const string DataCivOwned = "ne2_civ_owned";
        public const string DataCivXp = "ne2_civ_xp";
        public const string DataCivLastYear = "ne2_civ_last_year";
        public const string DataCivInitialized = "ne2_civ_init";

        // Plan 1.3 Kingdom Admin persistence keys (isolated on Kingdom.data)
        public const string DataKingdomInitialized = "ne2_k_init";
        public const string DataKingdomLastYear = "ne2_k_last_year";
        public const string DataKingdomDevOwned = "ne2_k_dev_owned";
        public const string DataKingdomDevSlotNode = "ne2_k_dev_slot";
        public const string DataKingdomDevSlotReq = "ne2_k_dev_req";
        public const string DataKingdomDevXp = "ne2_k_dev_xp";
        public const string DataKingdomPolicy = "ne2_k_policy";
        public const string DataKingdomPolicyYear = "ne2_k_policy_year";
        public const string DataKingdomPolicyManual = "ne2_k_policy_manual";
        public const string DataKingdomMobilization = "ne2_k_mob";
        public const string DataKingdomAppointment = "ne2_k_appoint";
        public const string DataKingdomAppointmentManual = "ne2_k_appoint_manual";
        public const string DataKingdomEnnoblement = "ne2_k_ennoble";
        public const string DataKingdomEnnoblementManual = "ne2_k_ennoble_manual";
        public const string DataKingdomMobilizationManual = "ne2_k_mob_manual";
        public const string DataKingdomDecisionKingId = "ne2_k_dec_king";
        public const string DataKingdomNobleDecisionYear = "ne2_k_noble_yr";
        public const string DataKingdomChiefScientistId = "ne2_k_chief_sci";
        public const string DataKingdomChiefScientistYear = "ne2_k_chief_sci_yr";
        public const string DataKingdomChiefCulturalId = "ne2_k_chief_cul";
        public const string DataKingdomChiefCulturalYear = "ne2_k_chief_cul_yr";
        public const string DataKingdomEnnobledChiefs = "ne2_k_ennobled";

        public const string CivTreeWindowId = "ne2_civ_tree_window";
        public const string KingdomDepartmentsWindowId = "ne2_kingdom_departments";
        public const string ClanAffairsWindowId = "ne2_clan_affairs";

        // Plan 2.2 Clan Affairs persistence keys (isolated on Clan.data)
        public const string DataClanInitialized = "ne2_clan_init";
        public const string DataClanLastYear = "ne2_clan_last_yr";
        public const string DataClanTreasury = "ne2_clan_treasury";
        public const string DataClanInfluence = "ne2_clan_influence";
        public const string DataClanFocus = "ne2_clan_focus";
        public const string DataClanFocusManual = "ne2_clan_focus_manual";
        public const string DataClanPriorityAffair = "ne2_clan_prio_affair";
        public const string DataClanPriorityManual = "ne2_clan_prio_manual";
        public const string DataClanDecisionChiefId = "ne2_clan_dec_chief";
        public const string DataClanDecisionYear = "ne2_clan_dec_yr";
        public const string DataClanAffairs = "ne2_clan_affairs";
        public const string DataClanOriginNote = "ne2_clan_origin_note";

        // Plan 2.3 Individual Career compact persistence key (single key on Actor.data)
        public const string DataUnitCareer = "ne2_career";
    }
}
