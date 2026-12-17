using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace NewEra2.CityResearch
{
    internal sealed class CityResearchState
    {
        internal const string DataKey = "ne2_city_research";
        internal const string ResourceKey = "ne2_city_research_resources";

        public int LastYear = int.MinValue;
        public float AnnualExperience;
        public Dictionary<string, int> Learned = new Dictionary<string, int>(StringComparer.Ordinal);
        public HashSet<string> CompletedResearch;
        public Dictionary<string, ImprovementProject> ImprovementProjects = new Dictionary<string, ImprovementProject>(StringComparer.Ordinal);
        public Dictionary<string, LocalImprovement> Improvements = new Dictionary<string, LocalImprovement>(StringComparer.Ordinal);
        [JsonIgnore] internal int BookRevision = int.MinValue;
        [JsonIgnore] internal long BookKingdom;
        [JsonIgnore] internal int TaggedVolumes;
        [JsonProperty("PausedExperience")]
        public Dictionary<string, float> Accumulation = new Dictionary<string, float>(StringComparer.Ordinal);
        public Dictionary<string, float> Breakthrough = new Dictionary<string, float>(StringComparer.Ordinal);
        public Dictionary<string, TechnologyFoundation> Foundations = new Dictionary<string, TechnologyFoundation>(StringComparer.Ordinal);
        public List<CityResearchSlot> Slots = new List<CityResearchSlot>();

        internal float ExperienceFor(string id) => Accumulation.TryGetValue(id, out float value) ? value : 0f;
        internal float ProgressFor(string id) => Breakthrough.TryGetValue(id, out float value) ? value : 0f;

        internal static CityResearchState Load(City city)
        {
            string json = null;
            city.data.get(DataKey, out json, string.Empty);
            if (string.IsNullOrEmpty(json)) return new CityResearchState();
            var state = JsonConvert.DeserializeObject<CityResearchState>(json) ?? new CityResearchState();
            state.Learned ??= new Dictionary<string, int>(StringComparer.Ordinal);
            state.ImprovementProjects ??= new Dictionary<string, ImprovementProject>(StringComparer.Ordinal);
            state.Improvements ??= new Dictionary<string, LocalImprovement>(StringComparer.Ordinal);
            state.Accumulation ??= new Dictionary<string, float>(StringComparer.Ordinal);
            state.Breakthrough ??= new Dictionary<string, float>(StringComparer.Ordinal);
            state.Foundations ??= new Dictionary<string, TechnologyFoundation>(StringComparer.Ordinal);
            state.Slots ??= new List<CityResearchSlot>();
            foreach (var slot in state.Slots)
            {
                if (string.IsNullOrEmpty(slot?.TechnologyId) || !CityTechnologyAsset.IsFinitePositive(slot.Experience)) continue;
                state.Accumulation[slot.TechnologyId] = state.ExperienceFor(slot.TechnologyId) + slot.Experience;
                slot.Experience = 0f;
            }
            return state;
        }

        internal void Save(City city) => city.data.set(DataKey, JsonConvert.SerializeObject(this));
    }

    internal sealed class CityResearchSlot
    {
        public string TechnologyId;
        public bool Locked;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool IsImprovement;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public float Experience;
    }

    internal sealed class TechnologyFoundation
    {
        internal const float DefaultStrength = 60f;
        public float Strength = DefaultStrength;
        public int LastPractice = int.MinValue;
        public bool Practiced;
        public PracticeSource PendingSource;
        public PracticeSource LastSource;
        public bool RelatedActivity;
        public int LastActivity = int.MinValue;
        public float LastChange;
    }

    internal enum PracticeSource
    {
        None,
        Production,
        Construction,
        Research,
        Writing,
        Service,
        Mining
    }

    public sealed class CityResearchProject
    {
        public string TechnologyId { get; }
        public float Experience { get; }
        public float RequiredExperience { get; }
        public float Breakthrough { get; }
        public bool Locked { get; }
        public bool Paused { get; }
        public string Researcher { get; }
        public float EurekaChance { get; }
        public bool ReferenceActive { get; }
        public IReadOnlyList<string> SupportingTechnologies { get; }
        public bool IsImprovement => SupportingTechnologies.Count > 0;
        public int RemainingYears { get; }

        internal CityResearchProject(string id, float experience, float requiredExperience, float breakthrough = 0f,
            bool locked = false, bool paused = false, Actor researcher = null, bool referenceActive = false, string[] supporting = null)
        {
            TechnologyId = id;
            Experience = experience;
            RequiredExperience = requiredExperience;
            Breakthrough = breakthrough;
            Locked = locked;
            Paused = paused;
            Researcher = researcher?.getName();
            EurekaChance = CityTechnologySystem.EurekaChance(researcher);
            ReferenceActive = referenceActive;
            SupportingTechnologies = supporting == null ? Array.Empty<string>() : Array.AsReadOnly(supporting);
            float rate = CityTechnologySystem.BreakthroughRate(researcher, referenceActive);
            for (float progress = Math.Max(0f, breakthrough); progress < 1f; progress += rate) RemainingYears++;
        }
    }

    public sealed class CityTechnologyEntry
    {
        public string TechnologyId { get; }
        public bool IsLocal { get; }
        public bool IsScattered { get; }

        internal CityTechnologyEntry(string id, bool local, bool scattered)
        {
            TechnologyId = id;
            IsLocal = local;
            IsScattered = scattered;
        }
    }

    public sealed class CityResearchOverview
    {
        public IReadOnlyList<CityResearchProject> Projects { get; }
        public IReadOnlyList<CityTechnologyEntry> Technologies { get; }
        public float AnnualExperience { get; }

        internal CityResearchOverview(IReadOnlyList<CityResearchProject> projects,
            IReadOnlyList<CityTechnologyEntry> technologies, float annualExperience)
        {
            Projects = projects;
            Technologies = technologies;
            AnnualExperience = annualExperience;
        }
    }
}
