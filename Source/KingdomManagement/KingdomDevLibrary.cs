using System;
using System.Collections.Generic;
using NewEra2.Civilization;
using NewEra2.Core;
using UnityEngine;

namespace NewEra2.KingdomManagement
{
    public enum KingdomDevTier
    {
        Pioneer = 0,
        Bronze = 1,
        Silver = 2,
        Gold = 3
    }

    [Serializable]
    public sealed class KingdomDevTagAsset : Asset, ILocalizedAsset
    {
        public float cost_weight;
        public string color = "#FFFFFF";

        [NonSerialized]
        private Color? _cachedColor;

        public string getLocaleID() => "ne2_kdev_tag_" + id;

        public Color getColor()
        {
            if (!_cachedColor.HasValue)
                _cachedColor = string.IsNullOrEmpty(color) ? Color.white : Toolbox.makeColor(color);
            return _cachedColor.Value;
        }
    }

    [Serializable]
    public sealed class KingdomDevPathAsset : Asset, ILocalizedAsset
    {
        public KingdomDevPathKind kind = KingdomDevPathKind.Regular;
        public string icon_path;
        public int sort_order;
        public string entry_node_id;

        [NonSerialized]
        public KingdomDevNodeAsset entry_node;

        public string getLocaleID() => "ne2_kdev_path_" + id;
    }

    /// <summary>
    /// Sealed 2.0 Kingdom Development node asset (109 nodes: 79 regular across 12 paths + 30 mastery across 9 paths).
    /// Uses explicit base_cost + DAG prerequisites + Civ core/spec gates + external conditions (no legacy era-tier lock).
    /// </summary>
    [Serializable]
    public sealed class KingdomDevNodeAsset : Asset, IDescriptionAsset
    {
        public const string TypedId = "ne2_kdev";

        public KingdomDevTier tier = KingdomDevTier.Pioneer;
        public KingdomDevAcquisition acquisition = KingdomDevAcquisition.Research;
        public float base_cost = 120f;

        public bool mastery;
        public bool IsSpecialization => mastery || mastery_path != null;

        public string path_id;
        [NonSerialized]
        public KingdomDevPathAsset path;

        public string mastery_path_id;
        [NonSerialized]
        public KingdomDevPathAsset mastery_path;

        public string icon_path;
        [NonSerialized]
        private Sprite _cachedSprite;

        public List<string> tag_ids = new List<string>();
        [NonSerialized]
        public KingdomDevTagAsset[] tags;

        /// <summary>Primary Civilization Tree prerequisite (first entry of required_civ_node_ids, for compatibility).</summary>
        public string required_civ_node_id;

        /// <summary>All Civilization Tree prerequisites (AND semantics; supports multi-core gates such as dev_house_6_plan).</summary>
        public List<string> required_civ_node_ids = new List<string>();

        /// <summary>Direct prerequisite Kingdom Development node IDs (AND semantics).</summary>
        public List<string> requirement_ids = new List<string>();
        [NonSerialized]
        public KingdomDevNodeAsset[] requirements;

        [NonSerialized]
        public KingdomDevNodeAsset alternative;
        public bool alternate_candidate;
        [NonSerialized]
        public KingdomDevNodeAsset introductory_choice;
        [NonSerialized]
        public KingdomDevNodeAsset advanced_result;

        public float pool_weight = 1f;

        [NonSerialized]
        public Func<Kingdom, bool> external_unlock_check;
        [NonSerialized]
        public Action<Kingdom, KingdomDevNodeAsset> action_on_acquire;

        public BaseStats base_stats;

        public float research_speed_bonus;
        public float admin_efficiency_bonus;
        public float loyalty_bonus;
        public bool unlocks_second_research_slot;

        public string getLocaleID() => $"{TypedId}_{id}_name";
        public string getDescriptionID() => $"{TypedId}_{id}_desc";
        public string getDescriptionID2() => $"{TypedId}_{id}_desc_2";

        public Sprite getSprite()
        {
            if (_cachedSprite == null && !string.IsNullOrEmpty(icon_path))
                _cachedSprite = SpriteTextureLoader.getSprite(icon_path);
            return _cachedSprite;
        }

        public bool HasTag(string tagId)
        {
            if (string.IsNullOrEmpty(tagId) || tags == null) return false;
            for (int i = 0; i < tags.Length; i++)
            {
                if (tags[i] != null && tags[i].id == tagId) return true;
            }
            return false;
        }

        public bool IsUnlocked(Kingdom kingdom, HashSet<string> ownedCivNodes, HashSet<string> ownedDevNodes)
        {
            if (ownedDevNodes != null && ownedDevNodes.Contains(id)) return false;
            if (alternative != null && ownedDevNodes != null && ownedDevNodes.Contains(alternative.id)) return false;
            if (introductory_choice != null && ownedDevNodes != null
                && !ownedDevNodes.Contains(introductory_choice.id)
                && (introductory_choice.alternative == null || !ownedDevNodes.Contains(introductory_choice.alternative.id)))
            {
                return false;
            }

            if (requirement_ids != null && requirement_ids.Count > 0
                && (requirements == null || requirements.Length != requirement_ids.Count))
            {
                return false;
            }

            if (required_civ_node_ids != null && required_civ_node_ids.Count > 0)
            {
                if (ownedCivNodes == null) return false;
                for (int i = 0; i < required_civ_node_ids.Count; i++)
                {
                    if (!ownedCivNodes.Contains(required_civ_node_ids[i])) return false;
                }
            }
            else if (!string.IsNullOrEmpty(required_civ_node_id)
                && (ownedCivNodes == null || !ownedCivNodes.Contains(required_civ_node_id)))
            {
                return false;
            }

            if (external_unlock_check != null && !external_unlock_check(kingdom)) return false;

            if (requirements != null)
            {
                for (int i = 0; i < requirements.Length; i++)
                {
                    if (ownedDevNodes == null || !ownedDevNodes.Contains(requirements[i].id)) return false;
                }
            }

            return true;
        }

        public static string GetTierLocaleKey(KingdomDevTier tier)
        {
            switch (tier)
            {
                case KingdomDevTier.Bronze: return "ne2.tier.bronze";
                case KingdomDevTier.Silver: return "ne2.tier.silver";
                case KingdomDevTier.Gold: return "ne2.tier.gold";
                default: return "ne2.tier.pioneer";
            }
        }

        public static string GetTierColorHex(KingdomDevTier tier)
        {
            switch (tier)
            {
                case KingdomDevTier.Bronze: return "#D49B54";
                case KingdomDevTier.Silver: return "#C2CEDE";
                case KingdomDevTier.Gold: return "#F5CE57";
                default: return "#B9C9A8";
            }
        }
    }

    /// <summary>
    /// Tag library aligned with the 17 canonical NodeTagLibrary tags plus legacy compatibility tags.
    /// </summary>
    public sealed class KingdomDevTagLibrary
    {
        public const string Research = "research";
        public const string Ideology = "ideology";
        public const string Knowledge = NodeTagLibrary.Knowledge;
        public const string Inheritance = NodeTagLibrary.Inheritance;
        public const string Smelting = NodeTagLibrary.Smelting;
        public const string Mining = NodeTagLibrary.Mining;
        public const string Craft = NodeTagLibrary.Craft;
        public const string Blueprint = "blueprint";
        public const string Administration = NodeTagLibrary.Administration;
        public const string Diplomacy = NodeTagLibrary.Diplomacy;
        public const string Military = NodeTagLibrary.Military;
        public const string War = NodeTagLibrary.War;
        public const string Lifestyle = NodeTagLibrary.Lifestyle;
        public const string Culture = NodeTagLibrary.Culture;
        public const string Settlement = NodeTagLibrary.Settlement;
        public const string Agriculture = NodeTagLibrary.Agriculture;
        public const string Construction = NodeTagLibrary.Construction;
        public const string Engineering = NodeTagLibrary.Engineering;
        public const string Maritime = NodeTagLibrary.Maritime;
        public const string Hygiene = NodeTagLibrary.Hygiene;

        public readonly List<KingdomDevTagAsset> List = new List<KingdomDevTagAsset>();
        public readonly Dictionary<string, KingdomDevTagAsset> Dict = new Dictionary<string, KingdomDevTagAsset>(StringComparer.Ordinal);

        public void Init()
        {
            List.Clear();
            Dict.Clear();

            Add(Research, 0.20f, "#7EC8E3");
            Add(Ideology, 0.18f, "#C792EA");
            Add(Knowledge, 0.08f, "#4DD0E1");
            Add(Inheritance, 0.16f, "#82AAFF");
            Add(Smelting, 0.15f, "#F78C6C");
            Add(Mining, 0.12f, "#B2A492");
            Add(Craft, 0.12f, "#FFCB6B");
            Add(Blueprint, 0.00f, "#FFD166");
            Add(Administration, 0.16f, "#C3E88D");
            Add(Diplomacy, 0.12f, "#89DDFF");
            Add(Military, 0.10f, "#BC5A5A");
            Add(War, 0.10f, "#F07178");
            Add(Lifestyle, 0.05f, "#A8C69F");
            Add(Culture, 0.05f, "#E6A4B4");
            Add(Settlement, 0.06f, "#A89172");
            Add(Agriculture, 0.05f, "#C8B66B");
            Add(Construction, 0.10f, "#A8A5A0");
            Add(Engineering, 0.14f, "#8FAAB0");
            Add(Maritime, 0.08f, "#63B8D8");
            Add(Hygiene, 0.08f, "#87D3A6");
        }

        public KingdomDevTagAsset Get(string id)
        {
            return !string.IsNullOrEmpty(id) && Dict.TryGetValue(id, out var t) ? t : null;
        }

        private void Add(string id, float costWeight, string color)
        {
            var tag = new KingdomDevTagAsset { id = id, cost_weight = costWeight, color = color };
            List.Add(tag);
            Dict[id] = tag;
        }
    }

    /// <summary>
    /// Sealed 21-path library (12 Regular + 9 Mastery paths). Each path maps to 1 expandable Development Compendium book.
    /// </summary>
    public sealed class KingdomDevPathLibrary
    {
        public readonly List<KingdomDevPathAsset> List = new List<KingdomDevPathAsset>();
        public readonly Dictionary<string, KingdomDevPathAsset> Dict = new Dictionary<string, KingdomDevPathAsset>(StringComparer.Ordinal);

        public void Init()
        {
            List.Clear();
            Dict.Clear();

            // 12 Regular Development Paths
            Add("housing", 0, "ui/Icons/iconResWood");
            Add("civic", 1, "ui/Icons/iconCity");
            Add("agriculture", 2, "ui/Icons/iconResBread");
            Add("fishing", 3, "ui/Icons/iconResFish");
            Add("mining", 4, "ui/Icons/iconResStone");
            Add("metallurgy", 5, "ui/Icons/iconReforge");
            Add("roads", 6, "ui/Icons/iconResStone");
            Add("knowledge", 7, "ui/Icons/iconKnowledge");
            Add("ruling", 8, "ui/Icons/iconCrown");
            Add("military", 9, "ui/Icons/iconWarriors");
            Add("culture", 10, "ui/Icons/iconCulture");
            Add("hygiene", 11, "ui/Icons/iconHealth");

            // 9 Mastery Specialization Paths (is_mastery = true)
            Add("mastery_forge", 20, "ui/Icons/iconAnvil", KingdomDevPathKind.Mastery);
            Add("mastery_enchant", 21, "ui/Icons/iconReforge", KingdomDevPathKind.Mastery);
            Add("mastery_arcane", 22, "ui/Icons/iconKnowledge", KingdomDevPathKind.Mastery);
            Add("mastery_machinery", 23, "ui/Icons/iconReforge", KingdomDevPathKind.Mastery);
            Add("mastery_academy", 24, "ui/Icons/iconBooks", KingdomDevPathKind.Mastery);
            Add("mastery_legion", 25, "ui/Icons/iconWarriors", KingdomDevPathKind.Mastery);
            Add("mastery_bastion", 26, "ui/Icons/iconCity", KingdomDevPathKind.Mastery);
            Add("mastery_hegemony", 27, "ui/Icons/iconCrown", KingdomDevPathKind.Mastery);
            Add("mastery_prosperity", 28, "ui/Icons/iconResBread", KingdomDevPathKind.Mastery);
        }

        public KingdomDevPathAsset Get(string id)
        {
            return !string.IsNullOrEmpty(id) && Dict.TryGetValue(id, out var p) ? p : null;
        }

        private void Add(string id, int order, string icon, KingdomDevPathKind kind = KingdomDevPathKind.Regular, string entryNodeId = null)
        {
            var p = new KingdomDevPathAsset
            {
                id = id,
                sort_order = order,
                icon_path = icon,
                kind = kind,
                entry_node_id = entryNodeId
            };
            List.Add(p);
            Dict[id] = p;
        }
    }

    /// <summary>
    /// Kingdom Development cost formula:
    /// RequiredXp = Round(BaseCost * (1 + Sum(tag.cost_weight)) * Min(1 + 0.01 * OwnedResearchCount, 2.0) * DiscountMult).
    /// </summary>
    public static class KingdomDevCost
    {
        public const float PioneerBase = 100f;
        public const float BronzeBase = 240f;
        public const float SilverBase = 480f;
        public const float GoldBase = 860f;
        public const float CountPenaltyPerNode = 0.01f;
        public const float CountPenaltyCap = 2.0f;

        public static float GetTierBase(KingdomDevTier tier)
        {
            switch (tier)
            {
                case KingdomDevTier.Bronze: return BronzeBase;
                case KingdomDevTier.Silver: return SilverBase;
                case KingdomDevTier.Gold: return GoldBase;
                default: return PioneerBase;
            }
        }

        public static float GetTagMultiplier(KingdomDevNodeAsset node)
        {
            float mult = 1f;
            if (node?.tags == null) return mult;
            for (int i = 0; i < node.tags.Length; i++)
            {
                if (node.tags[i] != null) mult += node.tags[i].cost_weight;
            }
            return mult;
        }

        public static float Compute(KingdomDevNodeAsset node, int ownedCount, float discountMult = 1f)
        {
            if (node == null) return 0f;
            float baseCost = node.base_cost > 0f ? node.base_cost : GetTierBase(node.tier);
            float countMult = Mathf.Min(1f + CountPenaltyPerNode * Mathf.Max(0, ownedCount), CountPenaltyCap);
            float mult = discountMult > 0f ? discountMult : 1f;
            return Mathf.Max(1f, Mathf.Round(baseCost * GetTagMultiplier(node) * countMult * mult));
        }
    }

    /// <summary>
    /// Sealed 109-node Kingdom Development library (79 regular + 30 mastery).
    /// </summary>
    public sealed class KingdomDevLibrary
    {
        public readonly KingdomDevTagLibrary Tags = new KingdomDevTagLibrary();
        public readonly KingdomDevPathLibrary Paths = new KingdomDevPathLibrary();
        public readonly List<KingdomDevNodeAsset> List = new List<KingdomDevNodeAsset>(112);
        public readonly Dictionary<string, KingdomDevNodeAsset> Dict = new Dictionary<string, KingdomDevNodeAsset>(112, StringComparer.Ordinal);
        public int RegularResearchableCount { get; private set; }

        public static bool HasNativeRoads(Kingdom kingdom)
            => kingdom?.culture != null && !kingdom.culture.isRekt() && kingdom.culture.hasTrait("roads");

        public void Init()
        {
            Tags.Init();
            Paths.Init();
            List.Clear();
            Dict.Clear();

            string TAgri = KingdomDevTagLibrary.Agriculture;
            string TMari = KingdomDevTagLibrary.Maritime;
            string TMine = KingdomDevTagLibrary.Mining;
            string TSmelt = KingdomDevTagLibrary.Smelting;
            string TCraft = KingdomDevTagLibrary.Craft;
            string TConst = KingdomDevTagLibrary.Construction;
            string TEng = KingdomDevTagLibrary.Engineering;
            string TSettle = KingdomDevTagLibrary.Settlement;
            string THyg = KingdomDevTagLibrary.Hygiene;
            string TKnow = KingdomDevTagLibrary.Knowledge;
            string TInh = KingdomDevTagLibrary.Inheritance;
            string TCul = KingdomDevTagLibrary.Culture;
            string TAdmin = KingdomDevTagLibrary.Administration;
            string TDip = KingdomDevTagLibrary.Diplomacy;
            string TMil = KingdomDevTagLibrary.Military;
            string TWar = KingdomDevTagLibrary.War;
            string TLife = KingdomDevTagLibrary.Lifestyle;
            string TBp = KingdomDevTagLibrary.Blueprint;

            // =========================================================================
            // 1. Housing Path (8 nodes: 1 initial + 7 research)
            // =========================================================================
            AddInitial("dev_tent_plan", "housing", "ui/Icons/iconResWood", new[] { TConst, TSettle, TBp });
            AddNode("dev_house_1_plan", 110f, "housing", new[] { CivNodeLibrary.CoreTimberHearthId },
                new[] { "dev_tent_plan" }, "ui/Icons/iconResWood", new[] { TConst, TSettle, TBp });
            AddNode("dev_house_2_plan", 160f, "housing", new[] { CivNodeLibrary.CoreFarmingWaterId },
                new[] { "dev_house_1_plan", "dev_hall_1_plan" }, "ui/Icons/iconResWood", new[] { TConst, TSettle, TBp });
            AddNode("dev_house_3_plan", 320f, "housing", new[] { CivNodeLibrary.CoreWalledPolisId },
                new[] { "dev_house_2_plan", "dev_hall_2_plan" }, "ui/Icons/iconResStone", new[] { TConst, TSettle, TBp });
            AddNode("dev_house_4_plan", 380f, "housing", new[] { CivNodeLibrary.CoreWalledPolisId },
                new[] { "dev_house_3_plan" }, "ui/Icons/iconResStone", new[] { TConst, TSettle, TBp });
            AddNode("dev_dense_quarters", 360f, "housing", new[] { CivNodeLibrary.CoreWalledPolisId },
                new[] { "dev_house_3_plan" }, "ui/Icons/iconCity", new[] { TSettle, TConst, TAdmin });
            AddNode("dev_house_5_plan", 580f, "housing", new[] { CivNodeLibrary.CoreImperiumId },
                new[] { "dev_house_4_plan", "dev_hall_3_plan" }, "ui/Icons/iconCity", new[] { TConst, TSettle, TBp });
            AddNode("dev_house_6_plan", 680f, "housing", new[] { CivNodeLibrary.CoreImperiumId, CivNodeLibrary.CoreSteelCraftId },
                new[] { "dev_house_5_plan" }, "ui/Icons/iconCity", new[] { TConst, TEng, TBp });

            // =========================================================================
            // 2. Civic Path (8 nodes: 1 initial + 7 research)
            // =========================================================================
            AddInitial("dev_camp_well_plan", "civic", "ui/Icons/iconFire", new[] { TSettle, THyg, TBp });
            AddNode("dev_hall_1_plan", 120f, "civic", new[] { CivNodeLibrary.CoreTimberHearthId },
                new[] { "dev_house_1_plan" }, "ui/Icons/iconCity", new[] { TSettle, TAdmin, TBp });
            AddNode("dev_statue_plan", 220f, "civic", new[] { CivNodeLibrary.CoreScriptRitesId },
                new[] { "dev_quarrying", "dev_hall_1_plan" }, "ui/Icons/iconCulture", new[] { TCul, TConst, TBp });
            AddNode("dev_hall_2_plan", 340f, "civic", new[] { CivNodeLibrary.CoreWalledPolisId },
                new[] { "dev_hall_1_plan", "dev_house_2_plan" }, "ui/Icons/iconCity", new[] { TSettle, TAdmin, TBp });
            AddNode("dev_market_plan", 350f, "civic", new[] { CivNodeLibrary.CoreWalledPolisId },
                new[] { "dev_hall_2_plan" }, "ui/Icons/iconResGold", new[] { TSettle, TLife, TBp });
            AddNode("dev_temple_plan", 360f, "civic", new[] { CivNodeLibrary.CoreWalledPolisId },
                new[] { "dev_hall_2_plan", "dev_statue_plan" }, "ui/Icons/iconCulture", new[] { TCul, TSettle, TBp });
            AddNode("dev_public_works", 420f, "civic", new[] { CivNodeLibrary.CoreBureaucracyId },
                new[] { "dev_hall_2_plan" }, "ui/Icons/citizen_jobs/iconCitizenJobBuilder", new[] { TConst, TEng, TAdmin });
            AddNode("dev_hall_3_plan", 620f, "civic", new[] { CivNodeLibrary.CoreImperiumId },
                new[] { "dev_hall_2_plan", "dev_house_4_plan", "dev_statue_plan", "dev_barracks_plan" },
                "ui/Icons/iconCrown", new[] { TSettle, TAdmin, TBp });

            // =========================================================================
            // 3. Agriculture Path (5 nodes: 1 initial + 4 research)
            // =========================================================================
            AddInitial("dev_farmland_plan", "agriculture", "ui/Icons/iconResBread", new[] { TAgri, TLife, TBp });
            AddNode("dev_seed_selection", 130f, "agriculture", new[] { CivNodeLibrary.CoreFarmingWaterId },
                new[] { "dev_farmland_plan" }, "ui/Icons/iconResWheat", new[] { TAgri, TLife });
            AddNode("dev_grain_tallies", 340f, "agriculture", new[] { CivNodeLibrary.CoreAgronomyMedId },
                new[] { "dev_seed_selection" }, "ui/Icons/iconResBread", new[] { TAgri, TAdmin },
                stats: MakeStats(("stewardship", 1f)));
            AddNode("dev_windmill_2_plan", 360f, "agriculture", new[] { CivNodeLibrary.CoreAgronomyMedId },
                new[] { "dev_seed_selection" }, "ui/Icons/iconResWheat", new[] { TAgri, TEng, TBp });
            AddNode("dev_ever_normal_granary", 440f, "agriculture", new[] { CivNodeLibrary.CoreBureaucracyId },
                new[] { "dev_grain_tallies" }, "ui/Icons/iconResBread", new[] { TAgri, TAdmin, TLife });

            // =========================================================================
            // 4. Fishing Path (5 nodes: 1 initial + 4 research)
            // =========================================================================
            AddInitial("dev_fishing_craft", "fishing", "ui/Icons/iconResFish", new[] { TMari, TLife });
            AddNode("dev_port_1_plan", 140f, "fishing", new[] { CivNodeLibrary.CoreCoastalCraftId },
                new[] { "dev_fishing_craft" }, "ui/Icons/iconBoat", new[] { TMari, TConst, TBp });
            AddNode("dev_fishing_nets", 160f, "fishing", new[] { CivNodeLibrary.CoreCoastalCraftId },
                new[] { "dev_port_1_plan" }, "ui/Icons/iconResFish", new[] { TMari, TCraft });
            AddNode("dev_harbor_charter", 340f, "fishing", new[] { CivNodeLibrary.CoreOceanTradeId },
                new[] { "dev_port_1_plan" }, "ui/Icons/iconBoat", new[] { TMari, TSettle, TEng });
            AddNode("dev_port_2_plan", 390f, "fishing", new[] { CivNodeLibrary.CoreOceanTradeId },
                new[] { "dev_harbor_charter", "dev_quarrying" }, "ui/Icons/iconBoat", new[] { TMari, TEng, TBp });

            // =========================================================================
            // 5. Mining Path (8 nodes: 8 research)
            // =========================================================================
            AddNode("dev_quarrying", 115f, "mining", new[] { CivNodeLibrary.CoreStoneCopperId },
                null, "ui/Icons/iconResStone", new[] { TMine, TConst });
            AddNode("dev_mine_plan", 140f, "mining", new[] { CivNodeLibrary.CoreStoneCopperId },
                new[] { "dev_quarrying", "dev_hall_1_plan" }, "ui/Icons/iconResStone", new[] { TMine, TConst, TBp });
            AddNode("dev_copper_picks", 155f, "mining", new[] { CivNodeLibrary.CoreStoneCopperId },
                new[] { "dev_mine_plan" }, "ui/Icons/iconResCommonMetals", new[] { TMine, TCraft });
            AddNode("dev_bronze_picks", 220f, "mining", new[] { CivNodeLibrary.CoreBronzeArmsId },
                new[] { "dev_copper_picks" }, "ui/Icons/iconResCommonMetals", new[] { TMine, TSmelt });
            AddNode("dev_iron_survey", 360f, "mining", new[] { CivNodeLibrary.CoreIronForgingId },
                new[] { "dev_bronze_picks" }, "ui/Icons/iconResCommonMetals", new[] { TMine, TEng });
            AddNode("dev_ore_grading", 390f, "mining", new[] { CivNodeLibrary.CoreIronForgingId },
                new[] { "dev_iron_survey" }, "ui/Icons/iconResCommonMetals", new[] { TMine, TSmelt });
            AddNode("dev_iron_picks", 380f, "mining", new[] { CivNodeLibrary.CoreIronForgingId },
                new[] { "dev_bronze_picks" }, "ui/Icons/iconResCommonMetals", new[] { TMine, TSmelt });
            AddNode("dev_steel_picks", 560f, "mining", new[] { CivNodeLibrary.CoreSteelCraftId },
                new[] { "dev_iron_picks" }, "ui/Icons/iconResCommonMetals", new[] { TMine, TSmelt, TEng });

            // =========================================================================
            // 6. Metallurgy Path (12 nodes: 2 initial + 10 research)
            // =========================================================================
            AddInitial("dev_wood_wpn_plan", "metallurgy", "ui/Icons/iconResWood", new[] { TCraft, TBp });
            AddInitial("dev_hide_bone_plan", "metallurgy", "ui/Icons/iconResLeather", new[] { TCraft, TBp });
            AddNode("dev_stone_wpn_plan", 115f, "metallurgy", new[] { CivNodeLibrary.CoreStoneCopperId },
                new[] { "dev_wood_wpn_plan" }, "ui/Icons/iconResStone", new[] { TCraft, TMine, TBp });
            AddNode("dev_copper_smelt_craft", 145f, "metallurgy", new[] { CivNodeLibrary.CoreStoneCopperId },
                new[] { "dev_mine_plan" }, "ui/Icons/iconResCommonMetals", new[] { TSmelt, TCraft });
            AddNode("dev_copper_arms_plan", 165f, "metallurgy", new[] { CivNodeLibrary.CoreStoneCopperId },
                new[] { "dev_copper_smelt_craft", "dev_stone_wpn_plan", "dev_hide_bone_plan" },
                "ui/Icons/iconReforge", new[] { TSmelt, TMil, TBp });
            AddNode("dev_bronze_smelt_craft", 225f, "metallurgy", new[] { CivNodeLibrary.CoreBronzeArmsId },
                new[] { "dev_copper_smelt_craft" }, "ui/Icons/iconReforge", new[] { TSmelt, TCraft });
            AddNode("dev_bronze_arms_plan", 250f, "metallurgy", new[] { CivNodeLibrary.CoreBronzeArmsId },
                new[] { "dev_bronze_smelt_craft", "dev_copper_arms_plan" },
                "ui/Icons/iconReforge", new[] { TSmelt, TMil, TBp });
            AddNode("dev_silver_plan", 360f, "metallurgy", new[] { CivNodeLibrary.CoreIronForgingId },
                new[] { "dev_bronze_smelt_craft" }, "ui/Icons/iconResSilver", new[] { TSmelt, TCraft, TBp });
            AddNode("dev_iron_smelt_craft", 380f, "metallurgy", new[] { CivNodeLibrary.CoreIronForgingId },
                new[] { "dev_bronze_smelt_craft" }, "ui/Icons/iconAnvil", new[] { TSmelt, TCraft });
            AddNode("dev_iron_arms_plan", 410f, "metallurgy", new[] { CivNodeLibrary.CoreIronForgingId },
                new[] { "dev_iron_smelt_craft", "dev_bronze_arms_plan" },
                "ui/Icons/iconAnvil", new[] { TSmelt, TMil, TBp });
            AddNode("dev_steel_smelt_craft", 560f, "metallurgy", new[] { CivNodeLibrary.CoreSteelCraftId },
                new[] { "dev_iron_smelt_craft" }, "ui/Icons/iconAnvil", new[] { TSmelt, TEng });
            AddNode("dev_steel_arms_plan", 610f, "metallurgy", new[] { CivNodeLibrary.CoreSteelCraftId },
                new[] { "dev_steel_smelt_craft", "dev_iron_arms_plan" },
                "ui/Icons/iconAnvil", new[] { TSmelt, TMil, TBp });

            // =========================================================================
            // 7. Roads Path (4 nodes: 1 conditional + 3 research, gated by native_roads)
            // =========================================================================
            AddCondition("dev_road_build", "roads", "ui/Icons/iconResStone", new[] { TConst, TSettle }, HasNativeRoads);
            AddNode("dev_road_1", 130f, "roads", new[] { CivNodeLibrary.CoreTimberHearthId },
                new[] { "dev_road_build" }, "ui/Icons/iconResStone", new[] { TConst, TSettle },
                externalCheck: HasNativeRoads);
            AddNode("dev_road_2", 330f, "roads", new[] { CivNodeLibrary.CoreWalledPolisId },
                new[] { "dev_road_1" }, "ui/Icons/iconResStone", new[] { TConst, TEng },
                externalCheck: HasNativeRoads);
            AddNode("dev_road_3", 580f, "roads", new[] { CivNodeLibrary.CoreImperiumId },
                new[] { "dev_road_2" }, "ui/Icons/iconResStone", new[] { TConst, TEng, TAdmin },
                externalCheck: HasNativeRoads);

            // =========================================================================
            // 8. Knowledge Path (8 nodes: 8 research)
            // =========================================================================
            AddNode("dev_writing_lib_plan", 200f, "knowledge", new[] { CivNodeLibrary.CoreScriptRitesId },
                new[] { "dev_hall_1_plan" }, "ui/Icons/iconBooks", new[] { TKnow, TInh, TBp }, resBonus: 0.05f);
            AddNode("dev_scholarship", 330f, "knowledge", new[] { CivNodeLibrary.CoreScholarshipId },
                new[] { "dev_writing_lib_plan" }, "ui/Icons/iconKnowledge", new[] { TKnow, TInh }, resBonus: 0.06f);
            AddNode("dev_attentive_read", 340f, "knowledge", new[] { CivNodeLibrary.CoreScholarshipId },
                new[] { "dev_writing_lib_plan" }, "ui/Icons/iconBooks", new[] { TKnow, TCul });
            AddNode("dev_chronicles", 380f, "knowledge", new[] { CivNodeLibrary.CoreScholarshipId },
                new[] { "dev_scholarship" }, "ui/Icons/iconBooks", new[] { TKnow, TInh });
            AddNode("dev_academy_system", 410f, "knowledge", new[] { CivNodeLibrary.CoreScholarshipId },
                new[] { "dev_scholarship" }, "ui/Icons/iconKnowledge", new[] { TKnow, TInh, TAdmin },
                resBonus: 0.08f, secondSlot: true, stats: MakeStats(("intelligence", 1f)));
            AddNode("dev_reading_lovers", 560f, "knowledge", new[] { CivNodeLibrary.CoreGrandCanonId },
                new[] { "dev_attentive_read" }, "ui/Icons/iconBooks", new[] { TKnow, TCul, TLife });
            AddNode("dev_fast_learners", 600f, "knowledge", new[] { CivNodeLibrary.CoreGrandCanonId },
                new[] { "dev_academy_system" }, "ui/Icons/iconKnowledge", new[] { TKnow, TInh }, resBonus: 0.10f);
            AddNode("dev_compendiums", 620f, "knowledge", new[] { CivNodeLibrary.CoreGrandCanonId },
                new[] { "dev_chronicles" }, "ui/Icons/iconBooks", new[] { TKnow, TInh });

            // =========================================================================
            // 9. Ruling Path (7 nodes: 7 research)
            // =========================================================================
            AddNode("dev_chieftain_rule", 110f, "ruling", new[] { CivNodeLibrary.CoreTimberHearthId },
                null, "ui/Icons/iconCrown", new[] { TAdmin, TSettle }, effBonus: 0.05f);
            AddNode("dev_tax_census", 210f, "ruling", new[] { CivNodeLibrary.CoreScriptRitesId },
                new[] { "dev_chieftain_rule" }, "ui/Icons/iconResGold", new[] { TAdmin, TSettle });
            AddNode("dev_royal_genealogy", 215f, "ruling", new[] { CivNodeLibrary.CoreScriptRitesId },
                new[] { "dev_chieftain_rule" }, "ui/Icons/iconClan", new[] { TAdmin, TInh, TCul });
            AddNode("dev_civil_office", 380f, "ruling", new[] { CivNodeLibrary.CoreBureaucracyId },
                new[] { "dev_tax_census" }, "ui/Icons/iconCrown", new[] { TAdmin, TSettle }, effBonus: 0.10f);
            AddNode("dev_legal_code", 430f, "ruling", new[] { CivNodeLibrary.CoreBureaucracyId },
                new[] { "dev_royal_genealogy", "dev_civil_office" }, "ui/Icons/iconCrown", new[] { TAdmin, TCul },
                loyaltyBonus: 3f);
            AddNode("dev_diplomacy_envoy", 410f, "ruling", new[] { CivNodeLibrary.CoreBureaucracyId },
                new[] { "dev_civil_office" }, "ui/Icons/iconDiplomacy", new[] { TDip, TAdmin },
                stats: MakeStats(("diplomacy", 1f)));
            AddNode("dev_royal_chancery", 640f, "ruling", new[] { CivNodeLibrary.CoreImperiumId },
                new[] { "dev_legal_code" }, "ui/Icons/iconCrown", new[] { TAdmin, TInh }, effBonus: 0.12f);

            // =========================================================================
            // 10. Military Path (8 nodes: 8 research)
            // =========================================================================
            AddNode("dev_barracks_plan", 220f, "military", new[] { CivNodeLibrary.CoreBronzeArmsId },
                new[] { "dev_hall_1_plan" }, "ui/Icons/iconWarriors", new[] { TMil, TConst, TBp });
            AddNode("dev_muster_roll", 240f, "military", new[] { CivNodeLibrary.CoreBronzeArmsId },
                new[] { "dev_barracks_plan" }, "ui/Icons/iconWarriors", new[] { TMil, TAdmin });
            AddNode("dev_fitness", 235f, "military", new[] { CivNodeLibrary.CoreBronzeArmsId },
                new[] { "dev_barracks_plan" }, "ui/Icons/iconHealth", new[] { TMil, TLife },
                stats: MakeStats(("health", 10f)));
            AddNode("dev_training_plan", 370f, "military", new[] { CivNodeLibrary.CoreFortWarfareId },
                new[] { "dev_barracks_plan", "dev_hall_2_plan" }, "ui/Icons/iconWarriors", new[] { TMil, TConst, TBp });
            AddNode("dev_annual_drill", 400f, "military", new[] { CivNodeLibrary.CoreFortWarfareId },
                new[] { "dev_fitness" }, "ui/Icons/iconWarriors", new[] { TMil, TWar });
            AddNode("dev_watchtower_plan", 410f, "military", new[] { CivNodeLibrary.CoreFortWarfareId },
                new[] { "dev_training_plan" }, "ui/Icons/iconCity", new[] { TMil, TConst, TBp });
            AddNode("dev_officer_corps", 440f, "military", new[] { CivNodeLibrary.CoreFortWarfareId },
                new[] { "dev_annual_drill" }, "ui/Icons/iconWarriors", new[] { TMil, TWar },
                stats: MakeStats(("armor", 1f), ("warfare", 1f)));
            AddNode("dev_training_pot", 640f, "military", new[] { CivNodeLibrary.CoreImperiumId },
                new[] { "dev_officer_corps" }, "ui/Icons/iconWarriors", new[] { TMil, TWar });

            // =========================================================================
            // 11. Culture Path (3 nodes: 3 research)
            // =========================================================================
            AddNode("dev_clan_totem", 115f, "culture", new[] { CivNodeLibrary.CoreTimberHearthId },
                null, "ui/Icons/iconClan", new[] { TCul, TSettle }, loyaltyBonus: 2f);
            AddNode("dev_expertise_talk", 220f, "culture", new[] { CivNodeLibrary.CoreScriptRitesId },
                new[] { "dev_clan_totem" }, "ui/Icons/iconCulture", new[] { TCul, TKnow });
            AddNode("dev_true_roots", 600f, "culture", new[] { CivNodeLibrary.CoreImperiumId },
                new[] { "dev_expertise_talk" }, "ui/Icons/iconCulture", new[] { TCul, TInh });

            // =========================================================================
            // 12. Hygiene Path (3 nodes: 3 research)
            // =========================================================================
            AddNode("dev_clean_drinking", 145f, "hygiene", new[] { CivNodeLibrary.CoreFarmingWaterId },
                new[] { "dev_camp_well_plan" }, "ui/Icons/iconHealth", new[] { THyg, TLife },
                stats: MakeStats(("lifespan", 3f)));
            AddNode("dev_public_hygiene", 350f, "hygiene", new[] { CivNodeLibrary.CoreAgronomyMedId },
                new[] { "dev_clean_drinking" }, "ui/Icons/iconHealth", new[] { THyg, TSettle },
                stats: MakeStats(("lifespan", 3f)));
            AddNode("dev_herbal_care", 390f, "hygiene", new[] { CivNodeLibrary.CoreAgronomyMedId },
                new[] { "dev_public_hygiene" }, "ui/Icons/iconHealth", new[] { THyg, TKnow });

            // =========================================================================
            // 13. Mastery: Forge (4 nodes)
            // =========================================================================
            AddMastery("dev_spec_weaponsmith", 920f, "mastery_forge", CivNodeLibrary.SpecDivineForgeId,
                new[] { "dev_steel_arms_plan" }, "ui/Icons/iconAnvil", new[] { TSmelt, TCraft, TMil });
            AddMastery("dev_spec_armorsmith", 920f, "mastery_forge", CivNodeLibrary.SpecDivineForgeId,
                new[] { "dev_steel_arms_plan" }, "ui/Icons/iconAnvil", new[] { TSmelt, TCraft, TMil });
            AddMastery("dev_spec_adamantine_smelt", 980f, "mastery_forge", CivNodeLibrary.SpecDivineForgeId,
                new[] { "dev_steel_smelt_craft", "dev_steel_picks" }, "ui/Icons/iconResAdamantine", new[] { TSmelt, TMine });
            AddMastery("dev_spec_adamantine_arms_plan", 1180f, "mastery_forge", CivNodeLibrary.SpecDivineForgeId,
                new[] { "dev_spec_adamantine_smelt", "dev_spec_weaponsmith", "dev_spec_armorsmith" },
                "ui/Icons/iconResAdamantine", new[] { TSmelt, TCraft, TBp });

            // =========================================================================
            // 14. Mastery: Enchant (4 nodes)
            // =========================================================================
            AddMastery("dev_spec_mythril_smelt", 940f, "mastery_enchant", CivNodeLibrary.SpecRunicEnchantId,
                new[] { "dev_silver_plan", "dev_steel_smelt_craft" }, "ui/Icons/iconResMythril", new[] { TSmelt, TCraft, TKnow });
            AddMastery("dev_spec_mythril_arms_plan", 1140f, "mastery_enchant", CivNodeLibrary.SpecRunicEnchantId,
                new[] { "dev_spec_mythril_smelt", "dev_steel_arms_plan" }, "ui/Icons/iconResMythril", new[] { TSmelt, TCraft, TBp });
            AddMastery("dev_spec_edge_runes", 1040f, "mastery_enchant", CivNodeLibrary.SpecRunicEnchantId,
                new[] { "dev_spec_mythril_smelt" }, "ui/Icons/iconReforge", new[] { TCraft, TKnow });
            AddMastery("dev_spec_ward_runes", 1040f, "mastery_enchant", CivNodeLibrary.SpecRunicEnchantId,
                new[] { "dev_spec_mythril_smelt" }, "ui/Icons/iconReforge", new[] { TCraft, TKnow });

            // =========================================================================
            // 15. Mastery: Arcane (8 nodes)
            // =========================================================================
            AddMastery("dev_spec_arcane_sanctum", 900f, "mastery_arcane", CivNodeLibrary.SpecArcaneStavesId,
                new[] { "dev_academy_system" }, "ui/Icons/iconKnowledge", new[] { TKnow, TCul, TInh });
            AddMastery("dev_spec_druid_staff_plan", 1080f, "mastery_arcane", CivNodeLibrary.SpecArcaneStavesId,
                new[] { "dev_spec_arcane_sanctum", "dev_herbal_care" }, "ui/Icons/iconKnowledge", new[] { TKnow, THyg, TBp });
            AddMastery("dev_spec_doctor_staff_plan", 1080f, "mastery_arcane", CivNodeLibrary.SpecArcaneStavesId,
                new[] { "dev_spec_arcane_sanctum", "dev_herbal_care" }, "ui/Icons/iconHealth", new[] { TKnow, THyg, TBp });
            AddMastery("dev_spec_white_staff_plan", 1080f, "mastery_arcane", CivNodeLibrary.SpecArcaneStavesId,
                new[] { "dev_spec_arcane_sanctum", "dev_temple_plan" }, "ui/Icons/iconCulture", new[] { TKnow, TCul, TBp });
            AddMastery("dev_spec_evil_staff_plan", 1080f, "mastery_arcane", CivNodeLibrary.SpecArcaneStavesId,
                new[] { "dev_spec_arcane_sanctum", "dev_temple_plan" }, "ui/Icons/iconCulture", new[] { TKnow, TCul, TBp });
            AddMastery("dev_spec_necro_staff_plan", 1080f, "mastery_arcane", CivNodeLibrary.SpecArcaneStavesId,
                new[] { "dev_spec_arcane_sanctum", "dev_chronicles" }, "ui/Icons/iconBooks", new[] { TKnow, TInh, TBp });
            AddMastery("dev_spec_flame_weapon_plan", 1120f, "mastery_arcane", CivNodeLibrary.SpecArcaneStavesId,
                new[] { "dev_spec_arcane_sanctum", "dev_steel_arms_plan" }, "ui/Icons/iconFire", new[] { TKnow, TCraft, TBp });
            AddMastery("dev_spec_ice_weapon_plan", 1120f, "mastery_arcane", CivNodeLibrary.SpecArcaneStavesId,
                new[] { "dev_spec_arcane_sanctum", "dev_steel_arms_plan" }, "ui/Icons/iconReforge", new[] { TKnow, TCraft, TBp });

            // =========================================================================
            // 16. Mastery: Machinery (3 nodes)
            // =========================================================================
            AddMastery("dev_spec_heavy_rigging", 960f, "mastery_machinery", CivNodeLibrary.SpecWondrousMechId,
                new[] { "dev_public_works", "dev_windmill_2_plan" }, "ui/Icons/iconReforge", new[] { TEng, TConst, TCraft });
            AddMastery("dev_spec_shotgun_plan", 1180f, "mastery_machinery", CivNodeLibrary.SpecWondrousMechId,
                new[] { "dev_spec_heavy_rigging", "dev_steel_arms_plan" }, "ui/Icons/iconWarriors", new[] { TEng, TCraft, TBp });
            AddMastery("dev_spec_blaster_plan", 1350f, "mastery_machinery", CivNodeLibrary.SpecWondrousMechId,
                new[] { "dev_spec_shotgun_plan", "dev_academy_system" }, "ui/Icons/iconKnowledge", new[] { TEng, TKnow, TBp });

            // =========================================================================
            // 17. Mastery: Academy (3 nodes)
            // =========================================================================
            AddMastery("dev_spec_ancestors_know", 940f, "mastery_academy", CivNodeLibrary.SpecLineageCanonId,
                new[] { "dev_fast_learners" }, "ui/Icons/iconClan", new[] { TKnow, TInh });
            AddMastery("dev_spec_grand_lectures", 1020f, "mastery_academy", CivNodeLibrary.SpecLineageCanonId,
                new[] { "dev_compendiums", "dev_reading_lovers" }, "ui/Icons/iconBooks", new[] { TKnow, TCul, TInh });
            AddMastery("dev_spec_immortal_archives", 1160f, "mastery_academy", CivNodeLibrary.SpecLineageCanonId,
                new[] { "dev_spec_grand_lectures" }, "ui/Icons/iconBooks", new[] { TKnow, TInh });

            // =========================================================================
            // 18. Mastery: Legion (2 nodes)
            // =========================================================================
            AddMastery("dev_spec_veteran_corps", 980f, "mastery_legion", CivNodeLibrary.SpecIronLegionId,
                new[] { "dev_training_pot" }, "ui/Icons/iconWarriors", new[] { TMil, TWar },
                stats: MakeStats(("damage", 2f), ("armor", 1f), ("critical_chance", 0.05f)));
            AddMastery("dev_spec_martial_fervor", 1140f, "mastery_legion", CivNodeLibrary.SpecIronLegionId,
                new[] { "dev_spec_veteran_corps" }, "ui/Icons/citizen_jobs/iconCitizenJobAttacker", new[] { TMil, TWar },
                stats: MakeStats(("warfare", 3f), ("diplomacy", -1f)));

            // =========================================================================
            // 19. Mastery: Bastion (2 nodes)
            // =========================================================================
            AddMastery("dev_spec_tower_expansion", 940f, "mastery_bastion", CivNodeLibrary.SpecBastionGuardId,
                new[] { "dev_watchtower_plan", "dev_hall_3_plan" }, "ui/Icons/iconCity", new[] { TConst, TMil, TSettle });
            AddMastery("dev_spec_frontier_wards", 1100f, "mastery_bastion", CivNodeLibrary.SpecBastionGuardId,
                new[] { "dev_spec_tower_expansion", "dev_royal_chancery" }, "ui/Icons/iconCrown", new[] { TConst, TMil, TSettle });

            // =========================================================================
            // 20. Mastery: Hegemony (2 nodes)
            // =========================================================================
            AddMastery("dev_spec_join_or_die", 1020f, "mastery_hegemony", CivNodeLibrary.SpecHegemonyId,
                new[] { "dev_true_roots", "dev_royal_chancery" }, "ui/Icons/iconWarriors", new[] { TAdmin, TWar, TDip });
            AddMastery("dev_spec_grand_dominion", 1140f, "mastery_hegemony", CivNodeLibrary.SpecHegemonyId,
                new[] { "dev_diplomacy_envoy", "dev_royal_chancery" }, "ui/Icons/iconCrown", new[] { TAdmin, TDip },
                loyaltyBonus: 5f);

            // =========================================================================
            // 21. Mastery: Prosperity (2 nodes)
            // =========================================================================
            AddMastery("dev_spec_kin_nurseries", 940f, "mastery_prosperity", CivNodeLibrary.SpecProsperityId,
                new[] { "dev_herbal_care", "dev_ever_normal_granary" }, "ui/Icons/iconPopulation", new[] { TLife, THyg, TSettle },
                stats: MakeStats(("offspring", 1f)));
            AddMastery("dev_spec_bountiful_realm", 1080f, "mastery_prosperity", CivNodeLibrary.SpecProsperityId,
                new[] { "dev_ever_normal_granary" }, "ui/Icons/iconResBread", new[] { TAgri, TMari, TLife });

            LinkAssets();
        }

        public KingdomDevNodeAsset Get(string id)
        {
            return !string.IsNullOrEmpty(id) && Dict.TryGetValue(id, out var a) ? a : null;
        }

        private void LinkAssets()
        {
            foreach (var node in List)
            {
                if (!string.IsNullOrEmpty(node.path_id))
                    node.path = Paths.Get(node.path_id);
                if (!string.IsNullOrEmpty(node.mastery_path_id))
                    node.mastery_path = Paths.Get(node.mastery_path_id);

                if (node.path == null)
                    throw new InvalidOperationException($"KingdomDevNode '{node.id}' references unknown path '{node.path_id}'.");

                if (node.tag_ids != null && node.tag_ids.Count > 0)
                {
                    var resolvedTags = new List<KingdomDevTagAsset>(node.tag_ids.Count);
                    for (int i = 0; i < node.tag_ids.Count; i++)
                    {
                        var tag = Tags.Get(node.tag_ids[i]);
                        if (tag == null)
                            throw new InvalidOperationException($"KingdomDevNode '{node.id}' references unknown tag '{node.tag_ids[i]}'.");
                        resolvedTags.Add(tag);
                    }
                    node.tags = resolvedTags.ToArray();
                }
                else
                {
                    node.tags = Array.Empty<KingdomDevTagAsset>();
                }

                if (node.requirement_ids != null && node.requirement_ids.Count > 0)
                {
                    var resolvedReqs = new List<KingdomDevNodeAsset>(node.requirement_ids.Count);
                    for (int i = 0; i < node.requirement_ids.Count; i++)
                    {
                        string reqId = node.requirement_ids[i];
                        if (reqId == node.id)
                            throw new InvalidOperationException($"KingdomDevNode '{node.id}' cannot require itself.");
                        var req = Get(reqId);
                        if (req == null)
                            throw new InvalidOperationException($"KingdomDevNode '{node.id}' references unknown prerequisite '{reqId}'.");
                        resolvedReqs.Add(req);
                    }
                    node.requirements = resolvedReqs.ToArray();
                }
                else
                {
                    node.requirements = Array.Empty<KingdomDevNodeAsset>();
                }
            }

            foreach (var path in Paths.List)
            {
                if (!string.IsNullOrEmpty(path.entry_node_id))
                    path.entry_node = Get(path.entry_node_id);
            }

            VerifyAcyclic();

            int regularCount = 0;
            for (int i = 0; i < List.Count; i++)
            {
                var dn = List[i];
                if (dn != null && !dn.IsSpecialization && dn.acquisition == KingdomDevAcquisition.Research)
                    regularCount++;
            }
            RegularResearchableCount = regularCount;
        }

        private void VerifyAcyclic()
        {
            var state = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var node in List)
                Visit(node, state);
        }

        private static void Visit(KingdomDevNodeAsset node, Dictionary<string, int> state)
        {
            if (state.TryGetValue(node.id, out int s))
            {
                if (s == 1) throw new InvalidOperationException($"Cycle detected in KingdomDevLibrary at '{node.id}'.");
                return;
            }
            state[node.id] = 1;
            if (node.requirements != null)
            {
                for (int i = 0; i < node.requirements.Length; i++)
                    Visit(node.requirements[i], state);
            }
            state[node.id] = 2;
        }

        private static BaseStats MakeStats(params (string Key, float Value)[] entries)
        {
            var bs = new BaseStats();
            for (int i = 0; i < entries.Length; i++)
                bs[entries[i].Key] = entries[i].Value;
            return bs;
        }

        private void AddInitial(string id, string pathId, string iconPath, string[] tagIds)
        {
            var node = new KingdomDevNodeAsset
            {
                id = id,
                acquisition = KingdomDevAcquisition.InitialGrant,
                base_cost = 0f,
                tier = KingdomDevTier.Pioneer,
                path_id = pathId,
                icon_path = iconPath,
                pool_weight = 0f
            };
            if (tagIds != null) node.tag_ids.AddRange(tagIds);
            List.Add(node);
            Dict[id] = node;
        }

        private void AddCondition(string id, string pathId, string iconPath, string[] tagIds, Func<Kingdom, bool> check)
        {
            var node = new KingdomDevNodeAsset
            {
                id = id,
                acquisition = KingdomDevAcquisition.ConditionGrant,
                base_cost = 0f,
                tier = KingdomDevTier.Pioneer,
                path_id = pathId,
                icon_path = iconPath,
                pool_weight = 0f,
                external_unlock_check = check
            };
            if (tagIds != null) node.tag_ids.AddRange(tagIds);
            List.Add(node);
            Dict[id] = node;
        }

        private void AddNode(
            string id,
            float baseCost,
            string pathId,
            string[] reqCivNodeIds,
            string[] reqDevIds,
            string iconPath,
            string[] tagIds,
            float resBonus = 0f,
            float effBonus = 0f,
            float loyaltyBonus = 0f,
            bool secondSlot = false,
            BaseStats stats = null,
            Func<Kingdom, bool> externalCheck = null)
        {
            var tier = baseCost < 180f ? KingdomDevTier.Pioneer
                : baseCost < 320f ? KingdomDevTier.Bronze
                : baseCost < 540f ? KingdomDevTier.Silver
                : KingdomDevTier.Gold;

            var node = new KingdomDevNodeAsset
            {
                id = id,
                tier = tier,
                acquisition = KingdomDevAcquisition.Research,
                base_cost = baseCost,
                path_id = pathId,
                icon_path = iconPath,
                research_speed_bonus = resBonus,
                admin_efficiency_bonus = effBonus,
                loyalty_bonus = loyaltyBonus,
                unlocks_second_research_slot = secondSlot,
                base_stats = stats,
                external_unlock_check = externalCheck
            };
            if (reqCivNodeIds != null && reqCivNodeIds.Length > 0)
            {
                node.required_civ_node_id = reqCivNodeIds[0];
                node.required_civ_node_ids.AddRange(reqCivNodeIds);
            }
            if (reqDevIds != null) node.requirement_ids.AddRange(reqDevIds);
            if (tagIds != null) node.tag_ids.AddRange(tagIds);

            List.Add(node);
            Dict[id] = node;
        }

        private void AddMastery(
            string id,
            float baseCost,
            string masteryPathId,
            string reqCivSpecId,
            string[] reqDevIds,
            string iconPath,
            string[] tagIds,
            float resBonus = 0f,
            float effBonus = 0f,
            float loyaltyBonus = 0f,
            BaseStats stats = null)
        {
            var node = new KingdomDevNodeAsset
            {
                id = id,
                tier = KingdomDevTier.Gold,
                acquisition = KingdomDevAcquisition.Research,
                base_cost = baseCost,
                mastery = true,
                path_id = masteryPathId,
                mastery_path_id = masteryPathId,
                required_civ_node_id = reqCivSpecId,
                icon_path = iconPath,
                research_speed_bonus = resBonus,
                admin_efficiency_bonus = effBonus,
                loyalty_bonus = loyaltyBonus,
                base_stats = stats
            };
            if (!string.IsNullOrEmpty(reqCivSpecId))
                node.required_civ_node_ids.Add(reqCivSpecId);
            if (reqDevIds != null) node.requirement_ids.AddRange(reqDevIds);
            if (tagIds != null) node.tag_ids.AddRange(tagIds);

            List.Add(node);
            Dict[id] = node;
        }
    }
}
