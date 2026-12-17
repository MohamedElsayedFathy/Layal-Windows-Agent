using System;
using System.Threading;
using System.Threading.Tasks;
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
    public async Task AggregateDeadlineCancelsActivePlannerOrToolToken()
    {
        var budget = new NativePlanExecutionBudget(TimeSpan.FromMilliseconds(40));
        using var deadline = budget.CreateCancellationSource(CancellationToken.None);

        var cancelled = false;
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, deadline.Token);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }

        Assert.IsTrue(cancelled, "The deadline token must cancel an in-flight cooperative operation.");
        Assert.IsTrue(deadline.IsCancellationRequested);
    }

    [TestMethod]
    public void CallerCancellationIsLinkedIntoTheTaskDeadlineToken()
    {
        var budget = new NativePlanExecutionBudget(TimeSpan.FromMinutes(1));
        using var caller = new CancellationTokenSource();
        using var deadline = budget.CreateCancellationSource(caller.Token);

        caller.Cancel();

        Assert.IsTrue(deadline.IsCancellationRequested);
        Assert.IsTrue(caller.IsCancellationRequested);
    }

    [TestMethod]
    public void RejectsNonPositiveInjectedTaskDuration()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            new NativePlanExecutionBudget(TimeSpan.Zero));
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
