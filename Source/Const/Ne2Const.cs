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
        public const string DataCivEraLevel = "ne2_civ_era";
        public const string DataCivEraNextYear = "ne2_civ_era_cd";
        public const string DataCivEraTitles = "ne2_civ_titles";
        public const string DataCivTagAmps = "ne2_civ_amps";
        public const string DataCivEraSampled = "ne2_civ_sampled";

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
        public const string DataKingdomTax = "ne2_k_tax";
        public const string DataKingdomTaxManual = "ne2_k_tax_manual";
        public const string DataKingdomConscription = "ne2_k_conscript";
        public const string DataKingdomConscriptionManual = "ne2_k_conscript_manual";
        public const string DataKingdomSuccession = "ne2_k_succession";
        public const string DataKingdomSuccessionManual = "ne2_k_succession_manual";
        public const string DataKingdomProvincialEdict = "ne2_k_prov_edict";
        public const string DataKingdomProvincialManual = "ne2_k_prov_manual";
        public const string DataKingdomDecisionKingId = "ne2_k_dec_king";
        public const string DataKingdomNobleDecisionYear = "ne2_k_noble_yr";
        public const string DataKingdomChiefScientistId = "ne2_k_chief_sci";
        public const string DataKingdomChiefScientistYear = "ne2_k_chief_sci_yr";
        public const string DataKingdomChiefCulturalId = "ne2_k_chief_cul";
        public const string DataKingdomChiefCulturalYear = "ne2_k_chief_cul_yr";
        public const string DataKingdomEnnobledChiefs = "ne2_k_ennobled";

        // Plan 2.4 gameplay & history persistence keys
        public const string DataCityTransferKingdom = "ne2_city_xfer_k";
        public const string DataCityTransferYear = "ne2_city_xfer_yr";
        public const string DataActorDrillHealth = "ne2_drill_hp";
        public const string DataActorDrillYear = "ne2_drill_yr";
        public const string DataKingdomBookXpYear = "ne2_book_xp_yr";
        public const string DataKingdomBookXpTotal = "ne2_book_xp_sum";
        public const string DataKingdomBookReadXp = "ne2_book_read_xp";

        public const string CivTreeWindowId = "ne2_civ_tree_window";
        public const string KingdomDepartmentsWindowId = "ne2_kingdom_departments";
        public const string ClanAffairsWindowId = "ne2_clan_affairs";
        public const string HistoryLedgerWindowId = "ne2_history_ledger";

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
