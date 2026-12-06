using System;
using System.Collections.Generic;
using NewEra2.Civilization;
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

    /// <summary>
    /// Tag asset mirroring 1.0 EraNodeTagAsset: provides category identity, tooltip color, and additive cost weight.
    /// </summary>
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

    /// <summary>
    /// Path asset mirroring 1.0 EraNodePath: groups related development nodes into regular or mastery paths.
    /// </summary>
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
    /// Kingdom Development node asset aligned with 1.0 EraNode format:
    /// identity / localization / icon / tier / path / tags / civ prerequisite / dev prerequisites / draw weight / effects.
    /// </summary>
    [Serializable]
    public sealed class KingdomDevNodeAsset : Asset, IDescriptionAsset
    {
        public const string TypedId = "ne2_kdev";

        public KingdomDevTier tier = KingdomDevTier.Pioneer;
        public KingdomDevAcquisition acquisition = KingdomDevAcquisition.Research;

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

        /// <summary>2.0 stepped prerequisite: owning kingdom's culture must own this Civilization Tree node.</summary>
        public string required_civ_node_id;

        /// <summary>Direct prerequisite Kingdom Development node IDs (AND semantics).</summary>
        public List<string> requirement_ids = new List<string>();
        [NonSerialized]
        public KingdomDevNodeAsset[] requirements;

        // Optional paired-choice / exclusivity hooks matching 1.0 EraNode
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

        // Structured 2.0 hooks consumed by 1.3 / 1.4 / 1.5 / 2.5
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

            if (!string.IsNullOrEmpty(required_civ_node_id)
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
    /// 18-tag library migrated directly from 1.0 EraNodeTagLibrary.
    /// </summary>
    public sealed class KingdomDevTagLibrary
    {
        public const string Research = "research";
        public const string Ideology = "ideology";
        public const string Knowledge = "knowledge";
        public const string Inheritance = "inheritance";
        public const string Smelting = "smelting";
        public const string Mining = "mining";
        public const string Craft = "craft";
        public const string Blueprint = "blueprint";
        public const string Administration = "administration";
        public const string Diplomacy = "diplomacy";
        public const string Military = "military";
        public const string War = "war";
        public const string Lifestyle = "lifestyle";
        public const string Culture = "culture";
        public const string Settlement = "settlement";
        public const string Agriculture = "agriculture";
        public const string Construction = "construction";
        public const string Engineering = "engineering";

        public readonly List<KingdomDevTagAsset> List = new List<KingdomDevTagAsset>();
        public readonly Dictionary<string, KingdomDevTagAsset> Dict = new Dictionary<string, KingdomDevTagAsset>();

        public void Init()
        {
            List.Clear();
            Dict.Clear();

            Add(Research, 0.30f, "#7EC8E3");
            Add(Ideology, 0.25f, "#C792EA");
            Add(Knowledge, 0.00f, "#4DD0E1");
            Add(Inheritance, 0.25f, "#82AAFF");
            Add(Smelting, 0.20f, "#F78C6C");
            Add(Mining, 0.15f, "#B2A492");
            Add(Craft, 0.15f, "#FFCB6B");
            Add(Blueprint, 0.00f, "#FFD166");
            Add(Administration, 0.20f, "#C3E88D");
            Add(Diplomacy, 0.15f, "#89DDFF");
            Add(Military, 0.10f, "#BC5A5A");
            Add(War, 0.10f, "#F07178");
            Add(Lifestyle, 0.05f, "#A8C69F");
            Add(Culture, 0.00f, "#E6A4B4");
            Add(Settlement, 0.05f, "#A89172");
            Add(Agriculture, 0.05f, "#C8B66B");
            Add(Construction, 0.10f, "#A8A5A0");
            Add(Engineering, 0.15f, "#8FAAB0");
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
    /// Path library aligned with 1.0 EraNodePathLibrary (regular development paths + mastery paths).
    /// </summary>
    public sealed class KingdomDevPathLibrary
    {
        public readonly List<KingdomDevPathAsset> List = new List<KingdomDevPathAsset>();
        public readonly Dictionary<string, KingdomDevPathAsset> Dict = new Dictionary<string, KingdomDevPathAsset>();

        public void Init()
        {
            List.Clear();
            Dict.Clear();

            Add("housing", 0, "ui/Icons/iconResWood");
            Add("agriculture", 1, "ui/Icons/iconResBread");
            Add("fishing", 2, "ui/Icons/iconResFish");
            Add("mining", 3, "ui/Icons/iconResStone");
            Add("metallurgy", 4, "ui/Icons/iconReforge");
            Add("civic", 5, "ui/Icons/iconCrown");
            Add("military", 6, "ui/Icons/iconWarriors");
            Add("roads", 7, "ui/Icons/iconResStone");
            Add("knowledge", 8, "ui/Icons/iconKnowledge");
            Add("culture", 9, "ui/Icons/iconCulture");
            Add("ruling", 10, "ui/Icons/iconCrown");
            Add("biology", 11, "ui/Icons/iconResBread");

            Add("academy_mastery", 20, "ui/Icons/iconBooks", KingdomDevPathKind.Mastery);
            Add("blacksmith_mastery", 21, "ui/Icons/iconReforge", KingdomDevPathKind.Mastery);
            Add("war_mastery", 22, "ui/Icons/iconWarriors", KingdomDevPathKind.Mastery);
            Add("hegemony_mastery", 23, "ui/Icons/iconCrown", KingdomDevPathKind.Mastery);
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
    /// Kingdom Development cost formula mirroring 1.0 EraCost:
    /// RequiredXp = Round(TierBase * (1 + Sum(tag.cost_weight)) * MasteryMult * Min(1 + 0.01 * OwnedCount, 2.0)).
    /// </summary>
    public static class KingdomDevCost
    {
        public const float PioneerBase = 100f;
        public const float BronzeBase = 300f;
        public const float SilverBase = 900f;
        public const float GoldBase = 2700f;
        public const float MasteryMultiplier = 3f;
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

        public static float GetMasteryMultiplier(KingdomDevNodeAsset node)
        {
            return node != null && node.mastery && node.alternative == null ? MasteryMultiplier : 1f;
        }

        public static float Compute(KingdomDevNodeAsset node, int ownedCount)
        {
            if (node == null) return 0f;
            float countMult = Mathf.Min(1f + CountPenaltyPerNode * Mathf.Max(0, ownedCount), CountPenaltyCap);
            return Mathf.Max(1f, Mathf.Round(
                GetTierBase(node.tier) * GetTagMultiplier(node) * GetMasteryMultiplier(node) * countMult));
        }
    }

    /// <summary>
    /// Kingdom Development library using 1.0's Tag + Path + Node asset schema (structural baseline; expanded in Plan 2.4).
    /// </summary>
    public sealed class KingdomDevLibrary
    {
        public readonly KingdomDevTagLibrary Tags = new KingdomDevTagLibrary();
        public readonly KingdomDevPathLibrary Paths = new KingdomDevPathLibrary();
        public readonly List<KingdomDevNodeAsset> List = new List<KingdomDevNodeAsset>();
        public readonly Dictionary<string, KingdomDevNodeAsset> Dict = new Dictionary<string, KingdomDevNodeAsset>();

        public void Init()
        {
            Tags.Init();
            Paths.Init();
            List.Clear();
            Dict.Clear();

            // === Knowledge / Research path (科研/典籍) ===
            Add("kdev_res_pioneer", KingdomDevTier.Pioneer, "knowledge", CivNodeLibrary.RootNodeId, null, "ui/Icons/iconKnowledge",
                new[] { KingdomDevTagLibrary.Knowledge }, resBonus: 0.05f);
            Add("kdev_res_bronze", KingdomDevTier.Bronze, "knowledge", CivNodeLibrary.CoreBronzeId, new[] { "kdev_res_pioneer" }, "ui/Icons/iconKnowledge",
                new[] { KingdomDevTagLibrary.Knowledge, KingdomDevTagLibrary.Research }, resBonus: 0.08f);
            Add("kdev_res_silver", KingdomDevTier.Silver, "knowledge", CivNodeLibrary.CoreSilverId, new[] { "kdev_res_bronze" }, "ui/Icons/iconBooks",
                new[] { KingdomDevTagLibrary.Research, KingdomDevTagLibrary.Inheritance }, resBonus: 0.12f);
            Add("dev_academy_system", KingdomDevTier.Silver, "knowledge", CivNodeLibrary.CoreSilverId, new[] { "kdev_res_silver" }, "ui/Icons/iconKnowledge",
                new[] { KingdomDevTagLibrary.Research, KingdomDevTagLibrary.Knowledge }, secondSlot: true);
            Add("kdev_res_gold", KingdomDevTier.Gold, "knowledge", CivNodeLibrary.CoreGoldId, new[] { "kdev_res_silver" }, "ui/Icons/iconBooks",
                new[] { KingdomDevTagLibrary.Research, KingdomDevTagLibrary.Inheritance }, resBonus: 0.18f);

            // === Metallurgy / Craft path (工艺/技术前置) ===
            Add("kdev_tech_pioneer", KingdomDevTier.Pioneer, "metallurgy", CivNodeLibrary.RootNodeId, null, "ui/Icons/iconReforge",
                new[] { KingdomDevTagLibrary.Craft, KingdomDevTagLibrary.Blueprint });
            Add("kdev_tech_bronze", KingdomDevTier.Bronze, "metallurgy", CivNodeLibrary.CoreBronzeId, new[] { "kdev_tech_pioneer" }, "ui/Icons/iconResCommonMetals",
                new[] { KingdomDevTagLibrary.Smelting, KingdomDevTagLibrary.Blueprint });
            Add("kdev_tech_silver", KingdomDevTier.Silver, "metallurgy", CivNodeLibrary.CoreSilverId, new[] { "kdev_tech_bronze" }, "ui/Icons/iconReforge",
                new[] { KingdomDevTagLibrary.Smelting, KingdomDevTagLibrary.Mining, KingdomDevTagLibrary.Blueprint });
            Add("kdev_tech_gold", KingdomDevTier.Gold, "metallurgy", CivNodeLibrary.CoreGoldId, new[] { "kdev_tech_silver" }, "ui/Icons/iconResGold",
                new[] { KingdomDevTagLibrary.Smelting, KingdomDevTagLibrary.Engineering, KingdomDevTagLibrary.Blueprint });

            // === Ruling / Civic path (治理/行政) ===
            Add("kdev_mgt_pioneer", KingdomDevTier.Pioneer, "ruling", CivNodeLibrary.RootNodeId, null, "ui/Icons/iconCrown",
                new[] { KingdomDevTagLibrary.Settlement }, effBonus: 0.05f);
            Add("kdev_mgt_bronze", KingdomDevTier.Bronze, "ruling", CivNodeLibrary.CoreBronzeId, new[] { "kdev_mgt_pioneer" }, "ui/Icons/iconCrown",
                new[] { KingdomDevTagLibrary.Administration }, effBonus: 0.08f, loyaltyBonus: 2f);
            Add("kdev_mgt_silver", KingdomDevTier.Silver, "ruling", CivNodeLibrary.CoreSilverId, new[] { "kdev_mgt_bronze" }, "ui/Icons/iconCrown",
                new[] { KingdomDevTagLibrary.Administration, KingdomDevTagLibrary.Diplomacy }, effBonus: 0.12f, loyaltyBonus: 3f);
            Add("kdev_mgt_gold", KingdomDevTier.Gold, "ruling", CivNodeLibrary.CoreGoldId, new[] { "kdev_mgt_silver" }, "ui/Icons/iconCrown",
                new[] { KingdomDevTagLibrary.Administration, KingdomDevTagLibrary.Ideology }, effBonus: 0.16f, loyaltyBonus: 5f);

            // === Agriculture / Biology path (农耕/民生) ===
            Add("kdev_liv_pioneer", KingdomDevTier.Pioneer, "agriculture", CivNodeLibrary.RootNodeId, null, "ui/Icons/iconResBread",
                new[] { KingdomDevTagLibrary.Agriculture, KingdomDevTagLibrary.Lifestyle }, loyaltyBonus: 1f);
            Add("kdev_liv_bronze", KingdomDevTier.Bronze, "agriculture", CivNodeLibrary.CoreBronzeId, new[] { "kdev_liv_pioneer" }, "ui/Icons/iconResBread",
                new[] { KingdomDevTagLibrary.Agriculture, KingdomDevTagLibrary.Construction }, loyaltyBonus: 2f);
            Add("kdev_liv_silver", KingdomDevTier.Silver, "biology", CivNodeLibrary.CoreSilverId, new[] { "kdev_liv_bronze" }, "ui/Icons/iconResFish",
                new[] { KingdomDevTagLibrary.Lifestyle, KingdomDevTagLibrary.Settlement }, loyaltyBonus: 3f);
            Add("kdev_liv_gold", KingdomDevTier.Gold, "civic", CivNodeLibrary.CoreGoldId, new[] { "kdev_liv_silver" }, "ui/Icons/iconResBread",
                new[] { KingdomDevTagLibrary.Lifestyle, KingdomDevTagLibrary.Administration }, loyaltyBonus: 5f);

            // === Culture / Military path (军礼/威望) ===
            Add("kdev_bon_pioneer", KingdomDevTier.Pioneer, "culture", CivNodeLibrary.RootNodeId, null, "ui/Icons/iconFavoriteStar",
                new[] { KingdomDevTagLibrary.Culture }, resBonus: 0.03f, effBonus: 0.03f);
            Add("kdev_bon_bronze", KingdomDevTier.Bronze, "military", CivNodeLibrary.CoreBronzeId, new[] { "kdev_bon_pioneer" }, "ui/Icons/iconWarriors",
                new[] { KingdomDevTagLibrary.Military, KingdomDevTagLibrary.Culture }, resBonus: 0.05f, effBonus: 0.05f);
            Add("kdev_bon_silver", KingdomDevTier.Silver, "military", CivNodeLibrary.CoreSilverId, new[] { "kdev_bon_bronze" }, "ui/Icons/iconWarriors",
                new[] { KingdomDevTagLibrary.Military, KingdomDevTagLibrary.War }, resBonus: 0.08f, effBonus: 0.08f);
            Add("kdev_bon_gold", KingdomDevTier.Gold, "culture", CivNodeLibrary.CoreGoldId, new[] { "kdev_bon_silver" }, "ui/Icons/iconFavoriteStar",
                new[] { KingdomDevTagLibrary.Culture, KingdomDevTagLibrary.Ideology }, resBonus: 0.12f, effBonus: 0.12f);

            LinkAssets();
        }

        public KingdomDevNodeAsset Get(string id)
        {
            return !string.IsNullOrEmpty(id) && Dict.TryGetValue(id, out var a) ? a : null;
        }

        private void LinkAssets()
        {
            // Link tags, paths, and prerequisites with strict validation (mirrors 1.0 EraNodeLibrary.linkAssets)
            foreach (var node in List)
            {
                if (!string.IsNullOrEmpty(node.path_id))
                    node.path = Paths.Get(node.path_id);
                if (!string.IsNullOrEmpty(node.mastery_path_id))
                    node.mastery_path = Paths.Get(node.mastery_path_id);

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
        }

        private void VerifyAcyclic()
        {
            var state = new Dictionary<string, int>(); // 0 = unvisited, 1 = visiting, 2 = done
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

        private void Add(
            string id,
            KingdomDevTier tier,
            string pathId,
            string reqCivNodeId,
            string[] reqDevIds,
            string iconPath,
            string[] tagIds,
            float resBonus = 0f,
            float effBonus = 0f,
            float loyaltyBonus = 0f,
            bool secondSlot = false)
        {
            var node = new KingdomDevNodeAsset
            {
                id = id,
                tier = tier,
                path_id = pathId,
                required_civ_node_id = reqCivNodeId,
                icon_path = iconPath,
                research_speed_bonus = resBonus,
                admin_efficiency_bonus = effBonus,
                loyalty_bonus = loyaltyBonus,
                unlocks_second_research_slot = secondSlot
            };
            if (reqDevIds != null) node.requirement_ids.AddRange(reqDevIds);
            if (tagIds != null) node.tag_ids.AddRange(tagIds);

            List.Add(node);
            Dict[id] = node;
        }
    }
}
