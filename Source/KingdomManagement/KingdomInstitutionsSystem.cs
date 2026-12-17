using System;
using System.Collections.Generic;
using System.Linq;
using NewEra2.Books;
using NewEra2.CityResearch;
using NewEra2.Civilization;
using NewEra2.Core;
using Newtonsoft.Json;
using UnityEngine;

namespace NewEra2.KingdomManagement
{
    public enum AcademyStage
    {
        Unestablished = 0,
        Established = 1,
        GrandAcademy = 2
    }

    internal sealed class RoyalLibraryState
    {
        internal const string DataKey = "ne2_royal_library";

        public int LastProcessedYear = int.MinValue;
        public int LastMigrationLostVolumes;
        public int TotalDailyLostVolumes;
        public List<LibraryIntegrationJob> Integrations = new List<LibraryIntegrationJob>();
        public List<MigratedArchiveBook> PendingArchive = new List<MigratedArchiveBook>();

        internal static RoyalLibraryState Load(Kingdom kingdom)
        {
            if (kingdom?.data == null) return new RoyalLibraryState();
            kingdom.data.get(DataKey, out string json, string.Empty);
            if (string.IsNullOrEmpty(json)) return new RoyalLibraryState();
            var state = JsonConvert.DeserializeObject<RoyalLibraryState>(json) ?? new RoyalLibraryState();
            state.Integrations ??= new List<LibraryIntegrationJob>();
            state.PendingArchive ??= new List<MigratedArchiveBook>();
            return state;
        }

        internal void Save(Kingdom kingdom)
        {
            if (kingdom?.data == null) return;
            kingdom.data.set(DataKey, JsonConvert.SerializeObject(this));
        }
    }

    internal sealed class LibraryIntegrationJob
    {
        public long SourceCityId;
        public string SourceBookId;
        public string GroupId;
        public string PrimaryVolumeId;
        public int VolumeCount;
        public float ProgressYears;
        public float RequiredYears;
    }

    internal sealed class MigratedArchiveBook
    {
        public string Id;
        public BookKind Kind;
        public string GroupId;
        public BookSource Source;
        public long SourceCityId;
        public long SourceKingdomId;
        public long NativeBookId = -1L;
        public List<MigratedVolume> Volumes = new List<MigratedVolume>();

        internal static MigratedArchiveBook FromSnapshot(CityBookSnapshot snap)
        {
            return new MigratedArchiveBook
            {
                Id = snap.Id,
                Kind = snap.Kind,
                GroupId = snap.GroupId,
                Source = snap.Source,
                SourceCityId = snap.SourceCityId,
                SourceKingdomId = snap.SourceKingdomId,
                NativeBookId = snap.NativeBookId,
                Volumes = snap.Volumes.Select(v => new MigratedVolume
                {
                    Id = v.Id,
                    OriginCityId = v.OriginCityId,
                    OriginKingdomId = v.OriginKingdomId
                }).ToList()
            };
        }

        internal CityBookSnapshot ToSnapshot()
        {
            return new CityBookSnapshot(
                Id,
                Kind,
                GroupId,
                Source,
                SourceCityId,
                SourceKingdomId,
                0f,
                Volumes.Select(v => new BookVolumeSnapshot(v.Id, v.OriginCityId, v.OriginKingdomId)),
                NativeBookId);
        }
    }

    internal sealed class MigratedVolume
    {
        public string Id;
        public long OriginCityId;
        public long OriginKingdomId;
    }

    /// <summary>
    /// Plan 1.5 engine driving Capital Academy and Royal Library:
    /// - Capital Academy: stepped establishment gates (scholarship + population/city tiers),
    ///   Chief Scientist multipliers (direction XP + numerical tech gain), policy-driven direction allocation,
    ///   and national city research overview.
    /// - Royal Library: capital native-library coupling, Chief Cultural Officer 5-fold capabilities,
    ///   unlimited parallel copying from outer cities into Capital Local shelf, national distribution
    ///   to Scattered shelves, national archive duplicate-draw suppression, daily packet loss,
    ///   normal capital relocation (zero loss) vs capital fall Great Migration packet loss.
    /// </summary>
    public sealed class KingdomInstitutionsSystem
    {
        public const string AcademyPrerequisiteDevId = "dev_academy_system";
        public const int GrandAcademyPopulationThreshold = 60;
        public const int GrandAcademyCityThreshold = 2;

        public const float DefaultIntegrationYears = 2.0f;
        public const float BaseDailyLossChance = 0.06f;
        public const float DailyScatteringVolumeLossChance = 0.35f;
        public const float BaseMigrationLossRate = 0.65f;

        public const float SuppressedInitialPassChance = 0.08f;
        public const float SuppressedCandidateWeightFactor = 0.02f;
        internal const float FocusedTopicWeight = 1.5f;

        private readonly KingdomAdminManager _adminManager;
        private readonly KingdomAdminSystem _adminSystem;
        private readonly KingdomDevLibrary _devLibrary;
        private readonly ICityBooks _books;
        private readonly Dictionary<long, RoyalLibraryState> _libraryStates = new Dictionary<long, RoyalLibraryState>();
        private CityTechnologySystem _cityTech;
        private bool _handlingCapitalLossSync;

        public KingdomInstitutionsSystem(
            KingdomAdminManager adminManager,
            KingdomAdminSystem adminSystem,
            KingdomDevLibrary devLibrary,
            ICityBooks books)
        {
            _adminManager = adminManager;
            _adminSystem = adminSystem;
            _devLibrary = devLibrary;
            _books = books;
            _books.BookLoss += OnBookLoss;
        }

        internal void AttachCityTechnologySystem(CityTechnologySystem cityTech)
        {
            _cityTech = cityTech;
        }

        public AcademyStage GetAcademyStage(Kingdom kingdom, int totalPop = -1)
        {
            if (kingdom == null || kingdom.isRekt() || kingdom.capital == null || kingdom.capital.isRekt())
                return AcademyStage.Unestablished;
            if (!_adminSystem.HasAcademyQualification(kingdom))
                return AcademyStage.Unestablished;

            int pop = totalPop >= 0 ? totalPop : KingdomAdminSystem.CountTotalPopulation(kingdom);
            if (pop < KingdomAdminSystem.AcademyPopulationThreshold)
                return AcademyStage.Unestablished;

            int cities = KingdomAdminSystem.CountLivingCities(kingdom);
            return pop >= GrandAcademyPopulationThreshold && cities >= GrandAcademyCityThreshold
                ? AcademyStage.GrandAcademy
                : AcademyStage.Established;
        }

        public bool IsAcademyEstablished(Kingdom kingdom, int totalPop = -1)
            => GetAcademyStage(kingdom, totalPop) != AcademyStage.Unestablished;

        public static string GetAcademyStageKey(AcademyStage stage)
        {
            switch (stage)
            {
                case AcademyStage.Established: return "ne2.status.established";
                case AcademyStage.GrandAcademy: return "ne2.status.academy_expanded";
                default: return "ne2.status.not_established";
            }
        }

        public float GetDirectionExpMultiplier(Kingdom kingdom, int totalPop = -1)
        {
            var stage = GetAcademyStage(kingdom, totalPop);
            if (stage == AcademyStage.Unestablished) return 1f;

            float baseMult = stage == AcademyStage.GrandAcademy ? 1.14f : 1.08f;
            var admin = _adminManager.Get(kingdom);
            var sci = admin != null ? KingdomAdminSystem.ResolveLivingOfficer(kingdom, admin.ChiefScientistActorId) : null;
            if (sci == null) return baseMult;
            return baseMult + Mathf.Clamp(sci.intelligence * 0.03f, 0.05f, 0.75f);
        }

        public float GetTechGainMultiplier(Kingdom kingdom, int totalPop = -1)
        {
            var stage = GetAcademyStage(kingdom, totalPop);
            if (stage == AcademyStage.Unestablished) return 1f;

            float baseMult = stage == AcademyStage.GrandAcademy ? 1.08f : 1.04f;
            var admin = _adminManager.Get(kingdom);
            var sci = admin != null ? KingdomAdminSystem.ResolveLivingOfficer(kingdom, admin.ChiefScientistActorId) : null;
            if (sci == null) return baseMult;
            return baseMult + Mathf.Clamp(sci.intelligence * 0.015f, 0.03f, 0.35f);
        }

        public float GetCityResearchDirectionMultiplier(City city, CityTechnologyAsset technology)
        {
            var kingdom = city?.kingdom;
            if (kingdom == null || kingdom.isRekt() || technology == null) return 1f;

            var stage = GetAcademyStage(kingdom);
            if (stage == AcademyStage.Unestablished) return 1f;

            var admin = _adminManager.Get(kingdom);
            if (admin == null) return 1f;

            var activePolicy = ActivePolicy(kingdom, admin);

            float dirMult = GetDirectionExpMultiplier(kingdom);
            if (activePolicy == KingdomDirectionPolicy.Balanced)
                return 1f + (dirMult - 1f) * 0.35f;

            return MatchesDirectionPolicy(activePolicy, technology.Tags) ? dirMult : 1f;
        }

        internal KingdomDirectionPolicy GetTopicFocus(Kingdom kingdom)
        {
            if (kingdom == null || kingdom.isRekt()) return KingdomDirectionPolicy.Balanced;
            var policy = ActivePolicy(kingdom, _adminManager.Get(kingdom));
            return policy != KingdomDirectionPolicy.Balanced && IsAcademyEstablished(kingdom)
                ? policy : KingdomDirectionPolicy.Balanced;
        }

        internal KingdomDirectionPolicy ActivePolicy(Kingdom kingdom, KingdomAdminState admin)
            => admin != null ? _adminSystem.EffectivePolicy(kingdom, admin) : KingdomDirectionPolicy.Balanced;

        public static bool MatchesDirectionPolicy(KingdomDirectionPolicy policy, IReadOnlyList<string> tags)
        {
            return NodeTagLibrary.MatchesDirectionPolicy(policy, tags);
        }

        public bool IsLibraryEstablished(Kingdom kingdom)
            => kingdom != null && !kingdom.isRekt() && KingdomAdminSystem.CountLibraries(kingdom.capital) > 0;

        public float GetIntegrationSpeedMultiplier(Kingdom kingdom)
        {
            if (!IsLibraryEstablished(kingdom)) return 1f;
            var admin = _adminManager.Get(kingdom);
            var cul = admin != null ? KingdomAdminSystem.ResolveLivingOfficer(kingdom, admin.ChiefCulturalOfficerActorId) : null;
            float mult = 1f;
            if (cul != null)
            {
                float skill = cul.intelligence + cul.diplomacy;
                mult += Mathf.Clamp(skill * 0.025f, 0.08f, 1.00f);
            }
            if (_adminSystem.HasDevelopment(kingdom, "dev_chronicles")) mult += 0.20f;
            if (kingdom.culture != null && !kingdom.culture.isRekt() && ModClass.I?.CivTreeSystem != null)
                mult += ModClass.I.CivTreeSystem.GetContinuousBonus(kingdom.culture, CivContinuousModKey.CopySpeed);
            if (_adminSystem.HasDevelopment(kingdom, "dev_spec_immortal_archives")) mult *= 1.333f;
            return mult;
        }

        public float GetSpreadMultiplier(Kingdom kingdom)
        {
            return IsLibraryEstablished(kingdom) ? GetOfficerSpreadMultiplier(kingdom) : 1f;
        }

        private float GetOfficerSpreadMultiplier(Kingdom kingdom)
        {
            var admin = _adminManager.Get(kingdom);
            var cul = admin != null ? KingdomAdminSystem.ResolveLivingOfficer(kingdom, admin.ChiefCulturalOfficerActorId) : null;
            if (cul == null) return 1f;
            float skill = cul.intelligence + cul.diplomacy;
            return 1f + Mathf.Clamp(skill * 0.02f, 0.06f, 0.70f);
        }

        public float GetSpreadStrength(Kingdom kingdom)
        {
            if (kingdom == null || kingdom.isRekt()) return 0f;
            return GetSpreadStrength(kingdom, KingdomAdminSystem.CountLibraries(kingdom.capital));
        }

        private float GetSpreadStrength(Kingdom kingdom, int capitalLibraries)
        {
            if (capitalLibraries == 0) return 0f;
            float baseShare = 0.45f + Mathf.Min(0.15f, Mathf.Max(0, capitalLibraries - 1) * 0.05f);
            return Mathf.Clamp(baseShare * GetOfficerSpreadMultiplier(kingdom), 0.35f, 1.00f);
        }

        public float GetDailyLossMitigation(Kingdom kingdom)
        {
            if (!IsLibraryEstablished(kingdom)) return 0f;
            return ComputeLossMitigationForOfficer(kingdom, ResolveCulturalOfficer(kingdom, allowDetachedActor: false));
        }

        private float ComputeLossMitigationForOfficer(Kingdom kingdom, Actor cul)
        {
            float mitigation = cul == null
                ? 0.10f
                : Mathf.Clamp01(0.15f + (cul.intelligence + cul.diplomacy) * 0.045f);

            var admin = _adminManager.Get(kingdom);
            if (admin != null)
            {
                foreach (string devId in admin.OwnedDevNodes)
                {
                    var node = _devLibrary.Get(devId);
                    if (node?.tags != null && node.tags.Any(t => t.id == KingdomDevTagLibrary.Inheritance))
                    {
                        mitigation += 0.10f;
                    }
                }
            }
            return Mathf.Clamp01(mitigation);
        }

        public float GetMigrationLossRate(Kingdom kingdom, Actor officerOverride = null)
        {
            var cul = officerOverride ?? ResolveCulturalOfficer(kingdom, allowDetachedActor: true);
            float mitigation = ComputeLossMitigationForOfficer(kingdom, cul);
            float rate = Mathf.Clamp(BaseMigrationLossRate * (1f - mitigation * 0.85f), 0.08f, 0.75f);
            if (_adminSystem.HasDevelopment(kingdom, "dev_spec_immortal_archives"))
                rate *= 0.50f;
            return rate;
        }

        public int CountRecordedTechVolumes(Kingdom kingdom)
        {
            if (kingdom?.capital == null || kingdom.capital.isRekt()) return 0;
            var localBooks = _books.GetBooks(kingdom.capital, BookSection.Local);
            var uniqueTechs = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < localBooks.Count; i++)
            {
                var book = localBooks[i];
                if (book.Kind != BookKind.Technology && book.Kind != BookKind.Codex) continue;
                for (int j = 0; j < book.Volumes.Count; j++)
                    uniqueTechs.Add(book.Volumes[j].Id);
            }
            return uniqueTechs.Count;
        }

        public float GetSystemWideXpMultiplier(Kingdom kingdom)
        {
            if (!IsLibraryEstablished(kingdom)) return 1f;
            var cul = ResolveCulturalOfficer(kingdom, allowDetachedActor: false);
            float officerBonus = cul != null
                ? Mathf.Clamp((cul.intelligence + cul.diplomacy) * 0.004f, 0.01f, 0.10f)
                : 0f;
            float archiveBonus = Mathf.Min(0.07f, CountRecordedTechVolumes(kingdom) * 0.01f);
            return 1.03f + officerBonus + archiveBonus;
        }

        public bool IsTechSuppressedByRoyalArchive(Kingdom kingdom, string technologyId)
        {
            if (kingdom?.capital == null || kingdom.capital.isRekt() || string.IsNullOrEmpty(technologyId))
                return false;
            return _books.HasVolume(kingdom.capital, BookSection.Local, technologyId);
        }

        public void ProcessYear(int currentYear)
        {
            if (World.world?.kingdoms == null) return;
            foreach (var kingdom in World.world.kingdoms)
            {
                if (kingdom == null || kingdom.isRekt() || !kingdom.isCiv()) continue;
                ProcessKingdomYear(kingdom, currentYear);
            }
        }

        public void ProcessKingdomYear(Kingdom kingdom, int currentYear)
        {
            if (kingdom == null || kingdom.isRekt() || !kingdom.isCiv()) return;
            var state = GetLibraryState(kingdom);
            if (state.LastProcessedYear >= currentYear) return;

            if (kingdom.capital != null && !kingdom.capital.isRekt() && state.PendingArchive.Count > 0)
            {
                TryRestorePendingArchive(kingdom, kingdom.capital);
            }

            if (IsLibraryEstablished(kingdom))
            {
                AdvanceParallelIntegrations(kingdom, state);
                RunDailyLossCheck(kingdom, state, null);
                SyncNationalDistribution(kingdom);
            }
            else
            {
                PruneInvalidIntegrations(kingdom, state);
                SyncNationalDistribution(kingdom);
            }

            state.LastProcessedYear = currentYear;
            state.Save(kingdom);
        }

        private void AdvanceParallelIntegrations(Kingdom kingdom, RoyalLibraryState state)
        {
            var capital = kingdom.capital;
            PruneInvalidIntegrations(kingdom, state);

            // Enqueue any newly written outer-city tech books containing volumes missing from capital Local shelf
            if (World.world?.cities != null)
            {
                var queuedBooks = new HashSet<(long CityId, string BookId)>();
                foreach (var job in state.Integrations)
                    queuedBooks.Add((job.SourceCityId, job.SourceBookId));

                foreach (var city in World.world.cities.list)
                {
                    if (city == null || city.isRekt() || city.kingdom != kingdom || city == capital) continue;
                    if (KingdomAdminSystem.CountLibraries(city) <= 0) continue;

                    long cityId = city.getID();
                    var cityBooks = _books.GetBooks(city, BookSection.Local);
                    for (int i = 0; i < cityBooks.Count; i++)
                    {
                        var book = cityBooks[i];
                        if (book.Source != BookSource.LocalWriting || book.Kind == BookKind.Development) continue;
                        if (!HasUnrecordedVolume(capital, book)) continue;

                        if (!queuedBooks.Add((cityId, book.Id)))
                            continue;

                        state.Integrations.Add(new LibraryIntegrationJob
                        {
                            SourceCityId = cityId,
                            SourceBookId = book.Id,
                            GroupId = book.GroupId,
                            PrimaryVolumeId = book.Volumes.Count > 0 ? book.Volumes[0].Edition?.Main ?? book.Volumes[0].Id : book.Id,
                            VolumeCount = book.Volumes.Count,
                            ProgressYears = 0f,
                            RequiredYears = DefaultIntegrationYears
                        });
                    }
                }
            }

            // Advance all active jobs in parallel
            float speed = GetIntegrationSpeedMultiplier(kingdom);
            for (int i = state.Integrations.Count - 1; i >= 0; i--)
            {
                var job = state.Integrations[i];
                var sourceCity = World.world?.cities?.get(job.SourceCityId);
                if (sourceCity == null || sourceCity.isRekt() || sourceCity.kingdom != kingdom)
                {
                    state.Integrations.RemoveAt(i);
                    continue;
                }

                job.ProgressYears += speed;
                if (job.ProgressYears + 0.0001f >= job.RequiredYears)
                {
                    _books.TryCopyToCapital(sourceCity, capital, job.SourceBookId);
                    state.Integrations.RemoveAt(i);
                }
            }
        }

        private bool IsIntegrationJobValid(Kingdom kingdom, LibraryIntegrationJob job, out City sourceCity, out CityBookSnapshot matchBook)
        {
            sourceCity = World.world?.cities?.get(job.SourceCityId);
            matchBook = null;
            if (sourceCity == null || sourceCity.isRekt() || sourceCity.kingdom != kingdom || sourceCity == kingdom.capital
                || KingdomAdminSystem.CountLibraries(sourceCity) <= 0)
            {
                return false;
            }

            var sourceBooks = _books.GetBooks(sourceCity, BookSection.Local);
            matchBook = sourceBooks.FirstOrDefault(b => b.Id == job.SourceBookId && b.Source == BookSource.LocalWriting);
            if (matchBook == null) return false;

            var capital = kingdom.capital;
            return capital == null || capital.isRekt() || HasUnrecordedVolume(capital, matchBook);
        }

        private void PruneInvalidIntegrations(Kingdom kingdom, RoyalLibraryState state)
        {
            for (int i = state.Integrations.Count - 1; i >= 0; i--)
            {
                var job = state.Integrations[i];
                if (!IsIntegrationJobValid(kingdom, job, out _, out var match))
                {
                    state.Integrations.RemoveAt(i);
                }
                else
                {
                    job.VolumeCount = match.Volumes.Count;
                    if (match.Volumes.Count > 0) job.PrimaryVolumeId = match.Volumes[0].Edition?.Main ?? match.Volumes[0].Id;
                }
            }
        }

        private bool HasUnrecordedVolume(City capital, CityBookSnapshot book)
        {
            for (int i = 0; i < book.Volumes.Count; i++)
            {
                if (!_books.HasVolume(capital, BookSection.Local, book.Volumes[i].Id))
                    return true;
            }
            return false;
        }

        internal bool RunDailyLossCheck(Kingdom kingdom, float? deterministicRoll = null)
        {
            if (!IsLibraryEstablished(kingdom)) return false;
            var state = GetLibraryState(kingdom);
            bool lost = RunDailyLossCheck(kingdom, state, deterministicRoll);
            if (lost)
            {
                SyncNationalDistribution(kingdom);
                state.Save(kingdom);
            }
            return lost;
        }

        private bool RunDailyLossCheck(Kingdom kingdom, RoyalLibraryState state, float? deterministicRoll)
        {
            float chance = BaseDailyLossChance * (1f - GetDailyLossMitigation(kingdom));
            if (_adminSystem.HasDevelopment(kingdom, "dev_compendiums")) chance *= 0.65f;
            if (_adminSystem.HasDevelopment(kingdom, "dev_spec_immortal_archives")) chance *= 0.50f;
            if (chance <= 0.0001f) return false;

            float roll = deterministicRoll ?? (float)Randy.rnd.NextDouble();
            if (roll >= chance) return false;

            var capital = kingdom.capital;
            var candidates = _books.GetBooks(capital, BookSection.Local)
                .Where(b => b.Kind is BookKind.Technology or BookKind.Codex or BookKind.Improvement)
                .ToList();
            if (candidates.Count == 0) return false;

            var victim = deterministicRoll.HasValue ? candidates[0] : candidates[Randy.rnd.Next(candidates.Count)];
            int beforeCount = victim.Volumes.Count;

            _handlingCapitalLossSync = true;
            bool changed;
            try
            {
                if (victim.Kind == BookKind.Codex && victim.Volumes.Count > 1)
                {
                    changed = _books.ApplyScattering(capital, BookSection.Local, victim.Id,
                        deterministicRoll.HasValue ? 0.55f : DailyScatteringVolumeLossChance);
                }
                else
                {
                    changed = _books.TryDeleteBook(capital, BookSection.Local, victim.Id);
                }
            }
            finally
            {
                _handlingCapitalLossSync = false;
            }

            if (changed)
            {
                var remaining = _books.GetBooks(capital, BookSection.Local).FirstOrDefault(b => b.Id == victim.Id);
                int afterCount = remaining?.Volumes.Count ?? 0;
                state.TotalDailyLostVolumes += Math.Max(1, beforeCount - afterCount);
            }
            return changed;
        }

        public void SyncNationalDistribution(Kingdom kingdom)
        {
            if (kingdom == null || kingdom.isRekt() || World.world?.cities == null) return;

            var capital = kingdom.capital;
            int capitalLibraries = KingdomAdminSystem.CountLibraries(capital);
            bool libraryActive = capitalLibraries > 0;
            float strength = GetSpreadStrength(kingdom, capitalLibraries);

            var capitalTechBooks = libraryActive
                ? _books.GetBooks(capital, BookSection.Local)
                    .Where(b => b.Kind is BookKind.Technology or BookKind.Codex or BookKind.Improvement)
                    .ToList()
                : new List<CityBookSnapshot>();
            var activeIds = new HashSet<string>(capitalTechBooks.Select(b => b.Id), StringComparer.Ordinal);

            _handlingCapitalLossSync = true;
            try
            {
                foreach (var city in World.world.cities.list)
                {
                    if (city == null || city.isRekt() || city.kingdom != kingdom) continue;

                    bool canReceive = libraryActive && KingdomAdminSystem.CountLibraries(city) > 0;
                    var existingScattered = _books.GetBooks(city, BookSection.Scattered);
                    for (int i = 0; i < existingScattered.Count; i++)
                    {
                        string id = existingScattered[i].Id;
                        if (!canReceive || !activeIds.Contains(id))
                        {
                            _books.TryDeleteBook(city, BookSection.Scattered, id);
                        }
                    }

                    if (!canReceive) continue;
                    for (int i = 0; i < capitalTechBooks.Count; i++)
                    {
                        _books.TryDistribute(capital, city, capitalTechBooks[i].Id, strength);
                    }
                }
            }
            finally
            {
                _handlingCapitalLossSync = false;
            }
        }

        /// <summary>
        /// Normal capital relocation: moves Royal Archive intact to the new capital with zero migration loss.
        /// </summary>
        public void OnNormalCapitalRelocated(Kingdom kingdom, City oldCapital, City newCapital)
        {
            if (kingdom == null || kingdom.isRekt() || oldCapital == null || newCapital == null || oldCapital == newCapital)
                return;

            var extracted = _books.ExtractRoyalArchive(oldCapital);
            if (extracted.Count > 0)
            {
                _books.RestoreRoyalArchive(newCapital, extracted);
            }

            TryRestorePendingArchive(kingdom, newCapital);
            SyncNationalDistribution(kingdom);
        }

        /// <summary>
        /// Capital fall (conquered or razed): extracts Royal Archive out of the fallen capital
        /// (preserving the fallen city's own LocalWriting books), applies one-time Great Migration
        /// packet loss governed by the Chief Cultural Officer's attributes, and stages survivors for the new capital.
        /// </summary>
        public int OnCapitalFallen(Kingdom kingdom, City fallenCapital, Func<float, bool> lossSampler = null)
        {
            if (kingdom == null || kingdom.isRekt() || fallenCapital == null || fallenCapital.isRekt())
                return 0;

            var extracted = _books.ExtractRoyalArchive(fallenCapital);
            if (extracted.Count == 0) return 0;

            var state = GetLibraryState(kingdom);
            float lossRate = GetMigrationLossRate(kingdom);
            int lostVolumes = 0;
            var survivors = new List<MigratedArchiveBook>();

            for (int i = 0; i < extracted.Count; i++)
            {
                var snap = extracted[i];
                var kept = new List<MigratedVolume>();
                for (int j = 0; j < snap.Volumes.Count; j++)
                {
                    bool lose = lossSampler != null
                        ? lossSampler(lossRate)
                        : (lossRate >= 1f || (lossRate > 0f && Randy.randomChance(lossRate)));
                    if (lose)
                    {
                        lostVolumes++;
                    }
                    else
                    {
                        var v = snap.Volumes[j];
                        kept.Add(new MigratedVolume
                        {
                            Id = v.Id,
                            OriginCityId = v.OriginCityId,
                            OriginKingdomId = v.OriginKingdomId
                        });
                    }
                }

                if (kept.Count > 0)
                {
                    survivors.Add(new MigratedArchiveBook
                    {
                        Id = snap.Id,
                        Kind = snap.Kind,
                        GroupId = snap.GroupId,
                        Source = snap.Source,
                        SourceCityId = snap.SourceCityId,
                        SourceKingdomId = snap.SourceKingdomId,
                        NativeBookId = snap.NativeBookId,
                        Volumes = kept
                    });
                }
                else if (snap.NativeBookId >= 0)
                {
                    (_books as NativeCityBooks)?.BurnDetachedBookEntity(snap.NativeBookId);
                }
            }

            state.LastMigrationLostVolumes = lostVolumes;
            state.PendingArchive.AddRange(survivors);

            if (kingdom.capital != null && !kingdom.capital.isRekt() && kingdom.capital != fallenCapital)
            {
                TryRestorePendingArchive(kingdom, kingdom.capital);
            }
            else
            {
                state.Save(kingdom);
            }

            return lostVolumes;
        }

        public void TryRestorePendingArchive(Kingdom kingdom, City newCapital)
        {
            if (kingdom == null || kingdom.isRekt() || newCapital == null || newCapital.isRekt()) return;
            var state = GetLibraryState(kingdom);
            if (state.PendingArchive.Count == 0) return;

            var snapshots = state.PendingArchive.Select(b => b.ToSnapshot()).ToList();
            state.PendingArchive.Clear();
            _books.RestoreRoyalArchive(newCapital, snapshots);
            state.Save(kingdom);
            SyncNationalDistribution(kingdom);
        }

        public void PopulateSnapshot(Kingdom kingdom, KingdomOverviewSnapshot snap)
        {
            if (kingdom == null || kingdom.isRekt() || snap == null) return;

            var stage = GetAcademyStage(kingdom, snap.TotalPopulation);
            snap.AcademyEstablished = stage != AcademyStage.Unestablished;
            snap.AcademyStatusKey = GetAcademyStageKey(stage);
            snap.DirectionExpMultiplier = GetDirectionExpMultiplier(kingdom, snap.TotalPopulation);
            snap.TechGainMultiplier = GetTechGainMultiplier(kingdom, snap.TotalPopulation);

            snap.CityResearchStatuses.Clear();
            if (_cityTech != null && World.world?.cities != null)
            {
                foreach (var city in World.world.cities.list)
                {
                    if (city == null || city.isRekt() || city.kingdom != kingdom) continue;
                    var ov = _cityTech.GetOverview(city, out int pop);
                    var entry = new CityResearchStatusSnapshot
                    {
                        CityId = city.getID(),
                        CityName = city.name ?? string.Empty,
                        IsCapital = city == kingdom.capital,
                        Population = pop,
                        AnnualExperience = ov.AnnualExperience,
                        ActiveTechCount = ov.Technologies.Count
                    };
                    for (int i = 0; i < ov.Projects.Count; i++)
                    {
                        var p = ov.Projects[i];
                        entry.Projects.Add(new CityResearchProjectSnapshot
                        {
                            TechnologyId = p.TechnologyId ?? string.Empty,
                            Experience = p.Experience,
                            RequiredExperience = p.RequiredExperience,
                            Breakthrough = p.Breakthrough,
                            ReferenceActive = p.ReferenceActive,
                            IsImprovement = p.IsImprovement,
                            Paused = p.Paused
                        });
                    }
                    snap.CityResearchStatuses.Add(entry);
                }
                snap.CityResearchStatuses.Sort((a, b) =>
                {
                    int capCmp = b.IsCapital.CompareTo(a.IsCapital);
                    return capCmp != 0 ? capCmp : a.CityId.CompareTo(b.CityId);
                });
            }

            snap.LibraryEstablished = IsLibraryEstablished(kingdom);
            snap.IntegrationSpeedMultiplier = GetIntegrationSpeedMultiplier(kingdom);
            snap.SpreadMultiplier = GetSpreadMultiplier(kingdom);
            snap.SpreadStrength = GetSpreadStrength(kingdom);
            snap.SystemWideXpMultiplier = GetSystemWideXpMultiplier(kingdom);
            snap.DailyLossMitigation = GetDailyLossMitigation(kingdom);
            snap.RecordedTechBookCount = CountRecordedTechVolumes(kingdom);

            var libState = GetLibraryState(kingdom);
            snap.ActiveIntegrations.Clear();
            for (int i = 0; i < libState.Integrations.Count; i++)
            {
                var job = libState.Integrations[i];
                if (!IsIntegrationJobValid(kingdom, job, out var srcCity, out _)) continue;
                snap.ActiveIntegrations.Add(new LibraryIntegrationSnapshot
                {
                    SourceCityName = srcCity != null && !srcCity.isRekt() ? srcCity.name : $"#{job.SourceCityId}",
                    BookId = job.SourceBookId ?? string.Empty,
                    DisplayTopicId = job.GroupId ?? job.PrimaryVolumeId ?? job.SourceBookId ?? string.Empty,
                    VolumeCount = Math.Max(1, job.VolumeCount),
                    ProgressYears = job.ProgressYears,
                    RequiredYears = job.RequiredYears
                });
            }
            snap.ActiveIntegrationCount = snap.ActiveIntegrations.Count;

            if (kingdom.culture != null && !kingdom.culture.isRekt() && ModClass.I?.CivExperienceProvider != null)
            {
                var dom = ModClass.I.CivExperienceProvider.ResolveDominance(kingdom.culture);
                snap.IsCultureDominant = dom?.DominantKingdom == kingdom;
            }
        }

        private void OnBookLoss(CityBookLoss loss)
        {
            if (_handlingCapitalLossSync || loss?.City == null || loss.Section != BookSection.Local) return;
            var kingdom = loss.City.kingdom;
            if (kingdom != null && !kingdom.isRekt() && kingdom.capital == loss.City)
            {
                SyncNationalDistribution(kingdom);
            }
        }

        private Actor ResolveCulturalOfficer(Kingdom kingdom, bool allowDetachedActor)
        {
            var admin = _adminManager.Get(kingdom);
            if (admin == null || admin.ChiefCulturalOfficerActorId < 0L) return null;
            var living = KingdomAdminSystem.ResolveLivingOfficer(kingdom, admin.ChiefCulturalOfficerActorId);
            if (living != null || !allowDetachedActor) return living;
            var raw = World.world?.units?.get(admin.ChiefCulturalOfficerActorId);
            return raw != null && !raw.isRekt() && raw.isAlive() ? raw : null;
        }

        internal RoyalLibraryState GetLibraryState(Kingdom kingdom)
        {
            long id = kingdom.getID();
            if (!_libraryStates.TryGetValue(id, out var state))
            {
                state = RoyalLibraryState.Load(kingdom);
                _libraryStates[id] = state;
            }
            return state;
        }

        public void Remove(Kingdom kingdom)
        {
            if (kingdom == null || kingdom.data == null) return;
            _libraryStates.Remove(kingdom.getID());
        }

        public void Clear() => _libraryStates.Clear();
    }

    /// <summary>
    /// Plan 1.5 ICivExperienceProvider integrating Royal Library dominant-kingdom scoring,
    /// Chief Cultural Officer system-wide XP bonus, and Capital Academy direction focus.
    /// Preserves cold-start fallback to population when no same-culture city has a native library.
    /// </summary>
    public sealed class KingdomCivExperienceProvider : ICivExperienceProvider
    {
        private readonly DefaultCivExperienceProvider _baseline = new DefaultCivExperienceProvider();
        private readonly KingdomAdminManager _adminManager;
        private readonly KingdomInstitutionsSystem _institutions;

        public KingdomCivExperienceProvider(KingdomAdminManager adminManager, KingdomInstitutionsSystem institutions)
        {
            _adminManager = adminManager;
            _institutions = institutions;
        }

        public CultureDominanceInfo ResolveDominance(Culture culture)
        {
            var info = new CultureDominanceInfo();
            if (culture == null || culture.isRekt()) return info;

            var metrics = Ne2AnnualWorldCache.GetOrComputeCultureMetrics(culture);
            if (metrics.Kingdoms.Count == 0) return info;

            bool anyLibrary = metrics.AnyKingdomLibrary;
            Kingdom best = null;
            int bestLibs = 0;
            float bestScore = -1f;

            for (int i = 0; i < metrics.Kingdoms.Count; i++)
            {
                var slice = metrics.Kingdoms[i];
                var kingdom = slice.Kingdom;
                int pop = slice.Population;
                int libs = slice.Libraries;

                float score;
                if (!anyLibrary)
                {
                    score = pop;
                }
                else
                {
                    float royalBonus = 0f;
                    if (_institutions != null && _institutions.IsLibraryEstablished(kingdom))
                    {
                        var admin = _adminManager?.Get(kingdom);
                        var cul = admin != null ? KingdomAdminSystem.ResolveLivingOfficer(kingdom, admin.ChiefCulturalOfficerActorId) : null;
                        float officerFactor = cul != null ? (cul.intelligence + cul.diplomacy) * 0.04f : 0f;
                        int volumes = _institutions.CountRecordedTechVolumes(kingdom);
                        royalBonus = 0.35f + volumes * 0.15f + officerFactor;
                    }
                    score = pop * (1f + libs * 0.35f + royalBonus);
                }

                if (score > bestScore || (Math.Abs(score - bestScore) < 0.001f && best != null && kingdom.getID() < best.getID()))
                {
                    bestScore = score;
                    best = kingdom;
                    bestLibs = libs;
                }
            }

            info.DominantKingdom = best;
            info.DominantName = best != null ? best.name : string.Empty;
            info.UsedPopulationFallback = !anyLibrary;
            if (best == null || _institutions == null) return info;

            info.LibraryBonusMultiplier = _institutions.IsLibraryEstablished(best)
                ? _institutions.GetSystemWideXpMultiplier(best)
                : (anyLibrary && bestLibs > 0
                    ? 1f + Math.Min(0.15f, bestLibs * 0.03f)
                    : 1f);

            if (_institutions.IsAcademyEstablished(best))
            {
                var admin = _adminManager?.Get(best);
                var policy = _institutions.ActivePolicy(best, admin);

                info.DominantDirectionPolicy = policy;
                info.FocusedDomain = MapPolicyToDomain(policy);
                if (policy != KingdomDirectionPolicy.Balanced)
                {
                    info.DirectionBonusMultiplier = 1f + (_institutions.GetDirectionExpMultiplier(best) - 1f) * 0.5f;
                }
            }

            return info;
        }

        private static CivDomain? MapPolicyToDomain(KingdomDirectionPolicy policy)
        {
            switch (policy)
            {
                case KingdomDirectionPolicy.Science: return CivDomain.Knowledge;
                case KingdomDirectionPolicy.Industry: return CivDomain.Metallurgy;
                case KingdomDirectionPolicy.Governance: return CivDomain.Civic;
                case KingdomDirectionPolicy.Military: return CivDomain.Military;
                default: return null;
            }
        }

        public Dictionary<CivDomain, float> CollectDomainBaseXp(Culture culture, int totalPopulation)
        {
            var careerSys = ModClass.I?.CareerSystem;
            if (careerSys == null || culture == null || culture.isRekt() || totalPopulation <= 0
                || !careerSys.TryGetCultureDomainCareerXp(culture, out var careerTotals))
            {
                return _baseline.CollectDomainBaseXp(culture, totalPopulation);
            }

            float anyCareerSum = 0f;
            for (int i = 0; i < careerTotals.Length; i++) anyCareerSum += careerTotals[i];
            if (anyCareerSum <= 0.01f)
            {
                return _baseline.CollectDomainBaseXp(culture, totalPopulation);
            }

            // 1. Universal population micro-floor so no unlockable node deadlocks at 0 XP
            float floor = DefaultCivExperienceProvider.BasePopulationFloorScale * (float)Math.Log(totalPopulation + 2d);
            var xp = new Dictionary<CivDomain, float>
            {
                [CivDomain.Origin] = floor,
                [CivDomain.Agriculture] = floor + careerTotals[(int)CivDomain.Agriculture],
                [CivDomain.Metallurgy] = floor + careerTotals[(int)CivDomain.Metallurgy],
                [CivDomain.Civic] = floor + careerTotals[(int)CivDomain.Civic],
                [CivDomain.Knowledge] = floor + careerTotals[(int)CivDomain.Knowledge],
                [CivDomain.Military] = floor + careerTotals[(int)CivDomain.Military],
                [CivDomain.Maritime] = floor + careerTotals[(int)CivDomain.Maritime],
                [CivDomain.Core] = floor
            };

            // 2. Micro resource-output experience (strictly bounded, O(1) via annual world cache)
            var m = Ne2AnnualWorldCache.GetOrComputeCultureMetrics(culture);
            int storedFood = m.StoredFood + m.StoredFish;
            int storedMetals = m.StoredMetals + m.StoredStone;

            xp[CivDomain.Agriculture] += Math.Min(6f, storedFood * 0.02f);
            xp[CivDomain.Metallurgy] += Math.Min(6f, storedMetals * 0.03f);
            return xp;
        }

        public Dictionary<string, float> CollectTagBaseXp(Culture culture, int totalPopulation)
        {
            var careerSys = ModClass.I?.CareerSystem;
            var nodeTags = ModClass.I?.NodeTags;
            if (careerSys == null || nodeTags == null || culture == null || culture.isRekt() || totalPopulation <= 0
                || !careerSys.TryGetCultureTagCareerXp(culture, out var tagTotals))
            {
                return _baseline.CollectTagBaseXp(culture, totalPopulation);
            }

            float anyTagSum = 0f;
            for (int i = 0; i < tagTotals.Length; i++) anyTagSum += tagTotals[i];
            if (anyTagSum <= 0.01f)
            {
                return _baseline.CollectTagBaseXp(culture, totalPopulation);
            }

            float floor = DefaultCivExperienceProvider.BasePopulationFloorScale * (float)Math.Log(totalPopulation + 2d);
            var xp = new Dictionary<string, float>(nodeTags.Count, StringComparer.Ordinal);
            var tags = nodeTags.List;
            for (int i = 0; i < tags.Count; i++)
            {
                var tag = tags[i];
                float careerPart = tag.Index >= 0 && tag.Index < tagTotals.Length ? tagTotals[tag.Index] : 0f;
                xp[tag.Id] = floor + careerPart;
            }

            var m = Ne2AnnualWorldCache.GetOrComputeCultureMetrics(culture);

            if (xp.ContainsKey(NodeTagLibrary.Agriculture))
                xp[NodeTagLibrary.Agriculture] += Math.Min(5f, m.StoredFood * 0.02f);
            if (xp.ContainsKey(NodeTagLibrary.Maritime))
                xp[NodeTagLibrary.Maritime] += Math.Min(4f, m.StoredFish * 0.03f);
            if (xp.ContainsKey(NodeTagLibrary.Mining))
                xp[NodeTagLibrary.Mining] += Math.Min(4f, m.StoredStone * 0.02f);
            if (xp.ContainsKey(NodeTagLibrary.Smelting))
                xp[NodeTagLibrary.Smelting] += Math.Min(5f, m.StoredMetals * 0.03f);
            if (xp.ContainsKey(NodeTagLibrary.Construction))
                xp[NodeTagLibrary.Construction] += Math.Min(4f, (m.StoredWood + m.StoredStone) * 0.015f);

            return xp;
        }

        public float GetDivineGuidanceMultiplier(Culture culture, CivNodeAsset node)
            => _baseline.GetDivineGuidanceMultiplier(culture, node);
    }
}
