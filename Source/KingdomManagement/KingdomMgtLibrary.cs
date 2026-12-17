using System;
using System.Collections.Generic;
using System.Linq;
using NewEra2.Civilization;

namespace NewEra2.KingdomManagement
{
    public enum KingdomMgtModule
    {
        PolicyAndOfficials = 0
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
        public IReadOnlyList<string> RequirementCivIds { get; }
        public string NameKey => "ne2_mgt_" + Id + "_name";
        public string DescKey => "ne2_mgt_" + Id + "_desc";

        public KingdomMgtNodeAsset(string id, string groupId, bool isDefault, params string[] requirementDevIds)
        {
            Id = id;
            GroupId = groupId;
            IsDefault = isDefault;
            RequirementDevIds = Array.AsReadOnly(requirementDevIds ?? Array.Empty<string>());
            RequirementCivIds = Array.AsReadOnly(RequirementDevIds.Select(legacyId => legacyId switch
            {
                "dev_royal_genealogy" => CivNodeLibrary.CoreScriptRitesId,
                "dev_civil_office" => CivNodeLibrary.CoreBureaucracyId,
                _ => legacyId
            }).ToArray());
        }
    }

    /// <summary>
    /// Sealed 3-group, 11-node Kingdom Management library (Direction Policy, Appointment Route, Ennoblement Rule).
    /// Registered into the shared NodeLibrary as NodeSystemKind.Management.
    /// Vanilla governance (taxes, conscription, wartime mobilization, succession, provincial edicts) is left untouched.
    /// </summary>
    public sealed class KingdomMgtLibrary
    {
        public const string GroupDirectionPolicy = "direction_policy";
        public const string GroupAppointmentRoute = "appointment_route";
        public const string GroupEnnoblementRule = "ennoblement_rule";

        public readonly List<KingdomMgtGroupAsset> Groups = new List<KingdomMgtGroupAsset>(3);
        public readonly List<KingdomMgtNodeAsset> Nodes = new List<KingdomMgtNodeAsset>(11);
        public readonly Dictionary<string, KingdomMgtNodeAsset> Dict = new Dictionary<string, KingdomMgtNodeAsset>(11, StringComparer.Ordinal);

        public void Init()
        {
            Groups.Clear();
            Nodes.Clear();
            Dict.Clear();

            AddGroup(GroupDirectionPolicy, KingdomMgtModule.PolicyAndOfficials, 0, "mgt_dir_balanced");
            AddNode("mgt_dir_balanced", GroupDirectionPolicy, isDefault: true);
            AddNode("mgt_dir_knowledge", GroupDirectionPolicy, false, "dev_civil_office");
            AddNode("mgt_dir_industry", GroupDirectionPolicy, false, "dev_civil_office");
            AddNode("mgt_dir_governance", GroupDirectionPolicy, false, "dev_civil_office");
            AddNode("mgt_dir_military", GroupDirectionPolicy, false, "dev_civil_office");

            AddGroup(GroupAppointmentRoute, KingdomMgtModule.PolicyAndOfficials, 1, "mgt_app_royal");
            AddNode("mgt_app_royal", GroupAppointmentRoute, isDefault: true);
            AddNode("mgt_app_clan", GroupAppointmentRoute, false, "dev_royal_genealogy");
            AddNode("mgt_app_merit", GroupAppointmentRoute, false, "dev_civil_office");

            AddGroup(GroupEnnoblementRule, KingdomMgtModule.PolicyAndOfficials, 2, "mgt_enn_none");
            AddNode("mgt_enn_none", GroupEnnoblementRule, isDefault: true);
            AddNode("mgt_enn_appoint", GroupEnnoblementRule, false);
            AddNode("mgt_enn_tenure", GroupEnnoblementRule, false);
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
