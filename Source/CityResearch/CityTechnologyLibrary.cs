using System;
using System.Collections.Generic;
using System.Linq;
using NewEra2.Core;

namespace NewEra2.CityResearch
{
    public sealed class CityTechnologyAsset
    {
        public string Id { get; }
        public float BaseCost { get; }
        public int DecayYears { get; }
        public int WriteBookYears { get; }
        public bool IsPermit { get; }
        public float LocalEffect { get; }
        public string CodexGroupId { get; }
        public IReadOnlyList<string> Tags { get; }
        public IReadOnlyList<string> RequirementIds { get; }
        public Func<City, bool> ExternalCondition { get; }

        public CityTechnologyAsset(string id, float cost, int decayYears, int writeBookYears, bool isPermit,
            float localEffect, string codexGroupId, IEnumerable<string> tags, IEnumerable<string> requirements,
            Func<City, bool> externalCondition = null)
        {
            if (string.IsNullOrWhiteSpace(id) || !id.StartsWith("tech_", StringComparison.Ordinal)
                || !IsFinitePositive(cost) || decayYears < 0 || writeBookYears < 1
                || localEffect < 0f || float.IsNaN(localEffect) || float.IsInfinity(localEffect))
                throw new ArgumentException($"Invalid technology definition '{id}'.");
            Id = id;
            BaseCost = cost;
            DecayYears = decayYears;
            WriteBookYears = writeBookYears;
            IsPermit = isPermit;
            LocalEffect = localEffect;
            CodexGroupId = codexGroupId;
            Tags = Array.AsReadOnly((tags ?? Array.Empty<string>()).ToArray());
            RequirementIds = Array.AsReadOnly((requirements ?? Array.Empty<string>()).ToArray());
            ExternalCondition = externalCondition;
        }

        internal static bool IsFinitePositive(float value) => value > 0f && !float.IsInfinity(value);
    }

    public sealed class CityTechnologyLibrary
    {
        private readonly NodeLibrary _nodes;
        private readonly List<CityTechnologyAsset> _technologies = new List<CityTechnologyAsset>();
        public IReadOnlyList<CityTechnologyAsset> Technologies { get; }

        public CityTechnologyLibrary(NodeLibrary nodes)
        {
            _nodes = nodes;
            Technologies = _technologies.AsReadOnly();
        }

        public void Add(CityTechnologyAsset technology)
        {
            _nodes.Add(technology.Id, NodeSystemKind.Technology, technology, technology.RequirementIds);
            _technologies.Add(technology);
        }

        public CityTechnologyAsset Get(string id) => _nodes.Get(id)?.Asset as CityTechnologyAsset;
        internal NodeDefinition GetNode(string id) => _nodes.Get(id);

        internal void AddDefaults()
        {
            Add(new CityTechnologyAsset("tech_local_crafts", 95f, 32, 3, false, 0.10f, null,
                new[] { "craft" }, new[] { "kdev_tech_pioneer" }));
            Add(new CityTechnologyAsset("tech_field_tools", 115f, 36, 4, true, 0f, "tools",
                new[] { "agriculture", "blueprint" }, new[] { "tech_local_crafts", "kdev_liv_pioneer" }));
            Add(new CityTechnologyAsset("tech_metal_tools", 175f, 40, 5, true, 0f, "tools",
                new[] { "smelting", "blueprint" }, new[] { "tech_field_tools", "kdev_tech_bronze" }));
            Add(new CityTechnologyAsset("tech_ore_processing", 150f, 35, 4, false, 0.15f, null,
                new[] { "mining", "smelting" }, new[] { "tech_local_crafts", "kdev_tech_bronze" }));
        }
    }
}
