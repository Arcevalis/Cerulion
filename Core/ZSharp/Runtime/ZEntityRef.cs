using System;
using System.IO;
using Cerulion.Geometry.Vectors;
using Cerulion.World;
using Cerulion.World.Entities;
using NLog;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// A handle to an entity, safe to hold across tics. It stores the world id and
/// the entity id, never a reference, so a destroyed entity or a replaced world
/// reports <see cref="IsValid"/> false instead of dangling.
/// </summary>
/// <remarks>
/// Reads and writes on an invalid handle do nothing. That is deliberate: a
/// script that checks <c>if (target)</c> before using it works, and one that
/// forgets does not crash the simulation thread.
/// </remarks>
public readonly struct ZEntityRef : IEquatable<ZEntityRef>
{
    /// <summary>
    /// <c>A_Log</c> lines one behavior may write per tick. A script in a tick can
    /// call it two million times per tick before the budget stops it, which would
    /// fill the log file; the cap turns that into a single dropped-message line.
    /// </summary>
    private const int LogsPerTick = 64;

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    /// <summary>Remaining <c>A_Log</c> lines, reset by each behavior entry point.</summary>
    [ThreadStatic]
    private static int s_logBudget;

    private readonly int m_worldId;
    private readonly int m_entityId;

    internal ZEntityRef(int worldId, int entityId)
    {
        m_worldId = worldId;
        m_entityId = entityId;
    }

    public static ZEntityRef None => default;

    public static ZEntityRef From(Entity? entity)
    {
        if (entity == null || entity.IsDisposed)
            return default;

        return new ZEntityRef(entity.World.Id, entity.Id);
    }

    /// <summary>The live entity, or null when the handle is stale.</summary>
    public Entity? Resolve()
    {
        if (m_entityId <= 0)
            return null;

        // The handle deliberately does not hold a world reference: the world a
        // script handle points at is the current one, and a handle from an
        // earlier map must not keep that map alive.
        IWorld world = WorldStatic.World;
        if (world.Id != m_worldId)
            return null;

        Entity? entity = world.EntityManager.FindById(m_entityId);
        return entity is { IsDisposed: false } ? entity : null;
    }

    public bool IsValid => Resolve() != null;

    public int Health
    {
        get => Resolve()?.Health ?? 0;
        set
        {
            Entity? entity = Resolve();
            if (entity != null)
                entity.Health = value;
        }
    }

    /// <summary>Facing angle in degrees, normalized to 0..360 when read.</summary>
    public double Angle
    {
        get
        {
            Entity? entity = Resolve();
            if (entity == null)
                return 0;

            double degrees = entity.AngleRadians * (180.0 / Math.PI);
            degrees %= 360.0;
            return degrees < 0 ? degrees + 360.0 : degrees;
        }
        set
        {
            Entity? entity = Resolve();
            if (entity != null)
                entity.AngleRadians = value * (Math.PI / 180.0);
        }
    }

    /// <summary>Position in map units. Read only in M1, because writing a single component of a value type would be silently lost.</summary>
    public ZVec3 Pos
    {
        get
        {
            Entity? entity = Resolve();
            return entity == null ? ZVec3.Zero : new ZVec3(entity.Position.X, entity.Position.Y, entity.Position.Z);
        }
    }

    public ZVec3 Vel
    {
        get
        {
            Entity? entity = Resolve();
            return entity == null ? ZVec3.Zero : new ZVec3(entity.Velocity.X, entity.Velocity.Y, entity.Velocity.Z);
        }
        set
        {
            Entity? entity = Resolve();
            if (entity != null)
                entity.Velocity = new Vec3D(value.X, value.Y, value.Z);
        }
    }

    public ZEntityRef Target
    {
        get => From(Resolve()?.Target());
        set
        {
            Entity? entity = Resolve();
            if (entity != null)
                entity.SetTarget(value.Resolve());
        }
    }

    /// <summary>Collision radius in map units.</summary>
    public double Radius
    {
        get => Resolve()?.Radius ?? 0;
        set
        {
            Entity? entity = Resolve();
            if (entity != null)
                entity.Radius = value;
        }
    }

    /// <summary>Collision height in map units.</summary>
    public double Height
    {
        get => Resolve()?.Height ?? 0;
        set
        {
            Entity? entity = Resolve();
            if (entity != null)
                entity.Height = value;
        }
    }

    /// <summary>
    /// Per entity render scale. A script's <c>Scale</c> is two dimensional, the
    /// way the reference engine declares it: X stretches horizontally and Y
    /// stretches vertically. The entity itself keeps a three dimensional scale
    /// on the world axes (Z is up), so the vertical component is exchanged here
    /// and the unused third script component reads back as 1.
    /// </summary>
    public ZVec3 Scale
    {
        get
        {
            Entity? entity = Resolve();
            return entity == null ? new ZVec3(1, 1, 1) : new ZVec3(entity.Scale.X, entity.Scale.Z, 1);
        }
        set
        {
            Entity? entity = Resolve();
            if (entity != null)
                entity.Scale = new Vec3D(value.X, entity.Scale.Y, value.Y);
        }
    }

    /// <summary>The highest floor under the entity.</summary>
    public double FloorZ => Resolve()?.FloorZ ?? 0;

    /// <summary>The lowest ceiling over the entity.</summary>
    public double CeilingZ => Resolve()?.CeilingZ ?? 0;

    public bool Solid
    {
        get => Resolve()?.Flags.Solid() ?? false;
        set
        {
            Entity? entity = Resolve();
            if (entity != null)
                entity.Flags.SetSolid(value);
        }
    }

    public bool Shootable
    {
        get => Resolve()?.Flags.Shootable() ?? false;
        set
        {
            Entity? entity = Resolve();
            if (entity != null)
                entity.Flags.SetShootable(value);
        }
    }

    public bool Invisible
    {
        get => Resolve()?.Flags.Invisible() ?? false;
        set
        {
            Entity? entity = Resolve();
            if (entity != null)
                entity.Flags.SetInvisible(value);
        }
    }

    public bool Dropped
    {
        get => Resolve()?.Flags.Dropped() ?? false;
        set
        {
            Entity? entity = Resolve();
            if (entity != null)
                entity.Flags.SetDropped(value);
        }
    }

    public bool Special
    {
        get => Resolve()?.Flags.Special() ?? false;
        set
        {
            Entity? entity = Resolve();
            if (entity != null)
                entity.Flags.SetSpecial(value);
        }
    }

    public bool IsMonster
    {
        get => Resolve()?.Flags.IsMonster() ?? false;
        set
        {
            Entity? entity = Resolve();
            if (entity != null)
                entity.Flags.SetIsMonster(value);
        }
    }

    public ZEntityRef Owner
    {
        get => From(Resolve()?.Owner());
        set
        {
            Entity? entity = Resolve();
            if (entity != null)
                entity.SetOwner(value.Resolve());
        }
    }

    public bool IsDead => Resolve() is { } entity && entity.Health <= 0;

    /// <summary>
    /// The player whose body this is, as a <c>PlayerInfo</c>. A handle that is not a
    /// player (or one that no longer resolves) yields an invalid wrapper, so
    /// <c>if (self.player)</c> is the idiom.
    /// </summary>
    public ZPlayerInfo Player => new(Resolve()?.PlayerObj);

    /// <summary>
    /// A ZScript <c>is</c> check. The engine classes match any live entity, and an
    /// actor class matches the entity's definition or any of its parents, which is
    /// what <see cref="Definition.EntityDefinition.IsType"/> already answers.
    /// </summary>
    public bool IsA(string className)
    {
        if (Resolve() is not { } entity)
            return false;

        if (className.Equals("Actor", StringComparison.OrdinalIgnoreCase) ||
            className.Equals("Thinker", StringComparison.OrdinalIgnoreCase) ||
            className.Equals("Object", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return entity.Definition.IsType(className);
    }

    /// <summary>
    /// Setters exist as methods, not only properties, because generated code has
    /// to write through an expression such as <c>target</c>: a property setter on a
    /// value returned by a property or call is a temporary, which C# rejects
    /// (CS1612). A method on a temporary is fine.
    /// </summary>
    public void SetHealth(int value)
    {
        Entity? entity = Resolve();
        if (entity != null)
            entity.Health = value;
    }

    public void SetAngle(double degrees)
    {
        Entity? entity = Resolve();
        if (entity != null)
            entity.AngleRadians = degrees * (Math.PI / 180.0);
    }

    public void SetVel(ZVec3 value)
    {
        Entity? entity = Resolve();
        if (entity != null)
            entity.Velocity = new Vec3D(value.X, value.Y, value.Z);
    }

    public void SetTarget(ZEntityRef value)
    {
        Entity? entity = Resolve();
        if (entity != null)
            entity.SetTarget(value.Resolve());
    }

    public void SetOwner(ZEntityRef value)
    {
        Entity? entity = Resolve();
        if (entity != null)
            entity.SetOwner(value.Resolve());
    }

    public bool SameAs(ZEntityRef other) =>
        m_worldId == other.m_worldId && m_entityId == other.m_entityId;

    /// <summary>
    /// Writes the handle to a script save. Only the entity id travels: entity ids
    /// are restored with the save, while the world id changes with every map load.
    /// </summary>
    public void WriteState(BinaryWriter writer) => writer.Write(m_entityId);

    /// <summary>
    /// Reads a handle written by <see cref="WriteState"/>. The world id is the
    /// current world's, so a handle saved in an earlier load is still valid.
    /// </summary>
    public static ZEntityRef ReadState(BinaryReader reader)
    {
        int entityId = reader.ReadInt32();
        if (entityId <= 0)
            return default;

        IWorld world = WorldStatic.World;
        return new ZEntityRef(world.Id, entityId);
    }

    /// <summary>
    /// The backing of the <c>A_Log</c> native function. The caller resets the
    /// per tick allowance, so the cap is per behavior per tick, not global.
    /// </summary>
    public void Log(string message)
    {
        if (s_logBudget <= 0)
            return;

        s_logBudget--;

        Entity? entity = Resolve();
        string name = entity?.Definition.Name ?? "<invalid>";
        Logger.Info("ZScript {0}: {1}", name, message);

        if (s_logBudget == 0)
            Logger.Warn("ZScript {0}: A_Log wrote {1} lines this tick; further messages are dropped", name, LogsPerTick);
    }

    /// <summary>Gives the caller a fresh <c>A_Log</c> allowance for this tick.</summary>
    internal static void ResetLogBudget() => s_logBudget = LogsPerTick;

    public bool Equals(ZEntityRef other) => SameAs(other);

    public override bool Equals(object? obj) => obj is ZEntityRef other && SameAs(other);

    public override int GetHashCode() => HashCode.Combine(m_worldId, m_entityId);

    public override string ToString() => IsValid ? $"ZEntityRef({m_entityId})" : "ZEntityRef(none)";
}
