using System;
using System.Diagnostics;
using System.Threading;

namespace Layal.Services;

/// <summary>
/// Caps aggregate tool invocations and wall-clock time across the original plan and its
/// single permitted read-only recovery plan. It does not change per-tool approval or verification.
/// </summary>
public sealed class NativePlanExecutionBudget
{
    public const int MaximumPlanRevisions = 1;
    public const int MaximumPlannerCalls = MaximumPlanRevisions + 1;
    public const int MaximumToolInvocations =
        NativePlanDependencyGraph.MaximumNodes * (MaximumPlanRevisions + 1) * 2;
    public static readonly TimeSpan MaximumTaskDuration = TimeSpan.FromMinutes(15);

    private readonly long _startedTimestamp = Stopwatch.GetTimestamp();
    private readonly TimeSpan _maximumTaskDuration;
    private int _toolInvocations;
    private int _planRevisions;
    private int _plannerCalls;

    public NativePlanExecutionBudget(TimeSpan? maximumTaskDuration = null)
    {
        _maximumTaskDuration = maximumTaskDuration ?? MaximumTaskDuration;
        if (_maximumTaskDuration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(maximumTaskDuration));
    }

    public TimeSpan TaskDurationLimit => _maximumTaskDuration;

    /// <summary>
    /// Creates a linked cancellation token that propagates both caller cancellation and
    /// the aggregate task deadline to every planner and tool invocation.
    /// </summary>
    public CancellationTokenSource CreateCancellationSource(CancellationToken callerToken)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(callerToken);
        source.CancelAfter(_maximumTaskDuration);
        return source;
    }

    public int ToolInvocationCount => _toolInvocations;
    public int PlanRevisionCount => _planRevisions;
    public int PlannerCallCount => _plannerCalls;

    public void EnsureWithinTimeBudget()
    {
        EnsureElapsedWithinLimit(Stopwatch.GetElapsedTime(_startedTimestamp), _maximumTaskDuration);
    }

    public void BeginToolInvocation()
    {
        EnsureWithinTimeBudget();
        if (_toolInvocations >= MaximumToolInvocations)
            throw new TimeoutException(
                $"The native task reached its aggregate limit of {MaximumToolInvocations} tool invocations. No further action was started.");
        _toolInvocations++;
    }

    public void BeginPlannerCall()
    {
        EnsureWithinTimeBudget();
        if (_plannerCalls >= MaximumPlannerCalls)
            throw new TimeoutException(
                $"The native task reached its aggregate limit of {MaximumPlannerCalls} local planner calls.");
        _plannerCalls++;
    }

    public void RecordPlanRevision()
    {
        if (_planRevisions >= MaximumPlanRevisions)
            throw new InvalidOperationException(
                $"The native task allows at most {MaximumPlanRevisions} bounded plan revision.");
        _planRevisions++;
        EnsureWithinTimeBudget();
    }

    public static void EnsureElapsedWithinLimit(TimeSpan elapsed, TimeSpan maximum)
    {
        if (elapsed < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(elapsed));
        if (maximum <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(maximum));
        if (elapsed > maximum)
            throw new TimeoutException(
                $"The native task exceeded its aggregate time budget of {maximum.TotalMinutes:0} minute(s). No further action was started.");
    }
}
