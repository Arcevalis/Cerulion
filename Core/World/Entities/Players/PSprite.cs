using Cerulion.Geometry.Vectors;
using Cerulion.World.Entities.Definition;
using Cerulion.World.Entities.Definition.States;
using Cerulion.World.Entities.Inventories;

namespace Cerulion.World.Entities.Players;

/// <summary>
/// The layer ids the engine itself uses, with the reference's values. Layer 0 is
/// not a real layer: the reference uses it to mean "the layer the running frame
/// belongs to", which this engine reads as the weapon layer.
/// </summary>
public static class PSpriteLayers
{
    public const int StrifeHands = -1;
    public const int Weapon = 1;
    public const int Flash = 1000;
    public const int TargetCenter = int.MaxValue - 2;
    public const int TargetLeft = int.MaxValue - 1;
    public const int TargetRight = int.MaxValue;
}

/// <summary>
/// The psprite flags a script can set with <c>A_OverlayFlags</c>. Only the ones the
/// renderer honours are here; the rest are accepted and stored so a script can read
/// them back.
/// </summary>
public static class PSpriteFlags
{
    public const int AddWeapon = 1 << 0;
    public const int AddBob = 1 << 1;
    public const int PowDouble = 1 << 2;
    public const int CVarFast = 1 << 3;
    public const int Alpha = 1 << 4;
    public const int RenderStyle = 1 << 5;
    public const int Flip = 1 << 6;
    public const int ForceAlpha = 1 << 7;
    public const int ForceStyle = 1 << 8;
    public const int Mirror = 1 << 9;
    public const int PlayerTranslated = 1 << 10;
    public const int PivotPercent = 1 << 11;
    public const int Interpolate = 1 << 12;

    /// <summary>What a layer a mod creates starts with, as the reference does it.</summary>
    public const int Default = AddWeapon | AddBob | CVarFast | PowDouble | PivotPercent;

    /// <summary>What a targeter layer starts with.</summary>
    public const int Target = CVarFast | PowDouble;
}

/// <summary>
/// The <c>A_OverlayOffset</c> / <c>A_OverlayScale</c> flags. <see cref="Relative"/>
/// is accepted but ignored: it is measured against the weapon's own sprite box,
/// which this engine's HUD does not model.
/// </summary>
public static class PSpriteOffsetFlags
{
    public const int KeepX = 1;
    public const int KeepY = 1 << 1;
    public const int Add = 1 << 2;
    public const int Interpolate = 1 << 3;
    public const int Relative = 1 << 4;
    public const int ZeroY = 1 << 5;
}

/// <summary>
/// One player sprite layer: the frame chain it advances through, the offset it is
/// drawn at, and the values a mod reads from <c>FindPSprite</c>.
/// </summary>
/// <remarks>
/// Layer 1 (the weapon) keeps its offset on the <see cref="Player"/>, because that
/// offset is the engine's own weapon raise/lower/bob state and the HUD interpolates
/// it there. Every other layer owns its offset here. The class owns its state, so a
/// layer can be added or removed without the weapon knowing.
/// </remarks>
public sealed class PSprite
{
    public readonly int Id;

    public readonly Player Player;

    /// <summary>The definition the layer's state labels resolve against.</summary>
    public EntityDefinition? Definition;

    /// <summary>
    /// The state owner the layer's frames run under, which is the reference's
    /// <c>DPSprite.Caller</c>: the weapon that created or last re-pointed the layer,
    /// or null when the player pawn created it (the reference stores the pawn itself
    /// there, and the two behave the same as an <c>invoker</c>). It is stamped when
    /// the layer is created or moved by <c>A_Overlay</c> and does not change as the
    /// frame chain advances.
    /// </summary>
    /// <remarks>
    /// The class whose block runs is <see cref="Definition"/>, not this: a label may
    /// resolve to another class than the caller, and the frame still belongs to the
    /// class it came from. This is only what a frame action sees as <c>invoker</c>.
    /// </remarks>
    public Weapon? Caller;

    /// <summary>The layer's animation. It is a struct, so it is a field and not a property.</summary>
    public FrameState State;

    public double Alpha = 1.0;

    public Vec2D Scale = (1, 1);

    /// <summary>The <see cref="PSpriteFlags"/> bits a mod set.</summary>
    public int Flags;

    private double m_x;
    private double m_y;
    private double m_previousX;
    private double m_previousY;

    public PSprite(int id, Player player, EntityDefinition? definition, in FrameState state)
    {
        Id = id;
        Player = player;
        Definition = definition;
        State = state;
        Flags = id >= PSpriteLayers.TargetCenter ? PSpriteFlags.Target : PSpriteFlags.Default;
    }

    /// <summary>True for the weapon layer, whose offset lives on the player.</summary>
    public bool UsesWeaponOffset => Id == PSpriteLayers.Weapon;

    /// <summary>The horizontal offset, in the 320x200 unit space the HUD draws in.</summary>
    public double X
    {
        get => UsesWeaponOffset ? Player.WeaponOffset.X : m_x;
        set
        {
            if (UsesWeaponOffset)
                Player.WeaponOffset.X = value;
            else
                m_x = value;
        }
    }

    /// <summary>The vertical offset, where 32 is the top of the screen area and 128 the bottom.</summary>
    public double Y
    {
        get => UsesWeaponOffset ? Player.WeaponOffset.Y : m_y;
        set
        {
            if (UsesWeaponOffset)
                Player.WeaponOffset.Y = value;
            else
                m_y = value;
        }
    }

    /// <summary>The offset the previous tic drew at, for the HUD interpolation.</summary>
    public double PreviousX
    {
        get => UsesWeaponOffset ? Player.PrevWeaponOffset.X : m_previousX;
        set
        {
            if (UsesWeaponOffset)
                Player.PrevWeaponOffset.X = value;
            else
                m_previousX = value;
        }
    }

    public double PreviousY
    {
        get => UsesWeaponOffset ? Player.PrevWeaponOffset.Y : m_previousY;
        set
        {
            if (UsesWeaponOffset)
                Player.PrevWeaponOffset.Y = value;
            else
                m_previousY = value;
        }
    }

    /// <summary>Drops the interpolation, so the layer is drawn where it is now.</summary>
    public void ResetInterpolation()
    {
        PreviousX = X;
        PreviousY = Y;
    }

    /// <summary>Remembers the current offset as the previous one, before a tick moves it.</summary>
    public void CopyPreviousOffset()
    {
        PreviousX = X;
        PreviousY = Y;
    }

    /// <summary>True when the layer has no frame to draw.</summary>
    public bool IsEmpty => State.Frame.IsNullFrame;

    public override string ToString() => $"PSprite({Id}, {State.Frame})";
}
