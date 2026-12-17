using System;
using System.Collections.Generic;
using System.Linq;
using NewEra2.Books;
using NewEra2.Civilization;
using NewEra2.Core;
using NewEra2.KingdomManagement;

namespace NewEra2.CityResearch
{
    public sealed partial class CityTechnologySystem
    {
        public const int DefaultSecondSlotPopulation = 30;
        public const float ResourceExperiencePerUnit = 0.10f;
        public const float ResourceExperienceCap = 8f;
        public const float CultureFeedbackMultiplier = 2f;
        internal const float FocusMultiplier = 3f;
        internal const float ReferenceMultiplier = 2f;
        internal const float ForgetThreshold = 20f;
        internal const float LossThreshold = 40f;
        internal const float GrowthThreshold = 70f;
        internal float FoundationDecayFactor { get; set; } = 1f;

        private readonly CityTechnologyLibrary _library;
        private readonly KingdomAdminSystem _kingdoms;
        private readonly CivTreeManager _cultures;
        private readonly Dictionary<City, CityResearchState> _states = new Dictionary<City, CityResearchState>();
        private readonly Dictionary<Culture, HashSet<string>> _feedback = new Dictionary<Culture, HashSet<string>>();
        private readonly Dictionary<CityTechnologyAsset, string[]> _civRequirements = new Dictionary<CityTechnologyAsset, string[]>();
        private readonly int _secondSlotPopulation;
        private readonly ICityBooks _books;
        private Func<City, CityTechnologyAsset, float> _researchRate;
        private KingdomInstitutionsSystem _institutions;

        public event Action<City, CityTechnologyAsset, int> OnCityTechCompleted;

        public CityTechnologySystem(CityTechnologyLibrary library, KingdomAdminSystem kingdoms,
            KingdomDevLibrary development, CivTreeManager cultures, ICityBooks books,
            int secondSlotPopulation = DefaultSecondSlotPopulation)
        {
            if (secondSlotPopulation < 1) throw new ArgumentOutOfRangeException(nameof(secondSlotPopulation));
            _library = library;
            _kingdoms = kingdoms;
            _cultures = cultures;
            _secondSlotPopulation = secondSlotPopulation;
            _books = books;
            foreach (var technology in library.Technologies)
                _civRequirements.Add(technology, FindCivRequirements(library.GetNode(technology.Id)));
        }

        public void SetResearchRateProvider(Func<City, CityTechnologyAsset, float> provider) => _researchRate = provider;

        internal void AttachInstitutions(KingdomInstitutionsSystem institutions) => _institutions = institutions;

        public void ProcessYear(int year)
        {
            if (World.world?.cities == null) return;
            foreach (City city in World.world.cities.list) ProcessCityYear(city, year);
        }

        internal void ProcessCityYear(City city, int year, Func<double> eurekaRoll = null, Func<double> improvementRoll = null)
        {
            var state = GetState(city);
            if (state == null || state.LastYear >= year) return;

            EnsureInitialGrants(city, state, year);

            float income = MeasureIncome(city, out int population);
            float resourceExperience = 0f;
            city.data.get(CityResearchState.ResourceKey, out resourceExperience, 0f);
            city.data.set(CityResearchState.ResourceKey, 0f);
            if (population > 0)
            {
                RecordAppliedEffect(city, "tech_clean_water", PracticeSource.Service);
                RecordAppliedEffect(city, "tech_public_health", PracticeSource.Service);
            }
            UpdateFoundations(state, year);
            float libraryXpMult = _institutions != null ? _institutions.GetSystemWideXpMultiplier(city.kingdom) : 1f;
            float archiveBonus = 1f + GetNumericalEffect(city, "tech_technical_archives") + GetNumericalEffect(city, "tech_spec_stone_vault");
            state.AnnualExperience = (income + resourceExperience) * _kingdoms.GetResearchSpeedMultiplier(city.kingdom) * libraryXpMult * archiveBonus;
            int activeSlots = SlotCount(city, population);
            while (state.Slots.Count < activeSlots) state.Slots.Add(null);
            var assigned = new HashSet<string>(StringComparer.Ordinal);
            var focused = new HashSet<string>(StringComparer.Ordinal);
            float discount = CostMultiplier(city);
            for (int index = 0; index < state.Slots.Count; index++)
            {
                var slot = state.Slots[index];
                if (slot == null) continue;
                if (slot.IsImprovement)
                {
                    if (index >= activeSlots || !state.ImprovementProjects.TryGetValue(slot.TechnologyId, out var project)
                        || !CanImprove(state, slot.TechnologyId, project.Supporting) || !assigned.Add(slot.TechnologyId)) state.Slots[index] = null;
                    continue;
                }
                var technology = _library.Get(slot.TechnologyId);
                if (technology?.IsLegacyOnly == true) continue;
                if (technology == null || technology.IsInitialGrant || state.Learned.ContainsKey(slot.TechnologyId)
                    || (!slot.Locked && (index >= activeSlots || !IsEligible(city, state, technology, year)))
                    || !assigned.Add(slot.TechnologyId))
                {
                    state.Slots[index] = null;
                    continue;
                }
                if (index < activeSlots && slot.Locked) focused.Add(slot.TechnologyId);
            }
            var eligible = _library.Technologies.Where(tech => IsEligible(city, state, tech, year)).ToList();
            float share = state.AnnualExperience / Math.Max(1, eligible.Count);
            bool accumulated = false;
            foreach (var tech in eligible)
            {
                float gain = GetProjectExperience(city, tech, share);
                if (focused.Contains(tech.Id)) gain *= FocusMultiplier;
                if (state.Foundations.TryGetValue(tech.Id, out var foundation) && foundation.Strength >= GrowthThreshold) gain *= 1.25f;
                if (gain > 0f && state.ExperienceFor(tech.Id) < tech.BaseCost) accumulated = true;
                state.Accumulation[tech.Id] = state.ExperienceFor(tech.Id) + gain;
            }
            if (accumulated)
            {
                RecordAppliedEffect(city, "tech_technical_archives", PracticeSource.Research);
                RecordAppliedEffect(city, "tech_spec_stone_vault", PracticeSource.Research);
            }
            foreach (var pair in state.Foundations)
            {
                if (pair.Value.Strength >= LossThreshold || !state.Accumulation.TryGetValue(pair.Key, out float experience)) continue;
                state.Accumulation[pair.Key] = Math.Max(0f, experience - 4f);
            }
            foreach (var tech in eligible)
                state.Accumulation[tech.Id] = Math.Min(tech.BaseCost, state.ExperienceFor(tech.Id));
            for (int index = 0; index < activeSlots; index++)
            {
                var previous = state.Slots[index];
                if (previous != null && !_library.Get(previous.TechnologyId).IsLegacyOnly) continue;
                if (previous != null && eligible.Count > 0)
                {
                    var replacement = eligible.FirstOrDefault(tech => !assigned.Contains(tech.Id));
                    if (replacement != null)
                    {
                        state.Accumulation[replacement.Id] = Math.Min(replacement.BaseCost,
                            state.ExperienceFor(replacement.Id) + state.ExperienceFor(previous.TechnologyId));
                        state.Accumulation.Remove(previous.TechnologyId);
                        state.Slots[index] = null;
                    }
                }
                if (state.Slots[index] == null && TryDrawImprovement(city, state, index, assigned, improvementRoll ?? Randy.rnd.NextDouble)) continue;
                var selected = Draw(city, state, assigned, eligible, discount);
                if (selected == null) continue;
                state.Slots[index] = new CityResearchSlot { TechnologyId = selected.Id };
                assigned.Add(selected.Id);
            }
            var researchers = SelectResearchers(city);
            for (int index = 0; index < activeSlots; index++)
            {
                var slot = state.Slots[index];
                if (slot == null) continue;
                if (slot.IsImprovement)
                {
                    AdvanceImprovement(city, state, index, year, researchers[index], eurekaRoll ?? Randy.rnd.NextDouble, improvementRoll ?? Randy.rnd.NextDouble);
                    continue;
                }
                var technology = _library.Get(slot.TechnologyId);
                if (!eligible.Contains(technology) || state.ExperienceFor(technology.Id) < technology.BaseCost * discount) continue;
                if (discount < 1f && state.ExperienceFor(technology.Id) < technology.BaseCost)
                    RecordPractice(city, "tech_research_coord", PracticeSource.Research);
                var researcher = researchers[index];
                float progress = state.ProgressFor(technology.Id) + BreakthroughRate(researcher, _books.HasResearchReference(city, technology.Id));
                bool eureka = progress < 1f && researcher != null && (eurekaRoll ?? Randy.rnd.NextDouble)() < EurekaChance(researcher);
                if (progress < 1f && !eureka)
                {
                    state.Breakthrough[technology.Id] = progress;
                    continue;
                }
                state.Breakthrough.Remove(technology.Id);
                state.Accumulation.Remove(technology.Id);
                var acquired = GetFoundation(state, technology.Id, year);
                acquired.Strength = Math.Max(TechnologyFoundation.DefaultStrength, acquired.Strength);
                acquired.LastPractice = year;
                acquired.LastSource = PracticeSource.Research;
                state.Learned[technology.Id] = year;
                if (technology.IsRegularResearch) state.CompletedResearch.Add(technology.Id);
                state.Slots[index] = null;
                int writeYears = ComputeWriteBookYears(city, technology.WriteBookYears);
                _books.QueueTechnology(city, technology.Id, technology.CodexGroupId, writeYears);
                OnBreakthrough?.Invoke(city, technology, year, researcher, eureka);
                OnCityTechCompleted?.Invoke(city, technology, year);
            }
            state.LastYear = year;
            state.Save(city);
            _books.ProcessYear(city, year);
        }

        internal event Action<City, CityTechnologyAsset, int, Actor, bool> OnBreakthrough;

        private float CostMultiplier(City city) => GetNumericalEffect(city, "tech_research_coord") > 0f ? 0.95f : 1f;

        internal static float BreakthroughRate(Actor researcher, bool hasReference = false)
        {
            float rate = 0.1f + Math.Min(0.2f, Math.Max(0f, researcher?.intelligence ?? 0f) * 0.005f);
            return hasReference ? rate * ReferenceMultiplier : rate;
        }
        internal static float EurekaChance(Actor researcher) => Math.Min(0.2f, Math.Max(0f, researcher?.intelligence ?? 0f) * 0.003f);

        private static Actor[] SelectResearchers(City city)
        {
            var result = new Actor[2];
            if (city.units == null) return result;
            foreach (var actor in city.units)
            {
                if (actor == null || actor.isRekt() || !actor.isAlive() || !actor.isAdult()) continue;
                for (int index = 0; index < result.Length; index++)
                {
                    var current = result[index];
                    if (current != null && (current.intelligence > actor.intelligence
                        || current.intelligence == actor.intelligence && current.getID() < actor.getID())) continue;
                    if (index == 0) result[1] = current;
                    result[index] = actor;
                    break;
                }
            }
            return result;
        }

        internal void UpdateFoundations(CityResearchState state, int year)
        {
            foreach (string id in state.Learned.Keys)
            {
                var tech = _library.Get(id);
                if (tech == null || tech.IsLegacyOnly || tech.DecayYears == 0 || state.Foundations.ContainsKey(id)) continue;
                GetFoundation(state, id, year);
            }
            foreach (var pair in state.Foundations)
            {
                var foundation = pair.Value;
                var tech = _library.Get(pair.Key);
                if (tech == null || tech.IsLegacyOnly || tech.DecayYears == 0) continue;
                float previous = foundation.Strength;
                bool mastered = state.Learned.ContainsKey(pair.Key);
                if (foundation.Practiced)
                {
                    foundation.Strength = Math.Min(100f, Math.Max(TechnologyFoundation.DefaultStrength, foundation.Strength + 15f));
                    foundation.LastPractice = year;
                    foundation.LastSource = foundation.PendingSource;
                }
                else if (foundation.RelatedActivity && !mastered)
                    foundation.Strength = Math.Max(previous, Math.Min(75f, previous + 5f));
                else if ((long)year - foundation.LastPractice > Math.Max(1, tech.DecayYears - 9))
                    foundation.Strength = Math.Max(0f, foundation.Strength - (foundation.RelatedActivity ? 2.5f : 5f) * FoundationDecayFactor);
                if (foundation.RelatedActivity) foundation.LastActivity = year;
                foundation.LastChange = foundation.Strength - previous;
                foundation.Practiced = false;
                foundation.PendingSource = PracticeSource.None;
                foundation.RelatedActivity = false;
                if (foundation.Strength < ForgetThreshold && state.Learned.Remove(pair.Key))
                {
                    state.Breakthrough.Remove(pair.Key);
                    state.Accumulation.Remove(pair.Key);
                }
            }
        }

        private static TechnologyFoundation GetFoundation(CityResearchState state, string id, int year)
        {
            if (!state.Foundations.TryGetValue(id, out var foundation))
                state.Foundations[id] = foundation = new TechnologyFoundation { LastPractice = year };
            return foundation;
        }

        internal bool SetFoundation(City city, string id, float strength)
        {
            var state = GetState(city);
            var tech = _library.Get(id);
            if (state == null || tech == null || tech.IsInitialGrant || tech.IsLegacyOnly || tech.DecayYears == 0
                || float.IsNaN(strength) || float.IsInfinity(strength)) return false;
            var foundation = GetFoundation(state, id, CurrentYear);
            foundation.Strength = Math.Max(0f, Math.Min(100f, strength));
            state.Save(city);
            return true;
        }

        internal void RecordAppliedEffect(City city, string id, PracticeSource source)
        {
            if (GetNumericalEffect(city, id) > 0f) RecordPractice(city, id, source);
        }

        internal void RecordActivity(City city, string id)
        {
            var state = GetState(city);
            if (state == null || SmoothLoader.isLoading() || _library.Get(id)?.IsRegularResearch != true) return;
            var foundation = GetFoundation(state, id, CurrentYear);
            if (foundation.RelatedActivity || foundation.Practiced) return;
            foundation.RelatedActivity = true;
            state.Save(city);
        }

        internal void RecordPractice(City city, string id, PracticeSource source)
        {
            var state = GetState(city);
            var tech = _library.Get(id);
            if (state == null || SmoothLoader.isLoading() || tech == null || tech.IsLegacyOnly || tech.DecayYears == 0) return;
            bool changed = MarkPractice(state, id, source);
            var improvement = ActiveImprovement(state, id);
            if (improvement != null && tech.LocalEffect + improvement.Bonus >= _books.GetScatteredStrength(city, id) * tech.LocalEffect)
                foreach (string supporting in improvement.Supporting) changed |= MarkPractice(state, supporting, source);
            if (changed) state.Save(city);
        }

        private static bool MarkPractice(CityResearchState state, string id, PracticeSource source)
        {
            var foundation = GetFoundation(state, id, CurrentYear);
            if (foundation.Practiced) return false;
            foundation.Practiced = true;
            foundation.PendingSource = source;
            return true;
        }

        private int ComputeWriteBookYears(City city, int baseYears)
        {
            float mult = 1f;
            if (GetNumericalEffect(city, "tech_book_scribing") > 0f) mult *= 0.75f;
            if (GetNumericalEffect(city, "tech_spec_stone_vault") > 0f) mult *= 0.75f;
            return Math.Max(1, (int)Math.Round(baseYears * mult));
        }

        internal void EnsureInitialGrants(City city, CityResearchState state, int year)
        {
            if (city == null || state == null) return;
            for (int i = 0; i < _library.Technologies.Count; i++)
            {
                var tech = _library.Technologies[i];
                if (!tech.IsInitialGrant || state.Learned.ContainsKey(tech.Id)) continue;
                bool ok = true;
                var node = _library.GetNode(tech.Id);
                if (node != null)
                {
                    foreach (var req in node.Requirements)
                    {
                        if (req.System == NodeSystemKind.Development && !_kingdoms.HasDevelopment(city.kingdom, req.Id))
                        {
                            ok = false;
                            break;
                        }
                    }
                }
                if (ok) state.Learned[tech.Id] = year;
            }
        }

        internal void RecordProduction(City city, int quantity)
        {
            if (quantity <= 0 || !IsLiving(city) || SmoothLoader.isLoading()) return;
            float current = 0f;
            city.data.get(CityResearchState.ResourceKey, out current, 0f);
            if (current < ResourceExperienceCap)
                city.data.set(CityResearchState.ResourceKey, Math.Min(ResourceExperienceCap, current + quantity * ResourceExperiencePerUnit));
        }

        public CityResearchOverview GetOverview(City city) => GetOverview(city, out _);

        internal CityResearchOverview GetOverview(City city, out int population)
        {
            population = 0;
            var state = GetState(city);
            if (state == null) return new CityResearchOverview(Array.Empty<CityResearchProject>(), Array.Empty<CityTechnologyEntry>(), 0f);
            population = city.units?.Count(actor => actor != null && !actor.isRekt()) ?? 0;
            int slotCount = SlotCount(city, population);
            int year = CurrentYear;
            var projects = new List<CityResearchProject>(slotCount);
            var researchers = SelectResearchers(city);
            float discount = CostMultiplier(city);
            for (int index = 0; index < slotCount; index++)
            {
                var slot = index < state.Slots.Count ? state.Slots[index] : null;
                var technology = _library.Get(slot?.TechnologyId);
                if (slot?.IsImprovement == true && state.ImprovementProjects.TryGetValue(slot.TechnologyId, out var project))
                {
                    projects.Add(new CityResearchProject(slot.TechnologyId, 1f, 1f, project.Progress, slot.Locked,
                        !CanImprove(state, slot.TechnologyId, project.Supporting), researchers[index], supporting: project.Supporting));
                    continue;
                }
                bool eligible = IsEligible(city, state, technology, year);
                projects.Add(eligible || (technology != null && slot.Locked)
                    ? new CityResearchProject(technology.Id, state.ExperienceFor(technology.Id), technology.BaseCost * discount,
                        state.ProgressFor(technology.Id), slot.Locked, !eligible, researchers[index],
                        eligible && state.ExperienceFor(technology.Id) >= technology.BaseCost * discount && _books.HasResearchReference(city, technology.Id))
                    : new CityResearchProject(null, 0f, 0f));
            }
            var technologies = new List<CityTechnologyEntry>();
            foreach (var technology in _library.Technologies)
            {
                if (technology.IsLegacyOnly) continue;
                bool local = IsLive(state, technology.Id, year);
                bool scattered = _books.HasVolume(city, BookSection.Scattered, technology.Id);
                if (local || scattered)
                    technologies.Add(new CityTechnologyEntry(technology.Id, local, scattered));
            }
            return new CityResearchOverview(projects.AsReadOnly(), technologies.AsReadOnly(), state.AnnualExperience);
        }

        public float GetNumericalEffect(City city, string technologyId)
        {
            var technology = _library.Get(technologyId);
            var state = GetState(city);
            if (state == null || technology == null || technology.IsPermit) return 0f;
            float local = IsLive(state, technologyId, CurrentYear) ? technology.LocalEffect : 0f;
            local += ActiveImprovement(state, technologyId)?.Bonus ?? 0f;
            float scattered = _books.GetScatteredStrength(city, technologyId) * technology.LocalEffect;
            float raw = Math.Max(local, scattered);
            if (raw <= 0f) return 0f;
            float gainMult = _institutions != null ? _institutions.GetTechGainMultiplier(city.kingdom) : 1f;
            float cultureMultiplier = ModClass.I?.CivTreeSystem?.GetTagMultiplier(city.culture, technology.Tags) ?? 1f;
            return raw * gainMult * cultureMultiplier;
        }

        public bool HasPermit(City city, string technologyId)
        {
            var tech = _library.Get(technologyId);
            if (tech == null || !tech.IsPermit) return false;
            var state = GetState(city);
            if (state == null) return false;
            if (tech.IsInitialGrant)
            {
                EnsureInitialGrants(city, state, CurrentYear);
                return state.Learned.ContainsKey(technologyId);
            }
            return IsLive(state, technologyId, CurrentYear) || _books.HasVolume(city, BookSection.Scattered, technologyId);
        }

        public bool HasCityTechOrBooked(City city, string technologyId)
        {
            if (city == null || city.isRekt() || string.IsNullOrEmpty(technologyId)) return false;
            var state = GetState(city);
            if (state == null) return false;
            return IsLive(state, technologyId, CurrentYear)
                || _books.HasVolume(city, BookSection.Local, technologyId)
                || _books.HasVolume(city, BookSection.Scattered, technologyId);
        }

        internal bool IsEligible(City city, CityResearchState state, CityTechnologyAsset technology, int year)
        {
            if (technology == null || technology.IsInitialGrant || technology.IsLegacyOnly || IsLive(state, technology.Id, year)) return false;
            if (technology.ExternalCondition != null && !technology.ExternalCondition(city)) return false;
            Kingdom kingdom = city.kingdom;
            foreach (var prerequisite in _library.GetNode(technology.Id).Requirements)
            {
                if (prerequisite.System == NodeSystemKind.Civilization) continue;
                if (prerequisite.System == NodeSystemKind.Development)
                {
                    if (!_kingdoms.HasDevelopment(kingdom, prerequisite.Id)) return false;
                }
                else if (!IsLive(state, prerequisite.Id, year)
                    && !_books.HasVolume(city, BookSection.Local, prerequisite.Id)
                    && !_books.HasVolume(city, BookSection.Scattered, prerequisite.Id)) return false;
            }
            return OwnsCultureRequirements(city.culture, _civRequirements[technology]);
        }

        internal List<CityTechnologyAsset> AvailableTopics(City city, int index)
        {
            var state = GetState(city);
            if (state == null) return new List<CityTechnologyAsset>();
            var assigned = new HashSet<string>(state.Slots.Where((slot, position) => slot != null && position != index)
                .Select(slot => slot.TechnologyId));
            return _library.Technologies.Where(tech => !assigned.Contains(tech.Id) && IsEligible(city, state, tech, CurrentYear))
                .OrderByDescending(tech => state.ExperienceFor(tech.Id) / tech.BaseCost).ToList();
        }

        internal bool SetTopic(City city, int index, string id)
        {
            var state = GetState(city);
            if (state == null || index < 0 || index >= SlotCount(city, city.units.Count(actor => actor != null && !actor.isRekt()))) return false;
            if (id != null && !AvailableTopics(city, index).Any(tech => tech.Id == id)) return false;
            while (state.Slots.Count <= index) state.Slots.Add(null);
            state.Slots[index] = id == null ? null : new CityResearchSlot { TechnologyId = id, Locked = true };
            state.Save(city);
            return true;
        }

        internal static double ResearchWeight(float cost) => CityTechnologyAsset.IsFinitePositive(cost) ? 1d / cost : 0d;

        internal CityTechnologyAsset Draw(City city, CityResearchState state, HashSet<string> assigned,
            IEnumerable<CityTechnologyAsset> eligible, float discount, Func<double> nextRoll = null)
        {
            Func<double> sample = nextRoll ?? Randy.rnd.NextDouble;
            var candidates = new List<(CityTechnologyAsset Node, double Weight)>();
            double totalWeight = 0d;
            var focus = _institutions?.GetTopicFocus(city?.kingdom) ?? KingdomDirectionPolicy.Balanced;

            foreach (var node in eligible)
            {
                if (assigned.Contains(node.Id) || state.ExperienceFor(node.Id) < node.BaseCost * discount) continue;

                bool suppressed = _institutions != null && _institutions.IsTechSuppressedByRoyalArchive(city.kingdom, node.Id);
                if (suppressed && sample() >= KingdomInstitutionsSystem.SuppressedInitialPassChance)
                    continue;

                double weight = ResearchWeight(node.BaseCost);
                if (KingdomInstitutionsSystem.MatchesDirectionPolicy(focus, node.Tags))
                    weight *= KingdomInstitutionsSystem.FocusedTopicWeight;
                if (suppressed) weight *= KingdomInstitutionsSystem.SuppressedCandidateWeightFactor;
                if (weight > 0d)
                {
                    candidates.Add((node, weight));
                    totalWeight += weight;
                }
            }

            if (candidates.Count == 0) return null;
            double roll = sample() * totalWeight;
            foreach (var candidate in candidates)
            {
                roll -= candidate.Weight;
                if (roll <= 0d) return candidate.Node;
            }
            return candidates[candidates.Count - 1].Node;
        }

        internal float RequiredAccumulation(City city, CityTechnologyAsset technology) => technology.BaseCost * CostMultiplier(city);

        private float GetProjectExperience(City city, CityTechnologyAsset technology, float baseline)
        {
            float multiplier = _researchRate?.Invoke(city, technology) ?? 1f;
            float adjusted = baseline * multiplier;
            return CityTechnologyAsset.IsFinitePositive(adjusted) ? adjusted : baseline;
        }

        internal int SlotCount(City city, int population)
        {
            if (population < _secondSlotPopulation) return 1;
            return (city.culture?.data != null && _cultures.Get(city.culture)?.OwnedNodes.Contains(CivNodeLibrary.CoreScholarshipId) == true)
                || _kingdoms.HasLegacyPermission(city.kingdom, KingdomInstitutionsSystem.AcademyPrerequisiteDevId) ? 2 : 1;
        }

        private bool OwnsCultureRequirements(Culture culture, string[] required)
        {
            if (required.Length == 0) return true;
            var owned = culture?.data == null ? null : _cultures.Get(culture)?.OwnedNodes;
            return owned != null && required.All(owned.Contains);
        }

        private static float MeasureIncome(City city, out int population)
        {
            population = 0;
            float intelligence = 0f;
            foreach (Actor actor in city.units)
            {
                if (actor == null || actor.isRekt()) continue;
                population++;
                intelligence += actor.intelligence;
            }
            return population == 0 ? 0f : KingdomAdminSystem.ComputeResearchIncome(population, intelligence / population);
        }

        private bool IsLive(CityResearchState state, string id, int year)
        {
            var technology = _library.Get(id);
            return technology != null && !technology.IsLegacyOnly && state.Learned.ContainsKey(id);
        }

        internal bool TryImportBlueprint(City city, string blueprint, float experience, float cost)
        {
            if (!CityTechnologyAsset.IsFinitePositive(cost) || !CityTechnologyAsset.IsFinitePositive(experience)) return false;
            string target = blueprint switch
            {
                "dev_house_1_plan" => "tech_house_1",
                "dev_house_2_plan" => "tech_house_2",
                "dev_house_3_plan" => "tech_house_3",
                "dev_house_4_plan" => "tech_house_4",
                "dev_house_5_plan" => "tech_house_5",
                "dev_house_6_plan" => "tech_house_6",
                "dev_hall_1_plan" => "tech_hall_1",
                "dev_hall_2_plan" => "tech_hall_2",
                "dev_hall_3_plan" => "tech_hall_3",
                "dev_statue_plan" => "tech_statue",
                "dev_temple_plan" => "tech_temple",
                "dev_market_plan" => "tech_market",
                "dev_port_1_plan" => "tech_port_1",
                "dev_port_2_plan" => "tech_port_2",
                "dev_mine_plan" => "tech_mine",
                "dev_barracks_plan" => "tech_barracks",
                "dev_watchtower_plan" => "tech_watchtower",
                _ => null
            };
            if (target == null) return false;
            var tech = _library.Get(target);
            var state = GetState(city);
            if (tech?.IsRegularResearch != true || state == null || IsLive(state, target, CurrentYear)) return false;
            float credit = Math.Min(1f, experience / cost) * tech.BaseCost;
            state.Accumulation[target] = Math.Min(tech.BaseCost, state.ExperienceFor(target) + credit);
            state.Save(city);
            return true;
        }

        internal void CollectRegularResearch(City city, HashSet<string> results)
        {
            var state = GetState(city);
            if (state == null) return;
            int year = CurrentYear;
            foreach (string id in state.Learned.Keys)
                if (_library.Get(id)?.IsRegularResearch == true && IsLive(state, id, year)) results.Add(id);
        }

        internal void PrepareCultureFeedback(int year)
        {
            _feedback.Clear();
            if (World.world?.cities == null) return;
            foreach (var city in World.world.cities.list)
            {
                var state = GetState(city);
                if (state == null || state.Learned.Count == 0) continue;
                foreach (string id in state.Learned.Keys)
                {
                    if (!IsLive(state, id, year)) continue;
                    var requirements = _civRequirements[_library.Get(id)];
                    AddFeedback(city.culture, requirements);
                }
            }
        }

        private void AddFeedback(Culture culture, string[] requirements)
        {
            if (culture?.data == null || culture.isRekt() || requirements.Length == 0) return;
            var owned = _cultures.Get(culture)?.OwnedNodes;
            if (owned == null) return;
            if (!_feedback.TryGetValue(culture, out var supported))
            {
                supported = new HashSet<string>(StringComparer.Ordinal);
                _feedback.Add(culture, supported);
            }
            foreach (string id in requirements)
                if (!owned.Contains(id)) supported.Add(id);
        }

        internal float GetCultureFeedback(Culture culture, string nodeId)
            => _feedback.TryGetValue(culture, out var supported) && supported.Contains(nodeId) ? CultureFeedbackMultiplier : 1f;

        private static string[] FindCivRequirements(NodeDefinition node)
        {
            var seen = new HashSet<NodeDefinition>();
            var cultures = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Stack<NodeDefinition>(node.Requirements);
            while (pending.Count > 0)
            {
                var requirement = pending.Pop();
                if (!seen.Add(requirement)) continue;
                if (requirement.System == NodeSystemKind.Civilization)
                {
                    cultures.Add(requirement.Id);
                    continue;
                }
                if (requirement.System == NodeSystemKind.Technology) continue;
                foreach (var upstream in requirement.Requirements) pending.Push(upstream);
            }
            return cultures.ToArray();
        }

        internal CityResearchState GetState(City city)
        {
            if (!IsLiving(city)) return null;
            if (!_states.TryGetValue(city, out var state))
            {
                state = CityResearchState.Load(city);
                state.CompletedResearch ??= new HashSet<string>(state.Learned.Keys, StringComparer.Ordinal);
                state.CompletedResearch.RemoveWhere(id => _library.Get(id)?.IsRegularResearch != true);
                _states.Add(city, state);
            }
            return state;
        }

        private static bool IsLiving(City city) => city?.data != null && !city.isRekt();
        private static int CurrentYear => World.world == null ? 0 : Date.getCurrentYear();

        internal void Remove(City city) => _states.Remove(city);

        internal void Clear()
        {
            _states.Clear();
            _feedback.Clear();
        }
    }
}
