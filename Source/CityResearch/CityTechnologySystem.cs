using System;
using System.Collections.Generic;
using System.Linq;
using NewEra2.Books;
using NewEra2.Civilization;
using NewEra2.Core;
using NewEra2.KingdomManagement;

namespace NewEra2.CityResearch
{
    public sealed class CityTechnologySystem
    {
        public const int DefaultSecondSlotPopulation = 30;
        public const float ResourceExperiencePerUnit = 0.10f;
        public const float ResourceExperienceCap = 8f;
        public const float CultureFeedbackMultiplier = 2f;

        private readonly CityTechnologyLibrary _library;
        private readonly KingdomAdminSystem _kingdoms;
        private readonly Dictionary<string, string[]> _secondSlotRequirements;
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
            _secondSlotRequirements = development.List.Where(node => node.unlocks_second_research_slot)
                .ToDictionary(node => node.id, node => FindCivRequirements(library.GetNode(node.id)), StringComparer.Ordinal);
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

        internal void ProcessCityYear(City city, int year)
        {
            var state = GetState(city);
            if (state == null || state.LastYear >= year) return;

            EnsureInitialGrants(city, state, year);

            foreach (string id in state.Learned.Keys.ToArray())
            {
                if (!IsLive(state, id, year) && _library.Get(id) != null) state.Learned.Remove(id);
            }

            float income = MeasureIncome(city, out int population);
            float resourceExperience = 0f;
            city.data.get(CityResearchState.ResourceKey, out resourceExperience, 0f);
            city.data.set(CityResearchState.ResourceKey, 0f);
            float libraryXpMult = _institutions != null ? _institutions.GetSystemWideXpMultiplier(city.kingdom) : 1f;
            float archiveBonus = 1f + GetNumericalEffect(city, "tech_technical_archives") + GetNumericalEffect(city, "tech_spec_stone_vault");
            state.AnnualExperience = (income + resourceExperience) * _kingdoms.GetResearchSpeedMultiplier(city.kingdom) * libraryXpMult * archiveBonus;
            int activeSlots = SlotCount(city, population);
            var assigned = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < state.Slots.Count; index++)
            {
                var slot = state.Slots[index];
                if (slot == null || !IsEligible(city, state, _library.Get(slot.TechnologyId), year)
                    || !assigned.Add(slot.TechnologyId)) state.Slots[index] = null;
            }
            while (state.Slots.Count < activeSlots) state.Slots.Add(null);
            for (int index = 0; index < activeSlots; index++)
            {
                if (state.Slots[index] != null) continue;
                var selected = Draw(city, state, assigned, year, state.AnnualExperience);
                if (selected == null) continue;
                state.Slots[index] = new CityResearchSlot { TechnologyId = selected.Id };
                assigned.Add(selected.Id);
            }
            float coordDiscount = GetNumericalEffect(city, "tech_research_coord") > 0f ? 0.95f : 1f;
            for (int index = 0; index < activeSlots; index++)
            {
                var slot = state.Slots[index];
                if (slot == null) continue;
                var technology = _library.Get(slot.TechnologyId);
                slot.Experience += GetProjectExperience(city, technology, state.AnnualExperience);
                float requiredCost = Math.Max(1f, technology.BaseCost * coordDiscount);
                if (slot.Experience < requiredCost) continue;
                state.Learned[technology.Id] = year;
                state.Slots[index] = null;
                int writeYears = ComputeWriteBookYears(city, technology.WriteBookYears);
                _books.QueueTechnology(city, technology.Id, technology.CodexGroupId, writeYears);
                OnCityTechCompleted?.Invoke(city, technology, year);
            }
            state.LastYear = year;
            state.Save(city);
            _books.ProcessYear(city, year);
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
            for (int index = 0; index < slotCount; index++)
            {
                var slot = index < state.Slots.Count ? state.Slots[index] : null;
                var technology = _library.Get(slot?.TechnologyId);
                projects.Add(IsEligible(city, state, technology, year)
                    ? new CityResearchProject(technology.Id, slot.Experience, technology.BaseCost)
                    : new CityResearchProject(null, 0f, 0f));
            }
            var technologies = new List<CityTechnologyEntry>();
            foreach (var technology in _library.Technologies)
            {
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
            if (technology == null || technology.IsInitialGrant || IsLive(state, technology.Id, year)) return false;
            if (technology.ExternalCondition != null && !technology.ExternalCondition(city)) return false;
            Kingdom kingdom = city.kingdom;
            foreach (var prerequisite in _library.GetNode(technology.Id).Requirements)
            {
                if (prerequisite.System == NodeSystemKind.Development)
                {
                    if (!_kingdoms.HasDevelopment(kingdom, prerequisite.Id)) return false;
                }
                else if (!IsLive(state, prerequisite.Id, year)
                    && !_books.HasVolume(city, BookSection.Local, prerequisite.Id)
                    && !_books.HasVolume(city, BookSection.Scattered, prerequisite.Id)) return false;
            }
            return OwnsCultureRequirements(kingdom?.culture, _civRequirements[technology]);
        }

        internal static double ResearchWeight(float cost, float annualExperience)
            => CityTechnologyAsset.IsFinitePositive(annualExperience) ? (double)annualExperience / cost : 0d;

        internal CityTechnologyAsset Draw(City city, CityResearchState state, HashSet<string> assigned, int year, float income, Func<double> nextRoll = null)
        {
            if (!CityTechnologyAsset.IsFinitePositive(income)) return null;
            Func<double> sample = nextRoll ?? Randy.rnd.NextDouble;
            var candidates = new List<(CityTechnologyAsset Node, double Weight)>();
            double totalWeight = 0d;

            foreach (var node in _library.Technologies)
            {
                if (assigned.Contains(node.Id) || !IsEligible(city, state, node, year)) continue;

                bool suppressed = _institutions != null && _institutions.IsTechSuppressedByRoyalArchive(city.kingdom, node.Id);
                if (suppressed && sample() >= KingdomInstitutionsSystem.SuppressedInitialPassChance)
                    continue;

                double weight = ResearchWeight(node.BaseCost, GetProjectExperience(city, node, income));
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

        private float GetProjectExperience(City city, CityTechnologyAsset technology, float baseline)
        {
            float multiplier = _researchRate?.Invoke(city, technology) ?? 1f;
            float adjusted = baseline * multiplier;
            return CityTechnologyAsset.IsFinitePositive(adjusted) ? adjusted : baseline;
        }

        internal int SlotCount(City city, int population)
        {
            var kingdom = city.kingdom;
            if (population < _secondSlotPopulation || kingdom?.culture == null) return 1;
            return _secondSlotRequirements.Any(entry => _kingdoms.HasDevelopment(kingdom, entry.Key)
                && OwnsCultureRequirements(kingdom.culture, entry.Value)) ? 2 : 1;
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
            return technology != null && state.Learned.TryGetValue(id, out int learnedYear)
                && (technology.DecayYears == 0 || (long)year - learnedYear < technology.DecayYears);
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
                    if (city.kingdom?.culture != city.culture) AddFeedback(city.kingdom?.culture, requirements);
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
                if (requirement.System == NodeSystemKind.Civilization) cultures.Add(requirement.Id);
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
