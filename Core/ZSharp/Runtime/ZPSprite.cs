using System;
using Cerulion.World.Entities.Players;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The <c>PSprite</c> a script sees: a handle to one of the player's sprite layers.
/// </summary>
/// <remarks>
/// It wraps the engine's layer, so a write through it moves the same sprite the HUD
/// draws and the same chain the state machine advances. A layer that does not exist
/// yields a wrapper whose <see cref="IsValid"/> is false, which is what makes
/// <c>let p = player.FindPSprite(id); if (p)</c> work.
/// </remarks>
public sealed class ZPSprite
{
    private readonly PSprite? m_sprite;

    public ZPSprite(PSprite? sprite)
    {
        m_sprite = sprite;
    }

    public bool IsValid => m_sprite != null;

    public int ID => m_sprite?.Id ?? 0;

    /// <summary>The player the layer belongs to.</summary>
    public ZPlayerInfo Owner => new(m_sprite?.Player);

    /// <summary>
    /// The actor that owns the layer's states, which is the reference's
    /// <c>PSprite.Caller</c>: the weapon that created or re-pointed the layer (its
    /// hidden holder entity, because a weapon is an inventory item here), or the
    /// player when the player's own state did. A write maps the actor's class to the
    /// weapon this player owns, or clears the caller, which is what
    /// <c>psp.Caller = ReadyWeapon</c> does in the reference.
    /// </summary>
    public ZEntityRef Caller
    {
        get
        {
            if (m_sprite == null)
                return default;

            return m_sprite.Caller is { } weapon
                ? ZEntityRef.From(weapon.ScriptEntity)
                : ZEntityRef.From(m_sprite.Player);
        }
        set
        {
            if (m_sprite == null)
                return;

            m_sprite.Caller = value.Resolve()?.Definition.Name is { } name
                ? m_sprite.Player.Inventory.Weapons.GetWeapon(name)
                : null;
        }
    }

    public double X
    {
        get => m_sprite?.X ?? 0.0;
        set
        {
            if (m_sprite != null)
                m_sprite.X = value;
        }
    }

    public double Y
    {
        get => m_sprite?.Y ?? 0.0;
        set
        {
            if (m_sprite != null)
                m_sprite.Y = value;
        }
    }

    public double Alpha
    {
        get => m_sprite?.Alpha ?? 1.0;
        set
        {
            if (m_sprite != null)
                m_sprite.Alpha = Math.Clamp(value, 0.0, 1.0);
        }
    }

    public ZVec2 Scale
    {
        get => m_sprite is { } sprite ? new ZVec2(sprite.Scale.X, sprite.Scale.Y) : new ZVec2(1, 1);
        set
        {
            if (m_sprite != null)
                m_sprite.Scale = (value.X, value.Y);
        }
    }

    public int Tics
    {
        get => m_sprite?.State.CurrentTick ?? -1;
        set
        {
            if (m_sprite != null)
                m_sprite.State.CurrentTick = value;
        }
    }

    /// <summary>The sprite lump the layer is on, such as <c>PISF</c>.</summary>
    public string Sprite => m_sprite?.State.Frame.Sprite ?? string.Empty;

    /// <summary>The frame letter index, where 0 is A.</summary>
    public int Frame => m_sprite?.State.Frame.Frame ?? 0;

    /// <summary>
    /// Identity: two wrappers are the same layer. It is here because a wrapper class has to
    /// answer the test the binder emits for <c>==</c>.
    /// </summary>
    public bool SameAs(ZPSprite? other) => other != null && ReferenceEquals(m_sprite, other.m_sprite);

    public override string ToString() => m_sprite?.ToString() ?? "PSprite(none)";
}
