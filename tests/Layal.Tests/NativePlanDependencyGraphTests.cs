using System;
using System.Linq;
using System.Collections.Generic;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class NativePlanDependencyGraphTests
{
    [TestMethod]
    public void OrdersNodesByDependenciesAndPreservesStableOrderForReadyNodes()
    {
        var nodes = new[]
        {
            new NativePlanDependencyNode<string>("publish", "publish", new[] { "build", "test" }),
            new NativePlanDependencyNode<string>("build", "build", Array.Empty<string>()),
            new NativePlanDependencyNode<string>("test", "test", new[] { "build" }),
        };

        var ordered = NativePlanDependencyGraph.Order(nodes);

        CollectionAssert.AreEqual(new[] { "build", "test", "publish" },
            ordered.Select(node => node.Id).ToArray());
    }

    [TestMethod]
    public void PreservesOriginalOrderForIndependentNodes()
    {
        var nodes = new[]
        {
            new NativePlanDependencyNode<int>("first", 1, Array.Empty<string>()),
            new NativePlanDependencyNode<int>("second", 2, Array.Empty<string>()),
            new NativePlanDependencyNode<int>("third", 3, Array.Empty<string>()),
        };

        var ordered = NativePlanDependencyGraph.Order(nodes);

        CollectionAssert.AreEqual(new[] { "first", "second", "third" },
            ordered.Select(node => node.Id).ToArray());
    }

    [TestMethod]
    public void RejectsDuplicateIdentifiersAndDependencies()
    {
        var duplicateIds = new[]
        {
            new NativePlanDependencyNode<string>("same", "a", Array.Empty<string>()),
            new NativePlanDependencyNode<string>("same", "b", Array.Empty<string>()),
        };
        Assert.ThrowsExactly<InvalidOperationException>(() => NativePlanDependencyGraph.Order(duplicateIds));

        var duplicateDependencies = new[]
        {
            new NativePlanDependencyNode<string>("a", "a", Array.Empty<string>()),
            new NativePlanDependencyNode<string>("b", "b", new[] { "a", "a" }),
        };
        Assert.ThrowsExactly<InvalidOperationException>(() => NativePlanDependencyGraph.Order(duplicateDependencies));
    }

    [TestMethod]
    public void RejectsMissingSelfAndCyclicDependencies()
    {
        var missing = new[]
        {
            new NativePlanDependencyNode<string>("a", "a", new[] { "absent" }),
        };
        Assert.ThrowsExactly<InvalidOperationException>(() => NativePlanDependencyGraph.Order(missing));

        var self = new[]
        {
            new NativePlanDependencyNode<string>("a", "a", new[] { "a" }),
        };
        Assert.ThrowsExactly<InvalidOperationException>(() => NativePlanDependencyGraph.Order(self));

        var cycle = new[]
        {
            new NativePlanDependencyNode<string>("a", "a", new[] { "b" }),
            new NativePlanDependencyNode<string>("b", "b", new[] { "a" }),
        };
        Assert.ThrowsExactly<InvalidOperationException>(() => NativePlanDependencyGraph.Order(cycle));
    }

    [TestMethod]
    public void RejectsPlansThatExceedConfiguredBounds()
    {
        var nodes = new[]
        {
            new NativePlanDependencyNode<string>("a", "a", Array.Empty<string>()),
            new NativePlanDependencyNode<string>("b", "b", Array.Empty<string>()),
        };

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            NativePlanDependencyGraph.Order(nodes, maximumNodes: 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            NativePlanDependencyGraph.Order(nodes, maximumNodes: NativePlanDependencyGraph.MaximumNodes + 1));
    }

    [TestMethod]
    public void RejectsInvalidNodeIdentifiers()
    {
        var nodes = new[]
        {
            new NativePlanDependencyNode<string>("", "empty", Array.Empty<string>()),
        };
        Assert.ThrowsExactly<InvalidOperationException>(() => NativePlanDependencyGraph.Order(nodes));
    }
}
