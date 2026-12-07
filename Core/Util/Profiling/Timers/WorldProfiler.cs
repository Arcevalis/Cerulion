using System.Collections.Generic;

namespace Cerulion.Util.Profiling.Timers;

public class WorldProfiler : ProfileComponent<WorldProfiler>
{
    public readonly ProfilerStopwatch TickEntity = new();
    public readonly ProfilerStopwatch TickPlayer = new();

    /// <summary>
    /// Time spent running entity script code: inline state blocks, DoEffect and
    /// the Tick override. It is nested inside <see cref="TickEntity"/>, so a
    /// scripted entity's cost is split out of the native tick cost.
    /// </summary>
    public readonly ProfilerStopwatch TickScript = new();

    /// <summary>Time spent in world event handler hooks called during a tic.</summary>
    public readonly ProfilerStopwatch TickScriptEvent = new();

    public readonly ProfilerStopwatch Total = new();

    public override List<ProfilerPath> Profilers { get; } = [];

    public WorldProfiler()
    {
        Profilers.Add(new(this, "World.TickEntity", TickEntity));
        Profilers.Add(new(this, "World.TickPlayer", TickPlayer));
        Profilers.Add(new(this, "World.TickScript", TickScript));
        Profilers.Add(new(this, "World.TickScriptEvent", TickScriptEvent));
        Profilers.Add(new(this, "World.Total", Total));
    }

    internal void ResetAll()
    {
        TickEntity.Reset();
        TickPlayer.Reset();
        TickScript.Reset();
        TickScriptEvent.Reset();
        Total.Reset();
    }
}
