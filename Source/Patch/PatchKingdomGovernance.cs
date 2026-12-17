using HarmonyLib;
using NewEra2.Const;
using UnityEngine;

namespace NewEra2.Patch
{
    public static class Ne2KingdomGovernanceLoyalty
    {
        public const string LoyaltyAssetId = "ne2_kingdom_governance";
        private static bool _registered;

        public static void RegisterLoyaltyAsset()
        {
            if (_registered || AssetManager.loyalty_library == null) return;
            _registered = true;
            if (AssetManager.loyalty_library.get(LoyaltyAssetId) != null) return;

            AssetManager.loyalty_library.add(new LoyaltyAsset
            {
                id = LoyaltyAssetId,
                translation_key = "ne2.loyalty.governance",
                calc = CalcCityGovernanceLoyalty
            });
        }

        public static int CalcCityGovernanceLoyalty(City city)
        {
            var kingdom = city?.kingdom;
            var mod = ModClass.I;
            if (kingdom == null || kingdom.isRekt() || !kingdom.isCiv() || city.isCapitalCity() || mod?.KingdomAdminSystem == null)
                return 0;

            var adminSys = mod.KingdomAdminSystem;
            int total = Mathf.RoundToInt(adminSys.GetGlobalLoyaltyModifier(kingdom));

            // dev_diplomacy_envoy: pacification bonus on recently annexed cities (<5 years)
            if (adminSys.HasDevelopment(kingdom, "dev_diplomacy_envoy") && IsRecentTransfer(city))
                total += 4;

            // dev_spec_frontier_wards: non-capital cities with watchtower gain +4 loyalty
            bool hasWatchtower = city.countBuildingsType("type_watch_tower") > 0;
            bool hasFrontierWards = adminSys.HasDevelopment(kingdom, "dev_spec_frontier_wards");
            if (hasFrontierWards && hasWatchtower)
                total += 4;

            return total;
        }

        public static bool IsRecentTransfer(City city)
        {
            if (city?.data == null || city.kingdom == null) return false;
            city.data.get(Ne2Const.DataCityTransferKingdom, out long targetId, -1L);
            city.data.get(Ne2Const.DataCityTransferYear, out int year, -1);
            int now = Date.getCurrentYear();
            return targetId == city.kingdom.getID() && year >= 0 && year <= now && now - year < 5;
        }
    }

    [HarmonyPatch(typeof(Kingdom), nameof(Kingdom.getMaxCities))]
    internal static class PatchGrandDominionMaxCities
    {
        private static void Postfix(Kingdom __instance, ref int __result)
        {
            if (__instance == null || __instance.isRekt()) return;
            if (ModClass.I?.KingdomAdminSystem?.HasDevelopment(__instance, "dev_spec_grand_dominion") == true)
                __result += 2;
        }
    }

    [HarmonyPatch(typeof(City), nameof(City.joinAnotherKingdom))]
    internal static class PatchCityTransferRecord
    {
        private static void Prefix(City __instance, out Kingdom __state) => __state = __instance?.kingdom;

        private static void Postfix(City __instance, Kingdom __state)
        {
            if (__instance?.data == null || __state == null || __instance.kingdom == null || __instance.kingdom == __state)
                return;
            __instance.data.set(Ne2Const.DataCityTransferKingdom, __instance.kingdom.getID());
            __instance.data.set(Ne2Const.DataCityTransferYear, Date.getCurrentYear());
        }
    }

    [HarmonyPatch(typeof(City), nameof(City.getArmyMaxMultiplier))]
    internal static class PatchArmyCapacityBonus
    {
        private static void Postfix(City __instance, ref float __result)
        {
            var kingdom = __instance?.kingdom;
            var admin = ModClass.I?.KingdomAdminSystem;
            if (kingdom == null || admin == null) return;

            float bonus = 0f;
            if (admin.HasDevelopment(kingdom, "dev_annual_drill")) bonus += 0.05f;
            if (admin.HasDevelopment(kingdom, "dev_spec_martial_fervor")) bonus += 0.10f;
            if (bonus > 0f) __result *= 1f + bonus;
        }
    }
}
