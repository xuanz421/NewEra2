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
        public List<CityResearchSlot> Slots = new List<CityResearchSlot>();

        internal static CityResearchState Load(City city)
        {
            string json = null;
            city.data.get(DataKey, out json, string.Empty);
            if (string.IsNullOrEmpty(json)) return new CityResearchState();
            var state = JsonConvert.DeserializeObject<CityResearchState>(json) ?? new CityResearchState();
            state.Learned ??= new Dictionary<string, int>(StringComparer.Ordinal);
            state.Slots ??= new List<CityResearchSlot>();
            return state;
        }

        internal void Save(City city) => city.data.set(DataKey, JsonConvert.SerializeObject(this));
    }

    internal sealed class CityResearchSlot
    {
        public string TechnologyId;
        public float Experience;
    }

    public sealed class CityResearchProject
    {
        public string TechnologyId { get; }
        public float Experience { get; }
        public float RequiredExperience { get; }

        internal CityResearchProject(string id, float experience, float requiredExperience)
        {
            TechnologyId = id;
            Experience = experience;
            RequiredExperience = requiredExperience;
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
