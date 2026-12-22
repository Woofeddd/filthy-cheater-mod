using System.Collections;
using System.Diagnostics;

namespace FilthyCheater.Core;

/// <summary>What a coroutine yields to say when it goes on.</summary>
public interface IYieldBase
{
    /// <summary>Asked every frame.</summary>
    bool Done { get; }
}

/// <summary>Goes on after some milliseconds.</summary>
public sealed class WaitTime(int milliseconds) : IYieldBase
{
    readonly long _until = Environment.TickCount64 + milliseconds;
    public int Milliseconds => milliseconds;
    public bool Done => Environment.TickCount64 >= _until;
}

/// <summary>Goes on after some frames.</summary>
public sealed class WaitRender(int frames = 1) : IYieldBase
{
    int _left = frames;
    public bool Done => --_left < 0;
}

/// <summary>Goes on after a random time.</summary>
public sealed class WaitRandom(int minimum, int maximum) : IYieldBase
{
    readonly WaitTime _wait = new(Random.Shared.Next(minimum, maximum + 1));
    public bool Done => _wait.Done;
}

/// <summary>Goes on once the function says no.</summary>
public sealed class WaitFunction(Func<bool> wait) : IYieldBase
{
    public bool Done => !wait();
}

/// <summary>Work spread over frames: an iterator that yields <see cref="IYieldBase"/>, further iterators, or null for the next
/// frame. Runs on the game thread, so it may use everything a plugin may.</summary>
public sealed class Coroutine
{
    readonly Stack<IEnumerator> _stack = [];
    IYieldBase? _waiting;

    public Coroutine(IEnumerator enumerator, IPlugin? owner, string name, bool autoStart = true)
    {
        (Owner, Name, Running) = (owner, name, autoStart);
        _stack.Push(enumerator);
    }

    /// <summary>The action every <paramref name="milliseconds"/>, or once.</summary>
    public Coroutine(Action action, int milliseconds, IPlugin? owner, string name, bool infinity = true, bool autoStart = true)
        : this(Every(action, milliseconds, infinity), owner, name, autoStart) => Timeout = $"{milliseconds} ms";

    static IEnumerator Every(Action action, int milliseconds, bool infinity)
    {
        do
        {
            action();
            yield return new WaitTime(milliseconds);
        }
        while (infinity);
    }

    public string Name { get; }
    public IPlugin? Owner { get; }
    public string OwnerName => Owner?.Name ?? "Core";
    public string Timeout { get; } = "-";
    public DateTime Started { get; } = DateTime.Now;
    public DateTime? Finished { get; private set; }
    public long Ticks { get; private set; }
    public double Milliseconds { get; private set; }
    public bool Running { get; private set; }
    public bool IsDone { get; private set; }

    /// <summary>Higher ones run first.</summary>
    public int Priority { get; set; }

    public void Pause() => Running = false;

    public void Resume() => Running = !IsDone;

    public bool Done()
    {
        if (IsDone) return false;
        (IsDone, Running, Finished) = (true, false, DateTime.Now);
        return true;
    }

    internal void Update()
    {
        if (!Running || _waiting is { Done: false }) return;
        _waiting = null;
        long start = Stopwatch.GetTimestamp();
        Ticks++;
        try { Advance(); }
        finally { Milliseconds += Stopwatch.GetElapsedTime(start).TotalMilliseconds; }
    }

    void Advance()
    {
        while (_stack.TryPeek(out IEnumerator? current))
        {
            if (!current.MoveNext())
            {
                _stack.Pop();
                continue;
            }
            if (current.Current is IEnumerator inner)
            {
                _stack.Push(inner);
                continue;
            }
            _waiting = current.Current as IYieldBase;
            return;
        }
        Done();
    }
}

/// <summary>Runs coroutines, one step per frame each.</summary>
public sealed class Runner(string name)
{
    const int KeepFinished = 50;
    readonly List<Coroutine> _coroutines = [];

    public string Name { get; } = name;
    public IReadOnlyList<Coroutine> Coroutines => _coroutines;
    public Queue<Coroutine> FinishedCoroutines { get; } = [];

    public Coroutine Run(Coroutine coroutine)
    {
        _coroutines.Add(coroutine);
        _coroutines.Sort((a, b) => b.Priority.CompareTo(a.Priority));
        return coroutine;
    }

    public Coroutine Run(IEnumerator enumerator, IPlugin owner, string name) => Run(new Coroutine(enumerator, owner, name));

    public Coroutine? FindByName(string name) => _coroutines.Find(c => c.Name == name);

    internal void Update()
    {
        foreach (Coroutine c in _coroutines.ToArray())
        {
            try { c.Update(); }
            catch (Exception e)
            {
                DebugWindow.LogError($"Coroutine {c.Name} ({c.OwnerName}): {e.GetType().Name}: {e.Message}");
                c.Done();
            }
            if (!c.IsDone) continue;
            _coroutines.Remove(c);
            FinishedCoroutines.Enqueue(c);
            if (FinishedCoroutines.Count > KeepFinished) FinishedCoroutines.Dequeue();
        }
    }

    internal void StopAll(IPlugin owner)
    {
        foreach (Coroutine c in _coroutines.Where(c => c.Owner == owner)) c.Done();
        _coroutines.RemoveAll(c => c.IsDone);
    }
}

/// <summary>A value read again only after some milliseconds.</summary>
public sealed class TimeCache<T>(Func<T> read, long milliseconds)
{
    long _next;
    T _value = default!;

    public T Value
    {
        get
        {
            long now = Environment.TickCount64;
            if (now < _next) return _value;
            _next = now + milliseconds;
            return _value = read();
        }
    }

    public void ForceUpdate() => _next = 0;
}
