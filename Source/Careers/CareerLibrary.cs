using System;
using System.Collections.Generic;
using NewEra2.Civilization;
using NewEra2.Core;
using NewEra2.KingdomManagement;

namespace NewEra2.Careers
{
    /// <summary>
    /// Four-stage career promotion ladder (实习 -> 正式 -> 资深 -> 精英).
    /// </summary>
    public enum CareerRank : byte
    {
        Intern = 0,
        Regular = 1,
        Senior = 2,
        Elite = 3
    }

    public struct CareerGrowthReward
    {
        public string StatKey;
        public float Amount;
        public float Weight;

        public CareerGrowthReward(string statKey, float amount, float weight = 1f)
        {
            StatKey = statKey;
            Amount = amount;
            Weight = weight;
        }
    }

    /// <summary>
    /// Open registry asset defining a single Career / Profession in Plan 2.3.
    /// Avoids closed career enums so future modules can register additional professions seamlessly.
    /// </summary>
    public sealed class CareerAsset
    {
        public string Id;
        public string NameKey;
        public string DescKey;
        public string IconPath;
        public string ActivityKey;
        public int ActivityChannelIndex = -1;
        public int SortOrder;

        // Civilization Tree output mapping (supports both 1.1 CivDomain and 2.4 NodeTag weights)
        public CivDomain PrimaryDomain = CivDomain.Origin;
        public CivDomain? SecondaryDomain;
        public float SecondaryDomainShare = 0.35f;
        public float CivXpScale = 1.0f;
        public readonly Dictionary<string, float> NodeTagWeights = new Dictionary<string, float>(StringComparer.Ordinal);
        internal KeyValuePair<int, float>[] CompiledTagWeights = Array.Empty<KeyValuePair<int, float>>();

        // Annual proficiency & permanent growth parameters
        public float PassiveAnnualProficiency = 4.5f;
        public float ActionMaxAnnualProficiency = 11.0f;
        public float ActionHalfSaturation = 6.0f;
        public float BaseGrowthChance = 0.20f;
        public readonly List<CareerGrowthReward> GrowthRewards = new List<CareerGrowthReward>();

        // Decade switch & initial assignment attribute weights
        public float BaseSwitchWeight = 4f;
        public float IntWeight;
        public float StewWeight;
        public float DipWeight;
        public float WarWeight;
        public bool RequiresCityDocks;
        public bool RequiresCityMineOrMetal;
        public bool RequiresCityLibrary;
        public bool PreferredByWarriors;
        public bool PreferredByRulers;
        public Func<Actor, float> CustomAffinityHook;
    }

    public sealed class CareerLibrary
    {
        public const string FarmerId = "career_farmer";
        public const string FisherId = "career_fisher";
        public const string MinerId = "career_miner";
        public const string SmithId = "career_smith";
        public const string BuilderId = "career_builder";
        public const string SoldierId = "career_soldier";
        public const string OfficialId = "career_official";
        public const string ScholarId = "career_scholar";

        public const string ActHarvest = "harvest";
        public const string ActFish = "fish";
        public const string ActMine = "mine";
        public const string ActForge = "forge";
        public const string ActBuild = "build";
        public const string ActCombat = "combat";
        public const string ActGovern = "govern";
        public const string ActScholar = "scholar";

        private readonly List<CareerAsset> _careers = new List<CareerAsset>();
        private readonly Dictionary<string, CareerAsset> _byId = new Dictionary<string, CareerAsset>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _channelByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<string> _channelKeys = new List<string>();

        public IReadOnlyList<CareerAsset> Careers => _careers;
        public int ActivityChannelCount => _channelKeys.Count;

        public int ChHarvest { get; private set; }
        public int ChFish { get; private set; }
        public int ChMine { get; private set; }
        public int ChForge { get; private set; }
        public int ChBuild { get; private set; }
        public int ChCombat { get; private set; }
        public int ChGovern { get; private set; }
        public int ChScholar { get; private set; }

        public void InitDefaults()
        {
            ChHarvest = GetOrCreateActivityChannel(ActHarvest);
            ChFish = GetOrCreateActivityChannel(ActFish);
            ChMine = GetOrCreateActivityChannel(ActMine);
            ChForge = GetOrCreateActivityChannel(ActForge);
            ChBuild = GetOrCreateActivityChannel(ActBuild);
            ChCombat = GetOrCreateActivityChannel(ActCombat);
            ChGovern = GetOrCreateActivityChannel(ActGovern);
            ChScholar = GetOrCreateActivityChannel(ActScholar);

            var farmer = new CareerAsset
            {
                Id = FarmerId,
                NameKey = "ne2.career.farmer",
                DescKey = "ne2.career.farmer_desc",
                IconPath = "ui/Icons/citizen_jobs/iconCitizenJobFarmer",
                ActivityKey = ActHarvest,
                SortOrder = 10,
                PrimaryDomain = CivDomain.Agriculture,
                CivXpScale = 1.0f,
                BaseSwitchWeight = 8f,
                StewWeight = 0.8f,
                WarWeight = 0.3f,
                BaseGrowthChance = 0.22f
            };
            farmer.NodeTagWeights[NodeTagLibrary.Agriculture] = 1.0f;
            farmer.NodeTagWeights[NodeTagLibrary.Lifestyle] = 0.35f;
            farmer.NodeTagWeights[NodeTagLibrary.Hygiene] = 0.20f;
            farmer.GrowthRewards.Add(new CareerGrowthReward("health", 4f, 3.0f));
            farmer.GrowthRewards.Add(new CareerGrowthReward("stamina", 4f, 1.2f));
            Register(farmer);

            var fisher = new CareerAsset
            {
                Id = FisherId,
                NameKey = "ne2.career.fisher",
                DescKey = "ne2.career.fisher_desc",
                IconPath = "ui/Icons/iconFishing",
                ActivityKey = ActFish,
                SortOrder = 20,
                PrimaryDomain = CivDomain.Maritime,
                SecondaryDomain = CivDomain.Agriculture,
                SecondaryDomainShare = 0.25f,
                CivXpScale = 1.05f,
                BaseSwitchWeight = 5f,
                StewWeight = 0.7f,
                WarWeight = 0.5f,
                RequiresCityDocks = true,
                BaseGrowthChance = 0.21f
            };
            fisher.NodeTagWeights[NodeTagLibrary.Maritime] = 1.0f;
            fisher.NodeTagWeights[NodeTagLibrary.Lifestyle] = 0.25f;
            fisher.GrowthRewards.Add(new CareerGrowthReward("stamina", 6f, 2.5f));
            fisher.GrowthRewards.Add(new CareerGrowthReward("health", 3f, 1.5f));
            Register(fisher);

            var miner = new CareerAsset
            {
                Id = MinerId,
                NameKey = "ne2.career.miner",
                DescKey = "ne2.career.miner_desc",
                IconPath = "ui/Icons/citizen_jobs/iconCitizenJobMiner",
                ActivityKey = ActMine,
                SortOrder = 30,
                PrimaryDomain = CivDomain.Metallurgy,
                CivXpScale = 1.05f,
                BaseSwitchWeight = 5.5f,
                WarWeight = 0.8f,
                StewWeight = 0.6f,
                RequiresCityMineOrMetal = true,
                BaseGrowthChance = 0.21f
            };
            miner.NodeTagWeights[NodeTagLibrary.Mining] = 1.0f;
            miner.GrowthRewards.Add(new CareerGrowthReward("health", 4f, 2.2f));
            miner.GrowthRewards.Add(new CareerGrowthReward("damage", 1f, 1.2f));
            Register(miner);

            var smith = new CareerAsset
            {
                Id = SmithId,
                NameKey = "ne2.career.smith",
                DescKey = "ne2.career.smith_desc",
                IconPath = "ui/Icons/iconAnvil",
                ActivityKey = ActForge,
                SortOrder = 40,
                PrimaryDomain = CivDomain.Metallurgy,
                CivXpScale = 1.20f,
                BaseSwitchWeight = 4.5f,
                StewWeight = 1.2f,
                IntWeight = 1.1f,
                WarWeight = 0.6f,
                RequiresCityMineOrMetal = true,
                BaseGrowthChance = 0.20f
            };
            smith.NodeTagWeights[NodeTagLibrary.Smelting] = 0.75f;
            smith.NodeTagWeights[NodeTagLibrary.Craft] = 0.75f;
            smith.GrowthRewards.Add(new CareerGrowthReward("armor", 1f, 2.0f));
            smith.GrowthRewards.Add(new CareerGrowthReward("damage", 1f, 1.5f));
            smith.GrowthRewards.Add(new CareerGrowthReward("stewardship", 1f, 0.7f));
            Register(smith);

            var builder = new CareerAsset
            {
                Id = BuilderId,
                NameKey = "ne2.career.builder",
                DescKey = "ne2.career.builder_desc",
                IconPath = "ui/Icons/citizen_jobs/iconCitizenJobBuilder",
                ActivityKey = ActBuild,
                SortOrder = 50,
                PrimaryDomain = CivDomain.Civic,
                SecondaryDomain = CivDomain.Metallurgy,
                SecondaryDomainShare = 0.35f,
                CivXpScale = 1.05f,
                BaseSwitchWeight = 6f,
                StewWeight = 1.3f,
                IntWeight = 0.7f,
                BaseGrowthChance = 0.20f
            };
            builder.NodeTagWeights[NodeTagLibrary.Construction] = 1.0f;
            builder.NodeTagWeights[NodeTagLibrary.Engineering] = 0.55f;
            builder.NodeTagWeights[NodeTagLibrary.Settlement] = 0.45f;
            builder.GrowthRewards.Add(new CareerGrowthReward("stamina", 5f, 2.4f));
            builder.GrowthRewards.Add(new CareerGrowthReward("health", 3f, 1.4f));
            builder.GrowthRewards.Add(new CareerGrowthReward("stewardship", 1f, 0.5f));
            Register(builder);

            var soldier = new CareerAsset
            {
                Id = SoldierId,
                NameKey = "ne2.career.soldier",
                DescKey = "ne2.career.soldier_desc",
                IconPath = "ui/Icons/citizen_jobs/iconCitizenJobAttacker",
                ActivityKey = ActCombat,
                SortOrder = 60,
                PrimaryDomain = CivDomain.Military,
                CivXpScale = 1.15f,
                BaseSwitchWeight = 5f,
                WarWeight = 2.4f,
                PreferredByWarriors = true,
                BaseGrowthChance = 0.22f
            };
            soldier.NodeTagWeights[NodeTagLibrary.Military] = 1.0f;
            soldier.NodeTagWeights[NodeTagLibrary.War] = 0.65f;
            soldier.GrowthRewards.Add(new CareerGrowthReward("warfare", 1f, 1.8f));
            soldier.GrowthRewards.Add(new CareerGrowthReward("health", 5f, 2.0f));
            soldier.GrowthRewards.Add(new CareerGrowthReward("damage", 1f, 1.4f));
            Register(soldier);

            var official = new CareerAsset
            {
                Id = OfficialId,
                NameKey = "ne2.career.official",
                DescKey = "ne2.career.official_desc",
                IconPath = "ui/Icons/iconCrown",
                ActivityKey = ActGovern,
                SortOrder = 70,
                PrimaryDomain = CivDomain.Civic,
                CivXpScale = 1.30f,
                BaseSwitchWeight = 2.5f,
                StewWeight = 2.0f,
                DipWeight = 1.8f,
                IntWeight = 0.8f,
                PreferredByRulers = true,
                BaseGrowthChance = 0.20f
            };
            official.NodeTagWeights[NodeTagLibrary.Administration] = 1.0f;
            official.NodeTagWeights[NodeTagLibrary.Diplomacy] = 0.70f;
            official.NodeTagWeights[NodeTagLibrary.Settlement] = 0.35f;
            official.GrowthRewards.Add(new CareerGrowthReward("stewardship", 1f, 2.2f));
            official.GrowthRewards.Add(new CareerGrowthReward("diplomacy", 1f, 1.8f));
            Register(official);

            var scholar = new CareerAsset
            {
                Id = ScholarId,
                NameKey = "ne2.career.scholar",
                DescKey = "ne2.career.scholar_desc",
                IconPath = "ui/Icons/iconBooks",
                ActivityKey = ActScholar,
                SortOrder = 80,
                PrimaryDomain = CivDomain.Knowledge,
                CivXpScale = 1.35f,
                BaseSwitchWeight = 3.0f,
                IntWeight = 2.6f,
                DipWeight = 0.8f,
                RequiresCityLibrary = true,
                BaseGrowthChance = 0.20f
            };
            scholar.NodeTagWeights[NodeTagLibrary.Knowledge] = 1.0f;
            scholar.NodeTagWeights[NodeTagLibrary.Inheritance] = 0.65f;
            scholar.NodeTagWeights[NodeTagLibrary.Culture] = 0.50f;
            scholar.NodeTagWeights[NodeTagLibrary.Hygiene] = 0.30f;
            scholar.GrowthRewards.Add(new CareerGrowthReward("intelligence", 1f, 2.8f));
            scholar.GrowthRewards.Add(new CareerGrowthReward("diplomacy", 1f, 0.9f));
            Register(scholar);
        }

        public int GetOrCreateActivityChannel(string activityKey)
        {
            if (string.IsNullOrWhiteSpace(activityKey)) return -1;
            if (_channelByKey.TryGetValue(activityKey, out int idx)) return idx;
            idx = _channelKeys.Count;
            _channelKeys.Add(activityKey);
            _channelByKey[activityKey] = idx;
            return idx;
        }

        public int GetActivityChannel(string activityKey)
        {
            return !string.IsNullOrEmpty(activityKey) && _channelByKey.TryGetValue(activityKey, out int idx) ? idx : -1;
        }

        public bool Register(CareerAsset asset)
        {
            if (asset == null || string.IsNullOrWhiteSpace(asset.Id)) return false;
            if (_byId.ContainsKey(asset.Id)) return false;
            if (!string.IsNullOrWhiteSpace(asset.ActivityKey))
                asset.ActivityChannelIndex = GetOrCreateActivityChannel(asset.ActivityKey);

            _byId[asset.Id] = asset;
            _careers.Add(asset);
            _careers.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
            if (ModClass.I?.NodeTags != null)
                CompileAssetTagWeights(asset, ModClass.I.NodeTags);
            return true;
        }

        public void CompileTagWeights(NodeTagLibrary nodeTags)
        {
            if (nodeTags == null) return;
            for (int i = 0; i < _careers.Count; i++)
                CompileAssetTagWeights(_careers[i], nodeTags);
        }

        private static void CompileAssetTagWeights(CareerAsset asset, NodeTagLibrary nodeTags)
        {
            if (asset == null || nodeTags == null || asset.NodeTagWeights.Count == 0)
            {
                if (asset != null) asset.CompiledTagWeights = Array.Empty<KeyValuePair<int, float>>();
                return;
            }

            var list = new List<KeyValuePair<int, float>>(asset.NodeTagWeights.Count);
            foreach (var pair in asset.NodeTagWeights)
            {
                int idx = nodeTags.GetIndex(pair.Key);
                if (idx >= 0 && pair.Value > 0f)
                    list.Add(new KeyValuePair<int, float>(idx, pair.Value));
            }
            asset.CompiledTagWeights = list.ToArray();
        }

        public CareerAsset Get(string id)
        {
            return !string.IsNullOrEmpty(id) && _byId.TryGetValue(id, out var asset) ? asset : null;
        }

        public static string GetRankLocaleKey(CareerRank rank)
        {
            switch (rank)
            {
                case CareerRank.Regular: return "ne2.career.rank.regular";
                case CareerRank.Senior: return "ne2.career.rank.senior";
                case CareerRank.Elite: return "ne2.career.rank.elite";
                default: return "ne2.career.rank.intern";
            }
        }

        public static float GetRankCivMultiplier(CareerRank rank)
        {
            switch (rank)
            {
                case CareerRank.Regular: return 1.6f;
                case CareerRank.Senior: return 2.5f;
                case CareerRank.Elite: return 4.0f;
                default: return 1.0f;
            }
        }
    }
}
