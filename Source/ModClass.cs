using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NeoModLoader.api;
using NewEra2.Books;
using NewEra2.Careers;
using NewEra2.CityResearch;
using NewEra2.Civilization;
using NewEra2.Clans;
using NewEra2.Const;
using NewEra2.Core;
using NewEra2.Gameplay;
using NewEra2.History;
using NewEra2.KingdomManagement;
using NewEra2.Patch;

namespace NewEra2
{
    /// <summary>
    /// New Era 2.0 entry point (clean independent codebase isolated from 1.x).
    /// </summary>
    public class ModClass : BasicMod<ModClass>
    {
        public CivNodeLibrary CivNodeLibrary { get; private set; }
        public CivTreeManager CivTreeManager { get; private set; }
        public ICivExperienceProvider CivExperienceProvider { get; private set; }
        public CivTreeSystem CivTreeSystem { get; private set; }
        public KingdomDevLibrary KingdomDevLibrary { get; private set; }
        public KingdomMgtLibrary KingdomMgtLibrary { get; private set; }
        public KingdomAdminManager KingdomAdminManager { get; private set; }
        public KingdomAdminSystem KingdomAdminSystem { get; private set; }
        public KingdomInstitutionsSystem KingdomInstitutions { get; private set; }
        public KingdomDepartmentRegistry KingdomDepartments { get; private set; }
        public IKingdomDepartmentProvider KingdomDepartmentProvider { get; private set; }
        public NodeTagLibrary NodeTags { get; private set; }
        public NodeLibrary Nodes { get; private set; }
        public CityTechnologyLibrary CityTechnologies { get; private set; }
        public CityTechnologySystem CityTechnologySystem { get; private set; }
        public ICityBooks CityBooks { get; private set; }
        public ClanAffairLibrary ClanAffairLibrary { get; private set; }
        public ClanAffairsManager ClanAffairsManager { get; private set; }
        public ClanAffairsSystem ClanAffairsSystem { get; private set; }
        public CareerLifespanRules CareerLifespanRules { get; private set; }
        public CareerLibrary CareerLibrary { get; private set; }
        public CareerSystem CareerSystem { get; private set; }
        public Ne2HistorySystem HistorySystem { get; private set; }
        public Ne2YearlyDriver YearlyDriver { get; private set; }

        private float _civXpFactor = 1f;
        private float _divineGuidanceFactor = 1f;

        protected override void OnModLoad()
        {
            Ne2BookTypes.Init();
            Ne2VanillaTraitRetirement.RetireAcquiredCultureTraits();
            Ne2KnowledgeRules.InstallVanillaBookGates();
            Ne2KingdomGovernanceLoyalty.RegisterLoyaltyAsset();
            ClanAffairsSystem.ApplyVanillaBaseline();

            NodeTags = new NodeTagLibrary();
            NodeTags.InitDefaults();

            CareerLifespanRules = new CareerLifespanRules();
            CareerLifespanRules.InitDefaults();
            CareerLifespanRules.ApplyToVanillaActorAssets();
            CareerLibrary = new CareerLibrary();
            CareerLibrary.InitDefaults();
            CareerLibrary.CompileTagWeights(NodeTags);

            CivNodeLibrary = new CivNodeLibrary { id = "ne2_civ_nodes" };
            CivNodeLibrary.Init();

            CivTreeManager = new CivTreeManager(CivNodeLibrary);
            CivTreeSystem = new CivTreeSystem(CivNodeLibrary, CivTreeManager, new DefaultCivExperienceProvider());

            KingdomDevLibrary = new KingdomDevLibrary();
            KingdomDevLibrary.Init();
            KingdomMgtLibrary = new KingdomMgtLibrary();
            KingdomMgtLibrary.Init();
            KingdomAdminManager = new KingdomAdminManager();
            KingdomAdminSystem = new KingdomAdminSystem(KingdomDevLibrary, KingdomAdminManager, CivTreeManager);

            KingdomDepartments = new KingdomDepartmentRegistry();
            KingdomDepartmentProvider = new DefaultKingdomDepartmentProvider();

            ClanAffairLibrary = new ClanAffairLibrary();
            ClanAffairLibrary.InitDefaults();
            ClanAffairsManager = new ClanAffairsManager();
            ClanAffairsSystem = new ClanAffairsSystem(ClanAffairLibrary, ClanAffairsManager, KingdomAdminManager);
            KingdomAdminSystem.AttachClanSystem(ClanAffairsSystem);
            KingdomAdminSystem.OnCommonerChiefEligibleForEnnoblement += ClanAffairsSystem.HandleCommonerChiefEnnoblement;

            CareerSystem = new CareerSystem(CareerLibrary, CareerLifespanRules, KingdomAdminManager);
            HistorySystem = new Ne2HistorySystem();
            HistorySystem.RegisterWorldLogAssets();
            InitializeCityResearch();
            SyncFromModConfig();

            CivTreeSystem.OnNodeCompleted += HistorySystem.OnCivNodeCompleted;
            CivTreeSystem.OnEraAdvanced += HistorySystem.OnCultureEraAdvanced;
            KingdomAdminSystem.OnManagementApplied += HistorySystem.RecordManagement;
            KingdomAdminSystem.OnChiefChanged += HistorySystem.OnChiefChanged;
            ClanAffairsSystem.OnChiefClanFounded += HistorySystem.OnChiefClanFounded;
            CityTechnologySystem.OnBreakthrough += HistorySystem.OnCityTechCompleted;

            YearlyDriver = new Ne2YearlyDriver();
            YearlyDriver.Register(CityTechnologySystem.PrepareCultureFeedback);
            YearlyDriver.Register(CareerSystem.ProcessYear);
            YearlyDriver.Register(CivTreeSystem.ProcessYear);
            YearlyDriver.Register(ClanAffairsSystem.ProcessYear);
            YearlyDriver.Register(KingdomAdminSystem.ProcessYear);
            YearlyDriver.Register(CityTechnologySystem.ProcessYear);
            YearlyDriver.Register(KingdomInstitutions.ProcessYear);

            Harmony.CreateAndPatchAll(Assembly.GetExecutingAssembly(), Ne2Const.HarmonyId);
            UI.Ne2PowerTab.Ensure();

#if NE2_TESTS
            Tests.CivTreeValidation.RunAll(CivNodeLibrary);
            Tests.KingdomPanelsValidation.RunAll(KingdomDepartments);
            Tests.KingdomAdminValidation.RunAll(KingdomDevLibrary);
            Tests.NodeLibraryValidation.RunAll(Nodes);
            Tests.ClanSystemValidation.RunAll(ClanAffairLibrary);
            Tests.CareerSystemValidation.RunAll(CareerLibrary, CareerLifespanRules);
            Tests.Content24Validation.RunAll(this);
            Tests.Ne2AcceptanceProbe.RunIfRequested();
#endif

            LogInfo($"NewEra2 loaded: {CivNodeLibrary.list.Count} civ, {KingdomDevLibrary.List.Count} dev, {KingdomMgtLibrary.Nodes.Count} mgt, {CityTechnologies.Technologies.Count} tech ({Nodes.Count} total nodes).");
        }

        private void InitializeCityResearch()
        {
            Nodes = new NodeLibrary();
            foreach (var node in CivNodeLibrary.list)
                Nodes.Add(node.id, NodeSystemKind.Civilization, node, node.Requirements);
            foreach (var node in KingdomDevLibrary.List)
            {
                var requirements = new List<string>(node.requirement_ids);
                if (node.required_civ_node_ids != null && node.required_civ_node_ids.Count > 0)
                {
                    for (int i = 0; i < node.required_civ_node_ids.Count; i++)
                    {
                        string civId = node.required_civ_node_ids[i];
                        if (!string.IsNullOrEmpty(civId) && !requirements.Contains(civId))
                            requirements.Add(civId);
                    }
                }
                else if (!string.IsNullOrEmpty(node.required_civ_node_id) && !requirements.Contains(node.required_civ_node_id))
                {
                    requirements.Add(node.required_civ_node_id);
                }
                Nodes.Add(node.id, NodeSystemKind.Development, node, requirements);
            }
            foreach (var mgt in KingdomMgtLibrary.Nodes)
                Nodes.Add(mgt.Id, NodeSystemKind.Management, mgt, mgt.RequirementCivIds);
            CityTechnologies = new CityTechnologyLibrary(Nodes);
            RegisterCityTechnologies(CityTechnologies);
            Nodes.LinkAssets();

            CityBooks = CreateCityBooks();
            KingdomInstitutions = new KingdomInstitutionsSystem(
                KingdomAdminManager, KingdomAdminSystem, KingdomDevLibrary, CityBooks);
            KingdomAdminSystem.AttachInstitutions(KingdomInstitutions);

            CityTechnologySystem = new CityTechnologySystem(CityTechnologies, KingdomAdminSystem,
                KingdomDevLibrary, CivTreeManager, CityBooks);
            CityTechnologySystem.AttachInstitutions(KingdomInstitutions);
            CityTechnologySystem.SetResearchRateProvider(KingdomInstitutions.GetCityResearchDirectionMultiplier);
            KingdomInstitutions.AttachCityTechnologySystem(CityTechnologySystem);

            CivExperienceProvider = new KingdomCivExperienceProvider(KingdomAdminManager, KingdomInstitutions);
            CivTreeSystem.SetExperienceProvider(CivExperienceProvider);
            CivTreeSystem.SetFeedbackProvider(CityTechnologySystem.GetCultureFeedback);
        }

        protected virtual void RegisterCityTechnologies(CityTechnologyLibrary library) => library.AddDefaults();

        protected virtual ICityBooks CreateCityBooks() => new NativeCityBooks();

        public void SetKingdomDepartmentProvider(IKingdomDepartmentProvider provider)
        {
            if (provider != null) KingdomDepartmentProvider = provider;
        }

        private void Update()
        {
#if NE2_TESTS
            Tests.Ne2AcceptanceProbe.Update();
#endif
            YearlyDriver?.Update();
        }

        internal void OnWorldStart()
        {
            UI.Ne2PowerTab.Ensure();
            ClanAffairsSystem.ApplyVanillaBaseline();
            CareerLifespanRules?.ApplyToVanillaActorAssets();
            SyncFromModConfig();
            ResetRuntimeState();
        }

        internal void OnWorldClear()
        {
            ResetRuntimeState();
        }

        private void ResetRuntimeState()
        {
            CivTreeManager?.Clear();
            KingdomAdminManager?.Clear();
            KingdomInstitutions?.Clear();
            CityTechnologySystem?.Clear();
            CityBooks?.Clear();
            ClanAffairsManager?.Clear();
            CareerSystem?.Clear();
            HistorySystem?.Clear();
            YearlyDriver?.Reset();
        }

        public float GetCivXpFactor() => _civXpFactor;
        public float GetDivineGuidanceFactor() => _divineGuidanceFactor;

        public void SetConfigFactors(float civXpFactor, float divineGuidanceFactor)
        {
            _civXpFactor = civXpFactor > 0f ? civXpFactor : 1f;
            _divineGuidanceFactor = divineGuidanceFactor > 0f ? divineGuidanceFactor : 1f;
        }

        public void SetDisableImmortality(bool disableImmortality)
        {
            if (CareerSystem != null)
                CareerSystem.DisableImmortality = disableImmortality;
        }

        public void SyncFromModConfig()
        {
            try
            {
                var cfg = GetConfig();
                if (cfg == null) return;
                var group = cfg["Default"];
                if (group == null) return;
                if (group.ContainsKey("NE2_CIV_XP_FACTOR"))
                    _civXpFactor = group["NE2_CIV_XP_FACTOR"].FloatVal > 0f ? group["NE2_CIV_XP_FACTOR"].FloatVal : 1f;
                if (group.ContainsKey("NE2_DIVINE_GUIDANCE"))
                    _divineGuidanceFactor = group["NE2_DIVINE_GUIDANCE"].FloatVal > 0f ? group["NE2_DIVINE_GUIDANCE"].FloatVal : 1f;
                if (group.ContainsKey("NE2_FOUNDATION_DECAY") && CityTechnologySystem != null)
                {
                    float factor = group["NE2_FOUNDATION_DECAY"].FloatVal;
                    CityTechnologySystem.FoundationDecayFactor = factor >= 0f && factor <= 3f ? factor : 1f;
                }
                if (group.ContainsKey("NE2_DISABLE_IMMORTALITY") && CareerSystem != null)
                    CareerSystem.DisableImmortality = group["NE2_DISABLE_IMMORTALITY"].BoolVal;
            }
            catch
            {
                // Ignore when running outside NML config lifecycle
            }
        }
    }
}
