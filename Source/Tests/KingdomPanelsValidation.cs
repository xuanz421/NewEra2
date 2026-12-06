#if NE2_TESTS
using System;
using NewEra2.KingdomManagement;

namespace NewEra2.Tests
{
    /// <summary>
    /// Deterministic structural self-tests for Plan 1.2 Kingdom Management registry and extension slots.
    /// </summary>
    public static class KingdomPanelsValidation
    {
        public static void RunAll(KingdomDepartmentRegistry liveRegistry)
        {
            VerifyDefaultDepartments(liveRegistry);
            VerifyExtensionRegistration();
        }

        private static void VerifyDefaultDepartments(KingdomDepartmentRegistry registry)
        {
            Assert(registry != null, "Live KingdomDepartmentRegistry is null.");
            Assert(registry.Departments.Count >= 3, $"Expected at least 3 core departments, got {registry.Departments.Count}.");
            Assert(registry.Departments[0].Id == KingdomDepartmentIds.AdminCenter, "First department must be admin_center.");
            Assert(registry.Departments[1].Id == KingdomDepartmentIds.CapitalAcademy, "Second department must be capital_academy.");
            Assert(registry.Departments[2].Id == KingdomDepartmentIds.RoyalLibrary, "Third department must be royal_library.");
            Assert(!registry.Register(new KingdomDepartmentDescriptor { Id = KingdomDepartmentIds.AdminCenter }),
                "Duplicate department registration must be rejected.");
        }

        private static void VerifyExtensionRegistration()
        {
            var isolated = new KingdomDepartmentRegistry();
            bool added = isolated.Register(new KingdomDepartmentDescriptor
            {
                Id = KingdomDepartmentIds.CapitalCommand,
                TitleKey = "ne2.dept.capital_command",
                DescKey = "ne2.dept.capital_command_desc",
                IconPath = "ui/Icons/iconWarriors",
                SortOrder = 25,
                IsExtensionSlot = true
            });
            Assert(added, "Extension slot registration failed.");
            Assert(isolated.Departments.Count == 4, $"Expected 4 departments after extension, got {isolated.Departments.Count}.");
            Assert(isolated.Departments[2].Id == KingdomDepartmentIds.CapitalCommand, "SortOrder ordering failed for extension slot.");
            Assert(isolated.Departments[3].Id == KingdomDepartmentIds.RoyalLibrary, "Trailing sort order shifted unexpectedly.");
            Assert(isolated.Contains(KingdomDepartmentIds.CapitalCommand), "Contains() returned false for registered extension.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("NewEra2 KingdomPanelsValidation failed: " + message);
        }
    }
}
#endif
