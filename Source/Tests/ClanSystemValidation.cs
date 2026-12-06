#if NE2_TESTS
using System;
using NewEra2.Clans;

namespace NewEra2.Tests
{
    internal static class ClanSystemValidation
    {
        public static void RunAll(ClanAffairLibrary library)
        {
            if (library == null || library.Affairs.Count < 3)
                throw new InvalidOperationException("ClanAffairLibrary failed to register core affairs.");

            if (library.FocusLibrary == null || library.FocusLibrary.Focuses.Count < 4)
                throw new InvalidOperationException("ClanTutoringFocusLibrary failed to register default focuses.");

            var divineDozen = AssetManager.clan_traits?.get("divine_dozen");
            if (divineDozen == null || Math.Abs(divineDozen.base_stats_meta["limit_clan_members"] - ClanAffairsSystem.DivineDozenBaseLimit) > 0.01f)
                throw new InvalidOperationException("Vanilla divine_dozen clan trait limit was not updated to 20.");

            for (int i = 0; i < library.Affairs.Count; i++)
            {
                var affair = library.Affairs[i];
                if (string.IsNullOrWhiteSpace(affair.Id) || affair.MaxLevel <= 0)
                    throw new InvalidOperationException($"Invalid ClanAffairAsset: {affair?.Id}");

                float prevCost = 0f;
                for (int t = 1; t <= affair.MaxLevel; t++)
                {
                    var tier = affair.GetTier(t);
                    if (tier == null || tier.UpgradeCost <= prevCost || tier.AnnualUpkeep < 0f)
                        throw new InvalidOperationException($"Non-monotonic tier cost on ClanAffairAsset '{affair.Id}' tier {t}.");
                    prevCost = tier.UpgradeCost;
                }
            }

            // Verify open extensibility on an isolated registry instance
            var extLib = new ClanAffairLibrary();
            extLib.InitDefaults();
            int baseAffairs = extLib.Affairs.Count;
            int baseFocuses = extLib.FocusLibrary.Focuses.Count;

            var customAffair = new ClanAffairAsset
            {
                Id = "affair_ext_test",
                NameKey = "ne2.clan.affair.ext_test",
                DescKey = "ne2.clan.affair.ext_test_desc",
                SortOrder = 99
            };
            customAffair.Tiers.Add(new ClanAffairTier { Level = 1, UpgradeCost = 30f, AnnualUpkeep = 5f, InfluenceOutput = 8f });
            if (!extLib.Register(customAffair) || extLib.Affairs.Count != baseAffairs + 1)
                throw new InvalidOperationException("ClanAffairLibrary open registration failed.");

            bool focusAdded = extLib.FocusLibrary.Register(new ClanTutoringFocusAsset
            {
                Id = "focus_ext_test",
                NameKey = "ne2.clan.focus.ext_test",
                MinSchoolTier = 3,
                SortOrder = 99,
                IntelligenceWeight = 2f
            });
            if (!focusAdded || extLib.FocusLibrary.Focuses.Count != baseFocuses + 1)
                throw new InvalidOperationException("ClanTutoringFocusLibrary open registration failed.");
        }
    }
}
#endif
