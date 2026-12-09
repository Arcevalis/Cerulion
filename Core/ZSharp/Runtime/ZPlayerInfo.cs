using System;
using Cerulion.World.Entities.Players;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The <c>PlayerInfo</c> a script sees: a handle to the player's body plus the
/// values a status bar reads every frame.
/// </summary>
/// <remarks>
/// It is a thin wrapper over the engine's <see cref="Player"/>, and it is never
/// stored by a script across worlds. This engine is single player, so there is one
/// of these and <c>consoleplayer</c> is 0.
/// </remarks>
public sealed class ZPlayerInfo
{
    private readonly Player? m_player;

    public ZPlayerInfo(Player? player)
    {
        m_player = player;
    }

    /// <summary>True when the wrapper actually refers to a player.</summary>
    public bool IsValid => m_player != null;

    /// <summary>The player's body, as a script actor handle.</summary>
    public ZEntityRef Mo => ZEntityRef.From(m_player);

    /// <summary>The health the status bar shows, which is the body's health.</summary>
    public int Health => m_player?.Health ?? 0;

    /// <summary>The armour points the status bar shows.</summary>
    public int Armor => m_player?.Armor ?? 0;

    /// <summary>
    /// The player's sprite layer with this id, or an invalid wrapper when the layer does
    /// not exist. Only a layer <c>A_Overlay</c> created, the weapon (1) or its flash
    /// (1000) exist; the check is <c>if (psp)</c>.
    /// </summary>
    public ZPSprite FindPSprite(int layer) => new(m_player?.PSprites.Find(layer));

    /// <summary>The engine player, for the code that has to reach the real object.</summary>
    internal Player? Player => m_player;

    /// <summary>
    /// Identity: two wrappers are the same player. It is here because a wrapper class has to
    /// answer the test the binder emits for <c>==</c>.
    /// </summary>
    public bool SameAs(ZPlayerInfo? other) => other != null && ReferenceEquals(m_player, other.m_player);

    public override string ToString() => m_player?.Info.Name ?? "no player";
}
