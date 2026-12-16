using System;
using System.Collections.Generic;
using NewEra2.KingdomManagement;
using UnityEngine;

namespace NewEra2.Core
{
    public sealed class NodeTagAsset
    {
        public string Id { get; }
        public int Index { get; }
        public string ColorHex { get; }
        public string IconPath { get; }
        public float CostWeight { get; }
        public string LocaleKey => "ne2_tag_" + Id;

        private Color? _cachedColor;

        internal NodeTagAsset(string id, int index, string colorHex, string iconPath, float costWeight)
        {
            Id = id;
            Index = index;
            ColorHex = colorHex;
            IconPath = iconPath;
            CostWeight = costWeight;
        }

        public Color GetColor()
        {
            if (!_cachedColor.HasValue)
                _cachedColor = string.IsNullOrEmpty(ColorHex) ? Color.white : Toolbox.makeColor(ColorHex);
            return _cachedColor.Value;
        }
    }

    /// <summary>
    /// Shared 17-tag registry driving Civilization Tree XP distribution, Culture Era Advancement
    /// TagAmplifiers, Specialization Crown soft gates, Capital Academy direction weighting,
    /// Kingdom Development tag weighting, and City Technology numerical amplification.
    /// </summary>
    public sealed class NodeTagLibrary
    {
        public const string Agriculture = "agriculture";
        public const string Maritime = "maritime";
        public const string Mining = "mining";
        public const string Smelting = "smelting";
        public const string Craft = "craft";
        public const string Construction = "construction";
        public const string Engineering = "engineering";
        public const string Settlement = "settlement";
        public const string Hygiene = "hygiene";
        public const string Knowledge = "knowledge";
        public const string Inheritance = "inheritance";
        public const string Culture = "culture";
        public const string Administration = "administration";
        public const string Diplomacy = "diplomacy";
        public const string Military = "military";
        public const string War = "war";
        public const string Lifestyle = "lifestyle";

        public const int CanonicalTagCount = 17;

        private readonly List<NodeTagAsset> _list = new List<NodeTagAsset>(CanonicalTagCount);
        private readonly Dictionary<string, NodeTagAsset> _dict = new Dictionary<string, NodeTagAsset>(StringComparer.Ordinal);

        public IReadOnlyList<NodeTagAsset> List => _list;
        public int Count => _list.Count;

        public void InitDefaults()
        {
            _list.Clear();
            _dict.Clear();

            Register(Agriculture, "#C8B66B", "ui/Icons/iconResBread", 0.05f);
            Register(Maritime, "#63B8D8", "ui/Icons/iconBoat", 0.08f);
            Register(Mining, "#B2A492", "ui/Icons/iconResStone", 0.12f);
            Register(Smelting, "#F78C6C", "ui/Icons/iconResCommonMetals", 0.18f);
            Register(Craft, "#FFCB6B", "ui/Icons/iconAnvil", 0.14f);
            Register(Construction, "#A8A5A0", "ui/Icons/citizen_jobs/iconCitizenJobBuilder", 0.10f);
            Register(Engineering, "#8FAAB0", "ui/Icons/iconReforge", 0.15f);
            Register(Settlement, "#A89172", "ui/Icons/iconCity", 0.06f);
            Register(Hygiene, "#87D3A6", "ui/Icons/iconHealth", 0.08f);
            Register(Knowledge, "#4DD0E1", "ui/Icons/iconKnowledge", 0.12f);
            Register(Inheritance, "#82AAFF", "ui/Icons/iconBooks", 0.20f);
            Register(Culture, "#E6A4B4", "ui/Icons/iconCulture", 0.06f);
            Register(Administration, "#C3E88D", "ui/Icons/iconCrown", 0.18f);
            Register(Diplomacy, "#89DDFF", "ui/Icons/iconDiplomacy", 0.14f);
            Register(Military, "#BC5A5A", "ui/Icons/iconWarriors", 0.10f);
            Register(War, "#F07178", "ui/Icons/citizen_jobs/iconCitizenJobAttacker", 0.10f);
            Register(Lifestyle, "#A8C69F", "ui/Icons/iconPopulation", 0.05f);
        }

        public NodeTagAsset Register(string id, string colorHex, string iconPath, float costWeight = 0.05f)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("NodeTag id cannot be empty.", nameof(id));
            if (_dict.TryGetValue(id, out var existing))
                return existing;

            var asset = new NodeTagAsset(id, _list.Count, colorHex, iconPath, costWeight);
            _list.Add(asset);
            _dict[id] = asset;
            return asset;
        }

        public NodeTagAsset Get(string id)
        {
            return !string.IsNullOrEmpty(id) && _dict.TryGetValue(id, out var tag) ? tag : null;
        }

        public int GetIndex(string id)
        {
            return !string.IsNullOrEmpty(id) && _dict.TryGetValue(id, out var tag) ? tag.Index : -1;
        }

        public static bool MatchesDirectionPolicySingleTag(KingdomDirectionPolicy policy, string tagId)
        {
            if (string.IsNullOrEmpty(tagId)) return false;
            switch (policy)
            {
                case KingdomDirectionPolicy.Science:
                    return tagId == Knowledge || tagId == Inheritance || tagId == Hygiene || tagId == "research";
                case KingdomDirectionPolicy.Industry:
                    return tagId == Agriculture || tagId == Maritime || tagId == Mining
                        || tagId == Smelting || tagId == Craft || tagId == Construction || tagId == Engineering;
                case KingdomDirectionPolicy.Governance:
                    return tagId == Administration || tagId == Diplomacy || tagId == Settlement
                        || tagId == Culture || tagId == Lifestyle || tagId == "ideology";
                case KingdomDirectionPolicy.Military:
                    return tagId == Military || tagId == War || tagId == "blueprint";
                default:
                    return false;
            }
        }

        public static bool MatchesDirectionPolicy(KingdomDirectionPolicy policy, IReadOnlyList<string> tagIds)
        {
            if (tagIds == null || tagIds.Count == 0) return false;
            for (int i = 0; i < tagIds.Count; i++)
            {
                if (MatchesDirectionPolicySingleTag(policy, tagIds[i]))
                    return true;
            }
            return false;
        }
    }
}
