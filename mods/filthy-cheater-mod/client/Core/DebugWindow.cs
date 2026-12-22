using System.Collections.Concurrent;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>Messages for a few seconds on screen, and in LECE's log. Callable from any thread.</summary>
public static class DebugWindow
{
    const int MaxShown = 12;
    static readonly ConcurrentQueue<(string Text, uint Color, long Until)> Incoming = [];
    static readonly List<(string Text, uint Color, long Until)> Shown = [];

    internal static IModLogger? Logger { get; set; }

    public static void LogMsg(string text, float seconds = 3f, uint? color = null)
    {
        Logger?.Info(text);
        Add(text, seconds, color ?? OverlayColors.Text);
    }

    public static void LogError(string text, float seconds = 6f)
    {
        Logger?.Error(text);
        Add(text, seconds, OverlayColors.Bad);
    }

    static void Add(string text, float seconds, uint color) =>
        Incoming.Enqueue((text, color, Environment.TickCount64 + (long)(seconds * 1000f)));

    internal static void Draw(IOverlayDraw ui)
    {
        while (Incoming.TryDequeue(out var line)) Shown.Add(line);
        long now = Environment.TickCount64;
        Shown.RemoveAll(l => l.Until <= now);
        if (Shown.Count > MaxShown) Shown.RemoveRange(0, Shown.Count - MaxShown);
        if (Shown.Count == 0) return;
        ui.BeginScreenDraw(OverlayDrawLayer.Foreground);
        float y = ui.State.DisplayHeight * 0.5f;
        foreach (var (text, color, _) in Shown)
        {
            ui.DrawText(12f, y, color, text);
            y += 16f;
        }
        ui.EndScreenDraw();
    }
}
