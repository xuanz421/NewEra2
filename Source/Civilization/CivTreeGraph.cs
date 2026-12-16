using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewEra2.Civilization
{
    /// <summary>
    /// Validates unique-root DAG invariants, computes deterministic node layout coordinates,
    /// and resolves four-state visibility in a single linear topological pass over pre-indexed arrays
    /// (stopping downstream expansion at uncompleted Core node boundaries without BFS queues or hash churn).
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

        public const float HorizontalSpacing = 84f;
        public const float VerticalSpacing = 56f;
        public const float PaddingX = 48f;
        public const float PaddingY = 36f;

        private readonly Dictionary<string, NodeLayout> _layouts = new Dictionary<string, NodeLayout>(StringComparer.Ordinal);
        private readonly List<CivNodeAsset> _topologicalOrder = new List<CivNodeAsset>();

        // Pre-indexed topological arrays for O(V + E) zero-allocation visibility evaluation
        private readonly int[][] _parentIndices;
        private readonly int[][] _ancestorCoreIndices;
        private readonly bool[] _isCore;
        private readonly bool[] _isRootOrCore;
        private readonly bool[] _completedScratch;
        private readonly bool[] _canExpandScratch;

        public string RootId { get; }
        public IReadOnlyList<CivNodeAsset> TopologicalOrder => _topologicalOrder;
        public IReadOnlyDictionary<string, NodeLayout> Layouts => _layouts;
        public float CanvasWidth { get; }
        public float CanvasHeight { get; }

        public CivTreeGraph(IList<CivNodeAsset> nodes)
        {
            if (nodes == null || nodes.Count == 0)
                throw new InvalidOperationException("Civilization tree cannot be empty.");

            var byId = new Dictionary<string, CivNodeAsset>(nodes.Count, StringComparer.Ordinal);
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
            var visiting = new HashSet<string>(StringComparer.Ordinal);
            var visited = new HashSet<string>(StringComparer.Ordinal);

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
            var reachable = new HashSet<string>(StringComparer.Ordinal);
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

            // Build pre-indexed topological adjacency tables
            int count = _topologicalOrder.Count;
            var topoIndexById = new Dictionary<string, int>(count, StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
                topoIndexById[_topologicalOrder[i].id] = i;

            _parentIndices = new int[count][];
            _ancestorCoreIndices = new int[count][];
            _isCore = new bool[count];
            _isRootOrCore = new bool[count];
            _completedScratch = new bool[count];
            _canExpandScratch = new bool[count];

            for (int i = 0; i < count; i++)
            {
                var node = _topologicalOrder[i];
                var layout = _layouts[node.id];
                _isCore[i] = node.Kind == CivNodeKind.Core;
                _isRootOrCore[i] = node.Kind == CivNodeKind.Root || node.Kind == CivNodeKind.Core;

                int reqCount = node.Requirements.Count;
                var pIdx = reqCount > 0 ? new int[reqCount] : Array.Empty<int>();
                for (int r = 0; r < reqCount; r++)
                    pIdx[r] = topoIndexById[node.Requirements[r]];
                _parentIndices[i] = pIdx;

                int ancCount = layout.AncestorCores.Count;
                if (ancCount > 0)
                {
                    var aIdx = new int[ancCount];
                    int k = 0;
                    foreach (string coreId in layout.AncestorCores)
                        aIdx[k++] = topoIndexById[coreId];
                    _ancestorCoreIndices[i] = aIdx;
                }
                else
                {
                    _ancestorCoreIndices[i] = Array.Empty<int>();
                }
            }

            // Compute bottom-up layered DAG coordinates (x = lane across width, y grows upward from Root at bottom)
            int maxDepth = 0;
            int maxCol = 0;
            var occupied = new HashSet<long>();
            var assignedCol = new int[count];

            for (int i = 0; i < count; i++)
            {
                var node = _topologicalOrder[i];
                var layout = _layouts[node.id];
                int depth = layout.Depth;
                int desiredCol = Math.Max(0, node.VisualLane);
                int col = ResolveNearestFreeColumn(occupied, depth, desiredCol);
                occupied.Add(((long)depth << 32) | (uint)col);
                assignedCol[i] = col;

                if (depth > maxDepth) maxDepth = depth;
                if (col > maxCol) maxCol = col;
            }

            CanvasWidth = PaddingX * 2f + maxCol * HorizontalSpacing + 68f;
            CanvasHeight = PaddingY * 2f + maxDepth * VerticalSpacing + 64f;

            float baseBottomY = CanvasHeight - PaddingY - 26f;
            for (int i = 0; i < count; i++)
            {
                var node = _topologicalOrder[i];
                var layout = _layouts[node.id];
                float x = PaddingX + 34f + assignedCol[i] * HorizontalSpacing;
                float y = -(baseBottomY - layout.Depth * VerticalSpacing);
                layout.Position = new Vector2(x, y);
            }
        }

        /// <summary>
        /// Computes four-state visibility for every node given the currently completed node set.
        /// </summary>
        public Dictionary<string, CivNodeVisibility> EvaluateVisibility(
            HashSet<string> completedNodes,
            Func<CivNodeAsset, bool> externalGate = null)
        {
            var result = new Dictionary<string, CivNodeVisibility>(_topologicalOrder.Count, StringComparer.Ordinal);
            EvaluateVisibilityInto(completedNodes, result, externalGate);
            return result;
        }

        /// <summary>
        /// Single-pass O(V + E) topological visibility evaluator that reuses caller's dictionary without allocating.
        /// </summary>
        public void EvaluateVisibilityInto(
            HashSet<string> completedNodes,
            Dictionary<string, CivNodeVisibility> target,
            Func<CivNodeAsset, bool> externalGate = null)
        {
            if (target == null) return;
            target.Clear();

            int count = _topologicalOrder.Count;
            for (int i = 0; i < count; i++)
            {
                var node = _topologicalOrder[i];
                bool isCompleted = completedNodes != null && completedNodes.Contains(node.id);
                _completedScratch[i] = isCompleted;

                if (isCompleted)
                {
                    // Completed Root/Core seeds downstream visibility; completed Ordinary passes along upstream expansion
                    bool expandedFromParent = false;
                    if (!_isRootOrCore[i])
                    {
                        var parents = _parentIndices[i];
                        for (int p = 0; p < parents.Length; p++)
                        {
                            if (_canExpandScratch[parents[p]])
                            {
                                expandedFromParent = true;
                                break;
                            }
                        }
                    }

                    bool ancMet = true;
                    var ancCores = _ancestorCoreIndices[i];
                    for (int a = 0; a < ancCores.Length; a++)
                    {
                        if (!_completedScratch[ancCores[a]])
                        {
                            ancMet = false;
                            break;
                        }
                    }

                    _canExpandScratch[i] = _isRootOrCore[i] || (expandedFromParent && ancMet);
                    target[node.id] = CivNodeVisibility.Completed;
                    continue;
                }

                // Uncompleted node: revealed iff all AncestorCores are completed AND at least one parent can expand
                bool allAncCoresDone = true;
                var cores = _ancestorCoreIndices[i];
                for (int a = 0; a < cores.Length; a++)
                {
                    if (!_completedScratch[cores[a]])
                    {
                        allAncCoresDone = false;
                        break;
                    }
                }

                bool anyParentExpands = false;
                if (allAncCoresDone)
                {
                    var parents = _parentIndices[i];
                    for (int p = 0; p < parents.Length; p++)
                    {
                        if (_canExpandScratch[parents[p]])
                        {
                            anyParentExpands = true;
                            break;
                        }
                    }
                }

                if (!anyParentExpands)
                {
                    _canExpandScratch[i] = false;
                    target[node.id] = CivNodeVisibility.Hidden;
                    continue;
                }

                // Stop expanding past an uncompleted Core boundary node; non-Core revealed nodes continue expanding
                _canExpandScratch[i] = !_isCore[i];

                bool allPrereqsDone = true;
                var reqs = _parentIndices[i];
                for (int r = 0; r < reqs.Length; r++)
                {
                    if (!_completedScratch[reqs[r]])
                    {
                        allPrereqsDone = false;
                        break;
                    }
                }

                if (allPrereqsDone && externalGate != null && !externalGate(node))
                    allPrereqsDone = false;

                target[node.id] = allPrereqsDone ? CivNodeVisibility.Unlockable : CivNodeVisibility.Silhouette;
            }
        }

        private static int ResolveNearestFreeColumn(HashSet<long> occupied, int depth, int desiredCol)
        {
            if (!occupied.Contains(((long)depth << 32) | (uint)desiredCol))
                return desiredCol;

            for (int delta = 1; delta <= 64; delta++)
            {
                int right = desiredCol + delta;
                if (!occupied.Contains(((long)depth << 32) | (uint)right))
                    return right;

                int left = desiredCol - delta;
                if (left >= 0 && !occupied.Contains(((long)depth << 32) | (uint)left))
                    return left;
            }
            return desiredCol;
        }
    }
}
