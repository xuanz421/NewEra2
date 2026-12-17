#if NE2_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using NewEra2.Books;
using NewEra2.CityResearch;
using NewEra2.Civilization;
using NewEra2.KingdomManagement;

namespace NewEra2.Tests
{
    internal static partial class Ne2AcceptanceProbe
    {
        private static int _savedActiveIntegrationCount;
        private static long _savedChiefCulturalOfficerId;

        private static void StepCheckInstitutions()
        {
            var kingdom = ResolveTargetKingdom();
            var capital = kingdom?.capital;
            if (kingdom == null || capital == null || capital.isRekt())
            {
                Add("FAIL", "institutions/fixture", "Target kingdom or capital unavailable for Plan 1.5 verification.");
                Next(Stage.SaveWorld);
                return;
            }

            CheckCapitalAcademyLoop(kingdom, capital);
            CheckRoyalLibraryAndRelocationLoop(kingdom, capital);
            Next(Stage.OpenInstitutionsAcademyCz);
        }

        private static void CheckCapitalAcademyLoop(Kingdom kingdom, City capital)
        {
            var mod = ModClass.I;
            var inst = mod.KingdomInstitutions;
            var admin = mod.KingdomAdminManager.Get(kingdom);
            var oreTech = mod.CityTechnologies.Get(OreProcessing);
            var fieldTech = mod.CityTechnologies.Get(FieldTools);

            var civ = mod.CivTreeManager.Get(kingdom.culture).OwnedNodes;
            bool hadScholarship = civ.Contains(CivNodeLibrary.CoreScholarshipId);
            var origPolicy = admin.DirectionPolicy;

            try
            {
                civ.Remove(CivNodeLibrary.CoreScholarshipId);
                bool unestablishedWithoutScholarship = inst.GetAcademyStage(kingdom, 45) == AcademyStage.Unestablished
                    && Approximately(inst.GetDirectionExpMultiplier(kingdom, 45), 1f)
                    && Approximately(inst.GetTechGainMultiplier(kingdom, 45), 1f);

                civ.Add(CivNodeLibrary.CoreScholarshipId);
                bool unestablishedLowPop = inst.GetAcademyStage(kingdom, KingdomAdminSystem.AcademyPopulationThreshold - 1) == AcademyStage.Unestablished;
                bool establishedStage = inst.GetAcademyStage(kingdom, 35) == AcademyStage.Established;

                float dirMult = inst.GetDirectionExpMultiplier(kingdom, 35);
                float gainMult = inst.GetTechGainMultiplier(kingdom, 35);
                bool multipliersActive = dirMult > 1.08f && gainMult > 1.04f;

                // Balanced allocation when < 3 cities
                float balancedRate = inst.GetCityResearchDirectionMultiplier(capital, oreTech);
                bool balancedOk = balancedRate > 1f && balancedRate < dirMult;

                // Specialized policy tag matching
                bool matchIndustry = KingdomInstitutionsSystem.MatchesDirectionPolicy(KingdomDirectionPolicy.Industry, oreTech.Tags)
                    && KingdomInstitutionsSystem.MatchesDirectionPolicy(KingdomDirectionPolicy.Industry, fieldTech.Tags)
                    && !KingdomInstitutionsSystem.MatchesDirectionPolicy(KingdomDirectionPolicy.Science, oreTech.Tags);

                bool ok = unestablishedWithoutScholarship && unestablishedLowPop && establishedStage && multipliersActive && balancedOk && matchIndustry;
                Add(ok ? "PASS" : "FAIL", "academy/stepped-and-direction",
                    $"NoScholarship={unestablishedWithoutScholarship}, LowPop={unestablishedLowPop}, Established={establishedStage}, DirMult=x{dirMult:0.00}, GainMult=x{gainMult:0.00}, BalancedRate=x{balancedRate:0.00}, TagMatch={matchIndustry}");
            }
            finally
            {
                if (!hadScholarship) civ.Remove(CivNodeLibrary.CoreScholarshipId);
                admin.DirectionPolicy = origPolicy;
                admin.SaveTo(kingdom);
            }
        }

        private static void CheckRoyalLibraryAndRelocationLoop(Kingdom kingdom, City capital)
        {
            var mod = ModClass.I;
            var inst = mod.KingdomInstitutions;
            var books = mod.CityBooks;
            var admin = mod.KingdomAdminManager.Get(kingdom);
            int year = Date.getCurrentYear() + 10;

            if (!EnsureFixtureLibrary(capital))
            {
                Add("INFO", "library/parallel-copy-and-spread", "No legal capital library site available on this map.");
                return;
            }

            mod.KingdomAdminSystem.RefreshOfficers(kingdom, year);
            var culOfficer = KingdomAdminSystem.ResolveLivingOfficer(kingdom, admin.ChiefCulturalOfficerActorId);
            bool officerAppointed = culOfficer != null && culOfficer != kingdom.king;

            var dom = mod.CivExperienceProvider.ResolveDominance(kingdom.culture);
            bool dominantScored = dom.DominantKingdom == kingdom && !dom.UsedPopulationFallback && dom.LibraryBonusMultiplier > 1.02f;

            City outerCity = _secondaryCityId >= 0 ? World.world.cities.get(_secondaryCityId) : null;
            if (outerCity == capital) outerCity = null;
            if (outerCity == null || outerCity.isRekt())
            {
                outerCity = World.world.cities.list.FirstOrDefault(c => c != null && !c.isRekt() && c != capital
                    && c.kingdom != null && c.kingdom.isCiv());
            }
            Kingdom originalOuterKingdom = outerCity?.kingdom;
            if (outerCity == null || outerCity.isRekt() || !EnsureFixtureLibrary(outerCity))
            {
                Add("INFO", "library/parallel-copy-and-spread", "Secondary city with library unavailable on this map.");
                return;
            }

            outerCity.joinAnotherKingdom(kingdom);
            outerCity.setCulture(kingdom.culture);

            // Clean any prior royal copies of FieldTools / OreProcessing on capital so parallel copying starts fresh
            string fieldGroup = mod.CityTechnologies.Get(FieldTools)?.CodexGroupId;
            string oreGroup = mod.CityTechnologies.Get(OreProcessing)?.CodexGroupId;
            if (!string.IsNullOrEmpty(fieldGroup)) books.TryDeleteBook(capital, BookSection.Local, "royal-codex:" + fieldGroup);
            if (!string.IsNullOrEmpty(oreGroup)) books.TryDeleteBook(capital, BookSection.Local, "royal-codex:" + oreGroup);
            books.TryDeleteBook(capital, BookSection.Local, "royal-technology:" + FieldTools);
            books.TryDeleteBook(capital, BookSection.Local, "royal-technology:" + OreProcessing);

            // Author TWO distinct books in outerCity (FieldTools already written or ensure both FieldTools + OreProcessing exist)
            if (!books.HasVolume(outerCity, BookSection.Local, FieldTools))
            {
                books.QueueTechnology(outerCity, FieldTools, mod.CityTechnologies.Get(FieldTools).CodexGroupId, 1);
                books.ProcessYear(outerCity, year + 1);
            }
            if (!books.HasVolume(outerCity, BookSection.Local, OreProcessing))
            {
                books.QueueTechnology(outerCity, OreProcessing, mod.CityTechnologies.Get(OreProcessing).CodexGroupId, 1);
                books.ProcessYear(outerCity, year + 2);
            }

            // Control officer stats during the 2-year deterministic parallel-copy check so speed < 2.0 (exercises parallel queue on tick 1)
            // and daily loss mitigation == 1.0 (no random daily packet-loss interference; daily loss is verified explicitly below).
            float origCopyInt = culOfficer != null ? culOfficer.stats["intelligence"] : 0f;
            float origCopyDip = culOfficer != null ? culOfficer.stats["diplomacy"] : 0f;
            float speed;
            bool parallelQueuedOrDone;
            bool bothCopiedToCapital;
            bool bothScatteredToOuter;
            var libState = inst.GetLibraryState(kingdom);
            int localTags = mod.CityTechnologySystem.CountTaggedVolumes(outerCity);
            int capitalTags = mod.CityTechnologySystem.CountTaggedVolumes(capital);
            try
            {
                if (culOfficer != null)
                {
                    culOfficer.stats["intelligence"] = 10f;
                    culOfficer.stats["diplomacy"] = 10f;
                }

                speed = inst.GetIntegrationSpeedMultiplier(kingdom);
                libState.Integrations.Clear();
                libState.LastProcessedYear = year;

                inst.ProcessKingdomYear(kingdom, year + 1);
                parallelQueuedOrDone = speed < KingdomInstitutionsSystem.DefaultIntegrationYears
                    ? libState.Integrations.Count >= 2
                    : (books.HasVolume(capital, BookSection.Local, FieldTools) && books.HasVolume(capital, BookSection.Local, OreProcessing));

                inst.ProcessKingdomYear(kingdom, year + 2);
                bothCopiedToCapital = books.HasVolume(capital, BookSection.Local, FieldTools)
                    && books.HasVolume(capital, BookSection.Local, OreProcessing);
                bothScatteredToOuter = books.HasVolume(outerCity, BookSection.Scattered, FieldTools)
                    && books.HasVolume(outerCity, BookSection.Scattered, OreProcessing)
                    && books.GetScatteredStrength(outerCity, OreProcessing) >= 0.35f;
            }
            finally
            {
                if (culOfficer != null)
                {
                    culOfficer.stats["intelligence"] = origCopyInt;
                    culOfficer.stats["diplomacy"] = origCopyDip;
                }
            }

            Add(officerAppointed && dominantScored && parallelQueuedOrDone && bothCopiedToCapital && bothScatteredToOuter ? "PASS" : "FAIL",
                "library/parallel-copy-and-spread",
                $"CulOfficer={officerAppointed}, Dominant={dominantScored}, Speed=x{speed:0.00}, Parallel={parallelQueuedOrDone}, Copied={bothCopiedToCapital}, Scattered={bothScatteredToOuter}");
            int localCopies = mod.CityTechnologySystem.CountTaggedVolumes(outerCity);
            int capitalCopies = mod.CityTechnologySystem.CountTaggedVolumes(capital);
            bool separate = localTags >= 1 && localCopies > localTags && capitalCopies > capitalTags
                && localCopies == mod.CityTechnologySystem.CountTaggedVolumes(outerCity)
                && CityTechnologySystem.ImprovementChance(localCopies) > CityTechnologySystem.ImprovementChance(localTags);
            Add(separate ? "PASS" : "FAIL", "library/improvement-tags",
                $"Local and spread={localTags}->{localCopies}, capital archive={capitalTags}->{capitalCopies}, stable on repeated query={separate}");
            CheckImprovementReading(capital, outerCity, year);

            // === Suppression & loss -> natural recovery ===
            var outerResearch = mod.CityTechnologySystem.GetState(outerCity);
            outerResearch.Learned.Clear();
            outerResearch.Learned["tech_mine"] = year + 3;
            var kCiv = mod.CivTreeManager.Get(kingdom.culture).OwnedNodes;
            AddCivWithAncestors(mod.Nodes, kCiv, CivNodeLibrary.CoreTimberHearthId);
            AddCivWithAncestors(mod.Nodes, kCiv, CivNodeLibrary.CoreStoneCopperId);
            bool suppressedFlag = inst.IsTechSuppressedByRoyalArchive(kingdom, LocalCrafts);
            var assigned = new HashSet<string>(StringComparer.Ordinal);
            // Roll 0.50 >= SuppressedInitialPassChance (0.08), so suppressed LocalCrafts is screened out!
            var candidate = mod.CityTechnologies.Get(LocalCrafts);
            outerResearch.Accumulation[LocalCrafts] = candidate.BaseCost;
            var blockedBySuppression = mod.CityTechnologySystem.Draw(outerCity, outerResearch, assigned, new[] { candidate }, 1f, () => 0.50);
            bool screenedOut = blockedBySuppression == null || blockedBySuppression.Id != LocalCrafts;

            // Delete LocalCrafts from capital archive -> suppression immediately lifts and Scattered withdraws!
            var capLocalCrafts = FindBook(capital, BookSection.Local, LocalCrafts);
            bool removedFromCapital = capLocalCrafts != null && books.TryDeleteBook(capital, BookSection.Local, capLocalCrafts.Id);
            bool suppressionLifted = !inst.IsTechSuppressedByRoyalArchive(kingdom, LocalCrafts)
                && !books.HasVolume(outerCity, BookSection.Scattered, LocalCrafts);
            bool eligibleAfterLift = mod.CityTechnologySystem.IsEligible(outerCity, outerResearch, mod.CityTechnologies.Get(LocalCrafts), year + 3);
            bool naturalRecoveryDraw = eligibleAfterLift && suppressionLifted
                && mod.CityTechnologySystem.Draw(outerCity, outerResearch, assigned, new[] { candidate }, 1f, () => 0.50) == candidate;

            // Verify high-stat Chief Cultural Officer completely suppresses daily packet loss (100% mitigation when int+dip >= 19)
            float origInt = culOfficer != null ? culOfficer.stats["intelligence"] : 0f;
            float origDip = culOfficer != null ? culOfficer.stats["diplomacy"] : 0f;
            bool highStatZeroDailyLoss = false;
            if (culOfficer != null)
            {
                culOfficer.stats["intelligence"] = 12f;
                culOfficer.stats["diplomacy"] = 10f;
                highStatZeroDailyLoss = Approximately(inst.GetDailyLossMitigation(kingdom), 1f)
                    && !inst.RunDailyLossCheck(kingdom, deterministicRoll: 0f);
                culOfficer.stats["intelligence"] = origInt;
                culOfficer.stats["diplomacy"] = origDip;
            }

            // Restore LocalCrafts book onto capital & re-distribute so post-save checks match pre-existing expectations
            books.QueueTechnology(capital, LocalCrafts, null, 1);
            books.ProcessYear(capital, year + 4);
            inst.SyncNationalDistribution(kingdom);

            Add(suppressedFlag && screenedOut && removedFromCapital && suppressionLifted && naturalRecoveryDraw && highStatZeroDailyLoss ? "PASS" : "FAIL",
                "library/suppression-and-recovery",
                $"Suppressed={suppressedFlag}, ScreenedOut={screenedOut}, Deleted={removedFromCapital}, LiftedAndWithdrawn={suppressionLifted}, NaturalRedraw={naturalRecoveryDraw}, HighOfficerZeroLoss={highStatZeroDailyLoss}");

            // === Normal Capital Relocation vs Capital Fall Great Migration ===
            int archiveBeforeReloc = inst.CountRecordedTechVolumes(kingdom);
            kingdom.setCapital(outerCity);
            bool normalRelocZeroLoss = kingdom.capital == outerCity
                && inst.CountRecordedTechVolumes(kingdom) == archiveBeforeReloc
                && books.HasVolume(outerCity, BookSection.Local, FieldTools)
                && books.HasVolume(outerCity, BookSection.Local, OreProcessing);
            // Move capital back cleanly via normal relocation
            kingdom.setCapital(capital);
            bool movedBackIntact = kingdom.capital == capital && inst.CountRecordedTechVolumes(kingdom) == archiveBeforeReloc;

            // Compare Great Migration loss severity: vacant officer vs skilled officer
            long savedCulId = admin.ChiefCulturalOfficerActorId;
            admin.ChiefCulturalOfficerActorId = -1L;
            float vacantLossRate = inst.GetMigrationLossRate(kingdom);
            admin.ChiefCulturalOfficerActorId = savedCulId;
            if (culOfficer != null)
            {
                culOfficer.stats["intelligence"] = 12f;
                culOfficer.stats["diplomacy"] = 10f;
            }
            float skilledLossRate = inst.GetMigrationLossRate(kingdom);
            if (culOfficer != null)
            {
                culOfficer.stats["intelligence"] = origInt;
                culOfficer.stats["diplomacy"] = origDip;
            }
            bool officerMitigatesMigration = skilledLossRate < vacantLossRate;

            // Execute native Capital Fall: conquer current capital into another kingdom while outerCity stays in kingdom!
            bool fallHandled = false;
            if (originalOuterKingdom != null && !originalOuterKingdom.isRekt() && originalOuterKingdom != kingdom)
            {
                // Seed an extra volume into royal-codex:codex_housing so capital archive has multiple volumes before fall
                const string metalToolsId = "tech_house_3";
                books.QueueTechnology(outerCity, metalToolsId, mod.CityTechnologies.Get(metalToolsId).CodexGroupId, 1);
                books.ProcessYear(outerCity, year + 5);
                books.TryCopyToCapital(outerCity, capital, "technology:" + metalToolsId);

                capital.joinAnotherKingdom(originalOuterKingdom);
                bool fallenCityKeptLocal = books.HasVolume(capital, BookSection.Local, LocalCrafts)
                    && !books.HasVolume(capital, BookSection.Scattered, OreProcessing);

                kingdom.setCapital(outerCity);
                bool migratedToNewCapital = kingdom.capital == outerCity;
                // Restore original fixture topology cleanly for UI & reload checks
                capital.joinAnotherKingdom(kingdom);
                kingdom.setCapital(capital);
                books.TryCopyToCapital(outerCity, capital, "technology:" + FieldTools);
                books.TryCopyToCapital(outerCity, capital, "technology:" + OreProcessing);
                inst.SyncNationalDistribution(kingdom);

                fallHandled = fallenCityKeptLocal && migratedToNewCapital;
            }

            Add(normalRelocZeroLoss && movedBackIntact && officerMitigatesMigration && fallHandled ? "PASS" : "FAIL",
                "library/relocation-vs-fall",
                $"NormalRelocZeroLoss={normalRelocZeroLoss && movedBackIntact}, VacantLoss={vacantLossRate:0.00}, SkilledLoss={skilledLossRate:0.00}, NativeCapitalFall={fallHandled}");

            // Seed an active research project on outerCity AND an active parallel integration job on RoyalLibrary
            // so the live Capital Academy & Royal Library screenshots and Save/Reload verify live in-flight state!
            var outerState = mod.CityTechnologySystem.GetState(outerCity);
            outerState.Learned.Clear();
            outerState.Slots.Clear();
            outerState.Slots.Add(new CityResearchSlot { TechnologyId = LocalCrafts, Locked = true });
            outerState.Accumulation[LocalCrafts] = 54f;
            outerState.AnnualExperience = 42.5f;
            outerState.Save(outerCity);

            books.TryDeleteBook(capital, BookSection.Local, "royal-codex:tools");
            libState.Integrations.Clear();
            libState.Integrations.Add(new LibraryIntegrationJob
            {
                SourceCityId = outerCity.getID(),
                SourceBookId = "technology:" + FieldTools,
                GroupId = "tools",
                PrimaryVolumeId = FieldTools,
                VolumeCount = 1,
                ProgressYears = 1.2f,
                RequiredYears = KingdomInstitutionsSystem.DefaultIntegrationYears
            });
            libState.Save(kingdom);
            inst.SyncNationalDistribution(kingdom);
        }

        private static void StepOpenInstitutionsDeptCz(string deptId, Stage captureStage)
        {
            var kingdom = ResolveTargetKingdom();
            LocalizedTextManager.instance.setLanguage("cz");
            World.world.console?.Hide();
            UI.KingdomDepartmentsWindow.Open(kingdom, deptId);
            UI.KingdomDepartmentsWindow.Instance?.SelectDepartment(deptId);
            Next(captureStage);
        }

        private static void RememberInstitutions()
        {
            var kingdom = ResolveTargetKingdom();
            if (kingdom == null) return;
            var admin = ModClass.I.KingdomAdminManager.Get(kingdom);
            var lib = ModClass.I.KingdomInstitutions.GetLibraryState(kingdom);
            _savedChiefCulturalOfficerId = admin.ChiefCulturalOfficerActorId;
            _savedActiveIntegrationCount = lib.Integrations.Count;
        }

        private static void VerifyInstitutionsReload()
        {
            var kingdom = World.world.kingdoms.get(_targetKingdomId);
            if (kingdom == null || kingdom.isRekt())
            {
                Add("FAIL", "persistence/institutions-reload", "Target kingdom missing after reload.");
                return;
            }

            var admin = ModClass.I.KingdomAdminManager.Get(kingdom);
            var lib = ModClass.I.KingdomInstitutions.GetLibraryState(kingdom);
            bool culMatch = admin.ChiefCulturalOfficerActorId == _savedChiefCulturalOfficerId;
            bool jobsMatch = lib.Integrations.Count == _savedActiveIntegrationCount;
            bool academyMatch = ModClass.I.KingdomInstitutions.IsAcademyEstablished(kingdom);
            bool libraryMatch = ModClass.I.KingdomInstitutions.IsLibraryEstablished(kingdom);
            string status = (culMatch && jobsMatch && academyMatch && libraryMatch)
                ? (_savedActiveIntegrationCount > 0 ? "PASS" : "INFO")
                : "FAIL";
            Add(status, "persistence/institutions-reload",
                $"ChiefCul={admin.ChiefCulturalOfficerActorId}/{_savedChiefCulturalOfficerId}, Integrations={lib.Integrations.Count}/{_savedActiveIntegrationCount}, Academy={academyMatch}, Library={libraryMatch}");
        }
    }
}
#endif
