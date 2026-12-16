using System;
using System.Collections.Generic;
using NewEra2.Civilization;
using NewEra2.Const;

namespace NewEra2.KingdomManagement
{
    /// <summary>
    /// Per-kingdom persistent state for Plan 1.3.
    /// Kingdom Development follows 1.0's single-slot research model (SlotNodeId, SlotRequiredXp, SlotXp, OwnedDevNodes)
    /// persisted on Kingdom.data using isolated ne2_k_* keys.
    /// </summary>
    public sealed class KingdomAdminState
    {
        public bool Initialized;
        public int LastProcessedYear = int.MinValue;

        // Kingdom Development (1.0-style single-slot automatic research + owned nodes)
        public readonly HashSet<string> OwnedDevNodes = new HashSet<string>();
        public string SlotNodeId = string.Empty;
        public float SlotRequiredXp;
        public float SlotXp;

        // Runtime-only last annual settlement diagnostics (mirrors 1.0 CultureExtend)
        public float LastDevGain;
        public int LastDevCorePop;
        public int LastDevTotalPop;

        // Civil Affairs (4 groups)
        public KingdomDirectionPolicy DirectionPolicy = KingdomDirectionPolicy.Balanced;
        public int LastPolicyChangeYear = int.MinValue;
        public bool ManualPolicyLocked;
        public TaxRegime TaxRegime = TaxRegime.Standard;
        public bool ManualTaxLocked;
        public ConscriptionRule ConscriptionRule = ConscriptionRule.Tradition;
        public bool ManualConscriptionLocked;
        public WartimeMobilizationMode WartimeMobilization = WartimeMobilizationMode.None;
        public bool ManualMobilizationLocked;

        // Noble Politics (4 groups)
        public AppointmentRoute AppointmentRoute = AppointmentRoute.RoyalFirst;
        public bool ManualAppointmentLocked;
        public EnnoblementRule EnnoblementRule = EnnoblementRule.None;
        public bool ManualEnnoblementLocked;
        public SuccessionLaw SuccessionLaw = SuccessionLaw.Tradition;
        public bool ManualSuccessionLocked;
        public ProvincialEdict ProvincialEdict = ProvincialEdict.None;
        public bool ManualProvincialLocked;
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
            EnnobledChiefIds.Clear();
            LastDevGain = 0f;
            LastDevCorePop = 0;
            LastDevTotalPop = 0;

            if (kingdom?.data == null)
            {
                Initialized = true;
                return;
            }

            kingdom.data.get(Ne2Const.DataKingdomInitialized, out bool init, false);
            kingdom.data.get(Ne2Const.DataKingdomLastYear, out int lastYear, int.MinValue);
            kingdom.data.get(Ne2Const.DataKingdomDevOwned, out string ownedRaw, string.Empty);
            kingdom.data.get(Ne2Const.DataKingdomDevSlotNode, out string slotNode, string.Empty);
            kingdom.data.get(Ne2Const.DataKingdomDevSlotReq, out float slotReq, 0f);
            kingdom.data.get(Ne2Const.DataKingdomDevXp, out float slotXp, 0f);
            kingdom.data.get(Ne2Const.DataKingdomPolicy, out int policyInt, (int)KingdomDirectionPolicy.Balanced);
            kingdom.data.get(Ne2Const.DataKingdomPolicyYear, out int policyYear, int.MinValue);
            kingdom.data.get(Ne2Const.DataKingdomPolicyManual, out bool policyManual, false);
            kingdom.data.get(Ne2Const.DataKingdomMobilization, out int mobInt, (int)WartimeMobilizationMode.None);
            kingdom.data.get(Ne2Const.DataKingdomMobilizationManual, out bool mobManual, false);
            kingdom.data.get(Ne2Const.DataKingdomTax, out int taxInt, (int)TaxRegime.Standard);
            kingdom.data.get(Ne2Const.DataKingdomTaxManual, out bool taxManual, false);
            kingdom.data.get(Ne2Const.DataKingdomConscription, out int conInt, (int)ConscriptionRule.Tradition);
            kingdom.data.get(Ne2Const.DataKingdomConscriptionManual, out bool conManual, false);
            kingdom.data.get(Ne2Const.DataKingdomAppointment, out int appointInt, (int)AppointmentRoute.RoyalFirst);
            kingdom.data.get(Ne2Const.DataKingdomAppointmentManual, out bool appointManual, false);
            kingdom.data.get(Ne2Const.DataKingdomEnnoblement, out int ennobleInt, (int)EnnoblementRule.None);
            kingdom.data.get(Ne2Const.DataKingdomEnnoblementManual, out bool ennobleManual, false);
            kingdom.data.get(Ne2Const.DataKingdomSuccession, out int sucInt, (int)SuccessionLaw.Tradition);
            kingdom.data.get(Ne2Const.DataKingdomSuccessionManual, out bool sucManual, false);
            kingdom.data.get(Ne2Const.DataKingdomProvincialEdict, out int provInt, (int)ProvincialEdict.None);
            kingdom.data.get(Ne2Const.DataKingdomProvincialManual, out bool provManual, false);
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
            SlotNodeId = slotNode ?? string.Empty;
            SlotRequiredXp = slotReq > 0f && !float.IsNaN(slotReq) ? slotReq : 0f;
            SlotXp = slotXp > 0f && !float.IsNaN(slotXp) ? slotXp : 0f;

            DirectionPolicy = Enum.IsDefined(typeof(KingdomDirectionPolicy), policyInt)
                ? (KingdomDirectionPolicy)policyInt
                : KingdomDirectionPolicy.Balanced;
            LastPolicyChangeYear = policyYear;
            ManualPolicyLocked = policyManual;

            WartimeMobilization = Enum.IsDefined(typeof(WartimeMobilizationMode), mobInt)
                ? (WartimeMobilizationMode)mobInt
                : WartimeMobilizationMode.None;
            ManualMobilizationLocked = mobManual;

            TaxRegime = Enum.IsDefined(typeof(TaxRegime), taxInt)
                ? (TaxRegime)taxInt
                : TaxRegime.Standard;
            ManualTaxLocked = taxManual;

            ConscriptionRule = Enum.IsDefined(typeof(ConscriptionRule), conInt)
                ? (ConscriptionRule)conInt
                : ConscriptionRule.Tradition;
            ManualConscriptionLocked = conManual;

            AppointmentRoute = Enum.IsDefined(typeof(AppointmentRoute), appointInt)
                ? (AppointmentRoute)appointInt
                : AppointmentRoute.RoyalFirst;
            ManualAppointmentLocked = appointManual;

            EnnoblementRule = Enum.IsDefined(typeof(EnnoblementRule), ennobleInt)
                ? (EnnoblementRule)ennobleInt
                : EnnoblementRule.None;
            ManualEnnoblementLocked = ennobleManual;

            SuccessionLaw = Enum.IsDefined(typeof(SuccessionLaw), sucInt)
                ? (SuccessionLaw)sucInt
                : SuccessionLaw.Tradition;
            ManualSuccessionLocked = sucManual;

            ProvincialEdict = Enum.IsDefined(typeof(ProvincialEdict), provInt)
                ? (ProvincialEdict)provInt
                : ProvincialEdict.None;
            ManualProvincialLocked = provManual;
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
            kingdom.data.set(Ne2Const.DataKingdomDevSlotNode, SlotNodeId ?? string.Empty);
            kingdom.data.set(Ne2Const.DataKingdomDevSlotReq, SlotRequiredXp);
            kingdom.data.set(Ne2Const.DataKingdomDevXp, SlotXp);
            kingdom.data.set(Ne2Const.DataKingdomPolicy, (int)DirectionPolicy);
            kingdom.data.set(Ne2Const.DataKingdomPolicyYear, LastPolicyChangeYear);
            kingdom.data.set(Ne2Const.DataKingdomPolicyManual, ManualPolicyLocked);
            kingdom.data.set(Ne2Const.DataKingdomMobilization, (int)WartimeMobilization);
            kingdom.data.set(Ne2Const.DataKingdomMobilizationManual, ManualMobilizationLocked);
            kingdom.data.set(Ne2Const.DataKingdomTax, (int)TaxRegime);
            kingdom.data.set(Ne2Const.DataKingdomTaxManual, ManualTaxLocked);
            kingdom.data.set(Ne2Const.DataKingdomConscription, (int)ConscriptionRule);
            kingdom.data.set(Ne2Const.DataKingdomConscriptionManual, ManualConscriptionLocked);
            kingdom.data.set(Ne2Const.DataKingdomAppointment, (int)AppointmentRoute);
            kingdom.data.set(Ne2Const.DataKingdomAppointmentManual, ManualAppointmentLocked);
            kingdom.data.set(Ne2Const.DataKingdomEnnoblement, (int)EnnoblementRule);
            kingdom.data.set(Ne2Const.DataKingdomEnnoblementManual, ManualEnnoblementLocked);
            kingdom.data.set(Ne2Const.DataKingdomSuccession, (int)SuccessionLaw);
            kingdom.data.set(Ne2Const.DataKingdomSuccessionManual, ManualSuccessionLocked);
            kingdom.data.set(Ne2Const.DataKingdomProvincialEdict, (int)ProvincialEdict);
            kingdom.data.set(Ne2Const.DataKingdomProvincialManual, ManualProvincialLocked);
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
