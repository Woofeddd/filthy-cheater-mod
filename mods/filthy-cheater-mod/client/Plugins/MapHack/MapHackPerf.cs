using System.Diagnostics;
using System.Text.Json;

namespace FilthyCheater.Client;

internal enum MapHackPerfStage
{
    UiDetect = 0,
    TerrainParse,
    TerrainSlice,
    TerrainBackground,
    Mobs,
    Targets,
    Loot,
    Icons,
    PathDispatch,
    PathTask,
    Draw,
    SnapshotIngest,
    DoorHints,
    UiTreeScan,
    MinimapIcons,
    // Below: finer-grained sub-steps (they may be nested inside the coarse stages above; do not add them up as one frame).
    DrawReveal,
    DrawIcons,
    DrawTraceLines,
    DrawTargets,
    DrawMobs,
    DrawPacks,
    DrawLoot,
    IconDisplayName,
    IconEntityLookup,
    IconChestQuery,
    IconChestName,
    Count,
}

/// <summary>
/// Non-overlapping sections that cover the top-level MapHack render callback, from after BeginFrame to return.
/// "Unaccounted" in the report is total render time minus the sum of these section samples. Early returns can leave
/// part of their last section in "unaccounted", and any future code added outside a Span/EndRender pair also lands there.
/// </summary>
internal enum MapHackPerfSpan
{
    Settings = 0,
    UiDetect,
    WorldRead,
    TerrainPump,
    Lifecycle,
    TargetLiveness,
    SchedulingAndTasks,
    Draw,
    Count,
}

/// <summary>
/// Always-on, allocation-free timing and frame-pacing telemetry for MapHack. It is read from the
/// "maphack_perf" control action (reset / report) for before/after measurements. Records the interval
/// between renderer callbacks (frame time) plus per-stage stopwatch samples and LECE draw-call counts.
/// </summary>
internal static class MapHackPerf
{
    private const int FrameCapacity = 16384;
    private const int StageCapacity = 8192;
    private const int StageCount = (int)MapHackPerfStage.Count;
    private const int SpanCount = (int)MapHackPerfSpan.Count;
    private const int SlowFrameCapacity = 16;
    private static readonly Lock Gate = new();

    private sealed class StageData
    {
        public readonly double[] Samples = new double[StageCapacity];
        public int Pos;
        public long Count;
        public double TotalMs;
        public double MaxMs;

        public void Add(double ms)
        {
            Samples[Pos] = ms;
            Pos = (Pos + 1) % StageCapacity;
            Count++;
            TotalMs += ms;
            if (ms > MaxMs) MaxMs = ms;
        }

        public void Reset()
        {
            Pos = 0;
            Count = 0;
            TotalMs = 0;
            MaxMs = 0;
        }
    }

    private static readonly StageData[] StageStats = CreateStageStats(StageCount);
    private static readonly StageData[] SpanStats = CreateStageStats(SpanCount);
    private static readonly StageData RenderStats = new();
    private static readonly double[] FrameMs = new double[FrameCapacity];
    private static readonly int[] LinesPerFrame = new int[FrameCapacity];
    private static readonly int[] ShapesPerFrame = new int[FrameCapacity];
    private static readonly int[] TextsPerFrame = new int[FrameCapacity];
    private static int _pos;
    private static long _frameSamples;
    private static double _frameSumMs;
    private static double _frameMaxMs;
    private static long _lastFrameTs;
    private static bool _haveLastTs;
    private static long _windowStartTs;
    private static int _frameLines;
    private static int _frameShapes;
    private static int _frameTexts;
    private static int _frameHeavy;
    private static long _framesWithHeavy;
    private static int _maxHeavyPerFrame;
    private static long _mobReuseHits;
    private static long _heightCacheHits;
    private static long _pathJobsCancelled;
    private static long _doorHintChanges;
    private static long _terrainResets;
    private static long _movingFrames;
    private static long _mobSnapshotOnlyHits;
    private static long _minimapIconCacheHits;
    private static long _adaptiveEscalations;
    // Per-frame section accumulation; guarded by Gate. Cleared at the start of each new frame.
    private static readonly double[] FrameSpanMs = new double[SpanCount];
    private static double _lastRenderMs;
    private static double _lastUnaccountedMs;
    private static double _maxUnaccountedMs;
    // Fixed-size top-N slowest complete render callbacks. Times are milliseconds relative to the report window.
    private static readonly double[] SlowAtMs = new double[SlowFrameCapacity];
    private static readonly double[] SlowRenderMs = new double[SlowFrameCapacity];
    private static readonly double[] SlowUnaccountedMs = new double[SlowFrameCapacity];
    private static readonly int[] SlowLines = new int[SlowFrameCapacity];
    private static readonly int[] SlowShapes = new int[SlowFrameCapacity];
    private static readonly int[] SlowTexts = new int[SlowFrameCapacity];
    private static readonly int[] SlowHeavy = new int[SlowFrameCapacity];
    private static readonly double[,] SlowSpanMs = new double[SlowFrameCapacity, SpanCount];
    private static int _slowFrameCount;

    private static StageData[] CreateStageStats(int count)
    {
        var stats = new StageData[count];
        for (int i = 0; i < stats.Length; i++) stats[i] = new StageData();
        return stats;
    }

    /// <summary>Called once at the top of every renderer callback, even when MapHack is off or hidden.</summary>
    public static void BeginFrame()
    {
        long now = Stopwatch.GetTimestamp();
        int heavy = Interlocked.Exchange(ref _frameHeavy, 0);
        lock (Gate)
        {
            if (heavy > 0) _framesWithHeavy++;
            if (heavy > _maxHeavyPerFrame) _maxHeavyPerFrame = heavy;
            if (_haveLastTs)
            {
                double ms = (now - _lastFrameTs) * 1000.0 / Stopwatch.Frequency;
                if (ms >= 0 && ms < 60000)
                {
                    FrameMs[_pos] = ms;
                    LinesPerFrame[_pos] = Volatile.Read(ref _frameLines);
                    ShapesPerFrame[_pos] = Volatile.Read(ref _frameShapes);
                    TextsPerFrame[_pos] = Volatile.Read(ref _frameTexts);
                    _pos = (_pos + 1) % FrameCapacity;
                    _frameSamples++;
                    _frameSumMs += ms;
                    if (ms > _frameMaxMs) _frameMaxMs = ms;
                }
            }
            _lastFrameTs = now;
            _haveLastTs = true;
            if (_windowStartTs == 0) _windowStartTs = now;
            Array.Clear(FrameSpanMs, 0, FrameSpanMs.Length);
        }
        Interlocked.Exchange(ref _frameLines, 0);
        Interlocked.Exchange(ref _frameShapes, 0);
        Interlocked.Exchange(ref _frameTexts, 0);
    }

    public static void Record(MapHackPerfStage stage, long startTimestamp) =>
        RecordMs(stage, Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds);

    public static void RecordMs(MapHackPerfStage stage, double ms)
    {
        if (double.IsNaN(ms) || ms < 0) return;
        lock (Gate) StageStats[(int)stage].Add(ms);
    }

    /// <summary>
    /// Closes one non-overlapping top-level section at now and returns a timestamp for the next section.
    /// Cheap enough to call on every frame: one clock read plus one locked add.
    /// </summary>
    public static long Span(MapHackPerfSpan span, long startTimestamp)
    {
        long now = Stopwatch.GetTimestamp();
        RecordSpanMs(span, Stopwatch.GetElapsedTime(startTimestamp, now).TotalMilliseconds);
        return now;
    }

    /// <summary>Records a section from an existing start timestamp without changing the caller's clock cursor.</summary>
    public static void RecordSpanFrom(MapHackPerfSpan span, long startTimestamp) =>
        RecordSpanMs(span, Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds);

    private static void RecordSpanMs(MapHackPerfSpan span, double ms)
    {
        if (double.IsNaN(ms) || ms < 0) return;
        int i = (int)span;
        if ((uint)i >= SpanCount) return;
        lock (Gate)
        {
            SpanStats[i].Add(ms);
            FrameSpanMs[i] += ms;
        }
    }

    /// <summary>
    /// Paired with a timestamp taken right after BeginFrame, called from a finally around the whole render callback.
    /// Records actual whole-callback time (including early returns and all untimed glue) and feeds the slow-frame list.
    /// </summary>
    public static void EndRender(long startTimestamp)
    {
        long now = Stopwatch.GetTimestamp();
        double totalMs = Stopwatch.GetElapsedTime(startTimestamp, now).TotalMilliseconds;
        if (double.IsNaN(totalMs) || totalMs < 0 || totalMs >= 60000) return;
        int lines = Volatile.Read(ref _frameLines);
        int shapes = Volatile.Read(ref _frameShapes);
        int texts = Volatile.Read(ref _frameTexts);
        int heavy = Volatile.Read(ref _frameHeavy);
        lock (Gate)
        {
            RenderStats.Add(totalMs);
            double attributed = 0;
            for (int i = 0; i < SpanCount; i++) attributed += FrameSpanMs[i];
            double unaccounted = Math.Max(0, totalMs - attributed);
            _lastRenderMs = totalMs;
            _lastUnaccountedMs = unaccounted;
            if (unaccounted > _maxUnaccountedMs) _maxUnaccountedMs = unaccounted;

            int slot = -1;
            if (_slowFrameCount < SlowFrameCapacity) slot = _slowFrameCount++;
            else
            {
                int minAt = 0;
                for (int i = 1; i < _slowFrameCount; i++)
                    if (SlowRenderMs[i] < SlowRenderMs[minAt]) minAt = i;
                if (totalMs > SlowRenderMs[minAt]) slot = minAt;
            }
            if (slot >= 0)
            {
                SlowAtMs[slot] = _windowStartTs == 0 ? 0 : Stopwatch.GetElapsedTime(_windowStartTs, now).TotalMilliseconds;
                SlowRenderMs[slot] = totalMs;
                SlowUnaccountedMs[slot] = unaccounted;
                SlowLines[slot] = lines;
                SlowShapes[slot] = shapes;
                SlowTexts[slot] = texts;
                SlowHeavy[slot] = heavy;
                for (int i = 0; i < SpanCount; i++) SlowSpanMs[slot, i] = FrameSpanMs[i];
            }
        }
    }

    /// <summary>Whole MapHack render-callback time of the most recently completed frame (for maphack_status).</summary>
    public static double LastRenderMs => Volatile.Read(ref _lastRenderMs);

    /// <summary>Time in the last frame not attributed to a top-level Span.</summary>
    public static double LastUnaccountedMs => Volatile.Read(ref _lastUnaccountedMs);

    public static void AddLines(int count)
    {
        if (count > 0) Interlocked.Add(ref _frameLines, count);
    }

    public static void AddShapes(int count)
    {
        if (count > 0) Interlocked.Add(ref _frameShapes, count);
    }

    public static void AddTexts(int count)
    {
        if (count > 0) Interlocked.Add(ref _frameTexts, count);
    }

    /// <summary>Called once for a scheduled heavy task (mobs / targets / loot / path dispatch / terrain fetch).</summary>
    public static void MarkHeavyTask() => Interlocked.Increment(ref _frameHeavy);

    public static void CountMobReuseHit() => Interlocked.Increment(ref _mobReuseHits);

    public static void CountHeightCacheHit() => Interlocked.Increment(ref _heightCacheHits);

    public static void CountPathJobCancelled() => Interlocked.Increment(ref _pathJobsCancelled);

    public static void CountDoorHintChange() => Interlocked.Increment(ref _doorHintChanges);

    public static void CountTerrainReset() => Interlocked.Increment(ref _terrainResets);

    public static void CountMovingFrame() => Interlocked.Increment(ref _movingFrames);

    public static void CountMobSnapshotOnly() => Interlocked.Increment(ref _mobSnapshotOnlyHits);

    public static void CountMinimapIconCacheHit() => Interlocked.Increment(ref _minimapIconCacheHits);

    public static void CountAdaptiveEscalation() => Interlocked.Increment(ref _adaptiveEscalations);

    public static void Reset()
    {
        lock (Gate)
        {
            _pos = 0;
            _frameSamples = 0;
            _frameSumMs = 0;
            _frameMaxMs = 0;
            _lastFrameTs = 0;
            _haveLastTs = false;
            _windowStartTs = 0;
            _framesWithHeavy = 0;
            _maxHeavyPerFrame = 0;
            _mobReuseHits = 0;
            _heightCacheHits = 0;
            _pathJobsCancelled = 0;
            _doorHintChanges = 0;
            _terrainResets = 0;
            _movingFrames = 0;
            _mobSnapshotOnlyHits = 0;
            _minimapIconCacheHits = 0;
            _adaptiveEscalations = 0;
            for (int i = 0; i < StageStats.Length; i++) StageStats[i].Reset();
            for (int i = 0; i < SpanStats.Length; i++) SpanStats[i].Reset();
            RenderStats.Reset();
            Array.Clear(FrameSpanMs, 0, FrameSpanMs.Length);
            _lastRenderMs = 0;
            _lastUnaccountedMs = 0;
            _maxUnaccountedMs = 0;
            _slowFrameCount = 0;
            Array.Clear(SlowAtMs, 0, SlowAtMs.Length);
            Array.Clear(SlowRenderMs, 0, SlowRenderMs.Length);
            Array.Clear(SlowUnaccountedMs, 0, SlowUnaccountedMs.Length);
            Array.Clear(SlowLines, 0, SlowLines.Length);
            Array.Clear(SlowShapes, 0, SlowShapes.Length);
            Array.Clear(SlowTexts, 0, SlowTexts.Length);
            Array.Clear(SlowHeavy, 0, SlowHeavy.Length);
            Array.Clear(SlowSpanMs, 0, SlowSpanMs.Length);
        }
        Interlocked.Exchange(ref _frameLines, 0);
        Interlocked.Exchange(ref _frameShapes, 0);
        Interlocked.Exchange(ref _frameTexts, 0);
        Interlocked.Exchange(ref _frameHeavy, 0);
    }

    public static void WriteReport(Utf8JsonWriter w)
    {
        lock (Gate)
        {
            int n = (int)Math.Min(_frameSamples, FrameCapacity);
            var frames = new double[n];
            var lines = new int[n];
            var shapes = new int[n];
            var texts = new int[n];
            if (_frameSamples <= FrameCapacity)
            {
                Array.Copy(FrameMs, frames, n);
                Array.Copy(LinesPerFrame, lines, n);
                Array.Copy(ShapesPerFrame, shapes, n);
                Array.Copy(TextsPerFrame, texts, n);
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    int at = (_pos + i) % FrameCapacity;
                    frames[i] = FrameMs[at];
                    lines[i] = LinesPerFrame[at];
                    shapes[i] = ShapesPerFrame[at];
                    texts[i] = TextsPerFrame[at];
                }
            }

            double windowMs = _windowStartTs == 0 ? 0 : Stopwatch.GetElapsedTime(_windowStartTs).TotalMilliseconds;
            var sorted = (double[])frames.Clone();
            Array.Sort(sorted);
            double p50 = Percentile(sorted, 0.50);
            double p95 = Percentile(sorted, 0.95);
            double p99 = Percentile(sorted, 0.99);
            double avgFrameMs = _frameSamples > 0 ? _frameSumMs / _frameSamples : 0;
            double avgFps = _frameSumMs > 0 ? 1000.0 * _frameSamples / _frameSumMs : 0;
            int worstCount = Math.Max(1, (int)Math.Ceiling(_frameSamples * 0.01));
            worstCount = Math.Min(worstCount, n);
            double worstSum = 0;
            for (int i = 0; i < worstCount; i++) worstSum += sorted[n - 1 - i];
            double low1Fps = worstCount > 0 && worstSum > 0 ? 1000.0 * worstCount / worstSum : 0;
            int over25 = 0, over33 = 0, over50 = 0;
            for (int i = 0; i < n; i++)
            {
                double ms = frames[i];
                if (ms > 25.0) over25++;
                if (ms > 33.4) over33++;
                if (ms > 50.0) over50++;
            }

            w.WriteStartObject();
            w.WriteNumber("windowMs", Math.Round(windowMs, 1));
            w.WriteNumber("frames", _frameSamples);
            w.WriteNumber("avgFps", Math.Round(avgFps, 2));
            w.WriteNumber("avgFrameMs", Math.Round(avgFrameMs, 3));
            w.WriteNumber("p50FrameMs", Math.Round(p50, 3));
            w.WriteNumber("p95FrameMs", Math.Round(p95, 3));
            w.WriteNumber("p99FrameMs", Math.Round(p99, 3));
            w.WriteNumber("maxFrameMs", Math.Round(_frameMaxMs, 3));
            w.WriteNumber("low1Fps", Math.Round(low1Fps, 2));
            w.WriteNumber("hitchesOver25Ms", over25);
            w.WriteNumber("hitchesOver33Ms", over33);
            w.WriteNumber("hitchesOver50Ms", over50);
            w.WriteNumber("avgLinesPerFrame", Math.Round(Average(lines), 2));
            w.WriteNumber("maxLinesPerFrame", Max(lines));
            w.WriteNumber("avgShapesPerFrame", Math.Round(Average(shapes), 2));
            w.WriteNumber("maxShapesPerFrame", Max(shapes));
            w.WriteNumber("avgTextsPerFrame", Math.Round(Average(texts), 2));
            w.WriteNumber("maxTextsPerFrame", Max(texts));
            w.WriteNumber("framesWithHeavyTask", _framesWithHeavy);
            w.WriteNumber("maxHeavyTasksPerFrame", _maxHeavyPerFrame);
            w.WriteNumber("mobReuseHits", _mobReuseHits);
            w.WriteNumber("heightCacheHits", _heightCacheHits);
            w.WriteNumber("pathJobsCancelled", _pathJobsCancelled);
            w.WriteNumber("doorHintChanges", _doorHintChanges);
            w.WriteNumber("terrainResets", _terrainResets);
            w.WriteNumber("movingFrames", _movingFrames);
            w.WriteNumber("mobSnapshotOnlyHits", _mobSnapshotOnlyHits);
            w.WriteNumber("minimapIconCacheHits", _minimapIconCacheHits);
            w.WriteNumber("adaptiveEscalations", _adaptiveEscalations);

            double renderAvg = RenderStats.Count > 0 ? RenderStats.TotalMs / RenderStats.Count : 0;
            double[] renderSorted = SortedSampleCopy(RenderStats);
            double sectionTotalMs = 0;
            for (int i = 0; i < SpanStats.Length; i++) sectionTotalMs += SpanStats[i].TotalMs;
            double unaccountedAvg = RenderStats.Count > 0 ? Math.Max(0, RenderStats.TotalMs - sectionTotalMs) / RenderStats.Count : 0;
            w.WriteNumber("lastRenderMs", Math.Round(_lastRenderMs, 4));
            w.WriteNumber("lastUnaccountedMs", Math.Round(_lastUnaccountedMs, 4));
            w.WritePropertyName("render");
            w.WriteStartObject();
            w.WriteNumber("frames", RenderStats.Count);
            w.WriteNumber("avgMs", Math.Round(renderAvg, 4));
            w.WriteNumber("p50Ms", Math.Round(Percentile(renderSorted, 0.50), 4));
            w.WriteNumber("p95Ms", Math.Round(Percentile(renderSorted, 0.95), 4));
            w.WriteNumber("p99Ms", Math.Round(Percentile(renderSorted, 0.99), 4));
            w.WriteNumber("maxMs", Math.Round(RenderStats.MaxMs, 4));
            w.WriteNumber("totalMs", Math.Round(RenderStats.TotalMs, 2));
            w.WriteNumber("shareOfWindowPct", Math.Round(windowMs > 0 ? RenderStats.TotalMs * 100.0 / windowMs : 0, 2));
            w.WriteNumber("avgShareOfFramePct", Math.Round(avgFrameMs > 0 ? renderAvg * 100.0 / avgFrameMs : 0, 2));
            w.WriteNumber("unaccountedAvgMs", Math.Round(unaccountedAvg, 4));
            w.WriteNumber("unaccountedMaxMs", Math.Round(_maxUnaccountedMs, 4));
            w.WriteEndObject();

            // These sections are mutually exclusive slices of the whole render callback. Keep them separate from
            // "stages" because stages may nest (for example MinimapIcons inside Icons) and must not be summed as a frame total.
            w.WritePropertyName("sections");
            w.WriteStartObject();
            for (int i = 0; i < SpanStats.Length; i++)
            {
                StageData span = SpanStats[i];
                if (span.Count == 0) continue;
                double[] samples = SortedSampleCopy(span);
                double avg = span.TotalMs / span.Count;
                w.WritePropertyName(((MapHackPerfSpan)i).ToString());
                w.WriteStartObject();
                w.WriteNumber("calls", span.Count);
                w.WriteNumber("totalMs", Math.Round(span.TotalMs, 2));
                w.WriteNumber("avgMs", Math.Round(avg, 4));
                w.WriteNumber("maxMs", Math.Round(span.MaxMs, 4));
                w.WriteNumber("p50Ms", Math.Round(Percentile(samples, 0.50), 4));
                w.WriteNumber("p95Ms", Math.Round(Percentile(samples, 0.95), 4));
                w.WriteNumber("p99Ms", Math.Round(Percentile(samples, 0.99), 4));
                w.WriteNumber("shareOfRenderPct", Math.Round(renderAvg > 0 ? avg * 100.0 / renderAvg : 0, 2));
                w.WriteEndObject();
            }
            w.WriteEndObject();

            w.WritePropertyName("slowestRenderFrames");
            w.WriteStartArray();
            var slowOrder = new int[_slowFrameCount];
            for (int i = 0; i < slowOrder.Length; i++) slowOrder[i] = i;
            Array.Sort(slowOrder, (a, b) => SlowRenderMs[b].CompareTo(SlowRenderMs[a]));
            for (int k = 0; k < slowOrder.Length; k++)
            {
                int i = slowOrder[k];
                w.WriteStartObject();
                w.WriteNumber("atMs", Math.Round(SlowAtMs[i], 1));
                w.WriteNumber("renderMs", Math.Round(SlowRenderMs[i], 4));
                w.WriteNumber("unaccountedMs", Math.Round(SlowUnaccountedMs[i], 4));
                w.WriteNumber("lines", SlowLines[i]);
                w.WriteNumber("shapes", SlowShapes[i]);
                w.WriteNumber("texts", SlowTexts[i]);
                w.WriteNumber("heavyTasks", SlowHeavy[i]);
                w.WritePropertyName("sections");
                w.WriteStartObject();
                for (int s = 0; s < SpanCount; s++)
                {
                    double ms = SlowSpanMs[i, s];
                    if (ms > 0) w.WriteNumber(((MapHackPerfSpan)s).ToString(), Math.Round(ms, 4));
                }
                w.WriteEndObject();
                w.WriteEndObject();
            }
            w.WriteEndArray();

            w.WritePropertyName("stages");
            w.WriteStartObject();
            for (int i = 0; i < StageStats.Length; i++)
            {
                StageData stage = StageStats[i];
                if (stage.Count == 0) continue;
                int count = (int)Math.Min(stage.Count, StageCapacity);
                var samples = new double[count];
                if (stage.Count <= StageCapacity)
                {
                    Array.Copy(stage.Samples, samples, count);
                }
                else
                {
                    for (int k = 0; k < count; k++) samples[k] = stage.Samples[(stage.Pos + k) % StageCapacity];
                }
                Array.Sort(samples);
                w.WritePropertyName(((MapHackPerfStage)i).ToString());
                w.WriteStartObject();
                w.WriteNumber("calls", stage.Count);
                w.WriteNumber("totalMs", Math.Round(stage.TotalMs, 2));
                w.WriteNumber("avgMs", Math.Round(stage.TotalMs / stage.Count, 4));
                w.WriteNumber("maxMs", Math.Round(stage.MaxMs, 4));
                w.WriteNumber("p50Ms", Math.Round(Percentile(samples, 0.50), 4));
                w.WriteNumber("p95Ms", Math.Round(Percentile(samples, 0.95), 4));
                w.WriteNumber("p99Ms", Math.Round(Percentile(samples, 0.99), 4));
                w.WriteEndObject();
            }
            w.WriteEndObject();
            w.WriteEndObject();
        }
    }

    private static double Percentile(double[] sorted, double p)
    {
        if (sorted.Length == 0) return 0;
        int index = (int)Math.Ceiling(p * sorted.Length) - 1;
        index = Math.Clamp(index, 0, sorted.Length - 1);
        return sorted[index];
    }

    private static double[] SortedSampleCopy(StageData stage)
    {
        if (stage.Count == 0) return [];
        int count = (int)Math.Min(stage.Count, StageCapacity);
        var samples = new double[count];
        if (stage.Count <= StageCapacity)
        {
            Array.Copy(stage.Samples, samples, count);
        }
        else
        {
            for (int k = 0; k < count; k++) samples[k] = stage.Samples[(stage.Pos + k) % StageCapacity];
        }
        Array.Sort(samples);
        return samples;
    }

    private static double Average(int[] values)
    {
        if (values.Length == 0) return 0;
        long sum = 0;
        for (int i = 0; i < values.Length; i++) sum += values[i];
        return (double)sum / values.Length;
    }

    private static int Max(int[] values)
    {
        int max = 0;
        for (int i = 0; i < values.Length; i++) if (values[i] > max) max = values[i];
        return max;
    }
}
