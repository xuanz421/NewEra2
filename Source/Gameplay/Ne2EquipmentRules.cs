using System;
using System.Collections.Generic;
using NewEra2.Books;
using NewEra2.CityResearch;
using NewEra2.Civilization;

namespace NewEra2.Gameplay
{
    public enum SpecialWeaponQuotaTier
    {
        Tier1Arcane = 1,   // 3 per arcane workshop city, max 12 kingdom-wide
        Tier2Firearm = 2,  // 2 per mech workshop city, max 6 kingdom-wide (shotgun)
        Tier3Relic = 3     // max 1 kingdom-wide, or 2 at >=6 cities with codex_relics spread (alien_blaster)
    }

    public sealed class SpecialWeaponRecipe
    {
        public string QuotaGroupKey { get; }
        public string CivSpecId { get; }
        public string DevId { get; }
        public string TechId { get; }
        public string WorkshopTechId { get; }
        public SpecialWeaponQuotaTier Tier { get; }

        public SpecialWeaponRecipe(string quotaGroupKey, string civSpecId, string devId, string techId,
            string workshopTechId, SpecialWeaponQuotaTier tier)
        {
            QuotaGroupKey = quotaGroupKey;
            CivSpecId = civSpecId;
            DevId = devId;
            TechId = techId;
            WorkshopTechId = workshopTechId;
            Tier = tier;
        }
    }

    /// <summary>
    /// Equipment material permits (with bone merged into tech_hide_bone_gear),
    /// 9 special weapon recipes with live dominant-culture specialization verification,
    /// and 3-tier kingdom active quota caps.
    /// </summary>
    public static class Ne2EquipmentRules
    {
        public static readonly Dictionary<string, SpecialWeaponRecipe> SpecialWeapons =
            new Dictionary<string, SpecialWeaponRecipe>(StringComparer.Ordinal)
            {
                ["druid_staff"] = new SpecialWeaponRecipe("druid_staff", CivNodeLibrary.SpecArcaneStavesId,
                    "dev_spec_druid_staff_plan", "tech_spec_druid_staff", "tech_spec_arcane_workshop", SpecialWeaponQuotaTier.Tier1Arcane),
                ["plague_doctor_staff"] = new SpecialWeaponRecipe("plague_doctor_staff", CivNodeLibrary.SpecArcaneStavesId,
                    "dev_spec_doctor_staff_plan", "tech_spec_doctor_staff", "tech_spec_arcane_workshop", SpecialWeaponQuotaTier.Tier1Arcane),
                ["white_staff"] = new SpecialWeaponRecipe("white_staff", CivNodeLibrary.SpecArcaneStavesId,
                    "dev_spec_white_staff_plan", "tech_spec_white_staff", "tech_spec_arcane_workshop", SpecialWeaponQuotaTier.Tier1Arcane),
                ["evil_staff"] = new SpecialWeaponRecipe("evil_staff", CivNodeLibrary.SpecArcaneStavesId,
                    "dev_spec_evil_staff_plan", "tech_spec_evil_staff", "tech_spec_arcane_workshop", SpecialWeaponQuotaTier.Tier1Arcane),
                ["necromancer_staff"] = new SpecialWeaponRecipe("necromancer_staff", CivNodeLibrary.SpecArcaneStavesId,
                    "dev_spec_necro_staff_plan", "tech_spec_necro_staff", "tech_spec_arcane_workshop", SpecialWeaponQuotaTier.Tier1Arcane),
                ["flame_sword"] = new SpecialWeaponRecipe("flame_weapon", CivNodeLibrary.SpecArcaneStavesId,
                    "dev_spec_flame_weapon_plan", "tech_spec_flame_weapon", "tech_spec_arcane_workshop", SpecialWeaponQuotaTier.Tier1Arcane),
                ["flame_hammer"] = new SpecialWeaponRecipe("flame_weapon", CivNodeLibrary.SpecArcaneStavesId,
                    "dev_spec_flame_weapon_plan", "tech_spec_flame_weapon", "tech_spec_arcane_workshop", SpecialWeaponQuotaTier.Tier1Arcane),
                ["ice_hammer"] = new SpecialWeaponRecipe("ice_weapon", CivNodeLibrary.SpecArcaneStavesId,
                    "dev_spec_ice_weapon_plan", "tech_spec_ice_weapon", "tech_spec_arcane_workshop", SpecialWeaponQuotaTier.Tier1Arcane),
                ["shotgun"] = new SpecialWeaponRecipe("shotgun", CivNodeLibrary.SpecWondrousMechId,
                    "dev_spec_shotgun_plan", "tech_spec_shotgun_craft", "tech_spec_mech_workshop", SpecialWeaponQuotaTier.Tier2Firearm),
                ["alien_blaster"] = new SpecialWeaponRecipe("alien_blaster", CivNodeLibrary.SpecWondrousMechId,
                    "dev_spec_blaster_plan", "tech_spec_blaster_craft", "tech_spec_mech_workshop", SpecialWeaponQuotaTier.Tier3Relic)
            };

        public static bool TryGetSpecialRecipe(EquipmentAsset asset, out SpecialWeaponRecipe recipe)
            => SpecialWeapons.TryGetValue(asset?.id ?? string.Empty, out recipe);

        public static void PopulatePreferredSpecialWeapons(Culture culture)
        {
            if (culture == null || culture.isRekt() || ModClass.I?.CivTreeManager == null) return;
            var owned = ModClass.I.CivTreeManager.Get(culture)?.OwnedNodes;
            if (owned == null || owned.Count == 0) return;

            foreach (var pair in SpecialWeapons)
            {
                if (!owned.Contains(pair.Value.CivSpecId)) continue;
                var item = AssetManager.items?.get(pair.Key);
                if (item != null && !culture._preferred_weapons_craft_assets.Contains(item))
                    culture._preferred_weapons_craft_assets.Add(item);
            }
        }

        public static bool CanCraft(EquipmentAsset asset, City city)
        {
            if (asset == null || city == null) return true;
            var mod = ModClass.I;
            var techSys = mod?.CityTechnologySystem;
            if (techSys == null) return true;

            if (TryGetSpecialRecipe(asset, out var recipe))
                return CanCraftSpecialWeapon(city, recipe);

            bool isWeapon = asset.equipment_type == EquipmentType.Weapon;
            switch (asset.material)
            {
                case "wood":
                    return !isWeapon || techSys.HasPermit(city, "tech_wood_weapons");
                case "stone":
                    return !isWeapon || techSys.HasPermit(city, "tech_stone_weapons");
                case "leather":
                case "bone":
                    return isWeapon || techSys.HasPermit(city, "tech_hide_bone_gear");
                case "copper":
                    return CanCraftMetal(techSys, city, asset.equipment_type, "tech_copper_casting", "tech_copper_weapons", "tech_copper_armor");
                case "bronze":
                    return CanCraftMetal(techSys, city, asset.equipment_type, "tech_bronze_casting", "tech_bronze_weapons", "tech_bronze_armor");
                case "silver":
                    return techSys.HasPermit(city, "tech_silver_working");
                case "iron":
                    return CanCraftMetal(techSys, city, asset.equipment_type, "tech_iron_casting", "tech_iron_weapons", "tech_iron_armor");
                case "steel":
                    return CanCraftMetal(techSys, city, asset.equipment_type, "tech_steel_casting", "tech_steel_weapons", "tech_steel_armor");
                case "adamantine":
                    return CanCraftMetal(techSys, city, asset.equipment_type, "tech_spec_adamantine_casting", "tech_spec_adamantine_weapons", "tech_spec_adamantine_armor");
                case "mythril":
                    return CanCraftMetal(techSys, city, asset.equipment_type, "tech_spec_mythril_casting", "tech_spec_mythril_weapons", "tech_spec_mythril_armor");
                default:
                    return true;
            }
        }

        public static bool CanCraftSpecialWeapon(City city, SpecialWeaponRecipe recipe)
        {
            var mod = ModClass.I;
            var kingdom = city?.kingdom;
            if (mod == null || kingdom == null || kingdom.isRekt()) return false;

            // 1. City permit (live or scattered codex_relics)
            if (!mod.CityTechnologySystem.HasPermit(city, recipe.TechId))
                return false;

            // 2. Kingdom development blueprint
            if (!mod.KingdomAdminSystem.HasDevelopment(kingdom, recipe.DevId))
                return false;

            // 3. Live check of kingdom's CURRENT dominant culture specialization
            var dominantCulture = kingdom.culture;
            if (dominantCulture == null || dominantCulture.isRekt()) return false;
            var civState = mod.CivTreeManager.Get(dominantCulture);
            if (civState == null || !civState.OwnedNodes.Contains(recipe.CivSpecId))
                return false;

            // 4. 3-tier kingdom active quota cap
            int quota = ComputeKingdomSpecialWeaponQuota(kingdom, recipe);
            if (quota <= 0) return false;
            int extant = CountExtantSpecialWeaponsInKingdom(kingdom, recipe.QuotaGroupKey);
            return extant < quota;
        }

        public static int ComputeKingdomSpecialWeaponQuota(Kingdom kingdom, SpecialWeaponRecipe recipe)
        {
            if (kingdom == null || kingdom.isRekt() || recipe == null) return 0;
            var techSys = ModClass.I?.CityTechnologySystem;
            var books = ModClass.I?.CityBooks;
            if (techSys == null) return 0;

            int workshopCities = 0;
            int livingCities = 0;
            int citiesWithRelicsCodex = 0;

            if (kingdom.cities != null)
            {
                foreach (var c in kingdom.cities)
                {
                    if (c == null || c.isRekt()) continue;
                    livingCities++;
                    if (techSys.HasCityTechOrBooked(c, recipe.WorkshopTechId))
                        workshopCities++;
                    if (techSys.HasPermit(c, recipe.TechId) || (books != null && books.HasVolume(c, BookSection.Scattered, recipe.TechId)))
                        citiesWithRelicsCodex++;
                }
            }

            if (workshopCities <= 0) return 0;

            switch (recipe.Tier)
            {
                case SpecialWeaponQuotaTier.Tier1Arcane:
                    return Math.Min(12, workshopCities * 3);
                case SpecialWeaponQuotaTier.Tier2Firearm:
                    return Math.Min(6, workshopCities * 2);
                case SpecialWeaponQuotaTier.Tier3Relic:
                    return (livingCities >= 6 && citiesWithRelicsCodex >= livingCities) ? 2 : 1;
                default:
                    return 0;
            }
        }

        public static int CountExtantSpecialWeaponsInKingdom(Kingdom kingdom, string quotaGroupKey)
        {
            if (kingdom?.cities == null || string.IsNullOrEmpty(quotaGroupKey)) return 0;
            int count = 0;
            var itemManager = World.world?.items;

            foreach (var city in kingdom.cities)
            {
                if (city == null || city.isRekt()) continue;

                // Equipped weapons on living citizens
                if (city.units != null)
                {
                    for (int i = 0; i < city.units.Count; i++)
                    {
                        var actor = city.units[i];
                        if (actor == null || actor.isRekt() || !actor.isAlive() || actor.equipment == null) continue;
                        var weapon = actor.equipment.weapon?.getItem();
                        if (weapon?.asset != null
                            && SpecialWeapons.TryGetValue(weapon.asset.id, out var rec)
                            && rec.QuotaGroupKey == quotaGroupKey)
                        {
                            count++;
                        }
                    }
                }

                // Unequipped weapons stored in city inventory
                if (itemManager != null)
                {
                    var stored = city.getEquipmentList(EquipmentType.Weapon);
                    if (stored != null)
                    {
                        for (int i = 0; i < stored.Count; i++)
                        {
                            var item = itemManager.get(stored[i]);
                            if (item?.asset != null
                                && SpecialWeapons.TryGetValue(item.asset.id, out var rec)
                                && rec.QuotaGroupKey == quotaGroupKey)
                            {
                                count++;
                            }
                        }
                    }
                }
            }
            return count;
        }

        private static bool CanCraftMetal(CityTechnologySystem techSys, City city, EquipmentType type,
            string castingTech, string weaponTech, string armorTech)
        {
            if (!techSys.HasPermit(city, castingTech)) return false;
            if (type == EquipmentType.Weapon) return techSys.HasPermit(city, weaponTech);
            if (type == EquipmentType.Helmet || type == EquipmentType.Armor || type == EquipmentType.Boots)
                return techSys.HasPermit(city, armorTech);
            return true;
        }
    }
}
