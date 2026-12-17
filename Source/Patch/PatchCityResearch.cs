using System;
using ai.behaviours;
using HarmonyLib;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchCityResearch
    {
        [HarmonyPatch(typeof(City), nameof(City.setKingdom))]
        [HarmonyPrefix]
        private static void BeforeKingdomChange(City __instance, out (Kingdom Kingdom, bool WasCapital) __state)
        {
            var prev = __instance.kingdom;
            __state = (prev, prev != null && prev.capital == __instance);
        }

        [HarmonyPatch(typeof(City), nameof(City.setKingdom))]
        [HarmonyPostfix]
        private static void AfterKingdomChange(City __instance, bool pFromLoad, (Kingdom Kingdom, bool WasCapital) __state)
        {
            if (pFromLoad || SmoothLoader.isLoading() || __state.Kingdom == __instance.kingdom) return;

            ModClass.I?.HistorySystem?.RecordCityTransfer(__instance, __state.Kingdom, __instance.kingdom);
            if (__state.WasCapital && __state.Kingdom != null && !__state.Kingdom.isRekt() && __state.Kingdom.isCiv())
            {
                ModClass.I?.KingdomInstitutions?.OnCapitalFallen(__state.Kingdom, __instance);
            }
            ModClass.I?.CityBooks?.OnKingdomChanged(__instance);
        }

        [HarmonyPatch(typeof(City), nameof(City.removeFromCurrentKingdom))]
        [HarmonyPrefix]
        private static void BeforeRemoveFromKingdom(City __instance)
        {
            if (SmoothLoader.isLoading()) return;
            var prev = __instance.kingdom;
            if (prev != null && !prev.isRekt() && prev.isCiv() && prev.capital == __instance)
            {
                ModClass.I?.KingdomInstitutions?.OnCapitalFallen(prev, __instance);
            }
        }

        [HarmonyPatch(typeof(City), nameof(City.Dispose))]
        [HarmonyPrefix]
        private static void BeforeDispose(City __instance)
        {
            if (!SmoothLoader.isLoading())
            {
                var prev = __instance.kingdom;
                if (prev != null && !prev.isRekt() && prev.isCiv() && prev.capital == __instance)
                {
                    ModClass.I?.KingdomInstitutions?.OnCapitalFallen(prev, __instance);
                }
            }
            ModClass.I?.CityTechnologySystem?.Remove(__instance);
            ModClass.I?.CityBooks?.Remove(__instance);
        }
    }

    [HarmonyPatch]
    internal static class PatchCityProduction
    {
        [ThreadStatic] private static City _producingCity;

        [HarmonyPatch(typeof(CityBehProduceResources), nameof(CityBehProduceResources.tryToProduce))]
        [HarmonyPrefix]
        private static void BeginCityProduction(City pCity, out City __state) => Begin(pCity, out __state);

        [HarmonyPatch(typeof(CityBehProduceResources), nameof(CityBehProduceResources.tryToProduce))]
        [HarmonyFinalizer]
        private static void EndCityProduction(City __state) => _producingCity = __state;

        [HarmonyPatch(typeof(BuildingBiomeFoodProducer), nameof(BuildingBiomeFoodProducer.update))]
        [HarmonyPrefix]
        private static void BeginFoodProduction(BuildingBiomeFoodProducer __instance, out City __state)
            => Begin(__instance.building?.city, out __state);

        [HarmonyPatch(typeof(BuildingBiomeFoodProducer), nameof(BuildingBiomeFoodProducer.update))]
        [HarmonyFinalizer]
        private static void EndFoodProduction(City __state) => _producingCity = __state;

        [HarmonyPatch(typeof(BehThrowResources), nameof(BehThrowResources.execute))]
        [HarmonyPrefix]
        private static void BeginResidentDelivery(Actor pActor, out City __state) => Begin(pActor.city, out __state);

        [HarmonyPatch(typeof(BehThrowResources), nameof(BehThrowResources.execute))]
        [HarmonyFinalizer]
        private static void EndResidentDelivery(City __state) => _producingCity = __state;

        [HarmonyPatch(typeof(Building), nameof(Building.addResources))]
        [HarmonyPrefix]
        private static void ReadStockpile(Building __instance, string pResourceID, out int __state)
        {
            __state = _producingCity != null && __instance.city == _producingCity
                ? __instance.getResourcesAmount(pResourceID) : -1;
        }

        [HarmonyPatch(typeof(Building), nameof(Building.addResources))]
        [HarmonyPostfix]
        private static void CountProducedResources(Building __instance, string pResourceID, int __result, int __state)
        {
            if (__state < 0 || __result <= __state) return;
            var system = ModClass.I?.CityTechnologySystem;
            if (system == null) return;
            var city = __instance.city;
            system.RecordProduction(city, __result - __state);
            switch (pResourceID)
            {
                case "wheat":
                    system.RecordActivity(city, "tech_field_ditches");
                    system.RecordActivity(city, "tech_crop_schedule");
                    system.RecordActivity(city, "tech_farm_management");
                    system.RecordActivity(city, "tech_grain_stores");
                    break;
                case "fish":
                    system.RecordActivity(city, "tech_dock_ops");
                    system.RecordActivity(city, "tech_fishery_management");
                    break;
                case "common_metals":
                    system.RecordActivity(city, "tech_mine_timbering");
                    system.RecordActivity(city, "tech_ore_yard");
                    break;
            }
        }

        private static void Begin(City city, out City previous)
        {
            previous = _producingCity;
            _producingCity = city;
        }
    }
}
