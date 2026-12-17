using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NewEra2.Books;
using NewEra2.Civilization;
using NewEra2.Const;
using NewEra2.Core;
using NewEra2.KingdomManagement;
using UnityEngine;

namespace NewEra2.Careers
{
    /// <summary>
    /// Compact value-type career state per sapient unit to avoid per-unit heap bloat and GC pressure at 10k+ population.
    /// </summary>
    public struct UnitCareerRecord
    {
        public string CareerId;
        public string PreviousCareerId;
        public CareerRank Rank;
        public float Proficiency;
        public float EffectiveTenureYears;
        public ushort ActualTenureYears;
        public byte YearsSinceSwitchCheck;
        public ushort SwitchCount;
        public short BonusHealth;
        public byte BonusDamage;
        public byte BonusArmor;
        public short BonusStamina;
        public int LastProcessedYear;
        public bool Dirty;
        public bool BonusStatsApplied;

        public bool HasCareer => !string.IsNullOrEmpty(CareerId);
        public bool HasAnyBonusStats => BonusHealth > 0 || BonusDamage > 0 || BonusArmor > 0 || BonusStamina > 0;
    }

    public sealed class UnitCareerSnapshot
    {
        public bool IsEligible;
        public bool IsAdult;
        public string CareerId = string.Empty;
        public string PreviousCareerId = string.Empty;
        public CareerRank Rank;
        public float Proficiency;
        public float NextRankProficiency;
        public float EffectiveTenureYears;
        public float NextRankEffectiveYears;
        public int ActualTenureYears;
        public int YearsUntilSwitchReview;
        public int SwitchCount;
        public float SpeciesBaseLifespan;
        public float SlowdownFactor = 1f;
        public int BonusHealth;
        public int BonusDamage;
        public int BonusArmor;
        public int BonusStamina;
    }

    /// <summary>
    /// Plan 2.3 Individual Career System:
    /// - Lightweight O(1) within-year activity counters across 8+ extensible channels (including blacksmith & fishing proxies);
    /// - Single-pass annual settlement over living units (proficiency, probabilistic permanent growth, 4-tier promotion, 10-year switch);
    /// - Pre-aggregates per-culture CivDomain & NodeTag career XP in O(1) for Civilization Tree consumption;
    /// - Lazy dirty-flagged compact persistence (1 string key on Actor.data flushed only on save).
    /// </summary>
    public sealed class CareerSystem
    {
        public const int DecadeSwitchIntervalYears = 10;

        public const float RegularReqYears = 3f;
        public const float RegularReqProficiency = 22f;
        public const float SeniorReqYears = 9f;
        public const float SeniorReqProficiency = 72f;
        public const float EliteReqYears = 20f;
        public const float EliteReqProficiency = 160f;

        public const short MaxBonusHealth = 80;
        public const byte MaxBonusDamage = 15;
        public const byte MaxBonusArmor = 12;
        public const short MaxBonusStamina = 90;
        public const float MaxCultivatedCoreStat = 35f;

        private const int InlineChannelCapacity = 12;

        private struct ActivityBuffer
        {
            public ushort C0, C1, C2, C3, C4, C5, C6, C7, C8, C9, C10, C11;
            public ushort[] Overflow;

            public void Add(int idx, int amount)
            {
                if (idx < 0 || amount <= 0) return;
                switch (idx)
                {
                    case 0: C0 = SatAdd(C0, amount); break;
                    case 1: C1 = SatAdd(C1, amount); break;
                    case 2: C2 = SatAdd(C2, amount); break;
                    case 3: C3 = SatAdd(C3, amount); break;
                    case 4: C4 = SatAdd(C4, amount); break;
                    case 5: C5 = SatAdd(C5, amount); break;
                    case 6: C6 = SatAdd(C6, amount); break;
                    case 7: C7 = SatAdd(C7, amount); break;
                    case 8: C8 = SatAdd(C8, amount); break;
                    case 9: C9 = SatAdd(C9, amount); break;
                    case 10: C10 = SatAdd(C10, amount); break;
                    case 11: C11 = SatAdd(C11, amount); break;
                    default:
                        int ovIdx = idx - InlineChannelCapacity;
                        if (Overflow == null)
                            Overflow = new ushort[Math.Max(8, ovIdx + 4)];
                        else if (ovIdx >= Overflow.Length)
                            Array.Resize(ref Overflow, ovIdx + 8);
                        Overflow[ovIdx] = SatAdd(Overflow[ovIdx], amount);
                        break;
                }
            }

            public int Get(int idx)
            {
                switch (idx)
                {
                    case 0: return C0;
                    case 1: return C1;
                    case 2: return C2;
                    case 3: return C3;
                    case 4: return C4;
                    case 5: return C5;
                    case 6: return C6;
                    case 7: return C7;
                    case 8: return C8;
                    case 9: return C9;
                    case 10: return C10;
                    case 11: return C11;
                    default:
                        int ovIdx = idx - InlineChannelCapacity;
                        return Overflow != null && ovIdx >= 0 && ovIdx < Overflow.Length ? Overflow[ovIdx] : 0;
                }
            }

            private static ushort SatAdd(ushort cur, int add)
            {
                int next = cur + add;
                return next >= ushort.MaxValue ? ushort.MaxValue : (ushort)next;
            }
        }

        private sealed class CityEnvFlags
        {
            public bool HasDocks;
            public bool HasMineOrMetal;
            public bool HasLibrary;
            public int FishRoundRobin;
            public long CachedLeadSmithActorId = -1L;
            public readonly List<long> CachedFisherActorIds = new List<long>(8);
            public bool FishersScannedThisYear;
        }

        private readonly CareerLibrary _library;
        private readonly CareerLifespanRules _lifespanRules;
        private readonly KingdomAdminManager _kingdomAdminManager;

        private readonly Dictionary<long, UnitCareerRecord> _records = new Dictionary<long, UnitCareerRecord>(4096);
        private readonly HashSet<long> _hydratedActorIds = new HashSet<long>();
        private readonly Dictionary<long, ActivityBuffer> _yearlyActivities = new Dictionary<long, ActivityBuffer>(2048);
        private readonly Dictionary<long, CityEnvFlags> _cityEnvCache = new Dictionary<long, CityEnvFlags>(128);
        private readonly Dictionary<long, float[]> _cultureDomainXp = new Dictionary<long, float[]>(64);
        private readonly Dictionary<long, float[]> _cultureTagXp = new Dictionary<long, float[]>(64);
        private float[] _weightsScratch = new float[16];

        private int _lastProcessedWorldYear = int.MinValue;
        private bool _disableImmortality;

        public CareerLibrary Library => _library;
        public CareerLifespanRules LifespanRules => _lifespanRules;
        public int TrackedUnitCount => _records.Count;

        public bool DisableImmortality
        {
            get => _disableImmortality;
            set => _disableImmortality = value;
        }

        public CareerSystem(
            CareerLibrary library,
            CareerLifespanRules lifespanRules,
            KingdomAdminManager kingdomAdminManager)
        {
            _library = library;
            _lifespanRules = lifespanRules;
            _kingdomAdminManager = kingdomAdminManager;
        }

        public void Clear()
        {
            _records.Clear();
            _hydratedActorIds.Clear();
            _yearlyActivities.Clear();
            _cityEnvCache.Clear();
            _cultureDomainXp.Clear();
            _cultureTagXp.Clear();
            _lastProcessedWorldYear = int.MinValue;
        }

        public void RemoveActor(Actor actor)
        {
            if (actor?.data == null) return;
            long id = actor.data.id;
            _records.Remove(id);
            _hydratedActorIds.Remove(id);
            _yearlyActivities.Remove(id);
        }

        public void RecordActivity(Actor actor, int channelIndex, int amount = 1)
        {
            if (channelIndex < 0 || amount <= 0 || actor == null || actor.isRekt() || !actor.isAlive())
                return;
            if (actor.asset == null || actor.asset.is_boat || !actor.isSapient())
                return;

            long id = actor.data.id;
            _yearlyActivities.TryGetValue(id, out var buf);
            buf.Add(channelIndex, amount);
            _yearlyActivities[id] = buf;
        }

        public void RecordActivityByKey(Actor actor, string activityKey, int amount = 1)
        {
            int ch = _library.GetActivityChannel(activityKey);
            if (ch >= 0) RecordActivity(actor, ch, amount);
        }

        /// <summary>
        /// Fishing boat proxy: credits fish catches from a city's fishing boat to an adult citizen
        /// in that city (preferring active career_fisher citizens).
        /// </summary>
        public void RecordBoatFishingCatch(Actor boatActor)
        {
            if (boatActor == null || boatActor.isRekt()) return;
            var city = boatActor.city ?? boatActor.getHomeBuilding()?.city;
            if (city == null || city.isRekt() || city.units == null || city.units.Count == 0)
                return;

            long cityId = city.getID();
            if (!_cityEnvCache.TryGetValue(cityId, out var env))
            {
                env = new CityEnvFlags { HasDocks = true };
                _cityEnvCache[cityId] = env;
            }

            if (!env.FishersScannedThisYear && env.CachedFisherActorIds.Count == 0)
            {
                env.FishersScannedThisYear = true;
                for (int i = 0; i < city.units.Count; i++)
                {
                    var cand = city.units[i];
                    if (cand == null || cand.isRekt() || !cand.isAlive() || cand.asset.is_boat || !cand.isAdult() || !cand.isSapient())
                        continue;
                    if (_records.TryGetValue(cand.data.id, out var cRec) && cRec.CareerId == CareerLibrary.FisherId)
                        env.CachedFisherActorIds.Add(cand.data.id);
                }
            }

            int fisherCount = env.CachedFisherActorIds.Count;
            if (fisherCount > 0 && World.world?.units != null)
            {
                int fStart = Math.Abs(env.FishRoundRobin++) % fisherCount;
                for (int i = 0; i < fisherCount; i++)
                {
                    long fid = env.CachedFisherActorIds[(fStart + i) % fisherCount];
                    var fisher = World.world.units.get(fid);
                    if (fisher != null && !fisher.isRekt() && fisher.isAlive() && fisher.city == city
                        && _records.TryGetValue(fid, out var fRec) && fRec.CareerId == CareerLibrary.FisherId)
                    {
                        RecordActivity(fisher, _library.ChFish, 1);
                        return;
                    }
                }
            }

            int count = city.units.Count;
            int start = Math.Abs(env.FishRoundRobin++) % count;
            for (int step = 0; step < Math.Min(count, 16); step++)
            {
                var u = city.units[(start + step) % count];
                if (u == null || u.isRekt() || !u.isAlive() || u.asset.is_boat || !u.isAdult() || !u.isSapient())
                    continue;
                if (u.isKing() || u.isCityLeader()) continue;

                RecordActivity(u, _library.ChFish, 1);
                return;
            }
        }

        /// <summary>
        /// Blacksmith behavioral proxy: credits equipment forging to both the crafting citizen
        /// and the city's lead smith (if another citizen holds career_smith in that city).
        /// </summary>
        public void RecordEquipmentForged(Actor crafter, City city)
        {
            if (crafter != null && !crafter.isRekt() && crafter.isAlive() && !crafter.asset.is_boat && crafter.isSapient())
            {
                RecordActivity(crafter, _library.ChForge, 2);
            }

            var targetCity = city ?? crafter?.city;
            if (targetCity == null || targetCity.isRekt() || targetCity.units == null) return;

            long cid = targetCity.getID();
            if (_cityEnvCache.TryGetValue(cid, out var env) && env.CachedLeadSmithActorId >= 0L)
            {
                var smith = World.world?.units?.get(env.CachedLeadSmithActorId);
                if (smith != null && !smith.isRekt() && smith.isAlive() && smith.city == targetCity && smith != crafter)
                {
                    RecordActivity(smith, _library.ChForge, 2);
                }
            }
        }

        /// <summary>
        /// Returns bonus item crafting tries if the actor or their city's lead smith is Senior/Elite.
        /// </summary>
        public int GetCitySmithCraftingBonusTries(Actor crafter, City city)
        {
            int bonus = 0;
            if (crafter?.data != null && _records.TryGetValue(crafter.data.id, out var cRec) && cRec.CareerId == CareerLibrary.SmithId)
            {
                if (cRec.Rank == CareerRank.Elite) bonus = 2;
                else if (cRec.Rank == CareerRank.Senior) bonus = 1;
            }

            var targetCity = city ?? crafter?.city;
            if (targetCity != null && !targetCity.isRekt() && _cityEnvCache.TryGetValue(targetCity.getID(), out var env) && env.CachedLeadSmithActorId >= 0L)
            {
                if (_records.TryGetValue(env.CachedLeadSmithActorId, out var sRec) && sRec.CareerId == CareerLibrary.SmithId)
                {
                    int smithBonus = sRec.Rank == CareerRank.Elite ? 2 : (sRec.Rank == CareerRank.Senior ? 1 : 0);
                    if (smithBonus > bonus) bonus = smithBonus;
                }
            }
            return bonus;
        }

        public bool TryGetBonusStats(long actorId, out short hp, out byte dmg, out byte armor, out short stamina)
        {
            if (_records.TryGetValue(actorId, out var rec) && rec.HasAnyBonusStats)
            {
                hp = rec.BonusHealth;
                dmg = rec.BonusDamage;
                armor = rec.BonusArmor;
                stamina = rec.BonusStamina;
                return true;
            }
            hp = 0;
            dmg = 0;
            armor = 0;
            stamina = 0;
            return false;
        }

        public void ProcessYear(int currentYear)
        {
            if (_lastProcessedWorldYear >= currentYear) return;
            _lastProcessedWorldYear = currentYear;

            RefreshCityEnvironmentCache();
            ResetCultureDomainAccumulators();

            if (_disableImmortality && World.world?.clans != null)
            {
                foreach (var clan in World.world.clans)
                {
                    if (clan != null && !clan.isRekt() && clan.hasTrait("blood_of_eons"))
                    {
                        clan.removeTrait("blood_of_eons");
                        clan.forceRecalcBaseStats();
                    }
                }
            }

            var units = World.world?.units?.getSimpleList();
            if (units != null)
            {
                int count = units.Count;
                for (int i = 0; i < count; i++)
                {
                    var actor = units[i];
                    if (actor == null || actor.isRekt() || !actor.isAlive()) continue;
                    if (actor.asset == null || actor.asset.is_boat || !actor.isSapient()) continue;

                    if (_disableImmortality && actor.hasTrait("immortal"))
                    {
                        actor.removeTrait("immortal");
                        actor.setStatsDirty();
                    }

                    if (!actor.isAdult()) continue;
                    ProcessAdultActorYear(actor, currentYear, accumulateCultureXp: true);
                }
            }

            _yearlyActivities.Clear();
        }

        public void ProcessSingleActorYear(Actor actor, int currentYear)
        {
            if (actor == null || actor.isRekt() || !actor.isAlive() || actor.asset == null || actor.asset.is_boat || !actor.isSapient())
                return;
            if (!actor.isAdult()) return;

            RefreshSingleCityEnvironment(actor.city);
            ProcessAdultActorYear(actor, currentYear, accumulateCultureXp: false);
            _yearlyActivities.Remove(actor.data.id);
        }

        private void ProcessAdultActorYear(Actor actor, int currentYear, bool accumulateCultureXp)
        {
            long id = actor.data.id;
            EnsureHydrated(actor, id);

            _records.TryGetValue(id, out var rec);
            if (rec.LastProcessedYear >= currentYear) return;

            _yearlyActivities.TryGetValue(id, out var actBuf);
            InjectImplicitRoleActivity(actor, ref actBuf);

            CityEnvFlags cityEnv = null;
            if (actor.city != null && !actor.city.isRekt())
                _cityEnvCache.TryGetValue(actor.city.getID(), out cityEnv);

            // 1. Initial career assignment or 10-year career switch review
            CareerAsset career = rec.HasCareer ? _library.Get(rec.CareerId) : null;
            if (career == null)
            {
                career = PickCareerForActor(actor, null, CareerRank.Intern, 0f, ref actBuf, cityEnv);
                if (career == null) return;
                rec.CareerId = career.Id;
                rec.Rank = CareerRank.Intern;
                rec.Proficiency = 0f;
                rec.EffectiveTenureYears = 0f;
                rec.ActualTenureYears = 0;
                rec.YearsSinceSwitchCheck = 0;
                rec.Dirty = true;
            }
            else
            {
                rec.YearsSinceSwitchCheck++;
                if (rec.YearsSinceSwitchCheck >= DecadeSwitchIntervalYears)
                {
                    rec.YearsSinceSwitchCheck = 0;
                    var switched = PickCareerForActor(actor, career, rec.Rank, rec.Proficiency, ref actBuf, cityEnv);
                    if (switched != null && switched != career)
                    {
                        rec.PreviousCareerId = career.Id;
                        rec.CareerId = switched.Id;
                        rec.Rank = CareerRank.Intern;
                        rec.Proficiency *= 0.20f;
                        rec.EffectiveTenureYears = 0f;
                        rec.ActualTenureYears = 0;
                        if (rec.SwitchCount < ushort.MaxValue) rec.SwitchCount++;
                        career = switched;
                    }
                    rec.Dirty = true;
                }
            }

            // 2. Longevity slow-burn suppression factor
            float slowdown = _lifespanRules.ComputeSlowdownFactor(actor);

            // 3. Annual proficiency accumulation (amplified by culture's tag-linked continuous bonuses & TagAmplifiers)
            int actions = career.ActivityChannelIndex >= 0 ? actBuf.Get(career.ActivityChannelIndex) : 0;
            float actionBonus = actions > 0 && career.ActionHalfSaturation > 0f
                ? career.ActionMaxAnnualProficiency * (actions / (actions + career.ActionHalfSaturation))
                : 0f;
            if (actionBonus > 0f) actionBonus *= 1f + ImprovementEdition.LearnedPercent(actor, career.Id) * 0.01f;
            float rawProfGain = career.PassiveAnnualProficiency + actionBonus;
            float cultureProfMult = 1f;
            if (actor.culture != null && !actor.culture.isRekt() && ModClass.I?.CivTreeSystem != null)
                cultureProfMult += ModClass.I.CivTreeSystem.GetCareerProficiencyBonus(actor.culture, career.Id);
            float profGain = rawProfGain * slowdown * cultureProfMult;

            rec.Proficiency += profGain;
            rec.EffectiveTenureYears += slowdown;
            if (rec.ActualTenureYears < ushort.MaxValue) rec.ActualTenureYears++;
            rec.LastProcessedYear = currentYear;
            rec.Dirty = true;

            // 4. Probabilistic permanent stat growth (suppressed by longevity slowdown)
            float rankGrowthFactor = 1f + (int)rec.Rank * 0.12f;
            float activeWorkFactor = actions > 0 ? 1.20f : 0.85f;
            float growthChance = Mathf.Clamp01(career.BaseGrowthChance * rankGrowthFactor * activeWorkFactor * slowdown);
            if (career.GrowthRewards.Count > 0 && Randy.randomChance(growthChance))
            {
                ApplyPermanentGrowthReward(actor, ref rec, career.GrowthRewards);
            }

            // 5. Four-tier promotion check (at most 1 rank step per year)
            TryPromoteRank(ref rec);

            // Cache city lead smith & active fishers for behavioral proxies
            if (cityEnv != null)
            {
                if (career.Id == CareerLibrary.SmithId)
                {
                    if (cityEnv.CachedLeadSmithActorId < 0L
                        || (_records.TryGetValue(cityEnv.CachedLeadSmithActorId, out var prevSmith) && rec.Proficiency > prevSmith.Proficiency))
                    {
                        cityEnv.CachedLeadSmithActorId = id;
                    }
                }
                else if (career.Id == CareerLibrary.FisherId)
                {
                    cityEnv.CachedFisherActorIds.Add(id);
                    cityEnv.FishersScannedThisYear = true;
                }
            }

            // Ensure bonus stats are applied to Actor if loaded from save before first updateStats
            if (rec.HasAnyBonusStats && !rec.BonusStatsApplied)
            {
                rec.BonusStatsApplied = true;
                actor.setStatsDirty();
            }

            _records[id] = rec;

            // 6. Aggregate into Culture's CivDomain base XP pool in O(1)
            if (accumulateCultureXp && actor.culture != null && !actor.culture.isRekt())
            {
                AccumulateCultureCareerXp(actor.culture.getID(), career, rec.Rank, profGain, actions);
            }
        }

        public bool TryGetCultureDomainCareerXp(Culture culture, out float[] domainTotals)
        {
            if (culture != null && !culture.isRekt() && _cultureDomainXp.TryGetValue(culture.getID(), out domainTotals))
                return true;
            domainTotals = null;
            return false;
        }

        public bool TryGetCultureTagCareerXp(Culture culture, out float[] tagTotals)
        {
            if (culture != null && !culture.isRekt() && _cultureTagXp.TryGetValue(culture.getID(), out tagTotals))
                return true;
            tagTotals = null;
            return false;
        }

        public UnitCareerSnapshot BuildSnapshot(Actor actor)
        {
            var snap = new UnitCareerSnapshot();
            if (actor == null || actor.isRekt() || actor.asset == null || actor.asset.is_boat || !actor.isSapient())
                return snap;

            snap.IsEligible = true;
            snap.IsAdult = actor.isAdult();
            snap.SpeciesBaseLifespan = _lifespanRules.GetSpeciesBaseLifespan(actor);
            snap.SlowdownFactor = _lifespanRules.ComputeSlowdownFactor(actor);

            if (actor.data == null) return snap;
            long id = actor.data.id;
            EnsureHydrated(actor, id);

            if (_records.TryGetValue(id, out var rec) && rec.HasCareer)
            {
                snap.CareerId = rec.CareerId;
                snap.PreviousCareerId = rec.PreviousCareerId ?? string.Empty;
                snap.Rank = rec.Rank;
                snap.Proficiency = rec.Proficiency;
                snap.EffectiveTenureYears = rec.EffectiveTenureYears;
                snap.ActualTenureYears = rec.ActualTenureYears;
                snap.YearsUntilSwitchReview = Math.Max(1, DecadeSwitchIntervalYears - rec.YearsSinceSwitchCheck);
                snap.SwitchCount = rec.SwitchCount;
                snap.BonusHealth = rec.BonusHealth;
                snap.BonusDamage = rec.BonusDamage;
                snap.BonusArmor = rec.BonusArmor;
                snap.BonusStamina = rec.BonusStamina;
                GetNextPromotionThresholds(rec.Rank, out snap.NextRankEffectiveYears, out snap.NextRankProficiency);
            }
            else
            {
                snap.YearsUntilSwitchReview = DecadeSwitchIntervalYears;
                GetNextPromotionThresholds(CareerRank.Intern, out snap.NextRankEffectiveYears, out snap.NextRankProficiency);
            }

            return snap;
        }

        public bool TryGetRecord(Actor actor, out UnitCareerRecord record)
        {
            if (actor?.data != null)
            {
                long id = actor.data.id;
                EnsureHydrated(actor, id);
                return _records.TryGetValue(id, out record);
            }
            record = default;
            return false;
        }

        public void SetRecordForActor(Actor actor, UnitCareerRecord record)
        {
            if (actor?.data == null) return;
            long id = actor.data.id;
            _hydratedActorIds.Add(id);
            record.Dirty = true;
            _records[id] = record;
            if (record.CareerId == CareerLibrary.FisherId && actor.city != null && !actor.city.isRekt())
            {
                long cid = actor.city.getID();
                if (!_cityEnvCache.TryGetValue(cid, out var env))
                {
                    env = new CityEnvFlags();
                    _cityEnvCache[cid] = env;
                }
                if (!env.CachedFisherActorIds.Contains(id))
                    env.CachedFisherActorIds.Add(id);
            }
            if (record.HasAnyBonusStats)
                actor.setStatsDirty();
        }

        /// <summary>
        /// Flushes all dirty career records into their corresponding Actor.data["ne2_career"] compact string.
        /// Invoked automatically right before WorldBox saves the world.
        /// </summary>
        public int FlushAllToActorData()
        {
            if (_records.Count == 0 || World.world?.units == null) return 0;

            int flushed = 0;
            var keys = new List<long>(_records.Keys);
            var sb = new StringBuilder(64);

            for (int i = 0; i < keys.Count; i++)
            {
                long id = keys[i];
                var rec = _records[id];
                if (!rec.Dirty) continue;

                var actor = World.world.units.get(id);
                if (actor == null || actor.isRekt() || actor.data == null)
                {
                    _records.Remove(id);
                    _hydratedActorIds.Remove(id);
                    continue;
                }

                if (rec.HasCareer)
                {
                    actor.data.set(Ne2Const.DataUnitCareer, SerializeRecord(ref rec, sb));
                    flushed++;
                }
                rec.Dirty = false;
                _records[id] = rec;
            }

            return flushed;
        }

        /// <summary>
        /// Synthetic high-population benchmark helper verifying single-year career settlement throughput
        /// without mutating the live world state.
        /// </summary>
        public double BenchmarkBatchSettlementMilliseconds(int unitCount)
        {
            var careers = _library.Careers;
            if (careers.Count == 0 || unitCount <= 0) return 0d;

            var benchRecords = new UnitCareerRecord[unitCount];
            for (int i = 0; i < unitCount; i++)
            {
                benchRecords[i] = new UnitCareerRecord
                {
                    CareerId = careers[i % careers.Count].Id,
                    Rank = (CareerRank)(i % 4),
                    Proficiency = (i % 150) * 1.1f,
                    EffectiveTenureYears = i % 22,
                    ActualTenureYears = (ushort)(i % 30),
                    YearsSinceSwitchCheck = (byte)(i % 10)
                };
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            float domainSink = 0f;
            for (int i = 0; i < unitCount; i++)
            {
                var rec = benchRecords[i];
                var career = _library.Get(rec.CareerId);
                float slowdown = (i & 3) == 0 ? 0.30f : 1.0f;
                int actions = (i % 7) + 1;
                float gain = (career.PassiveAnnualProficiency
                    + career.ActionMaxAnnualProficiency * (actions / (actions + career.ActionHalfSaturation))) * slowdown;
                rec.Proficiency += gain;
                rec.EffectiveTenureYears += slowdown;
                rec.ActualTenureYears++;
                rec.YearsSinceSwitchCheck++;
                if (rec.YearsSinceSwitchCheck >= DecadeSwitchIntervalYears)
                    rec.YearsSinceSwitchCheck = 0;
                TryPromoteRank(ref rec);
                domainSink += gain * CareerLibrary.GetRankCivMultiplier(rec.Rank);
                benchRecords[i] = rec;
            }
            sw.Stop();
            if (domainSink < 0f) Debug.Log(domainSink);
            return sw.Elapsed.TotalMilliseconds;
        }

        private void EnsureHydrated(Actor actor, long id)
        {
            if (_hydratedActorIds.Contains(id)) return;
            _hydratedActorIds.Add(id);

            if (actor?.data == null) return;
            actor.data.get(Ne2Const.DataUnitCareer, out string raw, string.Empty);
            if (!string.IsNullOrEmpty(raw) && TryDeserializeRecord(raw, out var loaded))
            {
                _records[id] = loaded;
                if (loaded.HasAnyBonusStats)
                    actor.setStatsDirty();
            }
        }

        private void InjectImplicitRoleActivity(Actor actor, ref ActivityBuffer buf)
        {
            if (actor.isKing() || actor.isCityLeader())
            {
                buf.Add(_library.ChGovern, 4);
            }
            else if (actor.hasClan() && actor.clan.getChief() == actor)
            {
                buf.Add(_library.ChGovern, 2);
            }

            if (actor.isWarrior())
            {
                buf.Add(_library.ChCombat, 2);
            }

            if (actor.kingdom != null && !actor.kingdom.isRekt() && _kingdomAdminManager != null)
            {
                var ks = _kingdomAdminManager.Get(actor.kingdom);
                if (ks != null)
                {
                    long uid = actor.data.id;
                    if (ks.ChiefScientistActorId == uid)
                        buf.Add(_library.ChScholar, 5);
                    else if (ks.ChiefCulturalOfficerActorId == uid)
                    {
                        buf.Add(_library.ChScholar, 3);
                        buf.Add(_library.ChGovern, 2);
                    }
                }
            }
        }

        private CareerAsset PickCareerForActor(
            Actor actor,
            CareerAsset currentCareer,
            CareerRank currentRank,
            float currentProficiency,
            ref ActivityBuffer actBuf,
            CityEnvFlags cityEnv)
        {
            var careers = _library.Careers;
            int count = careers.Count;
            if (count == 0) return null;

            bool isRuler = actor.isKing() || actor.isCityLeader();
            bool isWarrior = actor.isWarrior();
            bool isChiefSci = false;
            bool isChiefCul = false;

            if (actor.kingdom != null && !actor.kingdom.isRekt() && _kingdomAdminManager != null)
            {
                var ks = _kingdomAdminManager.Get(actor.kingdom);
                if (ks != null)
                {
                    long uid = actor.data.id;
                    isChiefSci = ks.ChiefScientistActorId == uid;
                    isChiefCul = ks.ChiefCulturalOfficerActorId == uid;
                }
            }

            int aInt = Mathf.Max(1, actor.intelligence);
            int aStew = Mathf.Max(1, actor.stewardship);
            int aDip = Mathf.Max(1, actor.diplomacy);
            int aWar = Mathf.Max(1, actor.warfare);

            float totalWeight = 0f;
            if (_weightsScratch.Length < count)
                _weightsScratch = new float[count + 8];

            for (int i = 0; i < count; i++)
            {
                var c = careers[i];
                if (c.RequiresCityDocks && (cityEnv == null || !cityEnv.HasDocks))
                {
                    _weightsScratch[i] = 0f;
                    continue;
                }
                if (c.RequiresCityMineOrMetal && (cityEnv == null || !cityEnv.HasMineOrMetal) && !actor.hasTrait("miner"))
                {
                    _weightsScratch[i] = 0f;
                    continue;
                }
                if (c.RequiresCityLibrary && (cityEnv == null || !cityEnv.HasLibrary) && !isChiefSci && !isChiefCul && aInt < 12)
                {
                    _weightsScratch[i] = 0f;
                    continue;
                }

                float score = c.BaseSwitchWeight
                    + c.IntWeight * aInt
                    + c.StewWeight * aStew
                    + c.DipWeight * aDip
                    + c.WarWeight * aWar;

                int act = c.ActivityChannelIndex >= 0 ? actBuf.Get(c.ActivityChannelIndex) : 0;
                if (act > 0)
                    score += Mathf.Min(18f, act * 2.2f);

                if (c.PreferredByRulers)
                {
                    if (isRuler || isChiefCul) score *= 3.2f;
                    else if (!actor.hasClan()) score *= 0.45f;
                }

                if (c.PreferredByWarriors)
                {
                    if (isWarrior) score *= 2.8f;
                    else score *= 0.55f;
                }

                if (isChiefSci && c.Id == CareerLibrary.ScholarId)
                    score *= 3.5f;

                if (actor.hasTrait("miner") && c.Id == CareerLibrary.MinerId)
                    score *= 2.2f;
                if ((actor.hasTrait("genius") || actor.hasTrait("wise")) && c.Id == CareerLibrary.ScholarId)
                    score *= 2.2f;
                if ((actor.hasTrait("strong") || actor.hasTrait("tough")) && (c.Id == CareerLibrary.SoldierId || c.Id == CareerLibrary.SmithId))
                    score *= 1.5f;

                if (c.CustomAffinityHook != null)
                    score = Mathf.Max(0f, score + c.CustomAffinityHook(actor));

                // Mastery & incumbency inertia: seasoned masters rarely abandon their trade unless strongly pulled elsewhere
                if (currentCareer == c)
                {
                    float inertia = 1.25f + (int)currentRank * 0.55f + Mathf.Min(0.8f, currentProficiency * 0.004f);
                    score *= inertia;
                }

                float w = score > 0.05f ? score * score : 0f;
                _weightsScratch[i] = w;
                totalWeight += w;
            }

            if (totalWeight <= 0f)
                return _library.Get(CareerLibrary.FarmerId) ?? careers[0];

            float roll = Randy.randomFloat(0f, totalWeight);
            for (int i = 0; i < count; i++)
            {
                float w = _weightsScratch[i];
                if (w <= 0f) continue;
                if (roll <= w) return careers[i];
                roll -= w;
            }
            return careers[0];
        }

        private static void ApplyPermanentGrowthReward(Actor actor, ref UnitCareerRecord rec, List<CareerGrowthReward> rewards)
        {
            float total = 0f;
            for (int i = 0; i < rewards.Count; i++)
                total += Mathf.Max(0f, rewards[i].Weight);
            if (total <= 0f) return;

            float roll = Randy.randomFloat(0f, total);
            CareerGrowthReward chosen = rewards[0];
            for (int i = 0; i < rewards.Count; i++)
            {
                float w = Mathf.Max(0f, rewards[i].Weight);
                if (roll <= w)
                {
                    chosen = rewards[i];
                    break;
                }
                roll -= w;
            }

            switch (chosen.StatKey)
            {
                case "health":
                    if (rec.BonusHealth < MaxBonusHealth)
                    {
                        rec.BonusHealth = (short)Math.Min(MaxBonusHealth, rec.BonusHealth + Mathf.Max(1, Mathf.RoundToInt(chosen.Amount)));
                        rec.BonusStatsApplied = true;
                        actor.setStatsDirty();
                    }
                    break;
                case "damage":
                    if (rec.BonusDamage < MaxBonusDamage)
                    {
                        rec.BonusDamage = (byte)Math.Min(MaxBonusDamage, rec.BonusDamage + Mathf.Max(1, Mathf.RoundToInt(chosen.Amount)));
                        rec.BonusStatsApplied = true;
                        actor.setStatsDirty();
                    }
                    break;
                case "armor":
                    if (rec.BonusArmor < MaxBonusArmor)
                    {
                        rec.BonusArmor = (byte)Math.Min(MaxBonusArmor, rec.BonusArmor + Mathf.Max(1, Mathf.RoundToInt(chosen.Amount)));
                        rec.BonusStatsApplied = true;
                        actor.setStatsDirty();
                    }
                    break;
                case "stamina":
                    if (rec.BonusStamina < MaxBonusStamina)
                    {
                        rec.BonusStamina = (short)Math.Min(MaxBonusStamina, rec.BonusStamina + Mathf.Max(1, Mathf.RoundToInt(chosen.Amount)));
                        rec.BonusStatsApplied = true;
                        actor.setStatsDirty();
                    }
                    break;
                case "intelligence":
                case "stewardship":
                case "diplomacy":
                case "warfare":
                    if (actor.data != null && actor.data[chosen.StatKey] < MaxCultivatedCoreStat)
                    {
                        actor.data[chosen.StatKey] += Mathf.Max(1f, chosen.Amount);
                        actor.setStatsDirty();
                    }
                    break;
            }
        }

        public static void TryPromoteRank(ref UnitCareerRecord rec)
        {
            switch (rec.Rank)
            {
                case CareerRank.Intern:
                    if (rec.EffectiveTenureYears + 0.001f >= RegularReqYears && rec.Proficiency + 0.001f >= RegularReqProficiency)
                        rec.Rank = CareerRank.Regular;
                    break;
                case CareerRank.Regular:
                    if (rec.EffectiveTenureYears + 0.001f >= SeniorReqYears && rec.Proficiency + 0.001f >= SeniorReqProficiency)
                        rec.Rank = CareerRank.Senior;
                    break;
                case CareerRank.Senior:
                    if (rec.EffectiveTenureYears + 0.001f >= EliteReqYears && rec.Proficiency + 0.001f >= EliteReqProficiency)
                        rec.Rank = CareerRank.Elite;
                    break;
            }
        }

        public static void GetNextPromotionThresholds(CareerRank currentRank, out float reqYears, out float reqProf)
        {
            switch (currentRank)
            {
                case CareerRank.Intern:
                    reqYears = RegularReqYears;
                    reqProf = RegularReqProficiency;
                    break;
                case CareerRank.Regular:
                    reqYears = SeniorReqYears;
                    reqProf = SeniorReqProficiency;
                    break;
                case CareerRank.Senior:
                    reqYears = EliteReqYears;
                    reqProf = EliteReqProficiency;
                    break;
                default:
                    reqYears = EliteReqYears;
                    reqProf = EliteReqProficiency;
                    break;
            }
        }

        private void RefreshCityEnvironmentCache()
        {
            _cityEnvCache.Clear();
            if (World.world?.cities == null) return;
            foreach (var city in World.world.cities.list)
            {
                RefreshSingleCityEnvironment(city);
            }
        }

        private void RefreshSingleCityEnvironment(City city)
        {
            if (city == null || city.isRekt()) return;
            var flags = new CityEnvFlags();
            if (city.buildings != null)
            {
                foreach (var b in city.buildings)
                {
                    if (b == null || b.asset == null || b.isUnderConstruction()) continue;
                    string t = b.asset.type;
                    if (t == "type_docks") flags.HasDocks = true;
                    else if (t == "type_mine") flags.HasMineOrMetal = true;
                    else if (t == "type_library") flags.HasLibrary = true;
                }
            }
            if (!flags.HasMineOrMetal && city.hasStorages())
            {
                if (city.getResourcesAmount("common_metals") > 0
                    || city.getResourcesAmount("stone") > 4
                    || city.getResourcesAmount("silver") > 0
                    || city.getResourcesAmount("mythril") > 0)
                {
                    flags.HasMineOrMetal = true;
                }
            }
            _cityEnvCache[city.getID()] = flags;
        }

        private void ResetCultureDomainAccumulators()
        {
            foreach (var pair in _cultureDomainXp)
                Array.Clear(pair.Value, 0, pair.Value.Length);
            foreach (var pair in _cultureTagXp)
                Array.Clear(pair.Value, 0, pair.Value.Length);
        }

        private void AccumulateCultureCareerXp(long cultureId, CareerAsset career, CareerRank rank, float profGain, int actions)
        {
            if (!_cultureDomainXp.TryGetValue(cultureId, out var arr))
            {
                arr = new float[8];
                _cultureDomainXp[cultureId] = arr;
            }

            int tagCap = Math.Max(NodeTagLibrary.CanonicalTagCount, ModClass.I?.NodeTags?.Count ?? NodeTagLibrary.CanonicalTagCount);
            if (!_cultureTagXp.TryGetValue(cultureId, out var tagArr) || tagArr.Length < tagCap)
            {
                tagArr = new float[tagCap];
                _cultureTagXp[cultureId] = tagArr;
            }

            float rankMult = CareerLibrary.GetRankCivMultiplier(rank);
            float laborFactor = actions > 0 ? 1.15f : 0.75f;
            float unitContribution = (0.35f + profGain * 0.08f) * rankMult * career.CivXpScale * laborFactor;

            int primaryIdx = (int)career.PrimaryDomain;
            if (primaryIdx >= 0 && primaryIdx < arr.Length)
                arr[primaryIdx] += unitContribution;

            if (career.SecondaryDomain.HasValue)
            {
                int secIdx = (int)career.SecondaryDomain.Value;
                if (secIdx >= 0 && secIdx < arr.Length)
                    arr[secIdx] += unitContribution * career.SecondaryDomainShare;
            }

            var tagWeights = career.CompiledTagWeights;
            for (int i = 0; i < tagWeights.Length; i++)
            {
                var tw = tagWeights[i];
                if (tw.Key >= 0 && tw.Key < tagArr.Length)
                    tagArr[tw.Key] += unitContribution * tw.Value;
            }
        }

        public static string SerializeRecord(ref UnitCareerRecord rec, StringBuilder sb = null)
        {
            sb = sb ?? new StringBuilder(64);
            sb.Clear();
            sb.Append(rec.CareerId ?? string.Empty).Append('|')
              .Append(((int)rec.Rank).ToString(CultureInfo.InvariantCulture)).Append('|')
              .Append(rec.Proficiency.ToString("0.##", CultureInfo.InvariantCulture)).Append('|')
              .Append(rec.EffectiveTenureYears.ToString("0.###", CultureInfo.InvariantCulture)).Append('|')
              .Append(rec.ActualTenureYears.ToString(CultureInfo.InvariantCulture)).Append('|')
              .Append(rec.YearsSinceSwitchCheck.ToString(CultureInfo.InvariantCulture)).Append('|')
              .Append(rec.SwitchCount.ToString(CultureInfo.InvariantCulture)).Append('|')
              .Append(rec.BonusHealth.ToString(CultureInfo.InvariantCulture)).Append('|')
              .Append(rec.BonusDamage.ToString(CultureInfo.InvariantCulture)).Append('|')
              .Append(rec.BonusArmor.ToString(CultureInfo.InvariantCulture)).Append('|')
              .Append(rec.BonusStamina.ToString(CultureInfo.InvariantCulture)).Append('|')
              .Append(rec.LastProcessedYear.ToString(CultureInfo.InvariantCulture)).Append('|')
              .Append(rec.PreviousCareerId ?? string.Empty);
            return sb.ToString();
        }

        public static bool TryDeserializeRecord(string raw, out UnitCareerRecord rec)
        {
            rec = default;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string[] p = raw.Split('|');
            if (p.Length < 11 || string.IsNullOrWhiteSpace(p[0])) return false;

            rec.CareerId = p[0];
            int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rankInt);
            rec.Rank = rankInt >= 0 && rankInt <= (int)CareerRank.Elite ? (CareerRank)rankInt : CareerRank.Intern;
            float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out rec.Proficiency);
            float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out rec.EffectiveTenureYears);
            ushort.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out rec.ActualTenureYears);
            byte.TryParse(p[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out rec.YearsSinceSwitchCheck);
            ushort.TryParse(p[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out rec.SwitchCount);
            short.TryParse(p[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out rec.BonusHealth);
            byte.TryParse(p[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out rec.BonusDamage);
            byte.TryParse(p[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out rec.BonusArmor);
            short.TryParse(p[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out rec.BonusStamina);
            if (p.Length >= 12)
                int.TryParse(p[11], NumberStyles.Integer, CultureInfo.InvariantCulture, out rec.LastProcessedYear);
            if (p.Length >= 13)
                rec.PreviousCareerId = p[12];

            rec.Dirty = false;
            return true;
        }
    }
}
