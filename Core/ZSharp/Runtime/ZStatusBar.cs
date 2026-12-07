using System;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// Base class for the generated class of one ZScript <c>BaseStatusBar</c>. It has no
/// entity: one instance exists per world, created once the world is populated, and
/// the HUD pass drives its hooks.
/// </summary>
/// <remarks>
/// A status bar is not saved. Everything it shows is derived from the player and the
/// world each frame, which is what the reference does too, so a save carries nothing
/// for it and a load rebuilds it from scratch.
/// <para>
/// The engine calls the sealed entry points; the hooks are <c>protected virtual</c>
/// and the generated class overrides them. Every entry point is guarded by
/// <see cref="ZScriptHost"/>: a fault logs <c>ZS0020</c> once and only that bar goes
/// inert, so the rest of the HUD keeps drawing.
/// </para>
/// </remarks>
public abstract class ZStatusBar : ZWorldScriptObject
{
    /// <summary>The player the bar draws for, or null before <see cref="AttachToPlayer"/>.</summary>
    public ZPlayerInfo? CPlayer { get; private set; }

    /// <summary>
    /// True when the script class overrides <c>Draw</c>, which means the script owns
    /// the status bar and the engine's own bar is not drawn.
    /// </summary>
    public bool HasCustomDraw { get; set; }

    /// <summary>
    /// True when the script class overrides <c>DrawCrosshair</c>, in which case the
    /// engine draws the script's crosshair instead of its own.
    /// </summary>
    public bool HasCustomCrosshair { get; set; }

    public void Init()
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnInit();
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    public void Tick()
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnTick();
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    public void ScreenSizeChanged()
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnScreenSizeChanged();
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    public void AttachToPlayer(ZPlayerInfo player)
    {
        CPlayer = player;

        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnAttachToPlayer(player);
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    /// <summary>
    /// Draws the bar. <paramref name="state"/> is the reference's <c>EHudState</c>:
    /// 0 for the normal bar, 1 for the fullscreen HUD.
    /// </summary>
    public void Draw(int state, double ticFrac)
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnDraw(state, ticFrac);
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    public void DrawCrosshair(double ticFrac)
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnDrawCrosshair(ticFrac);
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    /// <summary>
    /// The top edge of the bar in screen pixels from the top of the screen, which is
    /// the space the bar occupies at the bottom and what the engine keeps its own HUD
    /// out of. 0 means "the bar covers nothing".
    /// </summary>
    public int GetTopOfStatusBar()
    {
        if (IsFaulted)
            return 0;

        BeginStep();
        try
        {
            return OnGetTopOfStatusBar();
        }
        catch (Exception e)
        {
            Fault(e);
            return 0;
        }
    }

    protected virtual void OnInit()
    {
    }

    protected virtual void OnTick()
    {
    }

    protected virtual void OnScreenSizeChanged()
    {
    }

    protected virtual void OnAttachToPlayer(ZPlayerInfo player)
    {
    }

    protected virtual void OnDraw(int state, double ticFrac)
    {
    }

    protected virtual void OnDrawCrosshair(double ticFrac)
    {
    }

    protected virtual int OnGetTopOfStatusBar() => 0;
}
