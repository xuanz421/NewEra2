using System;
using System.Collections.Generic;
using System.Linq;

namespace NewEra2.KingdomManagement
{
    public enum KingdomMgtModule
    {
        CivilAffairs = 0,
        NoblePolitics = 1
    }

    public sealed class KingdomMgtGroupAsset
    {
        public string Id { get; }
        public KingdomMgtModule Module { get; }
        public int SortOrder { get; }
        public string DefaultNodeId { get; }
        public string LocaleKey => "ne2_mgt_group_" + Id;

        public KingdomMgtGroupAsset(string id, KingdomMgtModule module, int sortOrder, string defaultNodeId)
        {
            Id = id;
            Module = module;
            SortOrder = sortOrder;
            DefaultNodeId = defaultNodeId;
        }
    }

    public sealed class KingdomMgtNodeAsset
    {
        public string Id { get; }
        public string GroupId { get; }
        public bool IsDefault { get; }
        public IReadOnlyList<string> RequirementDevIds { get; }
        public string NameKey => "ne2_mgt_" + Id + "_name";
        public string DescKey => "ne2_mgt_" + Id + "_desc";

        public KingdomMgtNodeAsset(string id, string groupId, bool isDefault, params string[] requirementDevIds)
        {
            Id = id;
            GroupId = groupId;
            IsDefault = isDefault;
            RequirementDevIds = Array.AsReadOnly(requirementDevIds ?? Array.Empty<string>());
        }
    }

    /// <summary>
    /// Sealed 8-group, 32-node Kingdom Management library (4 Civil Affairs + 4 Noble Politics).
    /// Registered into the shared NodeLibrary as NodeSystemKind.Management.
    /// </summary>
    public sealed class KingdomMgtLibrary
    {
        public const string GroupDirectionPolicy = "direction_policy";
        public const string GroupTaxRegime = "tax_regime";
        public const string GroupConscriptionRule = "conscription_rule";
        public const string GroupWartimeMobilization = "wartime_mobilization";
        public const string GroupAppointmentRoute = "appointment_route";
        public const string GroupEnnoblementRule = "ennoblement_rule";
        public const string GroupSuccessionLaw = "succession_law";
        public const string GroupProvincialEdict = "provincial_edict";

        public readonly List<KingdomMgtGroupAsset> Groups = new List<KingdomMgtGroupAsset>(8);
        public readonly List<KingdomMgtNodeAsset> Nodes = new List<KingdomMgtNodeAsset>(32);
        public readonly Dictionary<string, KingdomMgtNodeAsset> Dict = new Dictionary<string, KingdomMgtNodeAsset>(32, StringComparer.Ordinal);

        public void Init()
        {
            Groups.Clear();
            Nodes.Clear();
            Dict.Clear();

            // Civil Affairs (4 groups)
            AddGroup(GroupDirectionPolicy, KingdomMgtModule.CivilAffairs, 0, "mgt_dir_balanced");
            AddNode("mgt_dir_balanced", GroupDirectionPolicy, isDefault: true);
            AddNode("mgt_dir_knowledge", GroupDirectionPolicy, false, "dev_civil_office");
            AddNode("mgt_dir_industry", GroupDirectionPolicy, false, "dev_civil_office");
            AddNode("mgt_dir_governance", GroupDirectionPolicy, false, "dev_civil_office");
            AddNode("mgt_dir_military", GroupDirectionPolicy, false, "dev_civil_office");

            AddGroup(GroupTaxRegime, KingdomMgtModule.CivilAffairs, 1, "mgt_tax_standard");
            AddNode("mgt_tax_standard", GroupTaxRegime, isDefault: true);
            AddNode("mgt_tax_low", GroupTaxRegime, false, "dev_tax_census");
            AddNode("mgt_tax_high", GroupTaxRegime, false, "dev_tax_census");

            AddGroup(GroupConscriptionRule, KingdomMgtModule.CivilAffairs, 2, "mgt_con_tradition");
            AddNode("mgt_con_tradition", GroupConscriptionRule, isDefault: true);
            AddNode("mgt_con_male", GroupConscriptionRule, false, "dev_muster_roll");
            AddNode("mgt_con_female", GroupConscriptionRule, false, "dev_muster_roll");
            AddNode("mgt_con_universal", GroupConscriptionRule, false, "dev_legal_code");

            AddGroup(GroupWartimeMobilization, KingdomMgtModule.CivilAffairs, 3, "mgt_mob_standard");
            AddNode("mgt_mob_standard", GroupWartimeMobilization, isDefault: true);
            AddNode("mgt_mob_home_defense", GroupWartimeMobilization, false, "dev_muster_roll");
            AddNode("mgt_mob_war_economy", GroupWartimeMobilization, false, "dev_civil_office");
            AddNode("mgt_mob_levy_40", GroupWartimeMobilization, false, "dev_legal_code");
            AddNode("mgt_mob_levy_65", GroupWartimeMobilization, false, "dev_royal_chancery");

            // Noble Politics (4 groups)
            AddGroup(GroupAppointmentRoute, KingdomMgtModule.NoblePolitics, 4, "mgt_app_royal");
            AddNode("mgt_app_royal", GroupAppointmentRoute, isDefault: true);
            AddNode("mgt_app_clan", GroupAppointmentRoute, false, "dev_royal_genealogy");
            AddNode("mgt_app_merit", GroupAppointmentRoute, false, "dev_civil_office");

            AddGroup(GroupEnnoblementRule, KingdomMgtModule.NoblePolitics, 5, "mgt_enn_none");
            AddNode("mgt_enn_none", GroupEnnoblementRule, isDefault: true);
            AddNode("mgt_enn_appoint", GroupEnnoblementRule, false);
            AddNode("mgt_enn_tenure", GroupEnnoblementRule, false);

            AddGroup(GroupSuccessionLaw, KingdomMgtModule.NoblePolitics, 6, "mgt_suc_tradition");
            AddNode("mgt_suc_tradition", GroupSuccessionLaw, isDefault: true);
            AddNode("mgt_suc_oldest", GroupSuccessionLaw, false, "dev_royal_genealogy");
            AddNode("mgt_suc_youngest", GroupSuccessionLaw, false, "dev_royal_genealogy");
            AddNode("mgt_suc_martial", GroupSuccessionLaw, false, "dev_legal_code");
            AddNode("mgt_suc_merit", GroupSuccessionLaw, false, "dev_legal_code");

            AddGroup(GroupProvincialEdict, KingdomMgtModule.NoblePolitics, 7, "mgt_prov_none");
            AddNode("mgt_prov_none", GroupProvincialEdict, isDefault: true);
            AddNode("mgt_prov_liaison", GroupProvincialEdict, false, "dev_diplomacy_envoy");
            AddNode("mgt_prov_harmony", GroupProvincialEdict, false, "dev_diplomacy_envoy");
            AddNode("mgt_prov_inspect", GroupProvincialEdict, false, "dev_royal_chancery");
        }

        public KingdomMgtNodeAsset Get(string id)
            => !string.IsNullOrEmpty(id) && Dict.TryGetValue(id, out var node) ? node : null;

        private void AddGroup(string id, KingdomMgtModule module, int sortOrder, string defaultNodeId)
        {
            Groups.Add(new KingdomMgtGroupAsset(id, module, sortOrder, defaultNodeId));
        }

        private void AddNode(string id, string groupId, bool isDefault, params string[] reqDevIds)
        {
            var node = new KingdomMgtNodeAsset(id, groupId, isDefault, reqDevIds);
            Nodes.Add(node);
            Dict[id] = node;
        }
    }
}
