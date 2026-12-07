#if NE2_TESTS
using System;
using NewEra2.Careers;
using NewEra2.Civilization;

namespace NewEra2.Tests
{
    internal static class CareerSystemValidation
    {
        public static void RunAll(CareerLibrary library, CareerLifespanRules lifespanRules)
        {
            if (library == null || library.Careers.Count < 8)
                throw new InvalidOperationException("CareerLibrary failed to register the 8 core careers.");

            if (library.ActivityChannelCount < 8)
                throw new InvalidOperationException("CareerLibrary failed to register the 8 core activity channels.");

            string[] requiredCareerIds =
            {
                CareerLibrary.FarmerId,
                CareerLibrary.FisherId,
                CareerLibrary.MinerId,
                CareerLibrary.SmithId,
                CareerLibrary.BuilderId,
                CareerLibrary.SoldierId,
                CareerLibrary.OfficialId,
                CareerLibrary.ScholarId
            };

            for (int i = 0; i < requiredCareerIds.Length; i++)
            {
                var asset = library.Get(requiredCareerIds[i]);
                if (asset == null || string.IsNullOrWhiteSpace(asset.NameKey) || string.IsNullOrWhiteSpace(asset.DescKey))
                    throw new InvalidOperationException($"Missing or incomplete CareerAsset: {requiredCareerIds[i]}");
                if (asset.ActivityChannelIndex < 0)
                    throw new InvalidOperationException($"CareerAsset '{asset.Id}' has invalid ActivityChannelIndex.");
                if (asset.GrowthRewards.Count == 0)
                    throw new InvalidOperationException($"CareerAsset '{asset.Id}' has no permanent GrowthRewards.");
            }

            if (lifespanRules == null)
                throw new InvalidOperationException("CareerLifespanRules instance missing.");

            var orcAsset = AssetManager.actor_library?.get("orc");
            var elfAsset = AssetManager.actor_library?.get("elf");
            if (orcAsset?.genome_parts == null || !orcAsset.genome_parts.TryGetValue(new GenomePart("lifespan", 0f), out var orcGp)
                || Math.Abs(orcGp.value - CareerLifespanRules.DefaultOrcLifespan) > 0.01f)
            {
                throw new InvalidOperationException("Orc ActorAsset genome lifespan was not calibrated to 55.");
            }

            if (elfAsset?.genome_parts == null || !elfAsset.genome_parts.TryGetValue(new GenomePart("lifespan", 0f), out var elfGp)
                || Math.Abs(elfGp.value - CareerLifespanRules.DefaultElfLifespan) > 0.01f)
            {
                throw new InvalidOperationException("Elf ActorAsset genome lifespan was not calibrated to 300.");
            }

            float fOrc = CareerLifespanRules.ComputeSlowdownFromLifespan(55f);
            float fHuman = CareerLifespanRules.ComputeSlowdownFromLifespan(70f);
            float fDwarf = CareerLifespanRules.ComputeSlowdownFromLifespan(220f);
            float fElf = CareerLifespanRules.ComputeSlowdownFromLifespan(300f);
            float fImmortal = CareerLifespanRules.ComputeSlowdownFromLifespan(70f, isImmortal: true);

            if (!(fOrc >= fHuman && Math.Abs(fHuman - 1.0f) < 0.001f && fHuman > fDwarf && fDwarf > fElf && fElf > fImmortal && fImmortal >= CareerLifespanRules.MinSlowdownFactor))
            {
                throw new InvalidOperationException(
                    $"Longevity slow-burn monotonicity check failed: orc={fOrc}, human={fHuman}, dwarf={fDwarf}, elf={fElf}, immortal={fImmortal}");
            }

            // Verify compact record serialization roundtrip
            var sample = new UnitCareerRecord
            {
                CareerId = CareerLibrary.SmithId,
                PreviousCareerId = CareerLibrary.MinerId,
                Rank = CareerRank.Senior,
                Proficiency = 94.25f,
                EffectiveTenureYears = 12.5f,
                ActualTenureYears = 14,
                YearsSinceSwitchCheck = 4,
                SwitchCount = 2,
                BonusHealth = 12,
                BonusDamage = 3,
                BonusArmor = 2,
                BonusStamina = 10,
                LastProcessedYear = 108
            };
            string raw = CareerSystem.SerializeRecord(ref sample);
            if (!CareerSystem.TryDeserializeRecord(raw, out var parsed)
                || parsed.CareerId != sample.CareerId
                || parsed.PreviousCareerId != sample.PreviousCareerId
                || parsed.Rank != sample.Rank
                || Math.Abs(parsed.Proficiency - sample.Proficiency) > 0.05f
                || Math.Abs(parsed.EffectiveTenureYears - sample.EffectiveTenureYears) > 0.01f
                || parsed.ActualTenureYears != sample.ActualTenureYears
                || parsed.SwitchCount != sample.SwitchCount
                || parsed.BonusHealth != sample.BonusHealth
                || parsed.BonusArmor != sample.BonusArmor)
            {
                throw new InvalidOperationException("UnitCareerRecord compact serialization roundtrip failed.");
            }

            // Verify open extensibility on isolated instances
            var extLib = new CareerLibrary();
            extLib.InitDefaults();
            int baseCount = extLib.Careers.Count;
            int baseChannels = extLib.ActivityChannelCount;

            var customCareer = new CareerAsset
            {
                Id = "career_ext_herbalist",
                NameKey = "ne2.career.ext_herbalist",
                DescKey = "ne2.career.ext_herbalist_desc",
                ActivityKey = "herb_gathering",
                SortOrder = 95,
                PrimaryDomain = CivDomain.Knowledge
            };
            customCareer.GrowthRewards.Add(new CareerGrowthReward("health", 3f, 1f));

            if (!extLib.Register(customCareer)
                || extLib.Careers.Count != baseCount + 1
                || extLib.ActivityChannelCount != baseChannels + 1
                || customCareer.ActivityChannelIndex != baseChannels)
            {
                throw new InvalidOperationException("CareerLibrary open registration failed.");
            }

            var extLifespan = new CareerLifespanRules();
            extLifespan.InitDefaults();
            extLifespan.RegisterSpeciesLifespan("custom_ancient_species", 420f);
            if (!extLifespan.Overrides.TryGetValue("custom_ancient_species", out float customSpan) || Math.Abs(customSpan - 420f) > 0.01f)
            {
                throw new InvalidOperationException("CareerLifespanRules open species override registration failed.");
            }
        }
    }
}
#endif
