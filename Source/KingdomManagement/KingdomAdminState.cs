using System;
using System.Collections.Generic;
using NewEra2.Civilization;
using NewEra2.Const;

namespace NewEra2.KingdomManagement
{
    public sealed class KingdomAdminState
    {
        public bool Initialized;
        public int LastProcessedYear = int.MinValue;

        public readonly HashSet<string> OwnedDevNodes = new HashSet<string>();
        internal readonly HashSet<string> LegacyPermissions = new HashSet<string>();

        // Policy & Officials (3 groups: Direction Policy, Appointment Route, Ennoblement Rule)
        public KingdomDirectionPolicy DirectionPolicy = KingdomDirectionPolicy.Balanced;
        public int LastPolicyChangeYear = int.MinValue;
        public bool ManualPolicyLocked;
        public KingdomDirectionPolicy LockedPolicy;
        public AppointmentRoute AppointmentRoute = AppointmentRoute.RoyalFirst;
        public bool ManualAppointmentLocked;
        public AppointmentRoute LockedRoute;
        public EnnoblementRule EnnoblementRule = EnnoblementRule.None;
        public bool ManualEnnoblementLocked;
        public long LastDecisionKingId = -1L;
        public int LastNobleDecisionYear = int.MinValue;

        // Chief Officer tracking (appointed via Noble Politics; consumed by Plan 1.5)
        public long ChiefScientistActorId = -1L;
        public int ChiefScientistAppointedYear = int.MinValue;
        public long ChiefCulturalOfficerActorId = -1L;
        public int ChiefCulturalOfficerAppointedYear = int.MinValue;
        public readonly HashSet<long> EnnobledChiefIds = new HashSet<long>();

        public void LoadFrom(Kingdom kingdom)
        {
            OwnedDevNodes.Clear();
            LegacyPermissions.Clear();
            EnnobledChiefIds.Clear();

            if (kingdom?.data == null)
            {
                Initialized = true;
                return;
            }

            kingdom.data.get(Ne2Const.DataKingdomInitialized, out bool init, false);
            kingdom.data.get(Ne2Const.DataKingdomLastYear, out int lastYear, int.MinValue);
            kingdom.data.get(Ne2Const.DataKingdomDevOwned, out string ownedRaw, string.Empty);
            kingdom.data.get(Ne2Const.DataKingdomLegacyPermissions, out string permissions, string.Empty);
            kingdom.data.get(Ne2Const.DataKingdomDevSlotNode, out string slotNode, string.Empty);
            kingdom.data.get(Ne2Const.DataKingdomDevSlotReq, out float slotReq, 0f);
            kingdom.data.get(Ne2Const.DataKingdomDevXp, out float slotXp, 0f);
            kingdom.data.get(Ne2Const.DataKingdomPolicy, out int policyInt, (int)KingdomDirectionPolicy.Balanced);
            kingdom.data.get(Ne2Const.DataKingdomPolicyYear, out int policyYear, int.MinValue);
            kingdom.data.get(Ne2Const.DataKingdomPolicyManual, out bool policyManual, false);
            kingdom.data.get(Ne2Const.DataKingdomAppointment, out int appointInt, (int)AppointmentRoute.RoyalFirst);
            kingdom.data.get(Ne2Const.DataKingdomAppointmentManual, out bool appointManual, false);
            kingdom.data.get(Ne2Const.DataKingdomEnnoblement, out int ennobleInt, (int)EnnoblementRule.None);
            kingdom.data.get(Ne2Const.DataKingdomEnnoblementManual, out bool ennobleManual, false);
            kingdom.data.get(Ne2Const.DataKingdomDecisionKingId, out long decKingId, -1L);
            kingdom.data.get(Ne2Const.DataKingdomNobleDecisionYear, out int nobleDecYr, int.MinValue);
            kingdom.data.get(Ne2Const.DataKingdomChiefScientistId, out long sciId, -1L);
            kingdom.data.get(Ne2Const.DataKingdomChiefScientistYear, out int sciYr, int.MinValue);
            kingdom.data.get(Ne2Const.DataKingdomChiefCulturalId, out long culId, -1L);
            kingdom.data.get(Ne2Const.DataKingdomChiefCulturalYear, out int culYr, int.MinValue);
            kingdom.data.get(Ne2Const.DataKingdomEnnobledChiefs, out string ennobledRaw, string.Empty);

            Initialized = init;
            LastProcessedYear = lastYear;
            CivTreeState.DeserializeOwned(ownedRaw, OwnedDevNodes);
            if (!string.IsNullOrEmpty(slotNode))
            {
                kingdom.data.set(Ne2Const.DataKingdomLegacySlot, slotNode);
                kingdom.data.set(Ne2Const.DataKingdomLegacySlotCost, slotReq);
                kingdom.data.set(Ne2Const.DataKingdomLegacySlotXp, slotXp);
                kingdom.data.set(Ne2Const.DataKingdomLegacySlotCity, -1L);
            }
            if (!string.IsNullOrEmpty(slotNode) || slotReq != 0f || slotXp != 0f)
            {
                kingdom.data.set(Ne2Const.DataKingdomDevSlotNode, string.Empty);
                kingdom.data.set(Ne2Const.DataKingdomDevSlotReq, 0f);
                kingdom.data.set(Ne2Const.DataKingdomDevXp, 0f);
            }
            if (string.IsNullOrEmpty(permissions))
            {
                foreach (string id in OwnedDevNodes)
                    if (id == "dev_dense_quarters" || id == "dev_writing_lib_plan" || id == "dev_scholarship"
                        || id == "dev_chronicles" || id == "dev_academy_system" || id == "dev_royal_genealogy"
                        || id == "dev_civil_office") LegacyPermissions.Add(id);
                kingdom.data.set(Ne2Const.DataKingdomLegacyPermissions, "1|" + CivTreeState.SerializeOwned(LegacyPermissions));
            }
            else if (permissions.StartsWith("1|", StringComparison.Ordinal))
                CivTreeState.DeserializeOwned(permissions.Substring(2), LegacyPermissions);

            DirectionPolicy = Enum.IsDefined(typeof(KingdomDirectionPolicy), policyInt)
                ? (KingdomDirectionPolicy)policyInt
                : KingdomDirectionPolicy.Balanced;
            LastPolicyChangeYear = policyYear;
            ManualPolicyLocked = policyManual;
            kingdom.data.get(Ne2Const.DataKingdomPolicyTarget, out int policyTarget, (int)DirectionPolicy);
            LockedPolicy = policyManual && Enum.IsDefined(typeof(KingdomDirectionPolicy), policyTarget)
                ? (KingdomDirectionPolicy)policyTarget : DirectionPolicy;

            AppointmentRoute = Enum.IsDefined(typeof(AppointmentRoute), appointInt)
                ? (AppointmentRoute)appointInt
                : AppointmentRoute.RoyalFirst;
            ManualAppointmentLocked = appointManual;
            kingdom.data.get(Ne2Const.DataKingdomAppointmentTarget, out int routeTarget, (int)AppointmentRoute);
            LockedRoute = appointManual && Enum.IsDefined(typeof(AppointmentRoute), routeTarget)
                ? (AppointmentRoute)routeTarget : AppointmentRoute;

            EnnoblementRule = Enum.IsDefined(typeof(EnnoblementRule), ennobleInt)
                ? (EnnoblementRule)ennobleInt
                : EnnoblementRule.None;
            ManualEnnoblementLocked = ennobleManual;
            LastDecisionKingId = decKingId;
            LastNobleDecisionYear = nobleDecYr;

            ChiefScientistActorId = sciId;
            ChiefScientistAppointedYear = sciYr;
            ChiefCulturalOfficerActorId = culId;
            ChiefCulturalOfficerAppointedYear = culYr;
            DeserializeLongSet(ennobledRaw, EnnobledChiefIds);

            if (!Initialized)
            {
                Initialized = true;
                SaveTo(kingdom);
            }
        }

        public void SaveTo(Kingdom kingdom)
        {
            if (kingdom?.data == null) return;
            kingdom.data.set(Ne2Const.DataKingdomInitialized, Initialized);
            kingdom.data.set(Ne2Const.DataKingdomLastYear, LastProcessedYear);
            kingdom.data.set(Ne2Const.DataKingdomDevOwned, CivTreeState.SerializeOwned(OwnedDevNodes));
            kingdom.data.set(Ne2Const.DataKingdomPolicy, (int)DirectionPolicy);
            kingdom.data.set(Ne2Const.DataKingdomPolicyYear, LastPolicyChangeYear);
            kingdom.data.set(Ne2Const.DataKingdomPolicyManual, ManualPolicyLocked);
            kingdom.data.set(Ne2Const.DataKingdomPolicyTarget, (int)(ManualPolicyLocked ? LockedPolicy : DirectionPolicy));
            kingdom.data.set(Ne2Const.DataKingdomAppointment, (int)AppointmentRoute);
            kingdom.data.set(Ne2Const.DataKingdomAppointmentManual, ManualAppointmentLocked);
            kingdom.data.set(Ne2Const.DataKingdomAppointmentTarget, (int)(ManualAppointmentLocked ? LockedRoute : AppointmentRoute));
            kingdom.data.set(Ne2Const.DataKingdomEnnoblement, (int)EnnoblementRule);
            kingdom.data.set(Ne2Const.DataKingdomEnnoblementManual, ManualEnnoblementLocked);
            kingdom.data.set(Ne2Const.DataKingdomDecisionKingId, LastDecisionKingId);
            kingdom.data.set(Ne2Const.DataKingdomNobleDecisionYear, LastNobleDecisionYear);
            kingdom.data.set(Ne2Const.DataKingdomChiefScientistId, ChiefScientistActorId);
            kingdom.data.set(Ne2Const.DataKingdomChiefScientistYear, ChiefScientistAppointedYear);
            kingdom.data.set(Ne2Const.DataKingdomChiefCulturalId, ChiefCulturalOfficerActorId);
            kingdom.data.set(Ne2Const.DataKingdomChiefCulturalYear, ChiefCulturalOfficerAppointedYear);
            kingdom.data.set(Ne2Const.DataKingdomEnnobledChiefs, SerializeLongSet(EnnobledChiefIds));
        }

        public static string SerializeLongSet(HashSet<long> ids)
        {
            if (ids == null || ids.Count == 0) return string.Empty;
            var sorted = new List<long>(ids);
            sorted.Sort();
            return string.Join(",", sorted);
        }

        public static void DeserializeLongSet(string raw, HashSet<long> target)
        {
            target.Clear();
            if (string.IsNullOrWhiteSpace(raw)) return;
            string[] parts = raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                if (long.TryParse(part.Trim(), out long id) && id >= 0)
                    target.Add(id);
            }
        }
    }

    /// <summary>
    /// Lifecycle-scoped cache mapping Kingdom ID -> KingdomAdminState.
    /// </summary>
    public sealed class KingdomAdminManager
    {
        private readonly Dictionary<long, KingdomAdminState> _states = new Dictionary<long, KingdomAdminState>();

        public KingdomAdminState Get(Kingdom kingdom)
        {
            if (kingdom == null || kingdom.isRekt()) return null;
            long id = kingdom.getID();
            if (_states.TryGetValue(id, out var state)) return state;
            state = new KingdomAdminState();
            state.LoadFrom(kingdom);
            _states[id] = state;
            return state;
        }

        public void Remove(Kingdom kingdom)
        {
            if (kingdom == null || kingdom.data == null) return;
            _states.Remove(kingdom.getID());
        }

        public void Clear() => _states.Clear();
    }
}
