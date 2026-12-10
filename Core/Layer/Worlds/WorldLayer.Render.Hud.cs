using Cerulion.Geometry;
using Cerulion.Geometry.Boxes;
using Cerulion.Geometry.Vectors;
using Cerulion.Graphics;
using Cerulion.Layer.Worlds.StatusBar;
using Cerulion.Render;
using Cerulion.Render.Common;
using Cerulion.Render.Common.Context;
using Cerulion.Render.Common.Enums;
using Cerulion.Render.Common.Renderers;
using Cerulion.Render.Common.Textures;
using Cerulion.Render.OpenGL.Renderers.Legacy.World.Shader;
using Cerulion.Render.OpenGL.Texture.Fonts;
using Cerulion.Render.OpenGL.Util;
using Cerulion.Resources;
using Cerulion.Resources.Definitions.Decorate.States;
using Cerulion.Resources.Definitions.MapInfo;
using Cerulion.Resources.Definitions.StatusBar;
using Cerulion.Strings;
using Cerulion.Util;
using Cerulion.Util.Configs.Components;
using Cerulion.Util.Configs.Extensions;
using Cerulion.Util.Consoles;
using Cerulion.Util.Extensions;
using Cerulion.Util.Profiling;
using Cerulion.Util.Profiling.Timers;
using Cerulion.Util.Timing;
using Cerulion.World;
using Cerulion.World.Entities;
using Cerulion.World.Entities.Definition.States;
using Cerulion.World.Entities.Inventories;
using Cerulion.World.Entities.Inventories.Powerups;
using Cerulion.World.Entities.Players;
using Cerulion.World.Geometry.Sectors;
using Cerulion.World.StatusBar;
using Cerulion.ZSharp.Runtime;
using System;
using System.Collections.Generic;
using static Cerulion.Render.Common.RenderDimensions;

namespace Cerulion.Layer.Worlds;

public partial class WorldLayer
{
    readonly record struct WorldMessage(string Message, float Alpha, int MessageCount);

    private const double DoomVerticalScale = (320 / 200.0) / (640 / 480.0);
    private const int MapFontSize = 12;
    private const int DebugFontSize = 8;
    private const int LeftOffset = 1;
    private const int TopOffset = 1;
    private const int MessageSpacing = 1;
    private const int FpsMessageSpacing = 2;
    private const long MessageTransitionSpan = 350L * 1000L * 1000L;
    private const ResourceNamespace SpriteLookupNamespace = ResourceNamespace.Sprites;
    private static readonly Color PickupColor = (255, 255, 128);
    private static readonly Color DamageColor = (255, 0, 0);
    private const string SmallHudFont = Constants.Fonts.Small;
    private const string LargeHudFont = Constants.Fonts.LargeHud;
    private const string FixedNumberFont = Constants.Fonts.SmallGrayFixedWidthNumbers;
    private int m_padding = 4;
    private int m_hudPaddingX;
    private float m_scale = 1.0f;
    private float m_hudAlpha = 0.5f;
    private int m_infoFontSize = DebugFontSize;
    private int m_mapHeaderFontSize = MapFontSize;
    private Dimension m_viewport;
    private int m_renderTextCount;
    private int m_renderTextPad;
    private int m_renderFontHeight;
    private double m_renderTimeThreshold;
    private string m_hudMessageFont = SmallHudFont;
    private string m_hudInfoFont = FixedNumberFont;

    private readonly List<WorldMessage> m_messages = [];

    private string m_weaponSprite = StringBuffer.GetStringExact(6);
    private string m_weaponFlashSprite = StringBuffer.GetStringExact(6);
    private string m_renderMessageBufferString = StringBuffer.GetString();
    private readonly SpanString m_weaponSpriteSpan = new("123456");
    private readonly SpanString m_weaponFlashSpriteSpan = new("123456");
    
    private readonly StatusBarRenderer m_statusBarRenderer; 
    
    private readonly SpanString m_fpsString = new();
    private readonly SpanString m_fpsMinString = new();
    private readonly SpanString m_fpsMaxString = new();
    private readonly SpanString m_timeString = new();
    private readonly SpanString m_renderMessageSpan = new(128);
    private readonly SpanString m_hudMessageSpan = new(128);

    private readonly RenderableString m_renderFpsString;
    private readonly RenderableString m_renderFpsMinString;
    private readonly RenderableString m_renderFpsMaxString;
    private readonly RenderableString m_renderTimeString;

    private readonly RenderStat[] m_renderStats;

    private readonly List<StringSlice> m_lineWrapStrings = [];

    /// <summary>The surface size the scripted status bar was last told about.</summary>
    private int m_scriptHudWidth = -1;

    private int m_scriptHudHeight = -1;

    private void DrawHud(HudRenderContext hudContext, IHudRenderContext hud, bool automapVisible)
    {
        m_scale = (float)m_config.Hud.Scale.Value;
        m_hudAlpha = 1f - (float)m_config.Hud.Transparency.Value;
        m_infoFontSize = Math.Max((int)(m_scale * DebugFontSize), 16);
        m_mapHeaderFontSize = Math.Max((int)(m_scale * MapFontSize), 20);
        m_padding = (int)(4 * m_scale);
        m_viewport = hud.Dimension;
        m_hudMessageFont = m_config.Hud.MessageFont.Value == HudFont.Doom ? SmallHudFont : Constants.Fonts.Hud;
        m_hudInfoFont = m_config.Hud.InfoFont.Value == HudFont.Doom ? FixedNumberFont : Constants.Fonts.Hud;

        StatusBarLayoutDef? activeSbarLayout = GetActiveStatusBarLayout();

        StatusBarCoverage sbarCoverage = StatusBarCoverage.None;
        if (activeSbarLayout != null)
        {
            sbarCoverage = StatusBarRenderer.GetCoverage(activeSbarLayout);
        }

        // The underlay is drawn first, over the 3D view and under everything the HUD
        // pass adds, which is where a mod's tracking reticle belongs.
        DrawScriptUnderlay(hud);

        if ((m_renderHudOptions & RenderHudOptions.Weapon) != 0)
            DrawWeapon(hud, hudContext);

        if ((m_renderHudOptions & RenderHudOptions.Crosshair) != 0 && m_config.Hud.Crosshair)
            DrawCrosshair(hud);

        // The ACS HUD (an intro's fade and its messages) covers the view and the weapon, and the
        // engine's own info and status bar draw over it.
        AcsHudRenderer.Draw(hud, World.AcsHud);

        if ((m_renderHudOptions & RenderHudOptions.Hud) != 0)
        {
            SetHudPadding(hud);

            int topRightY = m_padding / 2;

            if ((sbarCoverage & StatusBarCoverage.FPS) == 0)
                DrawFPS(hud, ref topRightY);

            DrawPosition(hud, ref topRightY);

            DrawStatInfo(hud, automapVisible, (0, topRightY), ref topRightY,
                suppressStats: (sbarCoverage & StatusBarCoverage.Stats) != 0,
                suppressTime: (sbarCoverage & StatusBarCoverage.Time) != 0);

            DrawBottomHud(hud, automapVisible, activeSbarLayout);
            DrawScriptStatusBar(hud, activeSbarLayout);

            DrawProfilerStats(hud);

            DrawHudEffects(hud);
            hud.DrawPalette(false);

            bool hasCenteredMessage = false;
            long currentNanos = Ticker.NanoTime();
            lock (m_console.Messages)
            {
                var node = m_console.Messages.First;
                while (node != null)
                {
                    var msg = node.Value;
                    if (currentNanos - msg.TimeNanos > Constants.MaxMessageVisibleTimeNanos)
                        break;
                    if (msg.IsCentered)
                    {
                        hasCenteredMessage = true;
                        break;
                    }
                    node = node.Next;
                }
            }

            if (hasCenteredMessage)
                DrawCenterMessages(hud);

            if ((sbarCoverage & StatusBarCoverage.Messages) == 0)
                DrawRecentConsoleMessages(hud);

            DrawPause(hud);

            if (automapVisible && m_config.Hud.AutoMap.MapTitle && (sbarCoverage & StatusBarCoverage.MapTitle) == 0)
                DrawMapHeader(hud);

            hud.DrawPalette(true);
        }

        if ((m_renderHudOptions & RenderHudOptions.BackDrop) != 0)
        {
            var color = new Color(m_config.Hud.AutoMap.OverlayBackdropColor.Value);
            var alpha = 1 - (float)m_config.Hud.AutoMap.OverlayBackdropTransparency;
            hud.FillBox((0, 0, hud.Width, hud.Height), color, alpha: alpha);
        }

        // The overlay is last, so it covers the HUD as well as the 3D view.
        DrawScriptOverlay(hud);
    }

    private void DrawProfilerStats(IHudRenderContext hud)
    {
        m_renderTextCount = 0;
        m_renderTextPad = 0;
        m_renderFontHeight = hud.MeasureText(" ", Constants.Fonts.Hud, m_infoFontSize).Height;
        m_renderTimeThreshold = m_config.Profiler.TimeMarkThreshold.Value;
        var showAll = m_config.Profiler.All;
        DrawRenderProfilerStats(hud, showAll);
        DrawProfileTimes(hud, showAll);
        DrawBspStats(hud);
    }

    private void DrawRenderProfilerStats(IHudRenderContext hud, bool showAll)
    {
        if (showAll || m_config.Profiler.Draw)
        {
            ref var counts = ref hud.GetRenderDrawCounts();
            RenderDrawCountLines(hud, counts, "Draw Count");
        }
        
        if (showAll || m_config.Profiler.Vertex)
        {
            ref var counts = ref hud.GetRenderVertexCounts();
            RenderDrawCountLines(hud, counts, "Vertex Count");
        }
    }

    private void DrawProfileTimes(IHudRenderContext hud, bool showAll)
    {
        var drawTotal = false;
        if (showAll || m_config.Profiler.World.Value)
        {
            var world = hud.Profiler.World;
            DrawDebugLine(hud, $"Player:            {world.TickPlayer.DisplayedMilliseconds:N2}", GetTimeColor(world.TickPlayer.DisplayedMilliseconds));
            DrawDebugLine(hud, $"Entity:            {world.TickEntity.DisplayedMilliseconds:N2}", GetTimeColor(world.TickEntity.DisplayedMilliseconds));
            DrawDebugLine(hud, $"Script:            {world.TickScript.DisplayedMilliseconds:N2}", GetTimeColor(world.TickScript.DisplayedMilliseconds));
            DrawDebugLine(hud, $"Script Event:      {world.TickScriptEvent.DisplayedMilliseconds:N2}", GetTimeColor(world.TickScriptEvent.DisplayedMilliseconds));
            m_renderTextPad++;
            drawTotal = true;
        }

        if (showAll || m_config.Profiler.Misc.Value)
        {
            DrawDebugLine(hud, $"Automap Data:      {hud.Profiler.Automap.DisplayedMilliseconds:N2}", GetTimeColor(hud.Profiler.Automap.DisplayedMilliseconds));
            DrawDebugLine(hud, $"Input:             {hud.Profiler.Input.DisplayedMilliseconds:N2}", GetTimeColor(hud.Profiler.Input.DisplayedMilliseconds));
            DrawDebugLine(hud, $"Logic:             {hud.Profiler.Logic.DisplayedMilliseconds:N2}", GetTimeColor(hud.Profiler.Logic.DisplayedMilliseconds));
            m_renderTextPad++;
            drawTotal = true;
        }

        if (showAll || m_config.Profiler.Render.Value)
        {
            var render = hud.Profiler.Render;
            DrawDebugLine(hud, $"Automap:           {render.Automap.DisplayedMilliseconds:N2}", GetTimeColor(render.Automap.DisplayedMilliseconds));
            DrawDebugLine(hud, $"Misc Layers:       {render.MiscLayers.DisplayedMilliseconds:N2}", GetTimeColor(render.MiscLayers.DisplayedMilliseconds));
            DrawDebugLine(hud, $"World:             {render.World.DisplayedMilliseconds:N2}", GetTimeColor(render.World.DisplayedMilliseconds));
            DrawDebugLine(hud, $"World Flood Fill:  {render.WorldFloodFill.DisplayedMilliseconds:N2}", GetTimeColor(render.WorldFloodFill.DisplayedMilliseconds));
            DrawDebugLine(hud, $"World Geometry:    {render.WorldGeometry.DisplayedMilliseconds:N2}", GetTimeColor(render.WorldGeometry.DisplayedMilliseconds));
            DrawDebugLine(hud, $"World Transparent: {render.WorldTransparent.DisplayedMilliseconds:N2}", GetTimeColor(render.WorldTransparent.DisplayedMilliseconds));
            DrawDebugLine(hud, $"World Traversal:   {render.WorldTraversal.DisplayedMilliseconds:N2}", GetTimeColor(render.WorldTraversal.DisplayedMilliseconds));
            DrawDebugLine(hud, $"Swap Buffers:      {render.SwapBuffers.DisplayedMilliseconds:N2}", GetTimeColor(render.SwapBuffers.DisplayedMilliseconds));
            DrawDebugLine(hud, $"Render Total:      {render.Total.DisplayedMilliseconds:N2}", GetTimeColor(render.Total.DisplayedMilliseconds));
            m_renderTextPad++;
            drawTotal = true;
        }

        if (drawTotal)
            DrawDebugLine(hud, $"Total:             {hud.Profiler.Global.DisplayedMilliseconds:N2}");
    }

    private Color GetTimeColor(double milliseconds)
    {
        if (milliseconds > m_renderTimeThreshold)
            return Color.Red;
        return Color.White;
    }

    private void DrawBspStats(IHudRenderContext hud)
    {
        if (!m_config.Profiler.AdaptiveMode.Value)
            return;

        var bspHeuristics = World.GetBspHeuristics();
        if (bspHeuristics == null)
            return;

        DrawDebugLine(hud, $"Smooth Time (us): {bspHeuristics.Info.SmoothTime}");
        DrawDebugLine(hud, $"Above Threshold: {bspHeuristics.Info.AboveThresholdCount}");
        DrawDebugLine(hud, $"Below Threshold: {bspHeuristics.Info.BelowThresholdCount}");
        DrawDebugLine(hud, $"Segs: {bspHeuristics.Info.SegCount:N0}");
        DrawDebugLine(hud, bspHeuristics.Info.UseBsp ? "BSP" : "Static", bspHeuristics.Info.UseBsp ? Color.Yellow : Color.White);
    }

    private void RenderDrawCountLines(IHudRenderContext hud, DrawCounts counts, string title)
    {
        DrawDebugLine(hud, $"HudElements:       {counts.HudElements:N0}");
        DrawDebugLine(hud, $"Skies:             {counts.Skies:N0}");
        DrawDebugLine(hud, $"FloodFillDynamic:  {counts.FloodFillDynamic:N0}");
        DrawDebugLine(hud, $"FloodFillStatic:   {counts.FloodFillStatic:N0}");
        DrawDebugLine(hud, $"GeometryDynamic:   {counts.GeometryDynamic:N0}");
        DrawDebugLine(hud, $"GeometryStatic:    {counts.GeometryStatic:N0}");
        DrawDebugLine(hud, $"Sprites:           {counts.Sprites:N0}");
        DrawDebugLine(hud, $"{title}: {counts.Total():N0} (Level: {counts.LevelTotal():N0})");
        m_renderTextPad++;
    }

    private void DrawDebugLine(IHudRenderContext hud, string text) => DrawDebugLine(hud, text, Color.White);

    private void DrawDebugLine(IHudRenderContext hud, string text, Color color)
    {
        var pad = new Vec2I(m_padding, -m_renderFontHeight * m_renderTextCount - m_padding * (m_renderTextPad + 1));
        hud.Text(text, Constants.Fonts.Hud, m_infoFontSize, pad, out _, TextAlign.Center, both: Align.BottomLeft, color: color, alpha: m_hudAlpha);
        m_renderTextCount++;
    }

    public StatusBarLayoutDef? GetActiveStatusBarLayout()
    {
        if (!WorldStatic.World.DrawHud)
            return null;
        
        var sbarDef = World.ArchiveCollection.Definitions.StatusBarDefinition;
        if (sbarDef.StatusBars.Count == 0)
            return null;

        var layoutName = m_config.Hud.StatusBarLayout.Value;
        
        if (!string.IsNullOrEmpty(layoutName))
        {
            for (int i = 0; i < sbarDef.StatusBars.Count; i++)
            {
                if (sbarDef.StatusBars[i].Name.Equals(layoutName, StringComparison.OrdinalIgnoreCase))
                    return sbarDef.StatusBars[i];
            }
        }
        
        int manualIndex = m_config.Hud.SbarHudMode.Value;
        if (manualIndex >= 0 && manualIndex < sbarDef.StatusBars.Count)
            return sbarDef.StatusBars[manualIndex];
        
        for (int i = 0; i < sbarDef.StatusBars.Count; i++)
        {
            if (!sbarDef.StatusBars[i].FullscreenRender) return sbarDef.StatusBars[i];
        }
        
        return sbarDef.StatusBars[0];
    }
    
    /// <summary>
    /// Runs the scripted status bar's <c>Draw</c> with a screen target captured, at
    /// the point in the pass where the native bar would have been drawn.
    /// </summary>
    /// <remarks>
    /// The drawing time is charged to <c>Render.ScriptHud</c> rather than to the
    /// whole HUD pass, so a heavy bar can be told apart from the engine's own HUD.
    /// The target is created per frame because the render context only exists for the
    /// duration of the pass; the bar itself lives on the world.
    /// </remarks>
    private void DrawScriptStatusBar(IHudRenderContext hud, StatusBarLayoutDef? activeLayout)
    {
        if (!WorldStatic.World.DrawHud || !World.HasScriptStatusBar)
            return;

        ProfilerStopwatch scriptHud = m_profiler.Render.ScriptHud;
        scriptHud.Start();

        try
        {
            // A script picks its own colours, so it draws in truecolor: with palette
            // drawing on, a tint would be translated through the palette and a mod's
            // Font.CR_* would come out as whatever colour the palette maps to.
            hud.DrawPalette(false);

            // The bar lays itself out against the surface, so it is told when that
            // surface changes size. The first frame counts: the bar has never seen a
            // size before this one.
            if (hud.Width != m_scriptHudWidth || hud.Height != m_scriptHudHeight)
            {
                m_scriptHudWidth = hud.Width;
                m_scriptHudHeight = hud.Height;
                World.NotifyScriptStatusBarScreenSizeChanged();
            }

            HudScreenTarget target = new(hud);
            int state = HudStateOf(activeLayout);
            ZRenderFrame frame = BuildRenderFrame();
            World.DrawScriptStatusBar(target, in frame, state, m_lastTickInfo.Fraction);
        }
        finally
        {
            EndScriptHud(hud, scriptHud);
        }
    }

    /// <summary>
    /// Runs the <c>RenderUnderlay</c> hooks at the start of the pass that owns the 3D
    /// view, so they land over the world and under the engine's own HUD.
    /// </summary>
    /// <remarks>
    /// The automap overlay mode renders the HUD twice per frame, once around the weapon
    /// and once around the HUD itself. Gating on the weapon bit keeps the hook in the
    /// first of those two passes: running it in both would draw it twice, and the second
    /// copy would land on top of the automap rather than under it.
    /// </remarks>
    private void DrawScriptUnderlay(IHudRenderContext hud)
    {
        if (!WorldStatic.World.DrawHud || !World.HasScriptHud ||
            (m_renderHudOptions & RenderHudOptions.Weapon) == 0)
        {
            return;
        }

        ProfilerStopwatch scriptHud = m_profiler.Render.ScriptHud;
        scriptHud.Start();

        try
        {
            hud.DrawPalette(false);

            HudScreenTarget target = new(hud);
            ZRenderFrame frame = BuildRenderFrame();
            World.DrawScriptUnderlay(target, in frame);
        }
        finally
        {
            EndScriptHud(hud, scriptHud);
        }
    }

    /// <summary>
    /// Runs the <c>RenderOverlay</c> hooks at the end of the HUD pass, over everything.
    /// </summary>
    private void DrawScriptOverlay(IHudRenderContext hud)
    {
        if (!WorldStatic.World.DrawHud || !World.HasScriptHud ||
            (m_renderHudOptions & RenderHudOptions.Hud) == 0)
        {
            return;
        }

        ProfilerStopwatch scriptHud = m_profiler.Render.ScriptHud;
        scriptHud.Start();

        try
        {
            hud.DrawPalette(false);

            HudScreenTarget target = new(hud);
            ZRenderFrame frame = BuildRenderFrame();
            World.DrawScriptOverlay(target, in frame);
        }
        finally
        {
            EndScriptHud(hud, scriptHud);
        }
    }

    /// <summary>
    /// Runs the bar's <c>DrawCrosshair</c> instead of the engine's crosshair.
    /// </summary>
    private void DrawScriptCrosshair(IHudRenderContext hud)
    {
        ProfilerStopwatch scriptHud = m_profiler.Render.ScriptHud;
        scriptHud.Start();

        try
        {
            hud.DrawPalette(false);

            HudScreenTarget target = new(hud);
            ZRenderFrame frame = BuildRenderFrame();
            World.DrawScriptCrosshair(target, in frame, m_lastTickInfo.Fraction);
        }
        finally
        {
            EndScriptHud(hud, scriptHud);
        }
    }

    /// <summary>
    /// Releases everything a frame hook was allowed to change. A script that sets a
    /// clip and forgets to clear it would otherwise crop the rest of the pass, and a
    /// script that throws would leave palette drawing off for it.
    /// </summary>
    private static void EndScriptHud(IHudRenderContext hud, ProfilerStopwatch scriptHud)
    {
        hud.ClearClipRect();
        hud.DrawPalette(true);
        scriptHud.Stop();
    }

    /// <summary>
    /// The reference's <c>EHudState</c> for the active layout: 1 for the fullscreen
    /// HUD, 0 for the normal bar, and 0 when the engine has no bar at all.
    /// </summary>
    private static int HudStateOf(StatusBarLayoutDef? activeLayout) =>
        activeLayout is { FullscreenRender: true } ? 1 : 0;

    /// <summary>The camera state a frame hook sees, interpolated like the frame it is drawn on.</summary>
    private ZRenderFrame BuildRenderFrame()
    {
        Player camera = World.GetCameraPlayer();
        var oldCamera = camera.GetCamera(m_lastTickInfo.Fraction);

        return new ZRenderFrame(
            new ZVec3(oldCamera.PositionInterpolated.X, oldCamera.PositionInterpolated.Y,
                oldCamera.PositionInterpolated.Z),
            oldCamera.YawRadians * 180.0 / Math.PI,
            oldCamera.PitchRadians * 180.0 / Math.PI,
            0,
            m_lastTickInfo.Fraction,
            ZEntityRef.From(camera.ViewEntity));
    }

    private void SetHudPadding(IHudRenderContext hud)
    {
        var box = GetNativeDrawBox();
        if (m_config.Hud.Width == 0)
        {
            m_hudPaddingX = Math.Max(0, box.Left);
            return;
        }

        var scale = GetDoomScale(hud, out _);
        var width = m_config.Hud.Width.Value * 320.0 * scale.X;
        m_hudPaddingX = Math.Max((hud.Dimension.Width - (int)width) / 2, 0);
        m_hudPaddingX = Math.Max(m_hudPaddingX, box.Left);
    }

    private void DrawMapHeader(IHudRenderContext hud)
    {
        const int StatusBarSize = 32;
        float doomScale = hud.Dimension.Height / 200f;
        int padding = (int)(2 * m_scale);
        Vec2I pos = new(padding + m_hudPaddingX, -padding);
        
        var activeLayout = GetActiveStatusBarLayout();
        int offsetY = 0;
        if (activeLayout != null)
        {
            offsetY = activeLayout.FullscreenRender ? 0 : (int)(StatusBarSize * doomScale);
        }
        pos.Y -= offsetY;

        string text = World.MapInfo.GetDisplayNameWithPrefix(World.ArchiveCollection.Language);
        hud.Text(text, m_hudMessageFont, m_mapHeaderFontSize, pos, both: Align.BottomLeft);
    }

    private void DrawPause(IHudRenderContext hud)
    {
        if (!WorldStatic.World.DrawPause)
            return;

        hud.DoomVirtualResolution(m_virtualDrawPauseAction, hud);
    }

    private void VirtualDrawPause(IHudRenderContext hud)
    {
        hud.Image("M_PAUSE", (0, 8), both: Align.TopMiddle);
    }

    private void DrawStatInfo(IHudRenderContext hud, bool automapVisible, Vec2I start, ref int topRightY, 
        bool suppressStats = false, bool suppressTime = false)
    {
        if (!m_config.Hud.ShowStats && (!automapVisible || !m_config.Hud.AutoMap.ShowStats))
            return;

        start.X = -m_padding - m_hudPaddingX;
        Vec2I labelPos = start;
        
        if (!suppressStats)
        {
            int maxLabelWidth = 0;
            int maxValueWidth = 0;
            var align = Align.TopRight;

            if (HasTicks)
            {
                for (int i = 0; i < m_renderStats.Length; i++)
                {
                    var renderStat = m_renderStats[i];
                    renderStat.String.Clear();
                    (int current, int max) = renderStat.GetValues(World);
                    renderStat.String = AppendStatString(renderStat.String, current, max);
                    renderStat.RenderLabel = SetRenderableString(renderStat.Label, renderStat.RenderLabel, m_hudInfoFont, m_infoFontSize, useDoomScale: false);
                    renderStat.RenderValue = SetRenderableString(renderStat.String.AsSpan(), renderStat.RenderValue, m_hudInfoFont, m_infoFontSize,
                        GetStatColor(current, max), useDoomScale: false);
                }
            }

            for (int i = 0; i < m_renderStats.Length; i++)
            {
                var renderStat = m_renderStats[i];
                maxLabelWidth = Math.Max(renderStat.RenderLabel.DrawArea.Width, maxLabelWidth);
                maxValueWidth = Math.Max(renderStat.RenderValue.DrawArea.Width, maxValueWidth);
            }
            labelPos.X = -(maxValueWidth + m_padding + m_hudPaddingX);
            for (int i = 0; i < m_renderStats.Length; i++)
            {
                var renderStat = m_renderStats[i];
                if (!renderStat.ShouldRender(World))
                    continue;
                hud.Text(renderStat.RenderLabel, labelPos, both: align, alpha: m_hudAlpha);
                labelPos.Y += renderStat.RenderLabel.DrawArea.Height;
            }

            labelPos = start;

            for (int i = 0; i < m_renderStats.Length; i++)
            {
                var renderStat = m_renderStats[i];
                if (!renderStat.ShouldRender(World))
                    continue;
                hud.Text(renderStat.RenderValue, labelPos, both: align, alpha: m_hudAlpha);
                labelPos.Y += renderStat.RenderValue.DrawArea.Height;
            }
            labelPos.Y += m_padding;
        }

        if (!suppressTime)
        {
            if (HasTicks)
            {
                TimeSpan ts = TimeSpan.FromSeconds(World.LevelTime / 35);
                m_timeString.Clear();
                m_timeString.Append(ts.Hours, 2);
                m_timeString.Append(':');
                m_timeString.Append(ts.Minutes, 2);
                m_timeString.Append(':');
                m_timeString.Append(ts.Seconds, 2);

                SetRenderableString(m_timeString.AsSpan(), m_renderTimeString, m_hudInfoFont, m_infoFontSize, useDoomScale: false);
            }

            hud.Text(m_renderTimeString, labelPos, both: Align.TopRight, alpha: m_hudAlpha);
            labelPos.Y += m_renderTimeString.DrawArea.Height;
        }

        topRightY = labelPos.Y;
    }

    private static SpanString AppendStatString(SpanString str, int current, int max)
    {
        str.Append(current);
        if (max == int.MinValue)
            return str;
        str.Append(" / ");
        str.Append(max);
        return str;
    }

    private Box2I GetNativeDrawBox()
    {
        if (Renderer.GetNativeLetterBoxes(m_config, m_viewport, out var left, out var right))
            return new Box2I(new Vec2I(left.Max.X, left.Min.Y), new Vec2I(right.Min.X, right.Max.Y));

        return new Box2I(new Vec2I(0, 0), new Vec2I(m_viewport.Width, m_viewport.Height));
    }

    private void DrawHudEffects(IHudRenderContext hud)
    {
        if (!WorldStatic.World.DrawHud || (ShaderVars.PaletteColorMode && !m_config.Window.PaletteTrueColorOverlay))
            return;

        var box = GetNativeDrawBox();
        IPowerup? powerup = Player.Inventory.PowerupEffectColor;
        if (powerup is { DrawColor: not null, DrawPowerupEffect: true })
        {
            var alpha = powerup.DrawAlpha;
            if (powerup.PowerupType == PowerupType.Strength)
                alpha *= (float)m_config.Game.BerserkIntensity.Value;
            else if (powerup.PowerupType == PowerupType.IronFeet)
                alpha *= (float)m_config.Game.RadSuitIntensity.Value;

            hud.Clear(box, powerup.DrawColor.Value, alpha);
        }

        var invuln = Player.Inventory.PowerupEffectColorMap;
        if (m_config.Render.AlternativeInvulnerabilityOverlay && invuln is { PowerupType: PowerupType.Invulnerable, DrawPowerupEffect: true })
        {
            var customColor = m_config.Render.AlternativeInvulnerabilityColor.Value;
            hud.Clear(box, new Color((byte)customColor.X, (byte)customColor.Y, (byte)customColor.Z), 0.15f);
        }
        
        if (Player.BonusCount > 0)
        {
            const float PickupScaleAmount = 3f;
            var pickupScale = (Player.BonusCount + 7) / PickupScaleAmount;
            pickupScale *= 1 / PickupScaleAmount;
            hud.Clear(box, PickupColor, Math.Min(pickupScale, 0.2f));
        }

        if (Player.DamageCount > 0)
        {
            const float DamageScaleAmount = 8f;
            var damageScale = Math.Min(Player.DamageCount + 7, 100) / DamageScaleAmount;
            damageScale *= 1 / DamageScaleAmount;
            hud.Clear(box, DamageColor, Math.Min(damageScale, 0.89f) * (float)m_config.Game.PainIntensity);
        }
    }

    private void DrawFPS(IHudRenderContext hud, ref int topRightY)
    {
        if (!m_config.Hud.ShowFPS && !m_config.Hud.ShowMinMaxFPS)
            return;

        if (m_config.Hud.ShowFPS)
            DrawFpsValue(hud, "", m_fpsTracker.AverageFramesPerSecond, ref topRightY, m_fpsString, m_renderFpsString);

        if (m_config.Hud.ShowMinMaxFPS)
        {
            DrawFpsValue(hud, "Max ", m_fpsTracker.MaxFramesPerSecond, ref topRightY, m_fpsMaxString, m_renderFpsMaxString);
            DrawFpsValue(hud, "Min ", m_fpsTracker.MinFramesPerSecond, ref topRightY, m_fpsMinString, m_renderFpsMinString);
        }

        topRightY += m_padding;
    }

    void DrawFpsValue(IHudRenderContext hud, string prefix, double fps, ref int y, SpanString str, RenderableString renderableString)
    {
        str.Clear();
        str.Append(prefix);
        str.Append("FPS: ");
        str.Append($"{Math.Min((int)Math.Round(fps), 9999),4:####}");

        SetRenderableString(str.AsSpan(), renderableString, m_hudInfoFont, m_infoFontSize, useDoomScale: false);
        hud.Text(renderableString, (-m_padding - m_hudPaddingX, y), both: Align.TopRight, alpha: m_hudAlpha);

        y += renderableString.DrawArea.Height + FpsMessageSpacing;
    }

    private void DrawPosition(IHudRenderContext hud, ref int topRightY)
    {
        if (!Player.Cheats.IsCheatActive(Cerulion.World.Cheats.CheatType.ShowPosition))
            return;

        var player = Player.World.GetCameraPlayer();
        var velocity = player.CalcLastVelocity();
        DrawCoordinate(hud, "X", player.Position.X, ref topRightY);
        DrawCoordinate(hud, "Y", player.Position.Y, ref topRightY);
        DrawCoordinate(hud, "Z", player.Position.Z, ref topRightY);
        DrawCoordinate(hud, "A", player.AngleRadians % Math.PI * 180 / MathHelper.Pi, ref topRightY);
        DrawCoordinate(hud, "P", player.PitchRadians % Math.PI * 180 / MathHelper.Pi, ref topRightY);
        DrawCoordinate(hud, "VX", velocity.X, ref topRightY);
        DrawCoordinate(hud, "VY", velocity.Y, ref topRightY);
        DrawCoordinate(hud, "VZ", velocity.Z, ref topRightY);
        topRightY += m_padding;
    }

    void DrawCoordinate(IHudRenderContext hud, string axis, double position, ref int y)
    {
        hud.Text($"{axis}: {Math.Floor(position * 10000) / 10000,9:#####.000}", FixedNumberFont, m_infoFontSize,
            (-m_padding - m_hudPaddingX, y), out Dimension area, TextAlign.Right, both: Align.TopRight,
            color: Color.White, alpha: m_hudAlpha);
        y += area.Height + FpsMessageSpacing;
    }

        
    private void DrawBottomHud(IHudRenderContext hud, bool automapVisible, StatusBarLayoutDef? activeLayout)
    {
        if (!WorldStatic.World.DrawHud)
            return;

        // A scripted bar that overrides Draw owns the bar, so the engine's own bar is
        // skipped rather than drawn underneath it.
        if (World.ScriptStatusBarReplacesNative)
            return;

        if (activeLayout == null) 
            return;

        bool isWidescreen = hud.WindowDimension.AspectRatio > 4.0f / 3.0f;
        bool isCompact = hud.WindowDimension.AspectRatio < 4.0f / 3.0f;
        int fps = (int)Math.Round(m_fpsTracker.AverageFramesPerSecond);

        SpanString? consoleMsg = null;
        var msg = m_console.GetFirstMessageNotCentered();
        if (msg != null && Ticker.NanoTime() - msg.TimeNanos < Constants.MaxMessageVisibleTimeNanos)
        {
            if (msg.StackCount > 1)
            {
                var worldMsg = new WorldMessage(msg.Message, 1.0f, msg.StackCount);
                consoleMsg = GetRenderMessageWithCount(worldMsg, m_hudMessageSpan);
            }
            else
            {
                m_hudMessageSpan.Clear();
                m_hudMessageSpan.Append(msg.Message);
                consoleMsg = m_hudMessageSpan;
            }
        }

        var context = new StatusBarContext(World, Player, World.MapInfo, activeLayout, automapVisible, isWidescreen, isCompact, fps,
            consoleMsg, Player.Inventory.HasItemOfClass(Inventory.BackPackBaseClassName), HasTicks);
        m_statusBarRenderer.Draw(hud, activeLayout, context, m_hudPaddingX);
    }
    
    private void DrawWeapon(IHudRenderContext hud, HudRenderContext hudContext)
    {
        if (!WorldStatic.World.DrawHud)
            return;

        // A script camera is not the player's eyes, so the reference draws no weapon,
        // flash or targeter while the view is elsewhere (hw_weapon.cpp requires the
        // view camera to have a player).
        if (Player.ViewEntity.PlayerObj == null)
            return;

        // A mod can layer a sprite on a player that has no weapon at all, so only the
        // completely empty table is nothing to draw.
        if (Player.AnimationWeapon == null && Player.PSprites.Count == 0)
            return;

        // When using palette mode disable boom colormaps for weapons
        if (ShaderVars.PaletteColorMode)
            hudContext.DrawColorMap = true;
        else
            hudContext.DrawColorMap = Player.DrawInvulnerableColorMap();
            
        IPowerup? powerup = Player.Inventory.GetPowerup(PowerupType.Invisibility);
        if (powerup is { DrawPowerupEffect: true })
            hudContext.DrawFuzz = true;

        // Push the gun sprite up based on the status bar height. A scripted bar
        // that owns the HUD reports its own height, so the weapon clears it instead
        // of clearing the native layout it is no longer drawing.
        int yOffset = HudView.GetWeaponOffset(GetActiveStatusBarLayout());
        if (World.ScriptStatusBarReplacesNative)
        {
            ZRenderFrame scriptFrame = BuildRenderFrame();
            yOffset = World.ScriptStatusBarWeaponOffset(new HudScreenTarget(hud), in scriptFrame, hud.Height);
        }

        // Every layer, in ascending id: the weapon is 1, its flash 1000, and a mod's
        // overlays draw above both unless it picked a lower id.
        foreach (PSprite sprite in Player.PSprites.Layers)
        {
            if (sprite.IsEmpty || IsFinishedPSprite(sprite))
                continue;

            DrawHudPSprite(hud, sprite, yOffset);
        }

        hudContext.DrawColorMap = false;
        hudContext.DrawFuzz = false;
    }

    /// <summary>
    /// True for a layer whose state chain ended: the frame machine leaves a layer on
    /// its <c>Stop</c> frame instead of clearing it, which is the same rule the flash
    /// layer always used. A <c>-1</c> tic frame is deliberately held forever and keeps
    /// drawing.
    /// </summary>
    private static bool IsFinishedPSprite(PSprite sprite) =>
        sprite.State.Frame.BranchType == ActorStateBranch.Stop && sprite.State.Frame.Ticks != -1;

    private static short GetLightLevel(Player player)
    {
        if (Sector3D.TryGetValidViewLightSector3D(player, out var lightSector3D))
            return lightSector3D.LightLevel;

        var sector = player.Sector.GetRenderSector(player.Sector, player.Position.Z + player.ViewHeight);
        return (short)((sector.SetTransferFloorLightSector.LightLevel + sector.SetTransferCeilingLightSector.LightLevel) / 2);
    }

    private void DrawHudPSprite(IHudRenderContext hud, PSprite sprite, int yOffset)
    {
        if (Player.IsChaseCamera())
            return;

        FrameState frameState = sprite.State;
        string spriteName = sprite.Id is PSpriteLayers.Weapon or PSpriteLayers.Flash
            ? GetHudWeaponSpriteString(frameState, sprite.Id == PSpriteLayers.Flash)
            : GetPSpriteSpriteName(hud, frameState);

        if (!hud.Textures.TryGet(spriteName, out var handle, SpriteLookupNamespace))
        {
            // The weapon buffers build `SPRTA0`, which a weapon sprite shipped with
            // rotations does not have. The sprite table names the frame's first
            // rotation, which is what a psprite draws; overlays already came from it.
            string tableName = GetPSpriteSpriteName(hud, frameState);
            if (tableName == spriteName || !hud.Textures.TryGet(tableName, out handle, SpriteLookupNamespace))
                return;

            spriteName = tableName;
        }

        if (!hud.ArchiveCollection.TryGetWeaponFullBrightLookup(frameState.Frame, spriteName, out var brightmap))
            brightmap = hud.ArchiveCollection.GetBrightmapFor(spriteName, ResourceNamespace.Sprites);
        
        int lightLevel;
        int colorMapIndex;
        bool disableFullbright = brightmap?.DisableFullbright == true;
        if ((frameState.Frame.Properties.Bright && !disableFullbright) || Player.DrawFullBright())
        {
            lightLevel = 255;
            colorMapIndex = 0;
        }
        else
        {
            int extraLight = Player.GetExtraLightRender();
            lightLevel = GetLightLevel(Player);
            colorMapIndex = GLHelper.ColorMapIndex(lightLevel, extraLight);
            lightLevel = GLHelper.DoomLightLevelToColor(lightLevel, extraLight);
        }

        if (Player.HasLightAmp())
            colorMapIndex = Constants.ColorMapIndex.LightAmp;

        var camera = World.GetCameraPlayer().GetCamera(m_lastTickInfo.Fraction);
        var colorMixUniforms = Renderer.GetColorMix(Player, camera);
        var colorMix = colorMixUniforms.Global;

        if (colorMixUniforms.Sector != Vec3F.One)
            colorMix = colorMixUniforms.Sector;

        var lightLevelColor =
            ((byte)Math.Min(lightLevel * colorMix.X, 255),
            (byte)Math.Min(lightLevel * colorMix.Y, 255),
            (byte)Math.Min(lightLevel * colorMix.Z, 255));

        var offset = handle.Offset;
        offset.Y += yOffset;
        offset = TranslateDoomOffset(offset);
        var hudBox = GetInterpolatePSpriteBox(hud, handle, offset, sprite);

        hud.Image(spriteName, hudBox, color: lightLevelColor, alpha: (float)sprite.Alpha,
            colorMapIndex: colorMapIndex, resourceNamespace: SpriteLookupNamespace, brightmap: brightmap);
    }

    /// <summary>
    /// The lump name of a mod's overlay frame. The weapon and its flash reuse the two
    /// cached buffers below; an overlay asks the sprite table instead, because a psprite
    /// always draws rotation 0 and a sprite that has rotations stores its first one
    /// under a different lump name (<c>PLAYA1</c>, not <c>PLAYA0</c>).
    /// </summary>
    private static string GetPSpriteSpriteName(IHudRenderContext hud, in FrameState frameState)
    {
        SpriteDefinition? spriteDefinition = frameState.Frame.SpriteIndex >= 0
            ? hud.ArchiveCollection.TextureManager.GetSpriteDefinition(frameState.Frame.SpriteIndex)
            : null;
        if (spriteDefinition != null && frameState.Frame.Frame < SpriteDefinition.MaxFrames)
        {
            SpriteRotation? rotation = spriteDefinition.Rotations[frameState.Frame.Frame, 0];
            if (rotation != null)
                return rotation.Texture.Name;
        }

        return frameState.Frame.Sprite + (char)(frameState.Frame.Frame + 'A') + "0";
    }

    private HudBox GetInterpolatePSpriteBox(IHudRenderContext hud, IRenderableTextureHandle handle, Vec2I offset,
        PSprite sprite)
    {
        Vec2D scale = GetDoomScale(hud, out int centeredOffsetX);

        // Layer 1's offset is the weapon offset itself, so it must not be added twice.
        // Its bob is added here because the engine has always drawn the weapon at its
        // offset plus the bob, and the layer's own flags are not what decides that.
        bool addWeapon = (sprite.Flags & PSpriteFlags.AddWeapon) != 0 && sprite.Id != PSpriteLayers.Weapon;
        bool addBob = sprite.Id == PSpriteLayers.Weapon || (sprite.Flags & PSpriteFlags.AddBob) != 0;

        var previous = new Vec2D(sprite.PreviousX, sprite.PreviousY);
        var current = new Vec2D(sprite.X, sprite.Y);

        if (addWeapon)
        {
            previous += Player.PrevWeaponOffset;
            current += Player.WeaponOffset;
        }

        if (addBob)
        {
            previous += Player.PrevWeaponBobOffset;
            current += Player.WeaponBobOffset;
        }

        int width = Math.Max((int)Math.Round(handle.Dimension.Width * sprite.Scale.X), 1);
        int height = Math.Max((int)Math.Round(handle.Dimension.Height * sprite.Scale.Y), 1);

        var prevBox = TranslateDoomImageDimensions(offset.X + previous.X,
            offset.Y + previous.Y,
            width,
            height,
            scale);

        var box = TranslateDoomImageDimensions(offset.X + current.X,
            offset.Y + current.Y,
            width,
            height,
            scale);

        var prevBoxMin = prevBox.Min.Double;
        var prevBoxMax = prevBox.Max.Double;
        var boxMin = box.Min.Double;
        var boxMax = box.Max.Double;
        var interpolatedMin = prevBoxMin.Interpolate(boxMin, m_lastTickInfo.Fraction).Int;
        var interpolatedMax = prevBoxMax.Interpolate(boxMax, m_lastTickInfo.Fraction).Int;

        var centeredOffset = new Vec2I(centeredOffsetX, 0);
        return new HudBox(interpolatedMin + centeredOffset, interpolatedMax + centeredOffset);
    }

    private static HudBox TranslateDoomImageDimensions(double x, double y, int width, int height, Vec2D scale)
    {
        var start = (new Vec2D(x, y) * scale).Int;
        var end = (new Vec2D(x + width, y + height) * scale).Int;
        return new HudBox((start.X, start.Y), (end.X, end.Y));
    }

    private static Vec2D GetDoomScale(IHudRenderContext ctx, out int centeredOffsetX)
    {
        var dimension = ctx.Dimension;
        var virtualDimensions = new Dimension(320, 200);
        if (dimension == virtualDimensions)
        {
            centeredOffsetX = 0;
            return new Vec2D(1, 1);
        }

        double viewWidth = ctx.Dimension.Height * Constants.DoomVirtualAspectRatio;
        double scaleWidth = viewWidth / virtualDimensions.Width;
        double scaleHeight = ctx.Dimension.Height / (double)virtualDimensions.Height;
        var scale = new Vec2D(scaleWidth, scaleHeight);
        centeredOffsetX = (ctx.Dimension.Width - (int)(virtualDimensions.Width * scale.X)) / 2;
        return scale;
    }

    private string GetHudWeaponSpriteString(FrameState frameState, bool flash)
    {
        string sprite = flash ? m_weaponFlashSprite : m_weaponSprite;
        SpanString spriteSpan = flash ? m_weaponFlashSpriteSpan : m_weaponSpriteSpan;
        int oldLength = spriteSpan.Length;
        spriteSpan.Clear();
        spriteSpan.Append(frameState.Frame.Sprite);
        spriteSpan.Append((char)(frameState.Frame.Frame + 'A'));
        spriteSpan.Append('0');

        // This buffer string needs to have the exact length of the sprite. All these lookups are dependent on GetHashCode which changes with string.Length...
        int newLength = spriteSpan.Length;
        if (newLength != oldLength)
        {
            string exactSpriteString = StringBuffer.ToStringExact(sprite);
            if (!ReferenceEquals(exactSpriteString, sprite))
                StringBuffer.FreeString(sprite);
            if (flash)
                m_weaponFlashSprite = exactSpriteString;
            else
                m_weaponSprite = exactSpriteString;
        }
        else
        {
            StringBuffer.Clear(sprite);
            StringBuffer.Append(sprite, spriteSpan.AsSpan());
        }

        return sprite;
    }
    
    private void DrawCrosshair(IHudRenderContext hud)
    {
        // A chase camera has no crosshair, and neither does a view drawn from a camera
        // that has no player: the reference's crosshair asks `CPlayer.camera.player`.
        if (Player.IsChaseCamera() || Player.ViewEntity.PlayerObj == null)
            return;

        // A bar that draws its own crosshair owns it, the same way overriding Draw
        // takes over the bar itself.
        if (World.ScriptStatusBarReplacesNative && World.ScriptStatusBarHasCustomCrosshair)
        {
            DrawScriptCrosshair(hud);
            return;
        }

        int Width = Math.Max((int)(1 * m_scale), 1);
        int HalfWidth = Math.Max(Width / 2, 1);
        int Length = (int)(5 * m_scale * m_config.Hud.CrosshairScale.Value);

        Color color;
        var target = Player.CrosshairTarget.Get();
        bool hasTarget = target != null;
        bool shouldShrink = m_config.Hud.CrosshairTargetShrink.Value && hasTarget;
        int crosshairLength = shouldShrink ? (int)(Length * 0.8f) : Length;

        if (m_config.Hud.CrosshairHealthIndicator.Value)
        {
            // If the crosshair color and crosshair target color are not the same, then the player clearly wants it to change color
            // if we've detected a target.  Else, render a health indicator using hue angle (240 is blue, 120 green, 0 red).
            color = hasTarget && m_config.Hud.CrosshairColor != m_config.Hud.CrosshairTargetColor
                ? ToColor(m_config.Hud.CrosshairTargetColor.Value)
                : GetPlayerHealthColor(Player);                
        }
        else
        {
            color = hasTarget ? ToColor(m_config.Hud.CrosshairTargetColor.Value) : ToColor(m_config.Hud.CrosshairColor);
        }

        if (m_config.Hud.CrosshairTargetHealthIndicator.Value && target != null)
            color = GetEnemyTargetColor(target);

        int totalCrosshairLength = crosshairLength * 2;
        if (Width == 1)
            totalCrosshairLength += 1;

        Vec2I center = m_viewport.Vector / 2;
        center -= HudView.GetViewPortOffset(GetActiveStatusBarLayout(), m_viewport);

        Vec2I horizontal = center - new Vec2I(crosshairLength, HalfWidth);
        Vec2I vertical = center - new Vec2I(HalfWidth, crosshairLength);

        if (Width == 1)
        {
            vertical.X += 1;
            horizontal.Y += 1;
        }
        else
        {
            HalfWidth *= 2;
        }

        float alpha = 1f - (float)m_config.Hud.CrosshairTransparency;
        var lengthFraction = totalCrosshairLength;
        switch (m_config.Hud.CrosshairType.Value)
        {
            case CrosshairStyle.Cross1:
                lengthFraction /= 3;
                hud.FillBox((horizontal.X, horizontal.Y, horizontal.X + lengthFraction, horizontal.Y + HalfWidth), color, alpha: alpha);
                hud.FillBox((horizontal.X + totalCrosshairLength - lengthFraction, horizontal.Y, horizontal.X + totalCrosshairLength, horizontal.Y + HalfWidth), color, alpha: alpha);
                hud.FillBox((vertical.X, vertical.Y, vertical.X + HalfWidth, vertical.Y + lengthFraction), color, alpha: alpha);
                hud.FillBox((vertical.X, vertical.Y + totalCrosshairLength - lengthFraction, vertical.X + HalfWidth, vertical.Y + totalCrosshairLength), color, alpha: alpha);
                break;
            case CrosshairStyle.Cross2:
                lengthFraction = lengthFraction / 2 - 2;
                hud.FillBox((horizontal.X, horizontal.Y, horizontal.X + lengthFraction, horizontal.Y + HalfWidth), color, alpha: alpha);
                hud.FillBox((horizontal.X + totalCrosshairLength - lengthFraction, horizontal.Y, horizontal.X + totalCrosshairLength, horizontal.Y + HalfWidth), color, alpha: alpha);
                hud.FillBox((vertical.X, vertical.Y, vertical.X + HalfWidth, vertical.Y + lengthFraction), color, alpha: alpha);
                hud.FillBox((vertical.X, vertical.Y + totalCrosshairLength - lengthFraction, vertical.X + HalfWidth, vertical.Y + totalCrosshairLength), color, alpha: alpha);
                break;
            case CrosshairStyle.Cross3:
                hud.FillBox((horizontal.X, horizontal.Y, horizontal.X + totalCrosshairLength, horizontal.Y + HalfWidth), color, alpha: alpha);
                hud.FillBox((vertical.X, vertical.Y, vertical.X + HalfWidth, vertical.Y + totalCrosshairLength), color, alpha: alpha);
                break;
            case CrosshairStyle.Dot:
                var size = shouldShrink ? 1 : 1.5;
                totalCrosshairLength = Math.Max((int)(size * m_scale * m_config.Hud.CrosshairScale.Value), 1);
                hud.FillBox((center.X, center.Y, center.X + totalCrosshairLength, center.Y + totalCrosshairLength), color, alpha: alpha);
                break;
        }
    }

    private static Color GetPlayerHealthColor(Player player)
    {
        return Color.FromHSV((int)(Math.Clamp(player.Health, 0, 200) * 1.2f), 100, 100);
    }

    private static Color GetEnemyTargetColor(Entity entity)
    {
        var normalizedHealth = Math.Clamp(entity.Health / (float)entity.Properties.Health, 0f, 1f);
        // Scale health so that lower health enemies can show red
        var scale = MathF.Pow(normalizedHealth, 0.4f);
        return Color.FromHSV((int)(normalizedHealth * 120f * scale), 100, 100);
    }

    private static Color ToColor(CrossColor c) => c switch
    {
        CrossColor.Green => Color.LawnGreen,
        CrossColor.Blue => Color.Blue,
        CrossColor.Red => Color.Red,
        CrossColor.Yellow => Color.Yellow,
        _ => Color.White
    };

    private static Color GetStatColor(int current, int total)
    {
        if (current >= total && total != int.MinValue)
            return Color.LightGreen;
        return Color.White;
    }

    private RenderableString SetRenderableString(ReadOnlySpan<char> charSpan, RenderableString renderableString, string font, int fontSize, Color? drawColor = null,
        bool useDoomScale = true)
    {
        if (!HasTicks)
            return renderableString;

        renderableString.Set(charSpan, GetFontOrDefault(font),
            fontSize, drawColor: drawColor);
        if (useDoomScale)
            renderableString.DrawArea = new(renderableString.DrawArea.Width, (int)(renderableString.DrawArea.Height * DoomVerticalScale));
        return renderableString;
    }

    private bool HasTicks => m_lastTickInfo.Ticks > 0;

    private void DrawRecentConsoleMessages(IHudRenderContext hud)
    {
        int maxHudMessages = m_config.Hud.MaxMessages.Value;

        long currentNanos = Ticker.NanoTime();
        int messagesDrawn = 0;
        int offsetY = TopOffset;

        // We want to draw the ones that are less recent at the top first,
        // so when we iterate and see most recent to least recent, pushing
        // most recent onto the stack means when we iterate over this we
        // will draw the later ones at the top. Otherwise if we were to do
        // forward iteration without the stack, then they get drawn in the
        // reverse order and fading begins at the wrong end.

        long lastMessageTime = 0;
        lock (m_console.Messages)
        {
            LinkedListNode<ConsoleMessage>? node = m_console.Messages.First;
            while (node != null)
            {
                ConsoleMessage msg = node.Value;
                node = node.Next;
                
                if (msg.IsCentered)
                    continue;

                if (messagesDrawn >= maxHudMessages || MessageTooOldToDraw(msg, World, m_console, m_parent.OptionsLastClosedNanos))
                    break;

                long timeSinceMessage = currentNanos - msg.TimeNanos;
                if (timeSinceMessage > Constants.MaxMessageVisibleTimeNanos || m_parent.ConsoleLayer != null)
                    break;
                                
                m_messages.Add(new(msg.Message, CalculateFade(timeSinceMessage), msg.StackCount));
                messagesDrawn++;
                lastMessageTime = timeSinceMessage;
            }

            int fontSize = (int)(1.25 * hud.GetFontMaxHeight(m_hudMessageFont));
            int slideOffsetY = m_messages.Count <= 1 ? 0 : CalculateSlide(hud, lastMessageTime);
            var scale = GetDoomScale(hud, out _);
            var width = m_config.Hud.Width.Value * 320.0 * scale.X / m_scale;

            if (m_config.Hud.Width.Value == 0)
                width = hud.Dimension.Width / m_scale;

            for (int i = m_messages.Count - 1; i >= 0; i--)
            {
                var msg = m_messages[i];
                var renderMessageString = msg.Message;
                var renderMessageLength = msg.Message.Length;
                if (msg.MessageCount > 1)
                {
                    var renderMessage = GetRenderMessageWithCount(msg, m_renderMessageSpan);
                    StringBuffer.Clear(m_renderMessageBufferString);
                    m_renderMessageBufferString = StringBuffer.Append(m_renderMessageBufferString, renderMessage.AsSpan());
                    renderMessageString = m_renderMessageBufferString;
                    renderMessageLength = StringBuffer.StringLength(m_renderMessageBufferString);
                }

                hud.LineWrap(renderMessageString, m_hudMessageFont, fontSize, (int)width, m_lineWrapStrings, out int _, length: renderMessageLength);

                foreach (var line in m_lineWrapStrings)
                {
                    hud.Text(line.Source.AsSpan(line.Start, line.Length), m_hudMessageFont, fontSize, (LeftOffset + m_hudPaddingX, offsetY + slideOffsetY),
                        out Dimension drawArea, window: Align.TopLeft, scale: m_scale, alpha: msg.Alpha * m_hudAlpha);
                    offsetY += drawArea.Height + MessageSpacing;
                }               
            }

            m_messages.Clear();
        }
    }

    private static SpanString GetRenderMessageWithCount(WorldMessage msg, SpanString spanString)
    {
        spanString.Clear();
        spanString.Append(msg.Message);
        spanString.Append(" (x");
        spanString.Append(msg.MessageCount);
        spanString.Append(')');
        return spanString;
    }

    private void DrawCenterMessages(IHudRenderContext hud)
    {
        ConsoleMessage? centerMsg = null;
        long currentNanos = Ticker.NanoTime();
        
        lock (m_console.Messages)
        {
            var node = m_console.Messages.First;
            while (node != null)
            {
                var msg = node.Value;

                if (currentNanos - msg.TimeNanos > Constants.MaxMessageVisibleTimeNanos)
                    break;

                if (msg.IsCentered)
                {
                    centerMsg = msg;
                    break;
                }
                node = node.Next;
            }
        }

        if (centerMsg == null)
            return;

        long timeSinceMessage = currentNanos - centerMsg.TimeNanos;
        float alpha = CalculateFade(timeSinceMessage);
        
        int yPos = m_viewport.Height / 3;

        hud.LineWrap(centerMsg.Message, m_hudMessageFont, m_infoFontSize, m_viewport.Width, m_lineWrapStrings, out _);

        foreach (var line in m_lineWrapStrings)
        {
            hud.Text(line.Source.AsSpan(line.Start, line.Length), m_hudMessageFont, m_infoFontSize, (0, yPos),
                out Dimension drawArea, both: Align.TopMiddle, alpha: alpha * m_hudAlpha);
            yPos += drawArea.Height + MessageSpacing;
        }
    }

    private static bool MessageTooOldToDraw(ConsoleMessage msg, WorldBase world, CerulionConsole console, long optionsLastClosedNanos)
    {
        if (optionsLastClosedNanos > msg.TimeNanos)
            return true;

        return msg.TimeNanos < world.CreationTimeNanos || msg.TimeNanos < console.LastClosedNanos;
    }

    private int CalculateSlide(IHudRenderContext hud, long timeSinceMessage)
    {
        const long SlideNanoRange = Constants.MaxMessageVisibleTimeNanos - MessageTransitionSpan;
        if (timeSinceMessage < SlideNanoRange)
            return 0;

        var dim = hud.MeasureText("I", m_hudMessageFont, 8);
        double frac = 1.0 - (double)(Constants.MaxMessageVisibleTimeNanos - timeSinceMessage) / MessageTransitionSpan;
        return (int)(-(dim.Height + MessageSpacing) * frac * m_config.Hud.GetHudScaled(1));
    }

    private static float CalculateFade(long timeSinceMessage)
    {
        const long OpaqueNanoRange = Constants.MaxMessageVisibleTimeNanos - MessageTransitionSpan;
        if (timeSinceMessage < OpaqueNanoRange)
            return 1.0f;

        double fractionIntoFadeRange = (double)(timeSinceMessage - OpaqueNanoRange) / MessageTransitionSpan;
        return 1.0f - (float)fractionIntoFadeRange;
    }
}
