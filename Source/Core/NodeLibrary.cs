using System;
using System.Collections.Generic;
using System.Linq;

namespace NewEra2.Core
{
    public enum NodeSystemKind { Civilization, Development, Management, Technology }

    public sealed class NodeDefinition
    {
        public string Id { get; }
        public NodeSystemKind System { get; }
        public object Asset { get; }
        public IReadOnlyList<string> RequirementIds { get; }
        public IReadOnlyList<NodeDefinition> Requirements { get; internal set; }
        public IReadOnlyList<NodeDefinition> Dependents { get; internal set; }

        internal NodeDefinition(string id, NodeSystemKind system, object asset, IEnumerable<string> requirements)
        {
            Id = id;
            System = system;
            Asset = asset;
            RequirementIds = Array.AsReadOnly(requirements.ToArray());
        }
    }

    public sealed class NodeLibrary
    {
        private readonly Dictionary<string, NodeDefinition> _nodes = new Dictionary<string, NodeDefinition>(StringComparer.Ordinal);
        public bool IsLinked { get; private set; }
        public int Count => _nodes.Count;

        public NodeDefinition Get(string id) => id != null && _nodes.TryGetValue(id, out var node) ? node : null;

        public void Add(string id, NodeSystemKind system, object asset, IEnumerable<string> requirements)
        {
            if (IsLinked) throw new InvalidOperationException("The node library is already linked.");
            if (string.IsNullOrWhiteSpace(id) || _nodes.ContainsKey(id))
                throw new InvalidOperationException($"Invalid or duplicate node ID '{id}'.");
            _nodes.Add(id, new NodeDefinition(id, system, asset, requirements));
        }

        public void LinkAssets()
        {
            var reverse = _nodes.Values.ToDictionary(node => node, _ => new List<NodeDefinition>());
            foreach (var node in _nodes.Values)
            {
                var requirements = new List<NodeDefinition>();
                foreach (string id in node.RequirementIds)
                {
                    var required = Get(id);
                    if (required == null || !CanRequire(node.System, required.System) || requirements.Contains(required))
                        throw new InvalidOperationException($"Invalid prerequisite '{id}' on '{node.Id}'.");
                    requirements.Add(required);
                    reverse[required].Add(node);
                }
                node.Requirements = requirements.AsReadOnly();
            }
            var active = new HashSet<NodeDefinition>();
            var visited = new HashSet<NodeDefinition>();
            foreach (var node in _nodes.Values)
            {
                Visit(node, active, visited);
                node.Dependents = reverse[node].AsReadOnly();
            }
            IsLinked = true;
        }

        private static bool CanRequire(NodeSystemKind node, NodeSystemKind required) => node == required || node switch
        {
            NodeSystemKind.Development => required == NodeSystemKind.Civilization,
            NodeSystemKind.Management => required == NodeSystemKind.Civilization || required == NodeSystemKind.Development,
            NodeSystemKind.Technology => required == NodeSystemKind.Civilization || required == NodeSystemKind.Development,
            _ => false
        };

        private static void Visit(NodeDefinition node, HashSet<NodeDefinition> active, HashSet<NodeDefinition> visited)
        {
            if (visited.Contains(node)) return;
            if (!active.Add(node)) throw new InvalidOperationException($"Node prerequisite cycle at '{node.Id}'.");
            foreach (var required in node.Requirements) Visit(required, active, visited);
            active.Remove(node);
            visited.Add(node);
        }
    }
}
