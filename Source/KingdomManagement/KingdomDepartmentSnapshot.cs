using System.Collections.Generic;

namespace NewEra2.KingdomManagement
{
    /// <summary>
    /// Unified read-only UI snapshot for Kingdom Management overview and all department panels.
    /// Plan 1.2 populates live native kingdom metrics plus clean defaults;
    /// Plans 1.3 and 1.5 replace the stub fields with live stateful implementations without changing UI structure.
    /// </summary>
    public sealed class KingdomOverviewSnapshot
    {
        public string KingdomName = string.Empty;
        public string CapitalName = string.Empty;
        public string ChiefAdminName = string.Empty;
        public int ChiefAdminStewardship;
        public string CultureName = string.Empty;
        public int CultureCompletedNodes;
        public int CityCount;
        public int TotalPopulation;
        public int CapitalLibraryCount;
        public bool IsAtWar;

        // Admin Center -> Kingdom Development (Plan 1.3, 1.0-style single-slot + owned grid)
        public int DevUnlockedCount;
        public int DevTotalCount;
        public float AdminEfficiencyMultiplier = 1f;
        public float GlobalLoyaltyModifier;
        public string DevSlotNodeId = string.Empty;
        public float DevSlotXp;
        public float DevSlotRequiredXp;
        public float DevLastGain;
        public int DevCorePop;
        public int DevTotalPop;
        public readonly List<KingdomDevNodeAsset> OwnedDevNodes = new List<KingdomDevNodeAsset>();

        // Admin Center -> Civil Affairs (4 groups)
        public bool DirectionPolicyUnlocked;
        public KingdomDirectionPolicy ActiveDirectionPolicy = KingdomDirectionPolicy.Balanced;
        public string ActiveDirectionPolicyKey = "ne2.policy.balanced";
        public bool ManualPolicyLocked;
        public TaxRegime ActiveTaxRegime = TaxRegime.Standard;
        public string TaxRegimeKey = "ne2_mgt_mgt_tax_standard_name";
        public bool ManualTaxLocked;
        public ConscriptionRule ActiveConscriptionRule = ConscriptionRule.Tradition;
        public string ConscriptionRuleKey = "ne2_mgt_mgt_con_tradition_name";
        public bool ManualConscriptionLocked;
        public WartimeMobilizationMode ActiveMobilizationMode = WartimeMobilizationMode.None;
        public string WartimeMobilizationKey = "ne2.mob.peacetime";
        public bool ManualMobilizationLocked;

        // Admin Center -> Noble Politics (4 groups)
        public AppointmentRoute ActiveAppointmentRoute = AppointmentRoute.RoyalFirst;
        public string AppointmentRouteKey = "ne2.appoint.royal_first";
        public bool ManualAppointmentLocked;
        public EnnoblementRule ActiveEnnoblementRule = EnnoblementRule.None;
        public string EnnoblementRuleKey = "ne2.ennoble.none";
        public bool ManualEnnoblementLocked;
        public SuccessionLaw ActiveSuccessionLaw = SuccessionLaw.Tradition;
        public string SuccessionLawKey = "ne2_mgt_mgt_suc_tradition_name";
        public bool ManualSuccessionLocked;
        public ProvincialEdict ActiveProvincialEdict = ProvincialEdict.None;
        public string ProvincialEdictKey = "ne2_mgt_mgt_prov_none_name";
        public bool ManualProvincialLocked;
        public int ClanCount;
        public int NonCapitalCityCount;
        public float AverageCityLoyalty;

        // Capital Academy (Plan 1.5)
        public bool AcademyEstablished;
        public string AcademyStatusKey = "ne2.status.not_established";
        public string ChiefScientistName = string.Empty;
        public string AcademyDirectionKey = "ne2.policy.balanced";
        public float DirectionExpMultiplier = 1f;
        public float TechGainMultiplier = 1f;
        public readonly List<CityResearchStatusSnapshot> CityResearchStatuses = new List<CityResearchStatusSnapshot>();

        // Royal Library (Plan 1.5 / 2.1)
        public bool LibraryEstablished;
        public string ChiefCulturalOfficerName = string.Empty;
        public float IntegrationSpeedMultiplier = 1f;
        public float SpreadMultiplier = 1f;
        public float SpreadStrength;
        public float SystemWideXpMultiplier = 1f;
        public float DailyLossMitigation = 0f;
        public int RecordedTechBookCount;
        public int ActiveIntegrationCount;
        public bool IsCultureDominant;
        public readonly List<LibraryIntegrationSnapshot> ActiveIntegrations = new List<LibraryIntegrationSnapshot>();
    }

    public sealed class CityResearchProjectSnapshot
    {
        public string TechnologyId = string.Empty;
        public float Experience;
        public float RequiredExperience;
    }

    public sealed class CityResearchStatusSnapshot
    {
        public long CityId;
        public string CityName = string.Empty;
        public bool IsCapital;
        public int Population;
        public float AnnualExperience;
        public int ActiveTechCount;
        public readonly List<CityResearchProjectSnapshot> Projects = new List<CityResearchProjectSnapshot>();
    }

    public sealed class LibraryIntegrationSnapshot
    {
        public string SourceCityName = string.Empty;
        public string BookId = string.Empty;
        public string DisplayTopicId = string.Empty;
        public int VolumeCount;
        public float ProgressYears;
        public float RequiredYears;
    }

    public sealed class DepartmentRowEntry
    {
        public string LabelKey;
        public string ValueText;
        public bool UseLocalizedValue;
    }

    public interface IKingdomDepartmentProvider
    {
        KingdomOverviewSnapshot BuildSnapshot(Kingdom kingdom);
        IReadOnlyList<DepartmentRowEntry> BuildExtensionDepartmentRows(Kingdom kingdom, string departmentId);
    }
}
