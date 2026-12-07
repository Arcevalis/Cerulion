using System;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The base of every script object that belongs to a world rather than to an
/// entity: a world event handler and, from M3 on, a status bar.
/// </summary>
/// <remarks>
/// It exists so those two do not each carry their own copy of the initialize hook
/// and the budget and fault policy. Everything a subclass adds is a hook; the
/// guard around each one lives here and in <see cref="ZScriptHost"/>.
/// </remarks>
public abstract class ZWorldScriptObject : ZScriptHost
{
    private bool m_initialized;

    /// <summary>
    /// Runs the initializer once, after the object is attached to its world. A
    /// fault disables the object instead of escaping into the world tick.
    /// </summary>
    /// <remarks>
    /// Idempotent: the generated <c>OnInitialize</c> is the only place a class's field
    /// and <c>static</c> initializers run, so running it twice would reset script state
    /// that has already been built. A world that re-registers its objects cannot
    /// reach it a second time.
    /// </remarks>
    public void Initialize()
    {
        if (m_initialized || IsFaulted)
            return;

        m_initialized = true;
        BeginStep();
        try
        {
            OnInitialize();
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    /// <summary>The class's field initializers, which the generated override chains.</summary>
    protected virtual void OnInitialize()
    {
    }
}
