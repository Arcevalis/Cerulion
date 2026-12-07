using Cerulion.Geometry.Vectors;
using Cerulion.Maps.Specials;

namespace Cerulion.Models;

public class EntityModel
{
    public const int MidTexEntityFlag = 1 << 31;
    public const int Sector3DEntityFlag = 1 << 30;
    public string Name = string.Empty;
    public int Id;
    public int ThingId;
    public double AngleRadians;
    public EntityBoxModel Box;
    public double SpawnPointX;
    public double SpawnPointY;
    public double SpawnPointZ;
    public double VelocityX;
    public double VelocityY;
    public double VelocityZ;
    public int Health;
    public int Armor;
    public string? ArmorDefinition;
    public int FrozenTics;
    public int MoveCount;
    public int Sector;

    // Per entity render scale. Defaults to 1 for models and older saves, which
    // simply omit the fields.
    public double ScaleX = 1;
    public double ScaleY = 1;
    public double ScaleZ = 1;
    public int? Owner;
    public int? Target;
    public int? Tracer;

    public bool Refire;
    public bool MoveLinked;
    public bool Respawn;

    public int MoveDir;
    public bool BlockFloat;
    public bool? IsBlood;

    public FrameStateModel Frame;
    public EntityFlagsModel Flags;
    public int Threshold;
    public int ReactionTime;

    public int? HighSec;
    public int? LowSec;
    public int? HighEntity;
    public int? LowEntity;
    // Previously was not serialized
    public bool? OnGround;
    public double Gravity = 1;
    public float? Alpha;
    public int? RenderStyle;
    public int? MaxTargetRange;
    public int? MinMissileChance;
    public int? MeleeThreshold;
    public SpecialArgs Args;

    /// <summary>
    /// Set for a hidden inventory effect entity, which ticks script code for an
    /// actor but does not render, collide or take damage. Its owner is the actor
    /// that holds the effect.
    /// </summary>
    public bool IsInventoryEffect;
    public int InventoryEffectAmount;

    /// <summary>
    /// The serialized script fields of this entity's behavior, or null when it has
    /// none. The format belongs to the generated class, so only a build with the
    /// same script reads it.
    /// </summary>
    public byte[]? ScriptState;
}
