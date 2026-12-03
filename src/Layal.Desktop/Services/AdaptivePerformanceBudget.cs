using System;

namespace Layal.Services;

public enum PerformanceLoadLevel
{
    Normal = 0,
    Elevated = 1,
    Constrained = 2
}

public readonly record struct AdaptivePerformanceBudget(
    PerformanceLoadLevel LoadLevel,
    TimeSpan CameraPreviewInterval,
    TimeSpan CameraObservationInterval);

/// <summary>
/// Converts measurements of the Layal process into conservative preview/observation budgets.
/// No machine-wide process inventory, GPU identity, or user content is inspected.
/// </summary>
public static class AdaptivePerformancePolicy
{
    public static AdaptivePerformanceBudget Evaluate(PerformanceLoadLevel level) =>
        level switch
        {
            PerformanceLoadLevel.Normal => new(
                PerformanceLoadLevel.Normal,
                TimeSpan.FromMilliseconds(120),
                TimeSpan.FromSeconds(10)),
            PerformanceLoadLevel.Elevated => new(
                PerformanceLoadLevel.Elevated,
                TimeSpan.FromMilliseconds(200),
                TimeSpan.FromSeconds(15)),
            PerformanceLoadLevel.Constrained => new(
                PerformanceLoadLevel.Constrained,
                TimeSpan.FromMilliseconds(400),
                TimeSpan.FromSeconds(30)),
            _ => throw new ArgumentOutOfRangeException(nameof(level))
        };

    public static bool IsValidMeasurement(PerformanceMeasurement measurement)
    {
        ArgumentNullException.ThrowIfNull(measurement);
        return double.IsFinite(measurement.CpuPercent) &&
               measurement.CpuPercent >= 0 &&
               measurement.CpuPercent <= 100 &&
               measurement.PrivateBytes >= 0;
    }

    public static PerformanceLoadLevel Classify(PerformanceMeasurement measurement)
    {
        ArgumentNullException.ThrowIfNull(measurement);
        if (!IsValidMeasurement(measurement))
            return PerformanceLoadLevel.Constrained;

        if (measurement.CpuPercent >= 85 ||
            measurement.PrivateBytes >= 2L * 1024 * 1024 * 1024)
        {
            return PerformanceLoadLevel.Constrained;
        }

        if (measurement.CpuPercent >= 60 ||
            measurement.PrivateBytes >= 1024L * 1024 * 1024)
        {
            return PerformanceLoadLevel.Elevated;
        }

        return PerformanceLoadLevel.Normal;
    }
}

/// <summary>
/// Applies hysteresis so short CPU spikes do not constantly change camera cadence.
/// Two consecutive overload samples reduce work; three healthy samples restore it.
/// </summary>
public sealed class PerformanceBudgetController
{
    private const int SamplesToThrottle = 2;
    private const int SamplesToRecover = 3;
    private PerformanceLoadLevel _current = PerformanceLoadLevel.Normal;
    private int _consecutiveHigher;
    private int _consecutiveLower;

    public AdaptivePerformanceBudget Current => AdaptivePerformancePolicy.Evaluate(_current);

    public AdaptivePerformanceBudget Observe(PerformanceMeasurement measurement)
    {
        if (!AdaptivePerformancePolicy.IsValidMeasurement(measurement))
            return FailClosed();

        var observed = AdaptivePerformancePolicy.Classify(measurement);
        if (observed == _current)
        {
            _consecutiveHigher = 0;
            _consecutiveLower = 0;
            return Current;
        }

        if (observed > _current)
        {
            _consecutiveLower = 0;
            _consecutiveHigher++;
            if (_consecutiveHigher >= SamplesToThrottle)
            {
                _current = observed;
                _consecutiveHigher = 0;
            }
        }
        else
        {
            _consecutiveHigher = 0;
            _consecutiveLower++;
            if (_consecutiveLower >= SamplesToRecover)
            {
                _current = (PerformanceLoadLevel)Math.Max(
                    (int)PerformanceLoadLevel.Normal,
                    (int)_current - 1);
                _consecutiveLower = 0;
            }
        }

        return Current;
    }

    /// <summary>Immediately selects the conservative cadence after telemetry sampling fails.</summary>
    public AdaptivePerformanceBudget FailClosed()
    {
        _current = PerformanceLoadLevel.Constrained;
        _consecutiveHigher = 0;
        _consecutiveLower = 0;
        return Current;
    }

    public void Reset()
    {
        _current = PerformanceLoadLevel.Normal;
        _consecutiveHigher = 0;
        _consecutiveLower = 0;
    }
}
