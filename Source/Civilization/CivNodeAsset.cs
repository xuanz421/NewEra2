using System.Collections.Generic;

namespace NewEra2.Civilization
{
    /// <summary>
    /// Static definition of a single Civilization Tree node (unique-root DAG vertex).
    /// Supports Root, Ordinary (pure text transitions & micro-stat/tag-modifier nodes),
    /// Core milestone hubs (1:1 gating Kingdom Development groups), and Wave-5 Specialization Crown entries.
    /// </summary>
    public sealed class CivNodeAsset
    {
        public const string ExternalAdvancedComm = "advanced_comm";
        public const string ExternalSpecTagGate = "spec_tag_gate";

        public string id;
        public CivNodeKind Kind = CivNodeKind.Ordinary;
        public CivDomain Domain = CivDomain.Origin;
        public bool IsTextTransition;
        public float BaseCost = 100f;
        public int VisualLane;
        public string IconPath;
        public string ExternalConditionId;

        public readonly List<string> Tags = new List<string>();
        public readonly List<string> Requirements = new List<string>();
        public readonly List<CivDomain> CoreSourceDomains = new List<CivDomain>();

        public BaseStats BaseStats;
        public readonly List<CivContinuousModifier> ContinuousModifiers = new List<CivContinuousModifier>();

        public float MacroFlavorBonus;
        public string MacroFlavorStatId;

        public bool IsRoot => Kind == CivNodeKind.Root;
        public bool IsCoreHub => Kind == CivNodeKind.Core;
        public bool IsSpecialization => Kind == CivNodeKind.Specialization;

        public string NameKey => "ne2_civ_" + id + "_name";
        public string DescKey => "ne2_civ_" + id + "_desc";
    }
}
