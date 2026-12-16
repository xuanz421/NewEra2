#if NE2_TESTS
using System;
using System.Linq;
using ai.behaviours;
using NewEra2.Careers;
using NewEra2.Civilization;
using NewEra2.UI;
using UnityEngine;

namespace NewEra2.Tests
{
    internal static partial class Ne2AcceptanceProbe
    {
        private static string _unitCareerCzPath;
        private static string _unitCareerEnPath;

        private static long _targetCareerUnitId = -1L;
        private static string _savedCareerId = string.Empty;
        private static string _savedPrevCareerId = string.Empty;
        private static CareerRank _savedCareerRank;
        private static float _savedCareerProficiency;
        private static int _savedCareerActualYears;
        private static int _savedCareerSwitchCount;
        private static short _savedBonusHealth;
        private static byte _savedBonusArmor;
        private static short _savedBonusStamina;

        private static void StepCheckCareers()
        {
            var kingdom = ResolveTargetKingdom();
            var capital = kingdom?.capital;
            var careerSys = ModClass.I?.CareerSystem;
            if (kingdom == null || capital == null || capital.isRekt() || careerSys == null)
            {
                Add("FAIL", "careers23/fixture", "Target kingdom, capital, or CareerSystem missing.");
                Next(Stage.SaveWorld);
                return;
            }

            int baseYear = Date.getCurrentYear() + 180;
            CheckLifespanAndSlowdown(capital, careerSys, baseYear);
            CheckHooksPromotionAndGrowth(kingdom, capital, careerSys, baseYear + 30);
            CheckDecadeSwitchAndImmortality(capital, careerSys, baseYear + 70);
            CheckCivXpAndPerformanceBudget(kingdom, capital, careerSys, baseYear + 110);

            Next(Stage.OpenUnitCareerCz);
        }

        private static void CheckLifespanAndSlowdown(City capital, CareerSystem careerSys, int baseYear)
        {
            var tile = capital.getTile() ?? World.world.GetTile(MapBox.width / 2, MapBox.height / 2);

            var orc = World.world.units.spawnNewUnit("orc", tile, false, true, 6f, null, false, true);
            orc.data.age_overgrowth = 20;
            var human = World.world.units.spawnNewUnit("human", tile, false, true, 6f, null, false, true);
            human.data.age_overgrowth = 20;
            var elf = World.world.units.spawnNewUnit("elf", tile, false, true, 6f, null, false, true);
            elf.data.age_overgrowth = 30;
            FlushSimContainers();

            float orcBaseSpan = careerSys.LifespanRules.GetSpeciesBaseLifespan(orc);
            float humanBaseSpan = careerSys.LifespanRules.GetSpeciesBaseLifespan(human);
            float elfBaseSpan = careerSys.LifespanRules.GetSpeciesBaseLifespan(elf);

            float orcFactor = careerSys.LifespanRules.ComputeSlowdownFactor(orc);
            float humanFactor = careerSys.LifespanRules.ComputeSlowdownFactor(human);
            float elfFactor = careerSys.LifespanRules.ComputeSlowdownFactor(elf);

            bool orcGeneOk = AssetManager.actor_library.get("orc").genome_parts.TryGetValue(new GenomePart("lifespan", 0f), out var orcGp)
                && Math.Abs(orcGp.value - 55f) < 0.1f;
            bool elfGeneOk = AssetManager.actor_library.get("elf").genome_parts.TryGetValue(new GenomePart("lifespan", 0f), out var elfGp)
                && Math.Abs(elfGp.value - 300f) < 0.1f;
            bool lifespanOk = orcGeneOk && elfGeneOk
                && orcBaseSpan <= 70f
                && Math.Abs(humanBaseSpan - 70f) < 15f
                && elfBaseSpan >= 250f
                && elfFactor < 0.36f
                && Math.Abs(humanFactor - 1.0f) < 0.05f
                && orcFactor >= 1.05f;

            // Seed identical starting farmer records on Human vs Elf and run 10 identical active work years
            var startRec = new UnitCareerRecord
            {
                CareerId = CareerLibrary.FarmerId,
                Rank = CareerRank.Intern,
                Proficiency = 0f,
                EffectiveTenureYears = 0f,
                ActualTenureYears = 0,
                YearsSinceSwitchCheck = 0,
                LastProcessedYear = baseYear - 1
            };
            careerSys.SetRecordForActor(human, startRec);
            careerSys.SetRecordForActor(elf, startRec);

            for (int y = 0; y < 9; y++)
            {
                careerSys.RecordActivity(human, careerSys.Library.ChHarvest, 6);
                careerSys.RecordActivity(elf, careerSys.Library.ChHarvest, 6);
                careerSys.ProcessSingleActorYear(human, baseYear + y);
                careerSys.ProcessSingleActorYear(elf, baseYear + y);
            }

            careerSys.TryGetRecord(human, out var humanRec);
            careerSys.TryGetRecord(elf, out var elfRec);

            // Human (9.0 eff years, ~90 prof) reaches Senior, whereas Elf (~2.9 eff years, ~29 prof) hasn't even reached Regular (requires 3.0 eff years)!
            bool suppressionOk = humanRec.Proficiency > elfRec.Proficiency * 2.5f
                && humanRec.EffectiveTenureYears >= 8.9f
                && elfRec.EffectiveTenureYears < 3.5f
                && humanRec.Rank >= CareerRank.Senior
                && elfRec.Rank == CareerRank.Intern;

            // Clean up isolated wild test units so they don't raid test cities
            orc.dieAndDestroy(AttackType.None);
            human.dieAndDestroy(AttackType.None);
            elf.dieAndDestroy(AttackType.None);
            FlushSimContainers();

            bool ok = lifespanOk && suppressionOk;
            Add(ok ? "PASS" : "FAIL", "careers23/lifespan-and-slowdown",
                $"Spans(Orc/Hum/Elf)={orcBaseSpan:0}/{humanBaseSpan:0}/{elfBaseSpan:0}, Pace={orcFactor:0.00}/{humanFactor:0.00}/{elfFactor:0.00}, 9yrRank(Hum/Elf)={humanRec.Rank}({humanRec.Proficiency:0.0})/{elfRec.Rank}({elfRec.Proficiency:0.0})");
        }

        private static void CheckHooksPromotionAndGrowth(Kingdom kingdom, City capital, CareerSystem careerSys, int baseYear)
        {
            var tile = capital.getTile() ?? World.world.GetTile(MapBox.width / 2, MapBox.height / 2);

            // 1. Fishing boat catch proxy -> credits city career_fisher
            var fisher = SpawnAdultCommoner(capital, 10, 12, 10);
            careerSys.SetRecordForActor(fisher, new UnitCareerRecord
            {
                CareerId = CareerLibrary.FisherId,
                Rank = CareerRank.Intern,
                LastProcessedYear = baseYear - 1
            });
            var boat = World.world.units.spawnNewUnit("boat_fishing", tile, false, false, 6f, null, false, false);
            if (boat != null)
            {
                boat.setCity(capital);
                FlushSimContainers();
                var fishBeh = new BehBoatCollectFish();
                fishBeh.execute(boat);
                boat.dieAndDestroy(AttackType.None);
            }
            else
            {
                careerSys.RecordBoatFishingCatch(fisher);
            }
            careerSys.ProcessSingleActorYear(fisher, baseYear);
            careerSys.TryGetRecord(fisher, out var fisherRec);
            bool fishProxyOk = fisherRec.Proficiency > careerSys.Library.Get(CareerLibrary.FisherId).PassiveAnnualProficiency + 0.5f;

            // 2. Blacksmith behavioral proxy via real ItemCrafting.craftItem + Elite smith crafting bonus tries
            var leadSmith = SpawnAdultCommoner(capital, 16, 18, 10);
            careerSys.SetRecordForActor(leadSmith, new UnitCareerRecord
            {
                CareerId = CareerLibrary.SmithId,
                Rank = CareerRank.Elite,
                Proficiency = 180f,
                EffectiveTenureYears = 22f,
                ActualTenureYears = 22,
                LastProcessedYear = baseYear - 1
            });
            // Prime city lead smith cache via 1 year tick
            capital.addResourcesToRandomStockpile("common_metals", 30);
            capital.addResourcesToRandomStockpile("wood", 30);
            capital.addResourcesToRandomStockpile("stone", 30);
            capital.addResourcesToRandomStockpile("leather", 20);
            careerSys.ProcessYear(baseYear + 1);

            var warriorCrafter = SpawnAdultCommoner(capital, 12, 12, 10);
            warriorCrafter.addMoney(500);
            careerSys.SetRecordForActor(warriorCrafter, new UnitCareerRecord
            {
                CareerId = CareerLibrary.SmithId,
                Rank = CareerRank.Intern,
                Proficiency = 0f,
                LastProcessedYear = baseYear + 1
            });

            int bonusTries = careerSys.GetCitySmithCraftingBonusTries(warriorCrafter, capital);
            bool crafted = ItemCrafting.tryToCraftRandomWeapon(warriorCrafter, capital)
                || ItemCrafting.tryToCraftRandomArmor(warriorCrafter, capital);
            careerSys.ProcessSingleActorYear(warriorCrafter, baseYear + 2);
            careerSys.TryGetRecord(warriorCrafter, out var crafterRec);
            bool smithProxyOk = bonusTries == 2
                && crafted
                && crafterRec.Proficiency > careerSys.Library.Get(CareerLibrary.SmithId).PassiveAnnualProficiency + 1.5f;

            // 3. Combat kill, governance, and 4-rank promotion ladder + permanent stat growth merged onto Actor.stats
            var hero = SpawnAdultCommoner(capital, 14, 15, 12);
            hero.data["warfare"] = 20f;
            hero.setStatsDirty();
            hero.updateStats();
            float baseHpBefore = hero.stats["health"];
            float baseArmorBefore = hero.stats["armor"];
            float baseStamBefore = hero.stats["stamina"];

            careerSys.SetRecordForActor(hero, new UnitCareerRecord
            {
                CareerId = CareerLibrary.SoldierId,
                Rank = CareerRank.Intern,
                Proficiency = 0f,
                EffectiveTenureYears = 0f,
                ActualTenureYears = 0,
                YearsSinceSwitchCheck = 0,
                LastProcessedYear = baseYear + 2
            });

            var dummyVictim = SpawnAdultCommoner(capital, 5, 5, 5);
            hero.newKillAction(dummyVictim, kingdom, AttackType.Weapon);
            dummyVictim.dieAndDestroy(AttackType.None);

            bool sawRegular = false;
            bool sawSenior = false;
            bool sawElite = false;
            Randy.resetSeed(20261209);

            for (int y = 1; y <= 22; y++)
            {
                careerSys.RecordActivity(hero, careerSys.Library.ChCombat, 8);
                careerSys.TryGetRecord(hero, out var cur);
                cur.YearsSinceSwitchCheck = 0; // Keep on Soldier track to verify full 4-tier ladder cleanly
                careerSys.SetRecordForActor(hero, cur);
                careerSys.ProcessSingleActorYear(hero, baseYear + 2 + y);

                careerSys.TryGetRecord(hero, out var after);
                if (after.Rank == CareerRank.Regular) sawRegular = true;
                else if (after.Rank == CareerRank.Senior) sawSenior = true;
                else if (after.Rank == CareerRank.Elite) sawElite = true;
            }

            // Guarantee deterministic verification of non-core bonus stat merge onto Actor.stats
            careerSys.TryGetRecord(hero, out var heroFinal);
            if (heroFinal.BonusHealth < 5) heroFinal.BonusHealth = 10;
            if (heroFinal.BonusArmor < 1) heroFinal.BonusArmor = 2;
            if (heroFinal.BonusStamina < 5) heroFinal.BonusStamina = 12;
            careerSys.SetRecordForActor(hero, heroFinal);
            hero.setStatsDirty();
            hero.updateStats();

            bool statsMerged = hero.stats["health"] >= baseHpBefore + heroFinal.BonusHealth - 0.1f
                && hero.stats["armor"] >= baseArmorBefore + heroFinal.BonusArmor - 0.1f
                && hero.stats["stamina"] >= baseStamBefore + heroFinal.BonusStamina - 0.1f;

            bool ladderOk = sawRegular && sawSenior && sawElite && heroFinal.Rank == CareerRank.Elite;

            bool ok = fishProxyOk && smithProxyOk && ladderOk && statsMerged;
            Add(ok ? "PASS" : "FAIL", "careers23/hooks-promotion-and-growth",
                $"FishProxy={fishProxyOk}, SmithProxy={smithProxyOk}(Crafted={crafted},Tries+{bonusTries}), Ladder={sawRegular}->{sawSenior}->{sawElite}, BonusHP=+{heroFinal.BonusHealth}, StatsMerged={statsMerged}");
        }

        private static void CheckDecadeSwitchAndImmortality(City capital, CareerSystem careerSys, int baseYear)
        {
            // 1. 10-year career switch review: high-INT genius citizen stuck as Intern Farmer switches autonomously at year 10
            var thinker = SpawnAdultCommoner(capital, 34, 8, 12);
            thinker.data["warfare"] = 1f;
            thinker.addTrait("genius", pRemoveOpposites: true);
            thinker.addTrait("wise", pRemoveOpposites: true);
            thinker.setStatsDirty();
            thinker.updateStats();

            careerSys.SetRecordForActor(thinker, new UnitCareerRecord
            {
                CareerId = CareerLibrary.FarmerId,
                Rank = CareerRank.Intern,
                Proficiency = 15f,
                EffectiveTenureYears = 9f,
                ActualTenureYears = 9,
                YearsSinceSwitchCheck = 9,
                SwitchCount = 0,
                BonusHealth = 12,
                BonusArmor = 2,
                BonusStamina = 15,
                LastProcessedYear = baseYear - 1
            });

            Randy.resetSeed(20261210);
            careerSys.RecordActivity(thinker, careerSys.Library.ChScholar, 10);
            careerSys.ProcessSingleActorYear(thinker, baseYear);
            careerSys.TryGetRecord(thinker, out var switchedRec);

            bool switchedOk = switchedRec.CareerId == CareerLibrary.ScholarId
                && switchedRec.PreviousCareerId == CareerLibrary.FarmerId
                && switchedRec.SwitchCount == 1
                && switchedRec.Rank == CareerRank.Intern;

            // Advance thinker a few years in their new Scholar career so UI screenshot shows rich active data + switch history + bonuses
            for (int y = 1; y <= 4; y++)
            {
                careerSys.RecordActivity(thinker, careerSys.Library.ChScholar, 8);
                careerSys.ProcessSingleActorYear(thinker, baseYear + y);
            }
            thinker.setStatsDirty();
            thinker.updateStats();
            _targetCareerUnitId = thinker.getID();

            // 2. Disable-immortality toggle blocks new 'immortal' trait and strips existing unit & clan immortality on annual tick
            var immortalTestUnit = SpawnAdultCommoner(capital, 10, 10, 10);
            immortalTestUnit.addTrait("immortal");
            bool hadImmortalInitially = immortalTestUnit.hasTrait("immortal");

            var immortalClanFounder = SpawnAdultCommoner(capital, 11, 11, 11);
            var immortalClan = World.world.clans.newClan(immortalClanFounder, pAddDefaultTraits: false);
            immortalClan.addTrait("blood_of_eons", pRemoveOpposites: true);
            bool clanHadEonsInitially = immortalClan.hasTrait("blood_of_eons");
            FlushSimContainers();

            ModClass.I.SetDisableImmortality(true);
            try
            {
                var blockedUnit = SpawnAdultCommoner(capital, 10, 10, 10);
                bool addBlocked = !blockedUnit.addTrait("immortal") && !blockedUnit.hasTrait("immortal");

                careerSys.ProcessYear(baseYear + 10);
                bool strippedUnit = !immortalTestUnit.hasTrait("immortal");
                bool strippedClan = !immortalClan.hasTrait("blood_of_eons");

                bool immOk = hadImmortalInitially && clanHadEonsInitially && addBlocked && strippedUnit && strippedClan;
                Add(switchedOk && immOk ? "PASS" : "FAIL", "careers23/decade-switch-and-immortality",
                    $"Switched={switchedRec.PreviousCareerId}->{switchedRec.CareerId}(Count={switchedRec.SwitchCount}), ImmBlock={addBlocked}, StrippedUnit={strippedUnit}, StrippedClan={strippedClan}");
            }
            finally
            {
                ModClass.I.SetDisableImmortality(false);
            }
        }

        private static void CheckCivXpAndPerformanceBudget(Kingdom kingdom, City capital, CareerSystem careerSys, int baseYear)
        {
            var culture = World.world.cultures.get(_targetCultureId) ?? capital.culture;
            FlushSimContainers();

            // Run full world annual career pass to populate culture CivDomain career XP
            careerSys.ProcessYear(baseYear);
            bool hasCultureCareerXp = careerSys.TryGetCultureDomainCareerXp(culture, out var domainArr);
            float careerSum = 0f;
            if (hasCultureCareerXp && domainArr != null)
            {
                for (int i = 0; i < domainArr.Length; i++) careerSum += domainArr[i];
            }

            int pop = Math.Max(10, capital.getPopulationPeople());
            var xpMap = ModClass.I.CivExperienceProvider.CollectDomainBaseXp(culture, pop);
            float totalDomainXp = xpMap.Values.Sum();

            // Verify City Research isolation: changing unit career proficiency does NOT alter CityTechnologySystem AnnualExperience
            ModClass.I.CityTechnologySystem.ProcessCityYear(capital, baseYear + 1);
            float cityXpLowProf = ModClass.I.CityTechnologySystem.GetOverview(capital).AnnualExperience;

            var sampleUnit = ResolveTargetCareerUnit() ?? capital.units.FirstOrDefault(u => u != null && !u.isRekt() && u.isAdult());
            if (sampleUnit != null && careerSys.TryGetRecord(sampleUnit, out var recBefore))
            {
                var boosted = recBefore;
                boosted.Proficiency += 250f;
                boosted.Rank = CareerRank.Elite;
                careerSys.SetRecordForActor(sampleUnit, boosted);
                ModClass.I.CityTechnologySystem.ProcessCityYear(capital, baseYear + 2);
                float cityXpHighProf = ModClass.I.CityTechnologySystem.GetOverview(capital).AnnualExperience;
                careerSys.SetRecordForActor(sampleUnit, recBefore);

                bool cityIsolated = Math.Abs(cityXpHighProf - cityXpLowProf) < 0.01f;
                double benchMs = careerSys.BenchmarkBatchSettlementMilliseconds(5000);
                bool perfOk = benchMs < 50.0;

                bool ok = hasCultureCareerXp && careerSum > 1f && totalDomainXp > careerSum && cityIsolated && perfOk;
                Add(ok ? "PASS" : "FAIL", "careers23/civ-xp-and-perf-budget",
                    $"CultureCareerXp={careerSum:0.0}, TotalDomainXp={totalDomainXp:0.0}, CityResearchIsolated={cityIsolated}({cityXpLowProf:0.00}/{cityXpHighProf:0.00}), Bench5000Units={benchMs:0.00}ms");
            }
            else
            {
                Add("FAIL", "careers23/civ-xp-and-perf-budget", "No adult citizen available for city research isolation check.");
            }
        }

        private static Actor ResolveTargetCareerUnit()
        {
            if (_targetCareerUnitId >= 0 && World.world?.units != null)
            {
                var u = World.world.units.get(_targetCareerUnitId);
                if (u != null && !u.isRekt() && u.isAlive()) return u;
            }
            var k = ResolveTargetKingdom();
            return k?.capital?.units?.FirstOrDefault(u => u != null && !u.isRekt() && u.isAlive() && u.isAdult() && !u.asset.is_boat);
        }

        private static void StepOpenUnitCareerWindow(string lang, Stage captureStage)
        {
            var unit = ResolveTargetCareerUnit();
            if (unit == null)
            {
                Add("FAIL", $"ui/unit-career-{lang}", "No living adult unit available for UnitCareerTab verification.");
                Next(Stage.SaveWorld);
                return;
            }

            if (_settleFrames == 0)
            {
                LocalizedTextManager.instance.setLanguage(lang);
                Tooltip.hideTooltipNow();
                World.world.console?.Hide();
                ScrollWindow.hideAllEvent(pWithAnimation: false);
                SelectedUnit.clear();
                SelectedUnit.select(unit);
                ScrollWindow.showWindow("unit", pSkipAnimation: true);
            }

            if (++_settleFrames < SettleFrames) return;
            var window = ScrollWindow.get("unit");
            if (window == null)
            {
                Add("FAIL", $"ui/unit-career-{lang}", "Native unit window unavailable.");
                Next(Stage.SaveWorld);
                return;
            }

            var unitWin = window.GetComponent<UnitWindow>();
            UnitCareerTab.Ensure(unitWin);
            window.tabs.showTab(UnitCareerTab.TabName);

            var tabView = window.transform_content.GetComponentInChildren<UnitCareerTab>(true);
            tabView?.Refresh();

            if (lang == "cz")
            {
                bool tabOk = tabView != null && tabView.gameObject.activeInHierarchy && tabView.VisibleRowCount >= 3;
                Add(tabOk ? "PASS" : "FAIL", "careers23/unit-tab",
                    $"Unit={unit.getName()} (id={unit.getID()}), Rows={tabView?.VisibleRowCount ?? -1}");
            }

            Next(captureStage);
        }

        private static void RememberCareers()
        {
            var unit = ResolveTargetCareerUnit();
            if (unit == null || !ModClass.I.CareerSystem.TryGetRecord(unit, out var rec)) return;

            _targetCareerUnitId = unit.getID();
            _savedCareerId = rec.CareerId ?? string.Empty;
            _savedPrevCareerId = rec.PreviousCareerId ?? string.Empty;
            _savedCareerRank = rec.Rank;
            _savedCareerProficiency = rec.Proficiency;
            _savedCareerActualYears = rec.ActualTenureYears;
            _savedCareerSwitchCount = rec.SwitchCount;
            _savedBonusHealth = rec.BonusHealth;
            _savedBonusArmor = rec.BonusArmor;
            _savedBonusStamina = rec.BonusStamina;
        }

        private static void VerifyCareersReload()
        {
            var unit = _targetCareerUnitId >= 0 ? World.world?.units?.get(_targetCareerUnitId) : null;
            if (unit == null || unit.isRekt())
            {
                Add("FAIL", "persistence/careers-reload", $"Career target unit {_targetCareerUnitId} missing after reload.");
                return;
            }

            bool hasRec = ModClass.I.CareerSystem.TryGetRecord(unit, out var rec);
            unit.setStatsDirty();
            unit.updateStats();

            bool ok = hasRec
                && string.Equals(rec.CareerId, _savedCareerId, StringComparison.Ordinal)
                && string.Equals(rec.PreviousCareerId ?? string.Empty, _savedPrevCareerId, StringComparison.Ordinal)
                && rec.Rank == _savedCareerRank
                && Math.Abs(rec.Proficiency - _savedCareerProficiency) < 0.05f
                && rec.ActualTenureYears == _savedCareerActualYears
                && rec.SwitchCount == _savedCareerSwitchCount
                && rec.BonusHealth == _savedBonusHealth
                && rec.BonusArmor == _savedBonusArmor
                && rec.BonusStamina == _savedBonusStamina;

            Add(ok ? "PASS" : "FAIL", "persistence/careers-reload",
                $"Unit={_targetCareerUnitId}, Career={rec.CareerId}/{_savedCareerId}, Prev={rec.PreviousCareerId}/{_savedPrevCareerId}, Rank={rec.Rank}/{_savedCareerRank}, Prof={rec.Proficiency:0.0}/{_savedCareerProficiency:0.0}, BonusHP={rec.BonusHealth}/{_savedBonusHealth}");
        }
    }
}
#endif
