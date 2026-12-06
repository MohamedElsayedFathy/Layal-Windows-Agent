using System;
using System.Collections.Generic;
using System.Linq;

namespace Layal.Services;

/// <summary>
/// One bounded plan node. Dependencies are explicit node identifiers, not tool names
/// or raw execution arguments.
/// </summary>
public sealed record NativePlanDependencyNode<T>(
    string Id,
    T Value,
    IReadOnlyList<string> DependsOn);

/// <summary>
/// Validates and deterministically orders a small dependency graph before execution.
/// This type does not grant permissions, execute tools, or decide whether a node is trusted.
/// </summary>
public static class NativePlanDependencyGraph
{
    public const int MaximumNodes = 12;
    private const int MaximumIdLength = 64;

    public static IReadOnlyList<NativePlanDependencyNode<T>> Order<T>(
        IReadOnlyList<NativePlanDependencyNode<T>> nodes,
        int maximumNodes = MaximumNodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if (maximumNodes is < 1 or > MaximumNodes)
            throw new ArgumentOutOfRangeException(nameof(maximumNodes));
        if (nodes.Count > maximumNodes)
            throw new InvalidOperationException($"A plan may contain at most {maximumNodes} dependency nodes.");

        var indexes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < nodes.Count; index++)
        {
            var node = nodes[index];
            if (node is null)
                throw new InvalidOperationException("A plan cannot contain a null node.");
            if (string.IsNullOrWhiteSpace(node.Id) ||
                node.Id.Length > MaximumIdLength ||
                node.Id.Any(char.IsControl))
                throw new InvalidOperationException($"Plan node {index} has an invalid identifier.");
            if (node.DependsOn is null)
                throw new InvalidOperationException($"Plan node '{node.Id}' has a null dependency list.");
            if (!indexes.TryAdd(node.Id, index))
                throw new InvalidOperationException($"Plan node identifier '{node.Id}' is duplicated.");
        }

        var remainingDependencies = new int[nodes.Count];
        var dependents = Enumerable.Range(0, nodes.Count)
            .Select(_ => new List<int>())
            .ToArray();

        for (var index = 0; index < nodes.Count; index++)
        {
            var node = nodes[index];
            var seenDependencies = new HashSet<string>(StringComparer.Ordinal);
            foreach (var dependency in node.DependsOn)
            {
                if (string.IsNullOrWhiteSpace(dependency) ||
                    !seenDependencies.Add(dependency))
                    throw new InvalidOperationException($"Plan node '{node.Id}' contains an empty or duplicate dependency.");
                if (string.Equals(node.Id, dependency, StringComparison.Ordinal))
                    throw new InvalidOperationException($"Plan node '{node.Id}' cannot depend on itself.");
                if (!indexes.TryGetValue(dependency, out var dependencyIndex))
                    throw new InvalidOperationException(
                        $"Plan node '{node.Id}' depends on missing node '{dependency}'.");

                remainingDependencies[index]++;
                dependents[dependencyIndex].Add(index);
            }
        }

        // The sorted set preserves source order among nodes that are ready at the same time.
        var ready = new SortedSet<int>(
            Enumerable.Range(0, nodes.Count).Where(index => remainingDependencies[index] == 0));
        var ordered = new List<NativePlanDependencyNode<T>>(nodes.Count);

        while (ready.Count > 0)
        {
            var index = ready.Min;
            ready.Remove(index);
            ordered.Add(nodes[index]);

            foreach (var dependentIndex in dependents[index])
            {
                remainingDependencies[dependentIndex]--;
                if (remainingDependencies[dependentIndex] == 0)
                    ready.Add(dependentIndex);
            }
        }

        if (ordered.Count != nodes.Count)
            throw new InvalidOperationException("The plan dependency graph contains a cycle.");

        return ordered;
    }
}
