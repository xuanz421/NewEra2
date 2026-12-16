using System;
using System.Collections.Generic;
using NewEra2.Core;

namespace NewEra2.Civilization
{
    /// <summary>
    /// Sealed 109-node unique-root DAG library for the Civilization Tree (Stage 2.4):
    /// - 1 Unique Root (civ_root_spark)
    /// - 16 Core Hubs (civ_core_*, 1:1 unlocking 16 Core Kingdom Development groups)
    /// - 31 Attribute & Tag-Linked Continuous Bonus nodes
    /// - 52 3-tag Pure Text Transition nodes
    /// - 9 Wave-5 Specialization Crown entries (civ_spec_*, soft-gated by EraLevel >= 2 & TagAmplifiers)
    /// </summary>
    public sealed class CivNodeLibrary
    {
        public const string RootNodeId = "civ_root_spark";

        // Core Milestone Hub IDs (16 Core Hubs)
        public const string CoreTimberHearthId = "civ_core_timber_hearth";
        public const string CoreStoneCopperId = "civ_core_stone_copper";
        public const string CoreFarmingWaterId = "civ_core_farming_water";
        public const string CoreCoastalCraftId = "civ_core_coastal_craft";
        public const string CoreBronzeArmsId = "civ_core_bronze_arms";
        public const string CoreScriptRitesId = "civ_core_script_rites";
        public const string CoreWalledPolisId = "civ_core_walled_polis";
        public const string CoreOceanTradeId = "civ_core_ocean_trade";
        public const string CoreIronForgingId = "civ_core_iron_forging";
        public const string CoreAgronomyMedId = "civ_core_agronomy_med";
        public const string CoreScholarshipId = "civ_core_scholarship";
        public const string CoreBureaucracyId = "civ_core_bureaucracy";
        public const string CoreFortWarfareId = "civ_core_fort_warfare";
        public const string CoreSteelCraftId = "civ_core_steel_craft";
        public const string CoreGrandCanonId = "civ_core_grand_canon";
        public const string CoreImperiumId = "civ_core_imperium";

        // Specialization Crown IDs (9 Specializations)
        public const string SpecDivineForgeId = "civ_spec_divine_forge";
        public const string SpecRunicEnchantId = "civ_spec_runic_enchant";
        public const string SpecArcaneStavesId = "civ_spec_arcane_staves";
        public const string SpecWondrousMechId = "civ_spec_wondrous_mech";
        public const string SpecLineageCanonId = "civ_spec_lineage_canon";
        public const string SpecIronLegionId = "civ_spec_iron_legion";
        public const string SpecBastionGuardId = "civ_spec_bastion_guard";
        public const string SpecHegemonyId = "civ_spec_hegemony";
        public const string SpecProsperityId = "civ_spec_prosperity";

        // Legacy compatibility aliases mapped to Wave-1 / Wave-2 / Wave-4 core hubs
        public const string CoreBronzeId = CoreTimberHearthId;
        public const string CoreSilverId = CoreScriptRitesId;
        public const string CoreGoldId = CoreImperiumId;

        public string id = "ne2_civ_nodes";
        public readonly List<CivNodeAsset> list = new List<CivNodeAsset>(112);
        public readonly Dictionary<string, CivNodeAsset> dict = new Dictionary<string, CivNodeAsset>(112, StringComparer.Ordinal);
        public CivTreeGraph Graph { get; private set; }

        private CivNodeAsset _current;

        public CivNodeAsset Get(string nodeId)
        {
            return !string.IsNullOrEmpty(nodeId) && dict.TryGetValue(nodeId, out var asset) ? asset : null;
        }

        private void Add(CivNodeAsset node)
        {
            list.Add(node);
            dict[node.id] = node;
            _current = node;
        }

        public void Init()
        {
            list.Clear();
            dict.Clear();
            _current = null;

            string TAgri = NodeTagLibrary.Agriculture;
            string TMari = NodeTagLibrary.Maritime;
            string TMine = NodeTagLibrary.Mining;
            string TSmelt = NodeTagLibrary.Smelting;
            string TCraft = NodeTagLibrary.Craft;
            string TConst = NodeTagLibrary.Construction;
            string TEng = NodeTagLibrary.Engineering;
            string TSettle = NodeTagLibrary.Settlement;
            string THyg = NodeTagLibrary.Hygiene;
            string TKnow = NodeTagLibrary.Knowledge;
            string TInh = NodeTagLibrary.Inheritance;
            string TCul = NodeTagLibrary.Culture;
            string TAdmin = NodeTagLibrary.Administration;
            string TDip = NodeTagLibrary.Diplomacy;
            string TMil = NodeTagLibrary.Military;
            string TWar = NodeTagLibrary.War;
            string TLife = NodeTagLibrary.Lifestyle;

            // =========================================================================
            // 0. Unique Root (1)
            // =========================================================================
            AddRoot(RootNodeId, lane: 7, "ui/Icons/iconFire", new[] { TLife, TSettle });

            // =========================================================================
            // 1. Wave 1: Timber Hearth (8 nodes -> Core 1)
            // =========================================================================
            AddText("civ_shelter_weaving", 35f, 5, "ui/Icons/iconResWood",
                new[] { TConst, TLife, TSettle }, new[] { RootNodeId });
            AddText("civ_hearth_ash_floor", 50f, 5, "ui/Icons/iconFire",
                new[] { TConst, THyg, TLife }, new[] { "civ_shelter_weaving" });
            AddBonus("civ_timber_framing", 75f, 5, "ui/Icons/citizen_jobs/iconCitizenJobBuilder",
                new[] { TConst, TSettle }, new[] { "civ_hearth_ash_floor" })
                .WithStat("stamina", 4f)
                .WithMod(CivContinuousModKey.BuildSpeed, TConst, 0.03f);

            AddText("civ_campfire_lore", 35f, 7, "ui/Icons/iconCulture",
                new[] { TCul, TKnow, TInh }, new[] { RootNodeId });
            AddText("civ_totem_taboo", 50f, 7, "ui/Icons/iconClan",
                new[] { TCul, TAdmin, TDip }, new[] { "civ_campfire_lore" });
            AddBonus("civ_kinship_council", 75f, 7, "ui/Icons/iconCrown",
                new[] { TAdmin, TCul }, new[] { "civ_totem_taboo" })
                .WithStat("loyalty_traits", 1f);

            AddText("civ_palisade_ditch", 65f, 6, "ui/Icons/iconCity",
                new[] { TSettle, TMil, TConst }, new[] { "civ_timber_framing", "civ_kinship_council" });
            AddCore(CoreTimberHearthId, 120f, 6, "ui/Icons/iconFavoriteStar",
                new[] { TSettle, TConst, TAdmin }, new[] { "civ_palisade_ditch" });

            // =========================================================================
            // 2. Wave 1: Stone & Copper (7 nodes -> Core 2)
            // =========================================================================
            AddText("civ_flint_knapping", 35f, 13, "ui/Icons/iconResStone",
                new[] { TMine, TCraft, TWar }, new[] { RootNodeId });
            AddText("civ_polished_stone", 50f, 12, "ui/Icons/iconResStone",
                new[] { TCraft, TMine, TAgri }, new[] { "civ_flint_knapping" });
            AddBonus("civ_stone_dressing", 70f, 12, "ui/Icons/citizen_jobs/iconCitizenJobMiner",
                new[] { TMine, TConst }, new[] { "civ_polished_stone" })
                .WithMod(CivContinuousModKey.ProfMiner, TMine, 0.05f);

            AddText("civ_kiln_pottery", 50f, 14, "ui/Icons/iconFire",
                new[] { TSmelt, TCraft, TLife }, new[] { "civ_flint_knapping" });
            AddText("civ_charcoal_kiln", 65f, 14, "ui/Icons/iconFire",
                new[] { TSmelt, TEng, TLife }, new[] { "civ_kiln_pottery" });
            AddText("civ_malachite_smelt", 80f, 13, "ui/Icons/iconResCommonMetals",
                new[] { TMine, TSmelt, TCraft }, new[] { "civ_stone_dressing", "civ_charcoal_kiln" });
            AddCore(CoreStoneCopperId, 130f, 13, "ui/Icons/iconFavoriteStar",
                new[] { TMine, TSmelt, TCraft }, new[] { "civ_malachite_smelt" });

            // =========================================================================
            // 3. Wave 1: Farming & Water (7 nodes -> Core 3)
            // =========================================================================
            AddText("civ_wild_foraging", 35f, 3, "ui/Icons/iconResBerries",
                new[] { TAgri, TLife, TWar }, new[] { RootNodeId });
            AddText("civ_seed_keeping", 55f, 2, "ui/Icons/iconResWheat",
                new[] { TAgri, TKnow, TInh }, new[] { "civ_wild_foraging" });
            AddBonus("civ_slash_burn_fields", 85f, 2, "ui/Icons/citizen_jobs/iconCitizenJobFarmer",
                new[] { TAgri, TSettle }, new[] { "civ_seed_keeping" })
                .WithMod(CivContinuousModKey.ProfFarmer, TAgri, 0.05f)
                .WithMod(CivContinuousModKey.WheatYield, TAgri, 0.02f);

            AddText("civ_spring_clearing", 55f, 4, "ui/Icons/iconHealth",
                new[] { THyg, TLife, TSettle }, new[] { "civ_wild_foraging" });
            AddBonus("civ_ditch_wells", 85f, 4, "ui/Icons/iconHealth",
                new[] { TAgri, THyg }, new[] { "civ_seed_keeping", "civ_spring_clearing" })
                .WithStat("health", 4f);

            AddText("civ_earthen_cellar", 70f, 3, "ui/Icons/iconResBread",
                new[] { TAgri, TLife, TSettle }, new[] { "civ_slash_burn_fields", "civ_ditch_wells" });
            AddCore(CoreFarmingWaterId, 125f, 3, "ui/Icons/iconFavoriteStar",
                new[] { TAgri, THyg, TSettle }, new[] { "civ_earthen_cellar" });

            // =========================================================================
            // 4. Wave 1: Coastal Craft (4 nodes -> Core 4)
            // =========================================================================
            AddText("civ_shoal_fishing", 40f, 0, "ui/Icons/iconResFish",
                new[] { TMari, TLife, TAgri }, new[] { RootNodeId });
            AddText("civ_reed_cordage", 55f, 0, "ui/Icons/iconBoat",
                new[] { TMari, TCraft, TEng }, new[] { "civ_shoal_fishing" });
            AddBonus("civ_dugout_canoes", 80f, 0, "ui/Icons/iconFishing",
                new[] { TMari, TCraft }, new[] { "civ_reed_cordage" })
                .WithMod(CivContinuousModKey.ProfFisher, TMari, 0.05f)
                .WithMod(CivContinuousModKey.FishYield, TMari, 0.02f);
            AddCore(CoreCoastalCraftId, 125f, 0, "ui/Icons/iconFavoriteStar",
                new[] { TMari, TCraft }, new[] { "civ_dugout_canoes" });

            // =========================================================================
            // 5. Wave 2: Bronze Arms (7 nodes -> Core 5)
            // =========================================================================
            AddText("civ_tin_alloying", 105f, 13, "ui/Icons/iconResCommonMetals",
                new[] { TSmelt, TMine, TCraft }, new[] { CoreStoneCopperId });
            AddText("civ_clay_molds", 120f, 13, "ui/Icons/iconAnvil",
                new[] { TCraft, TSmelt, TEng }, new[] { "civ_tin_alloying" });
            AddBonus("civ_piece_mold_cast", 145f, 13, "ui/Icons/iconReforge",
                new[] { TSmelt, TCraft }, new[] { "civ_clay_molds" })
                .WithMod(CivContinuousModKey.ProfSmith, TCraft, 0.05f);

            AddText("civ_war_drums_banners", 115f, 11, "ui/Icons/iconWarriors",
                new[] { TMil, TWar, TCul }, new[] { CoreTimberHearthId });
            AddBonus("civ_shield_ranks", 145f, 11, "ui/Icons/citizen_jobs/iconCitizenJobAttacker",
                new[] { TMil, TWar }, new[] { "civ_war_drums_banners", "civ_tin_alloying" })
                .WithStat("warfare", 1f)
                .WithMod(CivContinuousModKey.ProfSoldier, TMil, 0.05f);

            AddText("civ_arsenal_tally", 155f, 12, "ui/Icons/iconWarriors",
                new[] { TMil, TAdmin, TCraft }, new[] { "civ_piece_mold_cast", "civ_shield_ranks" });
            AddCore(CoreBronzeArmsId, 200f, 12, "ui/Icons/iconFavoriteStar",
                new[] { TSmelt, TMil, TWar }, new[] { "civ_arsenal_tally" });

            // =========================================================================
            // 6. Wave 2: Script & Rites (7 nodes -> Core 6)
            // =========================================================================
            AddBonus("civ_spoken_lexicon", 115f, 8, "ui/Icons/iconLanguage",
                new[] { TKnow, TCul }, new[] { CoreTimberHearthId }, CivNodeAsset.ExternalAdvancedComm)
                .WithMod(CivContinuousModKey.CultureSpread, TCul, 0.04f);
            AddText("civ_tally_knots", 105f, 9, "ui/Icons/iconKnowledge",
                new[] { TKnow, TAdmin, TLife }, new[] { CoreTimberHearthId });
            AddText("civ_oracle_pictographs", 130f, 8, "ui/Icons/iconKnowledge",
                new[] { TKnow, TCul, TInh }, new[] { "civ_spoken_lexicon", "civ_tally_knots" });
            AddBonus("civ_written_script", 155f, 8, "ui/Icons/iconBooks",
                new[] { TKnow, TInh }, new[] { "civ_oracle_pictographs" })
                .WithMod(CivContinuousModKey.ProfScholar, TKnow, 0.05f);

            AddText("civ_guest_gift_etiquette", 125f, 10, "ui/Icons/iconDiplomacy",
                new[] { TDip, TCul, TLife }, new[] { "civ_tally_knots" });
            AddBonus("civ_ancestral_rites", 150f, 10, "ui/Icons/iconCulture",
                new[] { TCul, TDip, TAdmin }, new[] { "civ_guest_gift_etiquette" })
                .WithStat("diplomacy", 1f)
                .WithStat("opinion", 3f);

            AddCore(CoreScriptRitesId, 210f, 9, "ui/Icons/iconFavoriteStar",
                new[] { TKnow, TCul, TAdmin }, new[] { "civ_written_script", "civ_ancestral_rites" });

            // =========================================================================
            // 7. Wave 2: Walled Polis (7 nodes -> Core 7)
            // =========================================================================
            AddText("civ_plumb_leveling", 110f, 5, "ui/Icons/citizen_jobs/iconCitizenJobBuilder",
                new[] { TConst, TEng, TKnow }, new[] { CoreTimberHearthId, CoreFarmingWaterId });
            AddBonus("civ_rammed_earth", 135f, 5, "ui/Icons/iconResStone",
                new[] { TConst, TSettle }, new[] { "civ_plumb_leveling" })
                .WithStat("stamina", 4f);
            AddText("civ_brick_tile_kiln", 130f, 6, "ui/Icons/iconFire",
                new[] { TConst, TSmelt, TCraft }, new[] { CoreStoneCopperId, "civ_rammed_earth" });

            AddText("civ_shell_bullion_barter", 125f, 7, "ui/Icons/iconResGold",
                new[] { TLife, TDip, TSettle }, new[] { "civ_rammed_earth" });
            AddBonus("civ_weights_market", 150f, 7, "ui/Icons/iconResGold",
                new[] { TSettle, TLife, TAdmin }, new[] { "civ_shell_bullion_barter" })
                .WithStat("stewardship", 1f);

            AddText("civ_drainage_culverts", 155f, 6, "ui/Icons/iconCity",
                new[] { THyg, TEng, TSettle }, new[] { "civ_brick_tile_kiln", "civ_weights_market" });
            AddCore(CoreWalledPolisId, 220f, 6, "ui/Icons/iconFavoriteStar",
                new[] { TConst, TSettle, TEng }, new[] { "civ_drainage_culverts" });

            // =========================================================================
            // 8. Wave 2: Ocean Trade (5 nodes -> Core 8)
            // =========================================================================
            AddText("civ_caulked_planks", 115f, 0, "ui/Icons/iconBoat",
                new[] { TMari, TCraft, TLife }, new[] { CoreCoastalCraftId });
            AddBonus("civ_keel_shipwright", 160f, 0, "ui/Icons/iconBoat",
                new[] { TMari, TEng }, new[] { "civ_caulked_planks" })
                .WithMod(CivContinuousModKey.BuildSpeed, TEng, 0.03f);
            AddText("civ_monsoon_tides", 155f, 0, "ui/Icons/iconBoat",
                new[] { TMari, TKnow, TDip }, new[] { "civ_keel_shipwright" });
            AddBonus("civ_wind_rigging", 185f, 0, "ui/Icons/iconBoat",
                new[] { TMari, TDip }, new[] { "civ_monsoon_tides" })
                .WithStat("speed", 1f)
                .WithMod(CivContinuousModKey.FishYield, TMari, 0.03f);
            AddCore(CoreOceanTradeId, 240f, 0, "ui/Icons/iconFavoriteStar",
                new[] { TMari, TEng, TDip }, new[] { "civ_wind_rigging" });

            // =========================================================================
            // 9. Wave 3: Iron Forging (5 nodes -> Core 9)
            // =========================================================================
            AddText("civ_deep_veins", 175f, 14, "ui/Icons/citizen_jobs/iconCitizenJobMiner",
                new[] { TMine, TKnow, TEng }, new[] { CoreBronzeArmsId });
            AddText("civ_timbered_shafts", 195f, 14, "ui/Icons/iconResStone",
                new[] { TMine, TConst, TEng }, new[] { "civ_deep_veins" });
            AddText("civ_bloomery_iron", 215f, 14, "ui/Icons/iconResCommonMetals",
                new[] { TSmelt, TMine, TCraft }, new[] { "civ_timbered_shafts" });
            AddBonus("civ_quench_forging", 255f, 14, "ui/Icons/iconReforge",
                new[] { TSmelt, TCraft }, new[] { "civ_bloomery_iron" })
                .WithStat("damage", 1f)
                .WithMod(CivContinuousModKey.MetalYield, TSmelt, 0.03f);
            AddCore(CoreIronForgingId, 320f, 14, "ui/Icons/iconFavoriteStar",
                new[] { TSmelt, TMine, TCraft }, new[] { "civ_quench_forging" });

            // =========================================================================
            // 10. Wave 3: Agronomy & Medicine (8 nodes -> Core 10)
            // =========================================================================
            AddText("civ_gnomon_solstice", 185f, 2, "ui/Icons/iconKnowledge",
                new[] { TKnow, TAgri, TEng }, new[] { CoreFarmingWaterId, CoreScriptRitesId });
            AddBonus("civ_solar_calendar", 215f, 2, "ui/Icons/iconResWheat",
                new[] { TAgri, TKnow }, new[] { "civ_gnomon_solstice" })
                .WithMod(CivContinuousModKey.WheatYield, TAgri, 0.03f);
            AddText("civ_green_manure_mulch", 220f, 2, "ui/Icons/iconResBread",
                new[] { TAgri, THyg, TLife }, new[] { "civ_solar_calendar" });
            AddBonus("civ_crop_rotation", 250f, 2, "ui/Icons/citizen_jobs/iconCitizenJobFarmer",
                new[] { TAgri, TEng }, new[] { "civ_green_manure_mulch" })
                .WithStat("stamina", 5f)
                .WithMod(CivContinuousModKey.ProfFarmer, TAgri, 0.05f);

            AddText("civ_materia_medica", 195f, 4, "ui/Icons/iconResHerbs",
                new[] { THyg, TKnow, TLife }, new[] { CoreFarmingWaterId, CoreScriptRitesId });
            AddText("civ_pulse_acupuncture", 220f, 4, "ui/Icons/iconHealth",
                new[] { THyg, TCraft, TInh }, new[] { "civ_materia_medica" });
            AddBonus("civ_epidemic_wards", 250f, 4, "ui/Icons/iconHealth",
                new[] { THyg, TLife }, new[] { "civ_pulse_acupuncture" })
                .WithStat("lifespan", 2f)
                .WithStat("health", 4f);

            AddCore(CoreAgronomyMedId, 315f, 3, "ui/Icons/iconFavoriteStar",
                new[] { TAgri, THyg, TKnow }, new[] { "civ_crop_rotation", "civ_epidemic_wards" });

            // =========================================================================
            // 11. Wave 3: Scholarship (5 nodes -> Core 11)
            // =========================================================================
            AddText("civ_scroll_binding", 190f, 9, "ui/Icons/iconBooks",
                new[] { TInh, TCraft, TKnow }, new[] { CoreScriptRitesId });
            AddText("civ_ink_pulp_making", 215f, 9, "ui/Icons/iconBooks",
                new[] { TCraft, TKnow, TInh }, new[] { "civ_scroll_binding" });
            AddBonus("civ_private_tutoring", 245f, 8, "ui/Icons/iconKnowledge",
                new[] { TKnow, TCul }, new[] { "civ_ink_pulp_making" })
                .WithStat("intelligence", 1f);
            AddBonus("civ_annals_compilation", 255f, 10, "ui/Icons/iconBooks",
                new[] { TInh, TKnow }, new[] { "civ_ink_pulp_making" })
                .WithMod(CivContinuousModKey.CopySpeed, TInh, 0.05f);
            AddCore(CoreScholarshipId, 330f, 9, "ui/Icons/iconFavoriteStar",
                new[] { TKnow, TInh }, new[] { "civ_private_tutoring", "civ_annals_compilation" });

            // =========================================================================
            // 12. Wave 3: Bureaucracy (6 nodes -> Core 12)
            // =========================================================================
            AddText("civ_seal_tallies", 195f, 6, "ui/Icons/iconCrown",
                new[] { TAdmin, TCraft, TMil }, new[] { CoreScriptRitesId, CoreWalledPolisId });
            AddText("civ_census_registers", 220f, 5, "ui/Icons/iconCity",
                new[] { TAdmin, TSettle, TKnow }, new[] { "civ_seal_tallies" });
            AddBonus("civ_codified_statutes", 255f, 5, "ui/Icons/iconCrown",
                new[] { TAdmin, TSettle }, new[] { "civ_census_registers" })
                .WithStat("loyalty_traits", 2f);

            AddText("civ_border_translators", 215f, 7, "ui/Icons/iconDiplomacy",
                new[] { TDip, TCul, TKnow }, new[] { "civ_seal_tallies" });
            AddBonus("civ_envoy_protocol", 250f, 7, "ui/Icons/iconDiplomacy",
                new[] { TDip, TCul }, new[] { "civ_border_translators" })
                .WithStat("diplomacy", 1f)
                .WithStat("opinion", 4f);

            AddCore(CoreBureaucracyId, 340f, 6, "ui/Icons/iconFavoriteStar",
                new[] { TAdmin, TDip, TSettle }, new[] { "civ_codified_statutes", "civ_envoy_protocol" });

            // =========================================================================
            // 13. Wave 3: Fort Warfare (5 nodes -> Core 13)
            // =========================================================================
            AddText("civ_camp_logistics", 195f, 12, "ui/Icons/iconWarriors",
                new[] { TMil, TWar, TAdmin }, new[] { CoreBronzeArmsId, CoreWalledPolisId });
            AddText("civ_beacon_relays", 220f, 12, "ui/Icons/iconFire",
                new[] { TMil, TWar, TEng }, new[] { "civ_camp_logistics" });
            AddBonus("civ_tactical_treatises", 255f, 11, "ui/Icons/citizen_jobs/iconCitizenJobAttacker",
                new[] { TMil, TKnow, TWar }, new[] { "civ_beacon_relays", CoreScriptRitesId })
                .WithStat("warfare", 1f)
                .WithStat("accuracy", 1f);
            AddBonus("civ_masonry_bastions", 265f, 13, "ui/Icons/iconResStone",
                new[] { TMil, TConst, TEng }, new[] { "civ_beacon_relays" })
                .WithStat("armor", 1f)
                .WithStat("bonus_towers", 1f);
            AddCore(CoreFortWarfareId, 340f, 12, "ui/Icons/iconFavoriteStar",
                new[] { TMil, TConst, TWar }, new[] { "civ_tactical_treatises", "civ_masonry_bastions" });

            // =========================================================================
            // 14. Wave 4: Outer Ocean Leaf (2 nodes)
            // =========================================================================
            AddText("civ_sea_charts", 300f, 0, "ui/Icons/iconBoat",
                new[] { TMari, TKnow, TInh }, new[] { CoreOceanTradeId, CoreScholarshipId });
            AddBonus("civ_star_compass", 350f, 0, "ui/Icons/iconBoat",
                new[] { TMari, TKnow }, new[] { "civ_sea_charts" })
                .WithStat("speed", 1f)
                .WithMod(CivContinuousModKey.ProfFisher, TMari, 0.08f);

            // =========================================================================
            // 15. Wave 4: Steel Craft (5 nodes -> Core 14)
            // =========================================================================
            AddText("civ_blast_bellows", 325f, 14, "ui/Icons/iconFire",
                new[] { TSmelt, TEng, TMine }, new[] { CoreIronForgingId, CoreWalledPolisId });
            AddBonus("civ_geared_machinery", 360f, 13, "ui/Icons/iconReforge",
                new[] { TEng, TCraft }, new[] { CoreWalledPolisId, CoreAgronomyMedId })
                .WithMod(CivContinuousModKey.ProfSmith, TCraft, 0.05f)
                .WithMod(CivContinuousModKey.BuildSpeed, TEng, 0.05f);
            AddText("civ_standardized_molds", 380f, 13, "ui/Icons/iconAnvil",
                new[] { TCraft, TAdmin, TEng }, new[] { "civ_geared_machinery" });
            AddText("civ_cofusion_quenching", 410f, 14, "ui/Icons/iconReforge",
                new[] { TSmelt, TCraft, TWar }, new[] { "civ_blast_bellows", "civ_standardized_molds" });
            AddCore(CoreSteelCraftId, 520f, 14, "ui/Icons/iconFavoriteStar",
                new[] { TSmelt, TEng, TCraft }, new[] { "civ_cofusion_quenching" });

            // =========================================================================
            // 16. Wave 4: Grand Canon (5 nodes -> Core 15)
            // =========================================================================
            AddText("civ_armillary_optics", 335f, 8, "ui/Icons/iconKnowledge",
                new[] { TKnow, TEng, TCraft }, new[] { CoreScholarshipId, CoreAgronomyMedId });
            AddBonus("civ_natural_philosophy", 375f, 8, "ui/Icons/iconKnowledge",
                new[] { TKnow, TEng, THyg }, new[] { "civ_armillary_optics" })
                .WithStat("intelligence", 1f)
                .WithMod(CivContinuousModKey.ProfScholar, TKnow, 0.08f);
            AddText("civ_canon_collation", 345f, 10, "ui/Icons/iconBooks",
                new[] { TInh, TKnow, TCul }, new[] { CoreScholarshipId });
            AddBonus("civ_hundred_schools", 415f, 9, "ui/Icons/iconBooks",
                new[] { TKnow, TCul, TInh }, new[] { "civ_natural_philosophy", "civ_canon_collation" })
                .WithMod(CivContinuousModKey.CopySpeed, TInh, 0.08f)
                .WithMod(CivContinuousModKey.CultureSpread, TCul, 0.06f);
            AddCore(CoreGrandCanonId, 540f, 9, "ui/Icons/iconFavoriteStar",
                new[] { TKnow, TInh, TCul }, new[] { "civ_hundred_schools" });

            // =========================================================================
            // 17. Wave 4: Imperium (6 nodes -> Core 16)
            // =========================================================================
            AddText("civ_imperial_highways", 350f, 5, "ui/Icons/iconCity",
                new[] { TAdmin, TSettle, TConst }, new[] { CoreBureaucracyId, CoreWalledPolisId });
            AddBonus("civ_provincial_prefects", 410f, 5, "ui/Icons/iconCrown",
                new[] { TAdmin, TDip }, new[] { "civ_imperial_highways" })
                .WithStat("stewardship", 1f)
                .WithStat("cities", 1f);
            AddText("civ_tributary_ceremonial", 380f, 6, "ui/Icons/iconDiplomacy",
                new[] { TDip, TCul, TAdmin }, new[] { CoreBureaucracyId, "civ_imperial_highways" });
            AddText("civ_grand_arsenal_supply", 380f, 11, "ui/Icons/iconWarriors",
                new[] { TWar, TMil, TSettle }, new[] { CoreFortWarfareId, CoreBureaucracyId });
            AddBonus("civ_grand_strategy", 425f, 7, "ui/Icons/citizen_jobs/iconCitizenJobAttacker",
                new[] { TMil, TWar, TAdmin }, new[] { "civ_grand_arsenal_supply", "civ_tributary_ceremonial" })
                .WithStat("warfare", 1f)
                .WithStat("health", 6f)
                .WithMod(CivContinuousModKey.ProfSoldier, TMil, 0.08f);
            AddCore(CoreImperiumId, 580f, 6, "ui/Icons/iconFavoriteStar",
                new[] { TSettle, TAdmin, TMil }, new[] { "civ_provincial_prefects", "civ_grand_strategy" });

            // =========================================================================
            // 18. Wave 5: Specialization Crown (9 Specializations)
            // =========================================================================
            AddSpec(SpecProsperityId, 660f, 2, "ui/Icons/iconResWheat",
                new[] { TAgri, TMari, THyg, TLife, TSettle },
                new[] { CoreAgronomyMedId, CoreImperiumId })
                .WithStat("lifespan", 3f);

            AddSpec(SpecBastionGuardId, 660f, 4, "ui/Icons/iconResStone",
                new[] { TConst, TMil, TSettle },
                new[] { CoreImperiumId })
                .WithStat("armor", 1f);

            AddSpec(SpecHegemonyId, 700f, 6, "ui/Icons/iconCrown",
                new[] { TAdmin, TDip, TWar },
                new[] { CoreImperiumId })
                .WithStat("cities", 1f)
                .WithStat("opinion", 5f);

            AddSpec(SpecIronLegionId, 680f, 7, "ui/Icons/iconWarriors",
                new[] { TMil, TWar },
                new[] { CoreImperiumId })
                .WithMod(CivContinuousModKey.ProfSoldier, TMil, 0.12f);

            AddSpec(SpecLineageCanonId, 680f, 9, "ui/Icons/iconBooks",
                new[] { TKnow, TInh, TCul },
                new[] { CoreGrandCanonId })
                .WithMod(CivContinuousModKey.ProfScholar, TKnow, 0.12f);

            AddSpec(SpecArcaneStavesId, 700f, 10, "ui/Icons/iconKnowledge",
                new[] { TKnow, TCul, THyg, TInh },
                new[] { CoreGrandCanonId })
                .WithStat("mana", 15f);

            AddSpec(SpecRunicEnchantId, 680f, 12, "ui/Icons/iconReforge",
                new[] { TCraft, TKnow, TSmelt },
                new[] { CoreSteelCraftId, CoreGrandCanonId })
                .WithStat("mana", 10f);

            AddSpec(SpecWondrousMechId, 720f, 14, "ui/Icons/iconAnvil",
                new[] { TEng, TConst, TCraft },
                new[] { CoreSteelCraftId })
                .WithMod(CivContinuousModKey.BuildSpeed, TEng, 0.10f);

            AddSpec(SpecDivineForgeId, 680f, 15, "ui/Icons/iconReforge",
                new[] { TSmelt, TCraft, TMine },
                new[] { CoreSteelCraftId })
                .WithMod(CivContinuousModKey.ProfSmith, TSmelt, 0.10f);

            Graph = new CivTreeGraph(list);
        }

        private void AddRoot(string id, int lane, string icon, string[] tags)
        {
            var node = CreateBase(id, CivNodeKind.Root, 0f, lane, false, icon, tags, Array.Empty<string>(), null);
            Add(node);
        }

        private void AddText(string id, float cost, int lane, string icon, string[] tags, string[] reqs)
        {
            var node = CreateBase(id, CivNodeKind.Ordinary, cost, lane, true, icon, tags, reqs, null);
            Add(node);
        }

        private CivNodeLibrary AddBonus(string id, float cost, int lane, string icon, string[] tags, string[] reqs, string externalCond = null)
        {
            var node = CreateBase(id, CivNodeKind.Ordinary, cost, lane, false, icon, tags, reqs, externalCond);
            Add(node);
            return this;
        }

        private void AddCore(string id, float cost, int lane, string icon, string[] tags, string[] reqs)
        {
            var node = CreateBase(id, CivNodeKind.Core, cost, lane, false, icon, tags, reqs, null);
            node.Domain = CivDomain.Core;
            if (tags != null)
            {
                for (int i = 0; i < tags.Length; i++)
                {
                    var dom = MapPrimaryDomain(tags[i]);
                    if (dom != CivDomain.Origin && !node.CoreSourceDomains.Contains(dom))
                        node.CoreSourceDomains.Add(dom);
                }
            }
            Add(node);
        }

        private CivNodeLibrary AddSpec(string id, float cost, int lane, string icon, string[] tags, string[] reqs)
        {
            var node = CreateBase(id, CivNodeKind.Specialization, cost, lane, false, icon, tags, reqs, CivNodeAsset.ExternalSpecTagGate);
            Add(node);
            return this;
        }

        private CivNodeLibrary WithStat(string statKey, float val)
        {
            if (_current != null)
            {
                _current.BaseStats ??= new BaseStats();
                _current.BaseStats[statKey] = val;
                if (string.IsNullOrEmpty(_current.MacroFlavorStatId))
                {
                    _current.MacroFlavorStatId = statKey;
                    _current.MacroFlavorBonus = val;
                }
            }
            return this;
        }

        private CivNodeLibrary WithMod(string modKey, string tagId, float val)
        {
            if (_current != null)
            {
                _current.ContinuousModifiers.Add(new CivContinuousModifier(modKey, tagId, val));
                if (string.IsNullOrEmpty(_current.MacroFlavorStatId))
                {
                    _current.MacroFlavorStatId = modKey;
                    _current.MacroFlavorBonus = val;
                }
            }
            return this;
        }

        private static CivNodeAsset CreateBase(
            string id,
            CivNodeKind kind,
            float cost,
            int lane,
            bool isText,
            string icon,
            string[] tags,
            string[] reqs,
            string externalCond)
        {
            var node = new CivNodeAsset
            {
                id = id,
                Kind = kind,
                Domain = tags != null && tags.Length > 0 ? MapPrimaryDomain(tags[0]) : CivDomain.Origin,
                BaseCost = cost,
                VisualLane = lane,
                IsTextTransition = isText,
                IconPath = icon,
                ExternalConditionId = externalCond
            };
            if (tags != null) node.Tags.AddRange(tags);
            if (reqs != null) node.Requirements.AddRange(reqs);
            return node;
        }

        public static CivDomain MapPrimaryDomain(string tagId)
        {
            switch (tagId)
            {
                case NodeTagLibrary.Agriculture:
                case NodeTagLibrary.Hygiene:
                case NodeTagLibrary.Lifestyle:
                    return CivDomain.Agriculture;
                case NodeTagLibrary.Maritime:
                    return CivDomain.Maritime;
                case NodeTagLibrary.Mining:
                case NodeTagLibrary.Smelting:
                case NodeTagLibrary.Craft:
                case NodeTagLibrary.Engineering:
                    return CivDomain.Metallurgy;
                case NodeTagLibrary.Construction:
                case NodeTagLibrary.Settlement:
                case NodeTagLibrary.Administration:
                case NodeTagLibrary.Diplomacy:
                    return CivDomain.Civic;
                case NodeTagLibrary.Knowledge:
                case NodeTagLibrary.Inheritance:
                case NodeTagLibrary.Culture:
                    return CivDomain.Knowledge;
                case NodeTagLibrary.Military:
                case NodeTagLibrary.War:
                    return CivDomain.Military;
                default:
                    return CivDomain.Origin;
            }
        }
    }
}
