using System;
using System.Collections.Generic;

namespace NewEra2.Clans
{
    /// <summary>
    /// Extensible curriculum focus descriptor for Clan Private School cultivation.
    /// Registered via ClanTutoringFocusLibrary rather than a closed enum so new subjects can be added anytime.
    /// </summary>
    public sealed class ClanTutoringFocusAsset
    {
        public string Id;
        public string NameKey;
        public string ShortKey;
        public string DescKey;
        public int MinSchoolTier = 1;
        public int SortOrder;
        public float IntelligenceWeight;
        public float StewardshipWeight;
        public float DiplomacyWeight;
        public float WarfareWeight;
        public Action<Actor, int> CustomTutoringHook;
    }

    public sealed class ClanTutoringFocusLibrary
    {
        public const string BalancedId = "focus_balanced";
        public const string ScholarshipId = "focus_scholarship";
        public const string GovernanceId = "focus_governance";
        public const string DiplomacyId = "focus_diplomacy";
        public const string MartialId = "focus_martial";

        private readonly List<ClanTutoringFocusAsset> _focuses = new List<ClanTutoringFocusAsset>();
        private readonly Dictionary<string, ClanTutoringFocusAsset> _byId = new Dictionary<string, ClanTutoringFocusAsset>(StringComparer.Ordinal);

        public IReadOnlyList<ClanTutoringFocusAsset> Focuses => _focuses;

        public void InitDefaults()
        {
            Register(new ClanTutoringFocusAsset
            {
                Id = BalancedId,
                NameKey = "ne2.clan.focus.balanced",
                ShortKey = "ne2.clan.focus.short_balanced",
                DescKey = "ne2.clan.focus.balanced_desc",
                MinSchoolTier = 1,
                SortOrder = 10,
                IntelligenceWeight = 1f,
                StewardshipWeight = 1f,
                DiplomacyWeight = 1f,
                WarfareWeight = 1f
            });
            Register(new ClanTutoringFocusAsset
            {
                Id = ScholarshipId,
                NameKey = "ne2.clan.focus.scholarship",
                ShortKey = "ne2.clan.focus.short_scholarship",
                DescKey = "ne2.clan.focus.scholarship_desc",
                MinSchoolTier = 1,
                SortOrder = 20,
                IntelligenceWeight = 3.2f,
                StewardshipWeight = 0.6f,
                DiplomacyWeight = 0.4f,
                WarfareWeight = 0.2f
            });
            Register(new ClanTutoringFocusAsset
            {
                Id = GovernanceId,
                NameKey = "ne2.clan.focus.governance",
                ShortKey = "ne2.clan.focus.short_governance",
                DescKey = "ne2.clan.focus.governance_desc",
                MinSchoolTier = 1,
                SortOrder = 30,
                IntelligenceWeight = 0.8f,
                StewardshipWeight = 3.2f,
                DiplomacyWeight = 0.8f,
                WarfareWeight = 0.2f
            });
            Register(new ClanTutoringFocusAsset
            {
                Id = DiplomacyId,
                NameKey = "ne2.clan.focus.diplomacy",
                ShortKey = "ne2.clan.focus.short_diplomacy",
                DescKey = "ne2.clan.focus.diplomacy_desc",
                MinSchoolTier = 2,
                SortOrder = 40,
                IntelligenceWeight = 0.6f,
                StewardshipWeight = 0.8f,
                DiplomacyWeight = 3.2f,
                WarfareWeight = 0.2f
            });
            Register(new ClanTutoringFocusAsset
            {
                Id = MartialId,
                NameKey = "ne2.clan.focus.martial",
                ShortKey = "ne2.clan.focus.short_martial",
                DescKey = "ne2.clan.focus.martial_desc",
                MinSchoolTier = 2,
                SortOrder = 50,
                IntelligenceWeight = 0.3f,
                StewardshipWeight = 0.5f,
                DiplomacyWeight = 0.2f,
                WarfareWeight = 3.4f
            });
        }

        public bool Register(ClanTutoringFocusAsset asset)
        {
            if (asset == null || string.IsNullOrWhiteSpace(asset.Id)) return false;
            if (_byId.ContainsKey(asset.Id)) return false;
            _byId[asset.Id] = asset;
            _focuses.Add(asset);
            _focuses.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
            return true;
        }

        public ClanTutoringFocusAsset Get(string id)
        {
            return !string.IsNullOrEmpty(id) && _byId.TryGetValue(id, out var asset) ? asset : null;
        }

        public ClanTutoringFocusAsset GetOrDefault(string id)
        {
            return Get(id) ?? Get(BalancedId) ?? (_focuses.Count > 0 ? _focuses[0] : null);
        }
    }

    /// <summary>
    /// Single tier specification inside an extensible ClanAffairAsset.
    /// An affair can define any number of tiers without fixed global count assumptions.
    /// </summary>
    public sealed class ClanAffairTier
    {
        public int Level;
        public float UpgradeCost;
        public float AnnualUpkeep;
        public float TutoringEfficiency;
        public int ExtraMemberCapacity;
        public float InfluenceOutput;
    }

    /// <summary>
    /// Open registry descriptor for a Clan Affair line (e.g. Private School, Clan Hall Expansion, Clan Influence, or future affairs).
    /// </summary>
    public sealed class ClanAffairAsset
    {
        public string Id;
        public string NameKey;
        public string DescKey;
        public string IconPath;
        public int SortOrder;
        public bool SupportsCurriculumFocus;
        public readonly List<ClanAffairTier> Tiers = new List<ClanAffairTier>();
        public Action<Clan, ClanAffairsState, int> CustomYearlyEffect;

        public int MaxLevel => Tiers.Count;

        public ClanAffairTier GetTier(int level)
        {
            if (level <= 0 || Tiers.Count == 0) return null;
            int idx = Math.Min(level, Tiers.Count) - 1;
            return Tiers[idx];
        }
    }

    /// <summary>
    /// Registry-driven catalog of Clan Affairs. Supports open extension via Register().
    /// </summary>
    public sealed class ClanAffairLibrary
    {
        public const string PrivateSchoolId = "affair_private_school";
        public const string ClanHallId = "affair_clan_hall";
        public const string ClanInfluenceId = "affair_clan_influence";

        private readonly List<ClanAffairAsset> _affairs = new List<ClanAffairAsset>();
        private readonly Dictionary<string, ClanAffairAsset> _byId = new Dictionary<string, ClanAffairAsset>(StringComparer.Ordinal);

        public IReadOnlyList<ClanAffairAsset> Affairs => _affairs;
        public ClanTutoringFocusLibrary FocusLibrary { get; } = new ClanTutoringFocusLibrary();

        public void InitDefaults()
        {
            FocusLibrary.InitDefaults();

            var school = new ClanAffairAsset
            {
                Id = PrivateSchoolId,
                NameKey = "ne2.clan.affair.private_school",
                DescKey = "ne2.clan.affair.private_school_desc",
                IconPath = "ui/Icons/iconBooks",
                SortOrder = 10,
                SupportsCurriculumFocus = true
            };
            school.Tiers.Add(new ClanAffairTier { Level = 1, UpgradeCost = 24f, AnnualUpkeep = 4f, TutoringEfficiency = 0.28f, InfluenceOutput = 3f });
            school.Tiers.Add(new ClanAffairTier { Level = 2, UpgradeCost = 48f, AnnualUpkeep = 8f, TutoringEfficiency = 0.50f, InfluenceOutput = 6f });
            school.Tiers.Add(new ClanAffairTier { Level = 3, UpgradeCost = 85f, AnnualUpkeep = 14f, TutoringEfficiency = 0.75f, InfluenceOutput = 10f });
            school.Tiers.Add(new ClanAffairTier { Level = 4, UpgradeCost = 135f, AnnualUpkeep = 22f, TutoringEfficiency = 1.05f, InfluenceOutput = 15f });
            school.Tiers.Add(new ClanAffairTier { Level = 5, UpgradeCost = 200f, AnnualUpkeep = 32f, TutoringEfficiency = 1.40f, InfluenceOutput = 22f });
            Register(school);

            var hall = new ClanAffairAsset
            {
                Id = ClanHallId,
                NameKey = "ne2.clan.affair.clan_hall",
                DescKey = "ne2.clan.affair.clan_hall_desc",
                IconPath = "ui/Icons/iconClan",
                SortOrder = 20
            };
            hall.Tiers.Add(new ClanAffairTier { Level = 1, UpgradeCost = 28f, AnnualUpkeep = 4f, ExtraMemberCapacity = 4, InfluenceOutput = 2f });
            hall.Tiers.Add(new ClanAffairTier { Level = 2, UpgradeCost = 55f, AnnualUpkeep = 8f, ExtraMemberCapacity = 8, InfluenceOutput = 5f });
            hall.Tiers.Add(new ClanAffairTier { Level = 3, UpgradeCost = 95f, AnnualUpkeep = 13f, ExtraMemberCapacity = 14, InfluenceOutput = 9f });
            hall.Tiers.Add(new ClanAffairTier { Level = 4, UpgradeCost = 150f, AnnualUpkeep = 20f, ExtraMemberCapacity = 20, InfluenceOutput = 14f });
            hall.Tiers.Add(new ClanAffairTier { Level = 5, UpgradeCost = 220f, AnnualUpkeep = 30f, ExtraMemberCapacity = 30, InfluenceOutput = 20f });
            Register(hall);

            var influence = new ClanAffairAsset
            {
                Id = ClanInfluenceId,
                NameKey = "ne2.clan.affair.clan_influence",
                DescKey = "ne2.clan.affair.clan_influence_desc",
                IconPath = "ui/Icons/iconCrown",
                SortOrder = 30
            };
            influence.Tiers.Add(new ClanAffairTier { Level = 1, UpgradeCost = 22f, AnnualUpkeep = 5f, InfluenceOutput = 10f });
            influence.Tiers.Add(new ClanAffairTier { Level = 2, UpgradeCost = 45f, AnnualUpkeep = 10f, InfluenceOutput = 22f });
            influence.Tiers.Add(new ClanAffairTier { Level = 3, UpgradeCost = 80f, AnnualUpkeep = 16f, InfluenceOutput = 38f });
            influence.Tiers.Add(new ClanAffairTier { Level = 4, UpgradeCost = 125f, AnnualUpkeep = 25f, InfluenceOutput = 58f });
            influence.Tiers.Add(new ClanAffairTier { Level = 5, UpgradeCost = 185f, AnnualUpkeep = 36f, InfluenceOutput = 85f });
            Register(influence);
        }

        public bool Register(ClanAffairAsset asset)
        {
            if (asset == null || string.IsNullOrWhiteSpace(asset.Id) || asset.Tiers.Count == 0) return false;
            if (_byId.ContainsKey(asset.Id)) return false;
            _byId[asset.Id] = asset;
            _affairs.Add(asset);
            _affairs.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
            return true;
        }

        public bool Contains(string id) => !string.IsNullOrEmpty(id) && _byId.ContainsKey(id);

        public ClanAffairAsset Get(string id)
        {
            return !string.IsNullOrEmpty(id) && _byId.TryGetValue(id, out var asset) ? asset : null;
        }
    }
}
