using System;
using System.Collections.Generic;
using System.Linq;
using NewEra2.Civilization;
using NewEra2.Core;
using NewEra2.KingdomManagement;

namespace NewEra2.CityResearch
{
    public sealed class CityTechnologyAsset
    {
        public string Id { get; }
        public float BaseCost { get; }
        public int DecayYears { get; }
        public int WriteBookYears { get; }
        public bool IsPermit { get; }
        public bool IsInitialGrant { get; }
        public bool IsLegacyOnly { get; internal set; }
        public bool IsSpecialization => Id.StartsWith("tech_spec_", StringComparison.Ordinal);
        public bool IsRegularResearch => !IsInitialGrant && !IsLegacyOnly && !IsSpecialization;
        public float LocalEffect { get; }
        public string CodexGroupId { get; }
        public IReadOnlyList<string> Tags { get; }
        public IReadOnlyList<string> RequirementIds { get; }
        public Func<City, bool> ExternalCondition { get; }

        public CityTechnologyAsset(string id, float cost, int decayYears, int writeBookYears, bool isPermit,
            float localEffect, string codexGroupId, IEnumerable<string> tags, IEnumerable<string> requirements,
            Func<City, bool> externalCondition = null, bool isInitialGrant = false)
        {
            if (string.IsNullOrWhiteSpace(id) || !id.StartsWith("tech_", StringComparison.Ordinal)
                || (!isInitialGrant && !IsFinitePositive(cost)) || decayYears < 0 || writeBookYears < 1
                || localEffect < 0f || float.IsNaN(localEffect) || float.IsInfinity(localEffect))
                throw new ArgumentException($"Invalid technology definition '{id}'.");
            Id = id;
            BaseCost = cost;
            DecayYears = decayYears;
            WriteBookYears = writeBookYears;
            IsPermit = isPermit;
            IsInitialGrant = isInitialGrant;
            LocalEffect = localEffect;
            CodexGroupId = codexGroupId;
            Tags = Array.AsReadOnly((tags ?? Array.Empty<string>()).ToArray());
            RequirementIds = Array.AsReadOnly((requirements ?? Array.Empty<string>()).ToArray());
            ExternalCondition = externalCondition;
        }

        internal static bool IsFinitePositive(float value) => value > 0f && !float.IsInfinity(value);
    }

    /// <summary>
    /// Sealed 89-node City Technology library:
    /// - 5 initial auto-granted (decay_years = 0)
    /// - 49 permit technologies mapped to 6 Codices (codex_housing, codex_civic, codex_works, codex_military, codex_forging, codex_relics)
    /// - 35 craft/numerical technologies (24 regular + 11 mastery workshops/crafts)
    /// </summary>
    public sealed class CityTechnologyLibrary
    {
        public const string CodexHousing = "codex_housing";
        public const string CodexCivic = "codex_civic";
        public const string CodexWorks = "codex_works";
        public const string CodexMilitary = "codex_military";
        public const string CodexForging = "codex_forging";
        public const string CodexRelics = "codex_relics";

        public static readonly string[] AllCodexGroups =
        {
            CodexHousing, CodexCivic, CodexWorks, CodexMilitary, CodexForging, CodexRelics
        };

        private readonly NodeLibrary _nodes;
        private readonly List<CityTechnologyAsset> _technologies = new List<CityTechnologyAsset>(92);
        public IReadOnlyList<CityTechnologyAsset> Technologies { get; }
        public int RegularResearchCount { get; private set; }

        public CityTechnologyLibrary(NodeLibrary nodes)
        {
            _nodes = nodes;
            Technologies = _technologies.AsReadOnly();
        }

        public void Add(CityTechnologyAsset technology)
        {
            _nodes.Add(technology.Id, NodeSystemKind.Technology, technology, technology.RequirementIds);
            _technologies.Add(technology);
            if (technology.IsRegularResearch) RegularResearchCount++;
        }

        public CityTechnologyAsset Get(string id) => _nodes.Get(id)?.Asset as CityTechnologyAsset;
        internal NodeDefinition GetNode(string id) => _nodes.Get(id);

        private static bool HasCoastalZone(City city)
        {
            if (city?.zones == null || city.zones.Count == 0) return true;
            for (int i = 0; i < city.zones.Count; i++)
            {
                var zone = city.zones[i];
                if (zone?.tiles == null) continue;
                for (int t = 0; t < zone.tiles.Length; t++)
                {
                    var tile = zone.tiles[t];
                    if (tile != null && tile.Type.ocean) return true;
                }
            }
            return false;
        }

        internal void AddDefaults()
        {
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
            // A. 5 Initial Auto-Granted Technologies (decay_years = 0)
            // =========================================================================
            AddInitial("tech_shelter", new[] { TConst, TSettle });
            AddInitial("tech_well", new[] { TSettle, THyg });
            AddInitial("tech_farmland", new[] { TAgri, TLife });
            AddInitial("tech_wood_weapons", new[] { TCraft, TMil });
            AddInitial("tech_hide_bone_gear", new[] { TCraft, TLife });

            // =========================================================================
            // B. 49 Permit Technologies across 6 Codices (is_permit = true)
            // =========================================================================
            // 1. codex_housing (6)
            AddPermit("tech_house_1", 95f, 45, 3, CodexHousing, new[] { TConst, TSettle }, new[] { CivNodeLibrary.CoreTimberHearthId, "tech_shelter" });
            AddPermit("tech_house_2", 145f, 48, 3, CodexHousing, new[] { TConst, TSettle }, new[] { CivNodeLibrary.CoreFarmingWaterId, "tech_house_1", "tech_hall_1" });
            AddPermit("tech_house_3", 230f, 52, 4, CodexHousing, new[] { TConst, TSettle }, new[] { CivNodeLibrary.CoreWalledPolisId, "tech_house_2", "tech_hall_2" });
            AddPermit("tech_house_4", 280f, 55, 4, CodexHousing, new[] { TConst, TSettle }, new[] { CivNodeLibrary.CoreWalledPolisId, "tech_house_3" });
            AddPermit("tech_house_5", 390f, 60, 5, CodexHousing, new[] { TConst, TSettle }, new[] { CivNodeLibrary.CoreImperiumId, "tech_house_4", "tech_hall_3" });
            AddPermit("tech_house_6", 460f, 65, 5, CodexHousing, new[] { TConst, TEng }, new[] { CivNodeLibrary.CoreImperiumId, CivNodeLibrary.CoreSteelCraftId, "tech_house_5" });

            // 2. codex_civic (7)
            AddPermit("tech_hall_1", 110f, 45, 3, CodexCivic, new[] { TSettle, TAdmin }, new[] { CivNodeLibrary.CoreTimberHearthId, "tech_house_1" });
            AddPermit("tech_statue", 175f, 48, 3, CodexCivic, new[] { TCul, TConst }, new[] { CivNodeLibrary.CoreScriptRitesId, CivNodeLibrary.CoreStoneCopperId, "tech_hall_1" });
            AddPermit("tech_hall_2", 240f, 52, 4, CodexCivic, new[] { TSettle, TAdmin }, new[] { CivNodeLibrary.CoreWalledPolisId, "tech_hall_1", "tech_house_2" });
            AddPermit("tech_library", 180f, 50, 3, CodexCivic, new[] { TKnow, TInh }, new[] { CivNodeLibrary.CoreScriptRitesId, "tech_hall_1" });
            AddPermit("tech_market", 250f, 52, 4, CodexCivic, new[] { TSettle, TLife }, new[] { CivNodeLibrary.CoreWalledPolisId, "tech_hall_2" });
            AddPermit("tech_temple", 260f, 52, 4, CodexCivic, new[] { TCul, TSettle }, new[] { CivNodeLibrary.CoreWalledPolisId, "tech_hall_2", "tech_statue" });
            AddPermit("tech_hall_3", 410f, 60, 5, CodexCivic, new[] { TSettle, TAdmin },
                new[] { CivNodeLibrary.CoreImperiumId, "tech_hall_2", "tech_statue", "tech_mine", "tech_barracks" });

            // 3. codex_works (4)
            AddPermit("tech_windmill_2", 240f, 50, 4, CodexWorks, new[] { TAgri, TEng }, new[] { CivNodeLibrary.CoreAgronomyMedId, "tech_farm_management" });
            AddPermit("tech_port_1", 130f, 45, 3, CodexWorks, new[] { TMari, TConst }, new[] { CivNodeLibrary.CoreCoastalCraftId, "tech_shelter" }, HasCoastalZone);
            AddPermit("tech_port_2", 260f, 52, 4, CodexWorks, new[] { TMari, TEng }, new[] { CivNodeLibrary.CoreOceanTradeId, CivNodeLibrary.CoreStoneCopperId, "tech_port_1" }, HasCoastalZone);
            AddPermit("tech_mine", 130f, 45, 3, CodexWorks, new[] { TMine, TConst }, new[] { CivNodeLibrary.CoreStoneCopperId, "tech_hall_1" });

            // 4. codex_military (3)
            AddPermit("tech_barracks", 180f, 48, 3, CodexMilitary, new[] { TMil, TConst }, new[] { CivNodeLibrary.CoreBronzeArmsId, "tech_hall_1" });
            AddPermit("tech_training_yard", 260f, 52, 4, CodexMilitary, new[] { TMil, TConst }, new[] { CivNodeLibrary.CoreFortWarfareId, "tech_barracks" });
            AddPermit("tech_watchtower", 290f, 55, 4, CodexMilitary, new[] { TMil, TConst }, new[] { CivNodeLibrary.CoreFortWarfareId, "tech_training_yard" });

            // 5. codex_forging (14)
            AddPermit("tech_stone_weapons", 95f, 45, 3, CodexForging, new[] { TCraft, TMine }, new[] { CivNodeLibrary.CoreStoneCopperId, "tech_wood_weapons" });
            AddPermit("tech_copper_casting", 125f, 45, 3, CodexForging, new[] { TSmelt, TCraft }, new[] { CivNodeLibrary.CoreStoneCopperId, "tech_mine" });
            AddPermit("tech_copper_weapons", 140f, 46, 3, CodexForging, new[] { TSmelt, TMil }, new[] { CivNodeLibrary.CoreStoneCopperId, "tech_copper_casting", "tech_stone_weapons" });
            AddPermit("tech_copper_armor", 140f, 46, 3, CodexForging, new[] { TSmelt, TMil }, new[] { CivNodeLibrary.CoreStoneCopperId, "tech_copper_casting", "tech_hide_bone_gear" });
            AddPermit("tech_bronze_casting", 185f, 48, 4, CodexForging, new[] { TSmelt, TCraft }, new[] { CivNodeLibrary.CoreBronzeArmsId, "tech_copper_casting" });
            AddPermit("tech_bronze_weapons", 205f, 50, 4, CodexForging, new[] { TSmelt, TMil }, new[] { CivNodeLibrary.CoreBronzeArmsId, "tech_bronze_casting", "tech_copper_weapons" });
            AddPermit("tech_bronze_armor", 205f, 50, 4, CodexForging, new[] { TSmelt, TMil }, new[] { CivNodeLibrary.CoreBronzeArmsId, "tech_bronze_casting", "tech_copper_armor" });
            AddPermit("tech_silver_working", 260f, 52, 4, CodexForging, new[] { TSmelt, TCraft }, new[] { CivNodeLibrary.CoreIronForgingId, "tech_bronze_casting" });
            AddPermit("tech_iron_casting", 275f, 54, 4, CodexForging, new[] { TSmelt, TCraft }, new[] { CivNodeLibrary.CoreIronForgingId, "tech_bronze_casting" });
            AddPermit("tech_iron_weapons", 300f, 55, 4, CodexForging, new[] { TSmelt, TMil }, new[] { CivNodeLibrary.CoreIronForgingId, "tech_iron_casting", "tech_bronze_weapons" });
            AddPermit("tech_iron_armor", 300f, 55, 4, CodexForging, new[] { TSmelt, TMil }, new[] { CivNodeLibrary.CoreIronForgingId, "tech_iron_casting", "tech_bronze_armor" });
            AddPermit("tech_steel_casting", 390f, 58, 5, CodexForging, new[] { TSmelt, TEng }, new[] { CivNodeLibrary.CoreSteelCraftId, "tech_iron_casting" });
            AddPermit("tech_steel_weapons", 430f, 60, 5, CodexForging, new[] { TSmelt, TMil }, new[] { CivNodeLibrary.CoreSteelCraftId, "tech_steel_casting", "tech_iron_weapons" });
            AddPermit("tech_steel_armor", 430f, 60, 5, CodexForging, new[] { TSmelt, TMil }, new[] { CivNodeLibrary.CoreSteelCraftId, "tech_steel_casting", "tech_iron_armor" });

            // 6. codex_relics (15 mastery permits)
            AddPermit("tech_spec_adamantine_casting", 560f, 65, 5, CodexRelics, new[] { TSmelt, TMine }, new[] { "dev_spec_adamantine_smelt", "tech_steel_casting", "tech_spec_master_forge" });
            AddPermit("tech_spec_adamantine_weapons", 640f, 68, 6, CodexRelics, new[] { TSmelt, TMil }, new[] { "dev_spec_adamantine_arms_plan", "tech_spec_adamantine_casting", "tech_steel_weapons" });
            AddPermit("tech_spec_adamantine_armor", 640f, 68, 6, CodexRelics, new[] { TSmelt, TMil }, new[] { "dev_spec_adamantine_arms_plan", "tech_spec_adamantine_casting", "tech_steel_armor" });
            AddPermit("tech_spec_mythril_casting", 560f, 65, 5, CodexRelics, new[] { TSmelt, TKnow }, new[] { "dev_spec_mythril_smelt", "tech_silver_working", "tech_steel_casting" });
            AddPermit("tech_spec_mythril_weapons", 640f, 68, 6, CodexRelics, new[] { TSmelt, TMil }, new[] { "dev_spec_mythril_arms_plan", "tech_spec_mythril_casting", "tech_steel_weapons" });
            AddPermit("tech_spec_mythril_armor", 640f, 68, 6, CodexRelics, new[] { TSmelt, TMil }, new[] { "dev_spec_mythril_arms_plan", "tech_spec_mythril_casting", "tech_steel_armor" });
            AddPermit("tech_spec_druid_staff", 620f, 65, 6, CodexRelics, new[] { TKnow, THyg }, new[] { "dev_spec_druid_staff_plan", "tech_spec_arcane_workshop" });
            AddPermit("tech_spec_doctor_staff", 620f, 65, 6, CodexRelics, new[] { TKnow, THyg }, new[] { "dev_spec_doctor_staff_plan", "tech_spec_arcane_workshop" });
            AddPermit("tech_spec_white_staff", 620f, 65, 6, CodexRelics, new[] { TKnow, TCul }, new[] { "dev_spec_white_staff_plan", "tech_spec_arcane_workshop" });
            AddPermit("tech_spec_evil_staff", 620f, 65, 6, CodexRelics, new[] { TKnow, TCul }, new[] { "dev_spec_evil_staff_plan", "tech_spec_arcane_workshop" });
            AddPermit("tech_spec_necro_staff", 620f, 65, 6, CodexRelics, new[] { TKnow, TInh }, new[] { "dev_spec_necro_staff_plan", "tech_spec_arcane_workshop" });
            AddPermit("tech_spec_flame_weapon", 650f, 68, 6, CodexRelics, new[] { TKnow, TCraft }, new[] { "dev_spec_flame_weapon_plan", "tech_spec_arcane_workshop", "tech_steel_weapons" });
            AddPermit("tech_spec_ice_weapon", 650f, 68, 6, CodexRelics, new[] { TKnow, TCraft }, new[] { "dev_spec_ice_weapon_plan", "tech_spec_arcane_workshop", "tech_steel_weapons" });
            AddPermit("tech_spec_shotgun_craft", 700f, 70, 6, CodexRelics, new[] { TEng, TCraft }, new[] { "dev_spec_shotgun_plan", "tech_spec_mech_workshop", "tech_steel_weapons" });
            AddPermit("tech_spec_blaster_craft", 780f, 70, 6, CodexRelics, new[] { TEng, TKnow }, new[] { "dev_spec_blaster_plan", "tech_spec_shotgun_craft" });

            // =========================================================================
            // C. 35 Craft / Numerical Technologies (24 regular + 11 mastery, is_permit = false)
            // =========================================================================
            // Construction (3)
            AddCraft("tech_carpentry_joinery", 110f, 38, 3, 1.0f, new[] { TConst, TCraft }, new[] { CivNodeLibrary.CoreTimberHearthId, "tech_house_1" });
            AddCraft("tech_stone_masonry", 240f, 45, 4, 0.20f, new[] { TConst, TMine }, new[] { CivNodeLibrary.CoreWalledPolisId, "tech_house_3" });
            AddCraft("tech_public_builders", 290f, 48, 4, 1.0f, new[] { TConst, TEng }, new[] { CivNodeLibrary.CoreBureaucracyId, "tech_hall_2" });

            // Civic / Health / Relay (5)
            AddCraft("tech_sanitation", 85f, 35, 2, 0.05f, new[] { THyg, TSettle }, new[] { "tech_well" });
            AddCraft("tech_clean_water", 140f, 40, 3, 5.0f, new[] { THyg, TLife }, new[] { CivNodeLibrary.CoreFarmingWaterId, "tech_sanitation" });
            AddCraft("tech_public_health", 250f, 45, 4, 3.0f, new[] { THyg, TSettle }, new[] { CivNodeLibrary.CoreAgronomyMedId, "tech_clean_water" });
            AddCraft("tech_market_stalls", 240f, 45, 3, 0f, new[] { TSettle, TLife }, new[] { "dev_market_plan", "tech_market" }, legacyOnly: true);
            AddCraft("tech_relay_service", 310f, 48, 4, 0f, new[] { TDip, TSettle }, new[] { "dev_road_build", "dev_diplomacy_envoy", "tech_market_stalls" }, legacyOnly: true);

            // Agriculture / Fishing / Mining (8)
            AddCraft("tech_field_ditches", 80f, 35, 2, 0.03f, new[] { TAgri, TConst }, new[] { "tech_farmland" });
            AddCraft("tech_crop_schedule", 110f, 38, 3, 0.05f, new[] { TAgri, TLife }, new[] { "tech_field_ditches" });
            AddCraft("tech_farm_management", 150f, 42, 3, 0.10f, new[] { TAgri, TLife }, new[] { "tech_crop_schedule" });
            AddCraft("tech_grain_stores", 240f, 45, 4, 0.05f, new[] { TAgri, TAdmin }, new[] { CivNodeLibrary.CoreAgronomyMedId, "tech_farm_management" });
            AddCraft("tech_dock_ops", 240f, 45, 3, 0.05f, new[] { TMari, TSettle }, new[] { "tech_port_2" });
            AddCraft("tech_fishery_management", 290f, 48, 4, 0.10f, new[] { TMari, TLife }, new[] { "tech_dock_ops" });
            AddCraft("tech_mine_timbering", 155f, 42, 3, 0.05f, new[] { TMine, TConst }, new[] { CivNodeLibrary.CoreStoneCopperId, "tech_mine" });
            AddCraft("tech_ore_yard", 280f, 48, 4, 0.05f, new[] { TMine, TSmelt }, new[] { CivNodeLibrary.CoreIronForgingId, "tech_mine_timbering" });

            // Metallurgy Craft (3)
            AddCraft("tech_bellows_draft", 195f, 45, 3, 0.15f, new[] { TSmelt, TCraft }, new[] { CivNodeLibrary.CoreBronzeArmsId, "tech_bronze_casting" });
            AddCraft("tech_forge_tempering", 290f, 48, 4, 1.0f, new[] { TSmelt, TCraft }, new[] { CivNodeLibrary.CoreIronForgingId, "tech_iron_casting" });
            AddCraft("tech_fine_polishing", 410f, 52, 5, 1.0f, new[] { TSmelt, TEng }, new[] { CivNodeLibrary.CoreSteelCraftId, "tech_steel_casting", "tech_forge_tempering" });

            // Defense & Military (2)
            AddCraft("tech_drill_manual", 265f, 48, 4, 25.0f, new[] { TMil, TWar }, new[] { CivNodeLibrary.CoreFortWarfareId, "tech_training_yard" });
            AddCraft("tech_garrison_watch", 300f, 48, 4, 2.0f, new[] { TMil, TConst }, new[] { CivNodeLibrary.CoreFortWarfareId, "tech_watchtower" });

            // Archives & Scribing (3)
            AddCraft("tech_book_scribing", 190f, 45, 3, 0.25f, new[] { TKnow, TInh }, new[] { CivNodeLibrary.CoreScriptRitesId, "tech_library" });
            AddCraft("tech_technical_archives", 220f, 45, 3, 0.10f, new[] { TKnow, TInh }, new[] { "tech_library" });
            AddCraft("tech_research_coord", 270f, 48, 4, 0.05f, new[] { TKnow, TAdmin }, new[] { "tech_technical_archives" });

            // Mastery Workshops & Crafts (11)
            AddCraft("tech_spec_master_forge", 520f, 58, 5, 1.0f, new[] { TSmelt, TCraft }, new[] { "dev_spec_adamantine_smelt", "tech_fine_polishing" });
            AddCraft("tech_spec_rune_workshop", 520f, 58, 5, 1.0f, new[] { TCraft, TKnow }, new[] { "dev_spec_mythril_smelt", "tech_library", "tech_steel_casting" });
            AddCraft("tech_spec_edge_inscribe", 580f, 60, 5, 1.0f, new[] { TCraft, TKnow }, new[] { "dev_spec_edge_runes", "tech_spec_rune_workshop" });
            AddCraft("tech_spec_ward_inscribe", 580f, 60, 5, 1.0f, new[] { TCraft, TKnow }, new[] { "dev_spec_ward_runes", "tech_spec_rune_workshop" });
            AddCraft("tech_spec_arcane_workshop", 520f, 58, 5, 1.0f, new[] { TKnow, TCul }, new[] { "dev_spec_arcane_sanctum", "tech_library" });
            AddCraft("tech_spec_mech_workshop", 540f, 58, 5, 1.0f, new[] { TEng, TCraft }, new[] { "dev_spec_heavy_rigging", "tech_technical_archives", "tech_steel_casting" });
            AddCraft("tech_spec_crane_rigging", 590f, 60, 5, 1.0f, new[] { TEng, TConst }, new[] { "dev_spec_heavy_rigging", "tech_spec_mech_workshop", "tech_public_builders" });
            AddCraft("tech_spec_stone_vault", 580f, 60, 5, 0.15f, new[] { TKnow, TInh }, new[] { "dev_spec_immortal_archives", "tech_book_scribing", "tech_research_coord" });
            AddCraft("tech_spec_elite_arsenal", 580f, 60, 5, 10.0f, new[] { TMil, TWar }, new[] { "dev_spec_veteran_corps", "tech_drill_manual" });
            AddCraft("tech_spec_fortress_walls", 580f, 60, 5, 2.0f, new[] { TConst, TMil }, new[] { "dev_spec_tower_expansion", "tech_garrison_watch", "tech_stone_masonry" });
            AddCraft("tech_spec_granary_haven", 560f, 60, 5, 8.0f, new[] { TAgri, THyg }, new[] { "dev_spec_bountiful_realm", "tech_grain_stores", "tech_public_health" });
        }

        private void AddInitial(string id, string[] tags)
            => Add(new CityTechnologyAsset(id, 0f, 0, 1, true, 0f, null, tags, Array.Empty<string>(), isInitialGrant: true));

        private void AddPermit(string id, float cost, int decay, int writeYears, string codex, string[] tags, string[] reqs, Func<City, bool> cond = null)
            => Add(new CityTechnologyAsset(id, cost, decay, writeYears, true, 0f, codex, tags, reqs, cond));

        private void AddCraft(string id, float cost, int decay, int writeYears, float effect, string[] tags, string[] reqs, bool legacyOnly = false)
            => Add(new CityTechnologyAsset(id, cost, decay, writeYears, false, effect, null, tags, reqs) { IsLegacyOnly = legacyOnly });
    }
}
