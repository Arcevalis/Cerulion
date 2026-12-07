using System.Collections.Generic;

namespace Cerulion.Util.Profiling.Timers;

public struct DrawCounts
{
    public int Sprites;
    public int GeometryStatic;
    public int GeometryDynamic;
    public int FloodFillStatic;
    public int FloodFillDynamic;
    public int Skies;
    public int HudElements;

    public readonly int Total() => GeometryStatic + GeometryDynamic + FloodFillStatic + FloodFillDynamic + Skies + Sprites + HudElements;
    public readonly int LevelTotal() => Total() - HudElements;
}

public class RenderProfiler : ProfileComponent<RenderProfiler>
{
    public readonly ProfilerStopwatch FlushPipeline = new();
    public readonly ProfilerStopwatch Hud = new();

    /// <summary>
    /// The part of the HUD pass spent inside script drawing hooks
    /// (<c>BaseStatusBar.Draw</c>, <c>RenderOverlay</c>, <c>RenderUnderlay</c>).
    /// Kept separate from <see cref="Hud"/> so a mod's bar can be told apart from
    /// the engine's own status bar and crosshair.
    /// </summary>
    public readonly ProfilerStopwatch ScriptHud = new();
    public readonly ProfilerStopwatch MiscLayers = new();
    public readonly ProfilerStopwatch SwapBuffers = new();
    public readonly ProfilerStopwatch Total = new();
    public readonly ProfilerStopwatch World = new();
    public readonly ProfilerStopwatch WorldGeometry = new();
    // BSP / Blockmap traversal
    public readonly ProfilerStopwatch WorldTraversal = new();
    public readonly ProfilerStopwatch WorldTransparent = new();
    public readonly ProfilerStopwatch WorldFloodFill = new();
    public readonly ProfilerStopwatch Automap = new();

    public DrawCounts DrawCounts;
    public DrawCounts VertexCounts;
    public DrawCounts DisplayDrawCounts;
    public DrawCounts DisplayVertexCounts;

    private double m_lastUpdate;

    public override List<ProfilerPath> Profilers { get; } = [];

    public RenderProfiler()
    {
        Profilers.Add(new(this, "Render.FlushPipeline", FlushPipeline));
        Profilers.Add(new(this, "Render.Hud", Hud));
        Profilers.Add(new(this, "Render.ScriptHud", ScriptHud));
        Profilers.Add(new(this, "Render.MiscLayers", MiscLayers));
        Profilers.Add(new(this, "Render.SwapBuffers", SwapBuffers));
        Profilers.Add(new(this, "Render.Total", Total));
        Profilers.Add(new(this, "Render.World", World));
        Profilers.Add(new(this, "Render.WorldGeometry", WorldGeometry));
        Profilers.Add(new(this, "Render.WorldTraversal", WorldTraversal));
        Profilers.Add(new(this, "Render.WorldTransparent", WorldTransparent));
        Profilers.Add(new(this, "Render.WorldFloodFill", WorldFloodFill));
        Profilers.Add(new(this, "Render.Automap", Automap));
    }

    internal void ResetAll()
    {
        FlushPipeline.Reset();
        Hud.Reset();
        ScriptHud.Reset();
        MiscLayers.Reset();
        SwapBuffers.Reset();
        Total.Reset();
        World.Reset();
        WorldGeometry.Reset();
        WorldTraversal.Reset();
        WorldTransparent.Reset();
        WorldFloodFill.Reset();
        Automap.Reset();

        if (ProfilerStopwatch.ElapsedMilliseconds - m_lastUpdate >= ProfilerStopwatch.UpdateFrequency.Milliseconds)
        {
            DisplayDrawCounts = DrawCounts;
            DisplayVertexCounts = VertexCounts;
            m_lastUpdate = ProfilerStopwatch.ElapsedMilliseconds;
        }

        DrawCounts = default;
        VertexCounts = default;
    }
}
