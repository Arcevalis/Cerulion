using System;

namespace Cerulion.World;

/// <summary>
/// How one hit scan traversal behaves. Every value beyond the first four is off by
/// default, so a weapon's bullet still stops at the first thing it meets; a script's
/// line trace turns on the ones its flags ask for.
/// </summary>
[Flags]
public enum HitScanOptions
{
    Default = 0,

    /// <summary>Keep going past an actor that was hit, so the first wall wins.</summary>
    PassThroughEntities = 1,

    DrawRail = 2,

    /// <summary>
    /// A sky surface is a surface: a two-sided sky opening and a one-sided sky plane are
    /// reported as a hit instead of being ignored. A hit scan wants the opposite, which is
    /// why this is off by default.
    /// </summary>
    NoIgnoreSky = 4,

    /// <summary>Keep going past actors of the shooter's own definition.</summary>
    ThroughSpecies = 8,

    /// <summary>Ignore a line's <c>ML_BLOCKEVERYTHING</c> flag.</summary>
    ThroughBlockingLines = 16,

    /// <summary>Ignore a line's <c>ML_BLOCKHITSCAN</c> flag.</summary>
    ThroughHitscanLines = 32,

    /// <summary>A line's <c>ML_BLOCKUSE</c> flag blocks the trace.</summary>
    BlockUse = 64,

    /// <summary>The lines that block the shooter itself also block the trace.</summary>
    BlockSelf = 128,

    /// <summary>Trace against every actor, not only the shootable ones.</summary>
    AllActors = 256,

    /// <summary>Trace against solid actors as well as shootable ones.</summary>
    SolidActors = 512
}
