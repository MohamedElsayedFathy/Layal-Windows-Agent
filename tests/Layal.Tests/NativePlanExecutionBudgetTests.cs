using System;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class NativePlanExecutionBudgetTests
{
    [TestMethod]
    public void AllowsOnlyTheConfiguredAggregateToolInvocationCount()
    {
        var budget = new NativePlanExecutionBudget();
        for (var index = 0; index < NativePlanExecutionBudget.MaximumToolInvocations; index++)
            budget.BeginToolInvocation();

        Assert.AreEqual(NativePlanExecutionBudget.MaximumToolInvocations, budget.ToolInvocationCount);
        Assert.ThrowsExactly<TimeoutException>(() => budget.BeginToolInvocation());
        Assert.AreEqual(NativePlanExecutionBudget.MaximumToolInvocations, budget.ToolInvocationCount);
    }

    [TestMethod]
    public void AllowsOnlyTheInitialPlanAndOneRecoveryPlannerCall()
    {
        var budget = new NativePlanExecutionBudget();
        for (var index = 0; index < NativePlanExecutionBudget.MaximumPlannerCalls; index++)
            budget.BeginPlannerCall();

        Assert.AreEqual(NativePlanExecutionBudget.MaximumPlannerCalls, budget.PlannerCallCount);
        Assert.ThrowsExactly<TimeoutException>(() => budget.BeginPlannerCall());
        Assert.AreEqual(NativePlanExecutionBudget.MaximumPlannerCalls, budget.PlannerCallCount);
    }

    [TestMethod]
    public void AllowsOnlyOnePlanRevision()
    {
        var budget = new NativePlanExecutionBudget();
        budget.RecordPlanRevision();

        Assert.AreEqual(1, budget.PlanRevisionCount);
        Assert.ThrowsExactly<InvalidOperationException>(() => budget.RecordPlanRevision());
        Assert.AreEqual(1, budget.PlanRevisionCount);
    }

    [TestMethod]
    public void RejectsElapsedTimeBeyondTaskBudgetBeforeAnotherToolCanStart()
    {
        Assert.ThrowsExactly<TimeoutException>(() =>
            NativePlanExecutionBudget.EnsureElapsedWithinLimit(
                NativePlanExecutionBudget.MaximumTaskDuration + TimeSpan.FromMilliseconds(1),
                NativePlanExecutionBudget.MaximumTaskDuration));
        NativePlanExecutionBudget.EnsureElapsedWithinLimit(
            NativePlanExecutionBudget.MaximumTaskDuration,
            NativePlanExecutionBudget.MaximumTaskDuration);
    }

    [TestMethod]
    public void RejectsInvalidTimeBudgetInputs()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            NativePlanExecutionBudget.EnsureElapsedWithinLimit(TimeSpan.FromSeconds(-1), TimeSpan.FromMinutes(1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            NativePlanExecutionBudget.EnsureElapsedWithinLimit(TimeSpan.Zero, TimeSpan.Zero));
    }
}
