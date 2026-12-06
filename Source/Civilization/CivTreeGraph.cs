using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewEra2.Civilization
{
    /// <summary>
    /// Validates unique-root DAG invariants, computes deterministic node layout coordinates,
    /// and resolves four-state visibility using core-node downstream BFS (stopping at the next core boundary).
    /// </summary>
    public sealed class CivTreeGraph
    {
        public sealed class NodeLayout
        {
            public CivNodeAsset Asset;
            public int Depth;
            public Vector2 Position;
            public readonly List<string> Children = new List<string>();
            public readonly HashSet<string> AncestorCores = new HashSet<string>();
        }

        public const float HorizontalSpacing = 96f;
        public const float VerticalSpacing = 58f;
        public const float PaddingX = 52f;
        public const float PaddingY = 36f;

        private readonly Dictionary<string, NodeLayout> _layouts = new Dictionary<string, NodeLayout>();
        private readonly List<CivNodeAsset> _topologicalOrder = new List<CivNodeAsset>();

        public string RootId { get; }
        public IReadOnlyList<CivNodeAsset> TopologicalOrder => _topologicalOrder;
        public IReadOnlyDictionary<string, NodeLayout> Layouts => _layouts;
        public float CanvasWidth { get; }
        public float CanvasHeight { get; }

        public CivTreeGraph(IList<CivNodeAsset> nodes)
        {
            if (nodes == null || nodes.Count == 0)
                throw new InvalidOperationException("Civilization tree cannot be empty.");

            var byId = new Dictionary<string, CivNodeAsset>();
            string rootId = null;

            foreach (var node in nodes)
            {
                if (node == null || string.IsNullOrEmpty(node.id))
                    throw new InvalidOperationException("Civilization tree contains null or unnamed node.");
                if (byId.ContainsKey(node.id))
                    throw new InvalidOperationException("Duplicate civilization node id: " + node.id);
                byId.Add(node.id, node);

                if (node.Kind == CivNodeKind.Root)
                {
                    if (rootId != null)
                        throw new InvalidOperationException("Civilization tree must have exactly one Root node.");
                    if (node.Requirements.Count > 0)
                        throw new InvalidOperationException("Root node cannot have prerequisites: " + node.id);
                    rootId = node.id;
                }
                else if (node.Requirements.Count == 0)
                {
                    throw new InvalidOperationException("Non-root node must declare at least one prerequisite: " + node.id);
                }

                _layouts.Add(node.id, new NodeLayout { Asset = node });
            }

            if (rootId == null)
                throw new InvalidOperationException("Civilization tree is missing a Root node.");
            RootId = rootId;

            foreach (var node in nodes)
            {
                foreach (string req in node.Requirements)
                {
                    if (!byId.ContainsKey(req))
                        throw new InvalidOperationException($"Missing prerequisite '{req}' on node '{node.id}'.");
                    _layouts[req].Children.Add(node.id);
                }
            }

            // Cycle detection & topological ordering
            var visiting = new HashSet<string>();
            var visited = new HashSet<string>();

            void Visit(string id)
            {
                if (visited.Contains(id)) return;
                if (!visiting.Add(id))
                    throw new InvalidOperationException("Cycle detected in civilization tree at node: " + id);

                var asset = byId[id];
                var layout = _layouts[id];
                int maxParentDepth = -1;
                foreach (string req in asset.Requirements)
                {
                    Visit(req);
                    var parentLayout = _layouts[req];
                    maxParentDepth = Math.Max(maxParentDepth, parentLayout.Depth);
                    foreach (string coreId in parentLayout.AncestorCores)
                        layout.AncestorCores.Add(coreId);
                    if (parentLayout.Asset.Kind == CivNodeKind.Core)
                        layout.AncestorCores.Add(req);
                }

                visiting.Remove(id);
                visited.Add(id);
                layout.Depth = asset.Kind == CivNodeKind.Root ? 0 : maxParentDepth + 1;
                _topologicalOrder.Add(asset);
            }

            foreach (var node in nodes) Visit(node.id);

            // Verify every node is reachable from RootId
            var reachable = new HashSet<string>();
            var queue = new Queue<string>();
            reachable.Add(RootId);
            queue.Enqueue(RootId);
            while (queue.Count > 0)
            {
                string current = queue.Dequeue();
                foreach (string child in _layouts[current].Children)
                {
                    if (reachable.Add(child)) queue.Enqueue(child);
                }
            }

            if (reachable.Count != nodes.Count)
                throw new InvalidOperationException("Civilization tree contains nodes unreachable from the unique root.");

            // Compute bottom-up layered DAG coordinates (x = lane across width, y grows upward from Root at bottom)
            int maxDepth = 0;
            int maxCol = 0;
            var occupied = new HashSet<long>();
            var assignedCol = new Dictionary<string, int>(_layouts.Count);

            foreach (var node in _topologicalOrder)
            {
                var layout = _layouts[node.id];
                int depth = layout.Depth;
                int col = Math.Max(0, node.VisualLane);
                while (occupied.Contains(((long)depth << 32) | (uint)col)) col++;
                occupied.Add(((long)depth << 32) | (uint)col);
                assignedCol[node.id] = col;

                if (depth > maxDepth) maxDepth = depth;
                if (col > maxCol) maxCol = col;
            }

            CanvasWidth = PaddingX * 2f + maxCol * HorizontalSpacing + 68f;
            CanvasHeight = PaddingY * 2f + maxDepth * VerticalSpacing + 64f;

            float baseBottomY = CanvasHeight - PaddingY - 26f;
            foreach (var node in _topologicalOrder)
            {
                var layout = _layouts[node.id];
                int col = assignedCol[node.id];
                float x = PaddingX + 34f + col * HorizontalSpacing;
                // Unity top-left anchored coordinates: smaller magnitude negative Y is higher on screen.
                float y = -(baseBottomY - layout.Depth * VerticalSpacing);
                layout.Position = new Vector2(x, y);
            }
        }

        /// <summary>
        /// Computes four-state visibility for every node given the currently completed node set.
        /// Rule: completing a Root or Core node reveals all downstream nodes up to and including
        /// the next Core node boundary (stopping traversal at that Core node). Any revealed node
        /// whose prerequisites are all completed transitions from Silhouette to Unlockable.
        /// </summary>
        public Dictionary<string, CivNodeVisibility> EvaluateVisibility(HashSet<string> completedNodes)
        {
            var result = new Dictionary<string, CivNodeVisibility>(_layouts.Count);
            foreach (var pair in _layouts)
                result[pair.Key] = CivNodeVisibility.Hidden;

            bool AreAncestorCoresCompleted(string nodeId)
            {
                foreach (string coreId in _layouts[nodeId].AncestorCores)
                {
                    if (!completedNodes.Contains(coreId)) return false;
                }
                return true;
            }

            var revealed = new HashSet<string>();
            var queue = new Queue<string>();

            // Seed BFS from every completed Root or Core node.
            foreach (var node in _topologicalOrder)
            {
                if (!completedNodes.Contains(node.id)) continue;
                revealed.Add(node.id);
                if (node.Kind == CivNodeKind.Root || node.Kind == CivNodeKind.Core)
                {
                    foreach (string childId in _layouts[node.id].Children)
                    {
                        if (AreAncestorCoresCompleted(childId) && revealed.Add(childId))
                            queue.Enqueue(childId);
                    }
                }
            }

            while (queue.Count > 0)
            {
                string currentId = queue.Dequeue();
                var currentAsset = _layouts[currentId].Asset;

                // Stop expanding past an uncompleted Core node (boundary node itself stays revealed as Silhouette/Unlockable).
                if (currentAsset.Kind == CivNodeKind.Core && !completedNodes.Contains(currentId))
                    continue;

                foreach (string childId in _layouts[currentId].Children)
                {
                    if (AreAncestorCoresCompleted(childId) && revealed.Add(childId))
                        queue.Enqueue(childId);
                }
            }

            foreach (var node in _topologicalOrder)
            {
                if (completedNodes.Contains(node.id))
                {
                    result[node.id] = CivNodeVisibility.Completed;
                    continue;
                }

                if (!revealed.Contains(node.id))
                {
                    result[node.id] = CivNodeVisibility.Hidden;
                    continue;
                }

                bool allMet = true;
                foreach (string req in node.Requirements)
                {
                    if (!completedNodes.Contains(req))
                    {
                        allMet = false;
                        break;
                    }
                }

                result[node.id] = allMet ? CivNodeVisibility.Unlockable : CivNodeVisibility.Silhouette;
            }

            return result;
        }
    }
}
