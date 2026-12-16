using System.Collections.Generic;
using System.Reflection;
using ai.behaviours;
using HarmonyLib;
using NewEra2.Civilization;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchCivNodeEffects
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(BehExtractResourcesFromBuilding), nameof(BehExtractResourcesFromBuilding.execute));
            yield return AccessTools.Method(typeof(BehBoatCollectFish), nameof(BehBoatCollectFish.execute));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(Actor), nameof(Actor.addToInventory), new[] { typeof(string), typeof(int) });
            return Transpilers.MethodReplacer(instructions, original, AccessTools.Method(typeof(PatchCivNodeEffects), nameof(AddHarvest)));
        }

        private static void AddHarvest(Actor actor, string resource, int amount)
        {
            string key = resource switch
            {
                "wheat" => CivContinuousModKey.WheatYield,
                "fish" => CivContinuousModKey.FishYield,
                "common_metals" or "silver" or "mythril" or "adamantine" or "gold"
                    when actor.beh_building_target?.asset?.building_type == BuildingType.Building_Mineral => CivContinuousModKey.MetalYield,
                _ => null
            };
            var culture = actor.culture ?? actor.city?.culture;
            if (culture == null && resource == "fish")
                culture = actor.getHomeBuilding()?.city?.culture;
            actor.addToInventory(resource, key == null ? amount : ApplyBonus(amount, culture, key));
        }

        internal static int ApplyBonus(int amount, Culture culture, string key)
        {
            float bonus = ModClass.I?.CivTreeSystem?.GetContinuousBonus(culture, key) ?? 0f;
            if (amount <= 0 || bonus <= 0f) return amount;
            double extra = amount * (double)bonus;
            if (extra >= int.MaxValue - amount) return int.MaxValue;
            int whole = (int)extra;
            float fraction = (float)(extra - whole);
            return amount + whole + (fraction > 0f && Randy.randomChance(fraction) ? 1 : 0);
        }
    }

    [HarmonyPatch(typeof(Actor), nameof(Actor.getConstructionSpeed))]
    internal static class PatchCivConstruction
    {
        private static void Postfix(Actor __instance, ref int __result)
        {
            __result = PatchCivNodeEffects.ApplyBonus(__result, __instance.culture, CivContinuousModKey.BuildSpeed);
        }
    }

    [HarmonyPatch]
    internal static class PatchCivCultureSpread
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(BehFinishTalk), nameof(BehFinishTalk.decideCulture));
            yield return AccessTools.Method(typeof(BehFinishReading), nameof(BehFinishReading.tryToConvertActorToBookCulture));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(ListPoolExtensions), nameof(ListPoolExtensions.GetRandom), generics: new[] { typeof(Culture) });
            return Transpilers.MethodReplacer(instructions, original, AccessTools.Method(typeof(PatchCivCultureSpread), nameof(PickCulture)));
        }

        internal static Culture PickCulture(ListPool<Culture> pool)
        {
            // Both vanilla contests fill the pool with tickets for at most two cultures.
            if (pool.Count < 2) return pool.GetRandom();
            var first = pool[0];
            Culture second = null;
            int firstCount = 0;
            for (int i = 0; i < pool.Count; i++)
            {
                if (pool[i] == first) firstCount++;
                else if (second == null) second = pool[i];
                else if (pool[i] != second) return pool.GetRandom();
            }
            if (second == null) return pool.GetRandom();
            var tree = ModClass.I?.CivTreeSystem;
            float firstBonus = tree?.GetContinuousBonus(first, CivContinuousModKey.CultureSpread) ?? 0f;
            float secondBonus = tree?.GetContinuousBonus(second, CivContinuousModKey.CultureSpread) ?? 0f;
            if (firstBonus == secondBonus) return pool.GetRandom();
            float firstWeight = firstCount * (1f + firstBonus);
            float secondWeight = (pool.Count - firstCount) * (1f + secondBonus);
            return Randy.randomChance(firstWeight / (firstWeight + secondWeight)) ? first : second;
        }
    }
}
