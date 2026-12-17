using System;
using System.Collections.Generic;

namespace NewEra2.KingdomManagement
{
    /// <summary>
    /// Extensible registry of Kingdom Management departments.
    /// Ships with the 3 core departments (Admin Center, Capital Academy, Royal Library)
    /// and exposes RegisterExtension() for future modules (e.g. Capital Command, Capital Economics).
    /// </summary>
    public sealed class KingdomDepartmentRegistry
    {
        private readonly List<KingdomDepartmentDescriptor> _departments = new List<KingdomDepartmentDescriptor>();
        private readonly Dictionary<string, KingdomDepartmentDescriptor> _byId = new Dictionary<string, KingdomDepartmentDescriptor>();

        public IReadOnlyList<KingdomDepartmentDescriptor> Departments => _departments;

        public KingdomDepartmentRegistry()
        {
            Register(new KingdomDepartmentDescriptor
            {
                Id = KingdomDepartmentIds.AdminCenter,
                TitleKey = "ne2.dept.admin_center",
                DescKey = "ne2.dept.admin_center_desc",
                IconPath = "ui/Icons/iconCrown",
                SortOrder = 10,
                IsExtensionSlot = false
            });
            Register(new KingdomDepartmentDescriptor
            {
                Id = KingdomDepartmentIds.CapitalAcademy,
                TitleKey = "ne2.dept.capital_academy",
                DescKey = "ne2.dept.capital_academy_desc",
                IconPath = "ui/Icons/iconKnowledge",
                SortOrder = 20,
                IsExtensionSlot = false
            });
            Register(new KingdomDepartmentDescriptor
            {
                Id = KingdomDepartmentIds.RoyalLibrary,
                TitleKey = "ne2.dept.royal_library",
                DescKey = "ne2.dept.royal_library_desc",
                IconPath = "ui/Icons/iconBooks",
                SortOrder = 30,
                IsExtensionSlot = false
            });
        }

        public bool Register(KingdomDepartmentDescriptor descriptor)
        {
            if (descriptor == null || string.IsNullOrEmpty(descriptor.Id)) return false;
            if (_byId.ContainsKey(descriptor.Id)) return false;
            _byId[descriptor.Id] = descriptor;
            _departments.Add(descriptor);
            _departments.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
            return true;
        }

        public bool Contains(string id) => !string.IsNullOrEmpty(id) && _byId.ContainsKey(id);

        public KingdomDepartmentDescriptor Get(string id)
        {
            return !string.IsNullOrEmpty(id) && _byId.TryGetValue(id, out var d) ? d : null;
        }
    }

    /// <summary>
    /// Live kingdom department snapshot provider combining native WorldBox Kingdom state,
    /// Plan 1.1 Civilization Tree state, and Plan 1.3 Kingdom Development / Civil Affairs / Noble Politics state.
    /// </summary>
    public sealed class DefaultKingdomDepartmentProvider : IKingdomDepartmentProvider
    {
        private static readonly DepartmentRowEntry[] EmptyRows = Array.Empty<DepartmentRowEntry>();

        public KingdomOverviewSnapshot BuildSnapshot(Kingdom kingdom)
        {
            var snap = new KingdomOverviewSnapshot();
            if (kingdom == null || kingdom.isRekt()) return snap;

            snap.KingdomName = kingdom.name ?? string.Empty;
            snap.CapitalName = kingdom.capital != null && !kingdom.capital.isRekt() ? kingdom.capital.name : string.Empty;

            if (kingdom.king != null && !kingdom.king.isRekt())
            {
                snap.ChiefAdminName = kingdom.king.getName();
                snap.ChiefAdminStewardship = kingdom.king.stewardship;
            }

            if (kingdom.culture != null && !kingdom.culture.isRekt())
            {
                snap.CultureName = kingdom.culture.name;
                var civState = ModClass.I?.CivTreeManager?.Get(kingdom.culture);
                if (civState != null)
                {
                    snap.CultureCompletedNodes = civState.OwnedNodes.Count;
                    snap.IsCultureDominant = string.Equals(civState.LastDominantKingdomName, kingdom.name, StringComparison.Ordinal);
                }
            }

            int cityCount = 0;
            int nonCapitalCityCount = 0;
            int totalPop = 0;
            float nonCapitalLoyaltySum = 0f;
            var clanIds = new HashSet<long>();

            if (kingdom.cities != null)
            {
                foreach (var city in kingdom.cities)
                {
                    if (city == null || city.isRekt()) continue;
                    cityCount++;
                    if (city.units != null)
                    {
                        totalPop += city.units.Count;
                        foreach (var u in city.units)
                        {
                            if (u != null && !u.isRekt() && u.clan != null && !u.clan.isRekt())
                                clanIds.Add(u.clan.getID());
                        }
                    }
                    // Exclude capital's native +1000 loyalty immunity so average loyalty reflects provincial stability
                    if (!city.isCapitalCity())
                    {
                        nonCapitalCityCount++;
                        nonCapitalLoyaltySum += city.getCachedLoyalty();
                    }
                }
            }

            snap.CityCount = cityCount;
            snap.NonCapitalCityCount = nonCapitalCityCount;
            snap.TotalPopulation = totalPop;
            snap.ClanCount = clanIds.Count;
            snap.AverageCityLoyalty = nonCapitalCityCount > 0 ? nonCapitalLoyaltySum / nonCapitalCityCount : 0f;
            snap.IsAtWar = kingdom.hasEnemies();

            // Royal Library merges with the capital's native library building (type_library)
            snap.CapitalLibraryCount = KingdomAdminSystem.CountLibraries(kingdom.capital);
            snap.LibraryEstablished = snap.CapitalLibraryCount > 0;

            // Capital Academy threshold preview (refined in Plan 1.5)
            snap.AcademyEstablished = totalPop >= KingdomAdminSystem.AcademyPopulationThreshold;

            var mod = ModClass.I;
            var adminState = mod?.KingdomAdminManager?.Get(kingdom);
            var adminSystem = mod?.KingdomAdminSystem;

            if (adminState != null && adminSystem != null)
            {
                snap.AdminEfficiencyMultiplier = adminSystem.GetAdminEfficiencyMultiplier(kingdom);
                snap.GlobalLoyaltyModifier = adminSystem.GetGlobalLoyaltyModifier(kingdom);

                // Policy & Officials (3 groups)
                snap.DirectionPolicyUnlocked = adminSystem.IsPolicyUnlocked(kingdom, KingdomDirectionPolicy.Science);
                snap.ActiveDirectionPolicy = adminSystem.EffectivePolicy(kingdom, adminState);
                snap.LockedPolicy = adminState.LockedPolicy;
                snap.ActiveDirectionPolicyKey = KingdomAdminLocalization.GetPolicyKey(snap.ActiveDirectionPolicy);
                snap.ManualPolicyLocked = adminState.ManualPolicyLocked;

                snap.ActiveAppointmentRoute = adminSystem.EffectiveRoute(kingdom, adminState);
                snap.LockedRoute = adminState.LockedRoute;
                snap.AppointmentRouteKey = KingdomAdminLocalization.GetAppointmentKey(snap.ActiveAppointmentRoute);
                snap.ManualAppointmentLocked = adminState.ManualAppointmentLocked;
                snap.ActiveEnnoblementRule = adminState.EnnoblementRule;
                snap.EnnoblementRuleKey = KingdomAdminLocalization.GetEnnoblementKey(adminState.EnnoblementRule);
                snap.ManualEnnoblementLocked = adminState.ManualEnnoblementLocked;

                // Chief Officers & live Plan 1.5 Capital Academy + Royal Library snapshots
                snap.AcademyDirectionKey = snap.ActiveDirectionPolicyKey;
                var sci = KingdomAdminSystem.ResolveLivingOfficer(kingdom, adminState.ChiefScientistActorId);
                if (sci != null)
                {
                    snap.ChiefScientistName = $"{sci.getName()} ({sci.intelligence})";
                }

                var cul = KingdomAdminSystem.ResolveLivingOfficer(kingdom, adminState.ChiefCulturalOfficerActorId);
                if (cul != null)
                {
                    snap.ChiefCulturalOfficerName = $"{cul.getName()} ({cul.intelligence}/{cul.diplomacy})";
                }

                mod.KingdomInstitutions?.PopulateSnapshot(kingdom, snap);
            }

            return snap;
        }

        public IReadOnlyList<DepartmentRowEntry> BuildExtensionDepartmentRows(Kingdom kingdom, string departmentId)
        {
            return EmptyRows;
        }
    }
}
