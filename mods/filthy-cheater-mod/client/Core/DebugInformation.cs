using System.Diagnostics;

namespace FilthyCheater.Core;

/// <summary>Milliseconds of one part of the mod, the last <see cref="SizeArray"/> calls.</summary>
public sealed class DebugInformation
{
    public const int SizeArray = 512;
    readonly float[] _ticks = new float[SizeArray];

    /// <summary>Everything the debug window lists.</summary>
    internal static List<DebugInformation> All { get; } = [];

    /// <param name="main">On the window's first page; false: the second.</param>
    public DebugInformation(string name, string description = "", bool main = true)
    {
        (Name, Description, Main) = (name, description, main);
        All.Add(this);
    }

    public string Name { get; }
    public string Description { get; }
    public bool Main { get; }

    /// <summary>How many calls were measured, <see cref="SizeArray"/> at most.</summary>
    public int Count { get; private set; }

    public int Index { get; private set; }

    /// <summary>The last call.</summary>
    public double Tick { get; private set; }

    /// <summary>Since the start.</summary>
    public double Total { get; private set; }

    /// <summary>The highest average of a full window of calls.</summary>
    public float TotalMaxAverage { get; private set; }

    public ReadOnlySpan<float> Ticks => _ticks.AsSpan(0, Count);

    public (float Sum, float Min, float Max) Stats()
    {
        if (Count == 0) return default;
        float sum = 0f, min = float.MaxValue, max = 0f;
        foreach (float t in Ticks)
        {
            sum += t;
            min = MathF.Min(min, t);
            max = MathF.Max(max, t);
        }
        return (sum, min, max);
    }

    public float Average => Count == 0 ? 0f : Stats().Sum / Count;

    public void Add(long start) => Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);

    public void Add(double milliseconds)
    {
        Tick = milliseconds;
        Total += Tick;
        _ticks[Index] = (float)Tick;
        Count = Math.Max(Count, Index + 1);
        if (++Index < SizeArray) return;
        Index = 0;
        TotalMaxAverage = MathF.Max(TotalMaxAverage, Average);
    }

    public void TickAction(Action action)
    {
        long start = Stopwatch.GetTimestamp();
        action();
        Add(start);
    }

    internal void Remove() => All.Remove(this);
}
