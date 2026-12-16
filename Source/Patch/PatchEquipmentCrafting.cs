using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NewEra2.Gameplay;

namespace NewEra2.Patch
{
    [HarmonyPatch(typeof(Culture), "recalcBaseStats")]
    internal static class PatchCultureSpecialWeaponPool
    {
        private static void Postfix(Culture __instance)
        {
            Ne2EquipmentRules.PopulatePreferredSpecialWeapons(__instance);
        }
    }

    [HarmonyPatch(typeof(ItemCrafting), nameof(ItemCrafting.hasEnoughResourcesToCraft))]
    internal static class PatchEquipmentPermitsAndQuota
    {
        private static void Postfix(EquipmentAsset pAsset, City pCity, ref bool __result)
        {
            if (__result)
                __result = Ne2EquipmentRules.CanCraft(pAsset, pCity);
        }
    }

    [HarmonyPatch(typeof(ItemCrafting), nameof(ItemCrafting.craftItem))]
    internal static class PatchSmithMasteryTries
    {
        [ThreadStatic] internal static Actor CurrentSmith;
        [ThreadStatic] internal static City CurrentCity;

        private static void Prefix(Actor pActor, EquipmentType pType, ref int pTries, City pCity, out (Actor Smith, City City) __state)
        {
            __state = (CurrentSmith, CurrentCity);
            CurrentSmith = pActor;
            CurrentCity = pCity;

            var admin = ModClass.I?.KingdomAdminSystem;
            var kingdom = pCity?.kingdom ?? pActor?.kingdom;
            if (admin == null || kingdom == null) return;

            if (pType == EquipmentType.Weapon)
            {
                if (admin.HasDevelopment(kingdom, "dev_spec_weaponsmith")) pTries += 5;
            }
            else
            {
                if (admin.HasDevelopment(kingdom, "dev_spec_armorsmith")) pTries += 5;
            }
        }

        private static void Finalizer((Actor Smith, City City) __state)
        {
            CurrentSmith = __state.Smith;
            CurrentCity = __state.City;
        }
    }

    [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.generateItem))]
    internal static class PatchLocalMetalworkingTries
    {
        private static void Prefix(EquipmentAsset pItemAsset, Actor pActor, ref int pTries)
        {
            if (pActor == null || pActor != PatchSmithMasteryTries.CurrentSmith || pItemAsset == null) return;
            var city = PatchSmithMasteryTries.CurrentCity ?? pActor.city;
            var techSys = ModClass.I?.CityTechnologySystem;
            if (city == null || techSys == null) return;

            string mat = pItemAsset.material;
            if (mat == "silver" && techSys.HasPermit(city, "tech_silver_working")) pTries += 1;
            if (mat == "mythril" && techSys.HasPermit(city, "tech_spec_mythril_casting")) pTries += 1;
            if ((mat == "iron" || mat == "steel") && techSys.GetNumericalEffect(city, "tech_forge_tempering") > 0f) pTries += 1;
            if (mat == "steel" && techSys.GetNumericalEffect(city, "tech_fine_polishing") > 0f) pTries += 1;
            if ((mat == "bronze" || mat == "iron" || mat == "steel" || mat == "silver" || mat == "mythril" || mat == "adamantine")
                && techSys.GetNumericalEffect(city, "tech_bellows_draft") > 0f && Randy.randomChance(0.35f))
                pTries += 1;

            if (pItemAsset.equipment_type == EquipmentType.Weapon && techSys.GetNumericalEffect(city, "tech_spec_edge_inscribe") > 0f)
                pTries += 1;
            if ((pItemAsset.equipment_type == EquipmentType.Helmet || pItemAsset.equipment_type == EquipmentType.Armor || pItemAsset.equipment_type == EquipmentType.Boots)
                && techSys.GetNumericalEffect(city, "tech_spec_ward_inscribe") > 0f)
                pTries += 1;
        }
    }

    [HarmonyPatch(typeof(ItemManager), "generateModsFor")]
    internal static class PatchRunicModWeights
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var draw = AccessTools.Method(typeof(ItemManager), "getRandomModFromPool");
            var weightedDraw = AccessTools.Method(typeof(PatchRunicModWeights), nameof(Draw));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(draw))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_3).MoveLabelsFrom(instruction);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = weightedDraw;
                }
                yield return instruction;
            }
        }

        internal static ItemModAsset Draw(ItemManager items, EquipmentType type, Actor crafter)
        {
            var result = items.getRandomModFromPool(type);
            if (crafter == null || crafter != PatchSmithMasteryTries.CurrentSmith) return result;
            var city = PatchSmithMasteryTries.CurrentCity ?? crafter.city;
            var kingdom = city?.kingdom ?? crafter.kingdom;
            var admin = ModClass.I?.KingdomAdminSystem;
            var techSys = ModClass.I?.CityTechnologySystem;
            if (admin == null || kingdom == null) return result;

            string family = null;
            bool strong = false;
            if (type == EquipmentType.Weapon && admin.HasDevelopment(kingdom, "dev_spec_edge_runes"))
            {
                family = "power";
                strong = city != null && techSys != null && techSys.GetNumericalEffect(city, "tech_spec_edge_inscribe") > 0f;
            }
            else if ((type == EquipmentType.Helmet || type == EquipmentType.Armor || type == EquipmentType.Boots)
                && admin.HasDevelopment(kingdom, "dev_spec_ward_runes"))
            {
                family = "protection";
                strong = city != null && techSys != null && techSys.GetNumericalEffect(city, "tech_spec_ward_inscribe") > 0f;
            }
            else
            {
                return result;
            }

            int retries = strong ? 2 : 1;
            for (int i = 0; i < retries && result != null && result.mod_type != family; i++)
            {
                if (Randy.randomBool())
                    result = items.getRandomModFromPool(type);
            }
            return result;
        }
    }

    [HarmonyPatch]
    internal static class PatchForgeRepairs
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(BehCheckCanRepairEquipment), nameof(BehCheckCanRepairEquipment.execute));
            yield return AccessTools.Method(typeof(BehRepairEquipment), nameof(BehRepairEquipment.execute));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var multiplier = AccessTools.Field(typeof(SimGlobalAsset), nameof(SimGlobalAsset.item_repair_cost_multiplier));
            var price = AccessTools.Method(typeof(PatchForgeRepairs), nameof(LocalPrice));
            for (int i = 0; i < code.Count; i++)
            {
                yield return code[i];
                if (i >= 2 && code[i].opcode == OpCodes.Conv_I4 && code[i - 1].opcode == OpCodes.Mul
                    && code[i - 2].LoadsField(multiplier))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Call, price);
                }
            }
        }

        private static int LocalPrice(int price, Actor actor)
        {
            var city = actor?.city;
            var techSys = ModClass.I?.CityTechnologySystem;
            if (price <= 1 || city == null || techSys == null) return price;

            if (techSys.GetNumericalEffect(city, "tech_forge_tempering") > 0f && price >= 2)
                price -= 1;
            if (techSys.GetNumericalEffect(city, "tech_spec_master_forge") > 0f && price >= 2)
                price -= 1;
            return price;
        }
    }
}
