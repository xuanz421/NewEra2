using System;
using System.Collections.Generic;

namespace NewEra2.Civilization
{
    /// <summary>
    /// Unique-root DAG library for the Civilization Tree (1.1 structural baseline).
    /// Covers Pioneer -> Bronze -> Silver -> Gold core milestones with craft transition chains
    /// and multi-branch convergence; full content expansion occurs in Plan 2.4.
    /// </summary>
    public sealed class CivNodeLibrary
    {
        public const string RootNodeId = "civ_root_spark";
        public const string CoreBronzeId = "civ_core_bronze_age";
        public const string CoreSilverId = "civ_core_silver_age";
        public const string CoreGoldId = "civ_core_gold_age";

        public string id = "ne2_civ_nodes";
        public readonly List<CivNodeAsset> list = new List<CivNodeAsset>();
        public readonly Dictionary<string, CivNodeAsset> dict = new Dictionary<string, CivNodeAsset>();
        public CivTreeGraph Graph { get; private set; }

        public CivNodeAsset Get(string nodeId)
        {
            return !string.IsNullOrEmpty(nodeId) && dict.TryGetValue(nodeId, out var asset) ? asset : null;
        }

        private void Add(CivNodeAsset node)
        {
            list.Add(node);
            dict[node.id] = node;
        }

        public void Init()
        {
            list.Clear();
            dict.Clear();

            // === Unique Root ===
            AddNode(RootNodeId, CivNodeKind.Root, CivDomain.Origin, cost: 0f, lane: 2, isText: false, reqs: Array.Empty<string>());

            // === Pioneer Branches (revealed immediately by Root) ===
            // Lane 0: Agriculture
            AddNode("civ_foraging_camps", CivNodeKind.Ordinary, CivDomain.Agriculture, 45f, 0, true, new[] { RootNodeId });
            AddNode("civ_land_clearing", CivNodeKind.Ordinary, CivDomain.Agriculture, 70f, 0, true, new[] { "civ_foraging_camps" });
            AddNode("civ_early_farming", CivNodeKind.Ordinary, CivDomain.Agriculture, 100f, 0, false, new[] { "civ_land_clearing" });

            // Lane 1: Maritime
            AddNode("civ_coastal_foraging", CivNodeKind.Ordinary, CivDomain.Maritime, 55f, 1, true, new[] { RootNodeId });
            AddNode("civ_primitive_rafts", CivNodeKind.Ordinary, CivDomain.Maritime, 90f, 1, false, new[] { "civ_coastal_foraging" });

            // Lane 2: Metallurgy (classic craft-transition text chain)
            AddNode("civ_stone_knapping", CivNodeKind.Ordinary, CivDomain.Metallurgy, 45f, 2, true, new[] { RootNodeId });
            AddNode("civ_kiln_firing", CivNodeKind.Ordinary, CivDomain.Metallurgy, 65f, 2, true, new[] { "civ_stone_knapping" });
            AddNode("civ_ore_smelting", CivNodeKind.Ordinary, CivDomain.Metallurgy, 85f, 2, true, new[] { "civ_kiln_firing" });
            AddNode("civ_bronze_alloying", CivNodeKind.Ordinary, CivDomain.Metallurgy, 110f, 2, true, new[] { "civ_ore_smelting" });

            // Lane 3: Knowledge & Civic
            AddNode("civ_oral_tradition", CivNodeKind.Ordinary, CivDomain.Knowledge, 50f, 3, true, new[] { RootNodeId });
            AddNode("civ_proto_language", CivNodeKind.Ordinary, CivDomain.Knowledge, 85f, 3, false, new[] { "civ_oral_tradition" });
            AddNode("civ_tribal_councils", CivNodeKind.Ordinary, CivDomain.Civic, 95f, 4, false, new[] { "civ_oral_tradition" });

            // === Core Milestone 1: Bronze Civilization ===
            AddCore(CoreBronzeId, 180f, 2,
                new[] { "civ_early_farming", "civ_bronze_alloying", "civ_proto_language" },
                new[] { CivDomain.Agriculture, CivDomain.Metallurgy, CivDomain.Knowledge });

            // === Bronze -> Silver Branches (revealed by Bronze Core) ===
            AddNode("civ_irrigation_works", CivNodeKind.Ordinary, CivDomain.Agriculture, 150f, 0, true, new[] { CoreBronzeId, "civ_early_farming" });
            AddNode("civ_plow_cultivation", CivNodeKind.Ordinary, CivDomain.Agriculture, 210f, 0, false, new[] { "civ_irrigation_works" });

            AddNode("civ_keel_ships", CivNodeKind.Ordinary, CivDomain.Maritime, 190f, 1, false, new[] { CoreBronzeId, "civ_primitive_rafts" });

            AddNode("civ_iron_prospecting", CivNodeKind.Ordinary, CivDomain.Metallurgy, 150f, 2, true, new[] { CoreBronzeId });
            AddNode("civ_bloomery_smelting", CivNodeKind.Ordinary, CivDomain.Metallurgy, 190f, 2, true, new[] { "civ_iron_prospecting" });
            AddNode("civ_iron_forging", CivNodeKind.Ordinary, CivDomain.Metallurgy, 230f, 2, false, new[] { "civ_bloomery_smelting" });

            AddNode("civ_writing_script", CivNodeKind.Ordinary, CivDomain.Knowledge, 200f, 3, false, new[] { CoreBronzeId, "civ_proto_language" });
            AddNode("civ_archival_records", CivNodeKind.Ordinary, CivDomain.Knowledge, 240f, 3, false, new[] { "civ_writing_script" });

            AddNode("civ_organized_levy", CivNodeKind.Ordinary, CivDomain.Military, 210f, 4, false, new[] { CoreBronzeId, "civ_tribal_councils" });

            // === Core Milestone 2: Silver Civilization ===
            AddCore(CoreSilverId, 360f, 2,
                new[] { "civ_plow_cultivation", "civ_iron_forging", "civ_writing_script", "civ_organized_levy" },
                new[] { CivDomain.Agriculture, CivDomain.Metallurgy, CivDomain.Knowledge, CivDomain.Military });

            // === Silver -> Gold Branches (revealed by Silver Core) ===
            AddNode("civ_crop_rotation", CivNodeKind.Ordinary, CivDomain.Agriculture, 340f, 0, false, new[] { CoreSilverId });
            AddNode("civ_ocean_navigation", CivNodeKind.Ordinary, CivDomain.Maritime, 360f, 1, false, new[] { CoreSilverId, "civ_keel_ships" });

            AddNode("civ_blast_furnace", CivNodeKind.Ordinary, CivDomain.Metallurgy, 320f, 2, true, new[] { CoreSilverId });
            AddNode("civ_steel_refining", CivNodeKind.Ordinary, CivDomain.Metallurgy, 420f, 2, false, new[] { "civ_blast_furnace" });

            AddNode("civ_formal_academies", CivNodeKind.Ordinary, CivDomain.Knowledge, 360f, 3, false, new[] { CoreSilverId, "civ_archival_records" });
            AddNode("civ_state_bureaucracy", CivNodeKind.Ordinary, CivDomain.Civic, 400f, 3, false, new[] { "civ_formal_academies" });

            AddNode("civ_military_doctrine", CivNodeKind.Ordinary, CivDomain.Military, 380f, 4, false, new[] { CoreSilverId });

            // === Core Milestone 3: Gold Civilization ===
            AddCore(CoreGoldId, 650f, 2,
                new[] { "civ_crop_rotation", "civ_steel_refining", "civ_state_bureaucracy", "civ_military_doctrine" },
                new[] { CivDomain.Agriculture, CivDomain.Metallurgy, CivDomain.Civic, CivDomain.Military });

            Graph = new CivTreeGraph(list);
        }

        private void AddNode(string id, CivNodeKind kind, CivDomain domain, float cost, int lane, bool isText, string[] reqs)
        {
            var node = new CivNodeAsset
            {
                id = id,
                Kind = kind,
                Domain = domain,
                BaseCost = cost,
                VisualLane = lane,
                IsTextTransition = isText
            };
            if (reqs != null) node.Requirements.AddRange(reqs);
            Add(node);
        }

        private void AddCore(string id, float cost, int lane, string[] reqs, CivDomain[] sourceDomains)
        {
            var node = new CivNodeAsset
            {
                id = id,
                Kind = CivNodeKind.Core,
                Domain = CivDomain.Core,
                BaseCost = cost,
                VisualLane = lane,
                IsTextTransition = false
            };
            if (reqs != null) node.Requirements.AddRange(reqs);
            if (sourceDomains != null) node.CoreSourceDomains.AddRange(sourceDomains);
            Add(node);
        }
    }
}
