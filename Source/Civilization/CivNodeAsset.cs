using System.Collections.Generic;

namespace NewEra2.Civilization
{
    /// <summary>
    /// Static definition of a single Civilization Tree node (unique-root DAG vertex).
    /// Ordinary nodes provide minimal macro flavor or craft-chain transitions; Core nodes
    /// act as milestone hubs that reveal downstream silhouettes and gate Kingdom Development.
    /// </summary>
    public sealed class CivNodeAsset
    {
        public string id;
        public CivNodeKind Kind = CivNodeKind.Ordinary;
        public CivDomain Domain = CivDomain.Origin;
        public bool IsTextTransition;
        public float BaseCost = 100f;
        public int VisualLane;
        public string IconPath;
        public readonly List<string> Requirements = new List<string>();
        public readonly List<CivDomain> CoreSourceDomains = new List<CivDomain>();

        // Minimal macro modifier metadata (e.g. tiny flavor bonus); full development effects live in Kingdom Development.
        public float MacroFlavorBonus;
        public string MacroFlavorStatId;

        public string NameKey => "ne2_civ_" + id + "_name";
        public string DescKey => "ne2_civ_" + id + "_desc";
    }
}
