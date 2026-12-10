using Cerulion.Audio;
using Cerulion.Geometry.Vectors;
using Cerulion.Graphics.Palettes;
using Cerulion.Maps.Specials;
using Cerulion.Maps.Specials.ZDoom;
using Cerulion.Maps.Shared;
using Cerulion.Models;
using Cerulion.Resources.Definitions.Decorate.Properties.Enums;
using Cerulion.Resources.Definitions.MapInfo;
using Cerulion.Resources.Definitions.SoundInfo;
using Cerulion.Util;
using Cerulion.Util.Container;
using Cerulion.Util.Extensions;
using Cerulion.Util.Profiling;
using Cerulion.World.Entities.Definition;
using Cerulion.World.Entities.Definition.Flags;
using Cerulion.World.Entities.Definition.Properties;
using Cerulion.World.Entities.Definition.States;
using Cerulion.World.Entities.Inventories;
using Cerulion.World.Entities.Players;
using Cerulion.World.Geometry.Lines;
using Cerulion.World.Geometry.Sectors;
using Cerulion.World.Physics;
using Cerulion.World.Sound;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using static Cerulion.Util.Assertion.Assert;

namespace Cerulion.World.Entities;

public struct IntersectSectorNode(Sector sector, LinkableNode<Entity> node)
{
    public Sector Sector = sector;
    public LinkableNode<Entity> Node = node;
}

/// <summary>
/// An actor in a world.
/// </summary>
public partial class Entity : IDisposable, ITickable, ISoundSource, IFloorCeilingAnchor
{
    public const double WaterSinkSpeed = 0.5;
    public const double WaterSinkFactor = 0.125;
    private const double Speed = 47000 / 65536.0;
    protected const int ForceGibDamage = ushort.MaxValue;
    protected const int KillDamage = ushort.MaxValue - 1;
    private const int DefaultClosetChaseSpeed = 40;
    public const double FloatSpeed = 4.0;

    public int Index;
    public IWorld World;
    public Entity? Next;
    public Entity? Previous;
    public Line? MidTexLine;
    public Sector3D? Sector3D;

    public Entity? RenderBlockNext;
    public Entity? RenderBlockPrevious;
    public int RenderBlock = -1;
    public BlockRange BlockRange;

    public int BlockmapCount;
    public EntityFlags Flags;
    public int SubsectorId;
    public FrameState FrameState;
    public double AngleRadians;

    /// <summary>
    /// The actor's view pitch in radians, positive up. Only a view camera and a
    /// player read it; every other actor leaves it at zero.
    /// </summary>
    public double PitchRadians;

    /// <summary>
    /// The angles at the start of this tic, captured before it runs. A camera actor
    /// interpolates the rendered view from these, the way
    /// <see cref="PrevPosition"/> does for its position. A player is the exception: it
    /// turns in <c>HandleTickCommand</c> before its tick and keeps its own
    /// <c>PrevAngle</c>.
    /// </summary>
    public double PrevAngleRadians;

    public double PrevPitchRadians;

    public Vec3D Position;
    public Vec3D Velocity;
    public IAudioSource? AudioSource;
    public SubmersionLevel WaterSubmersionLevel;
    public Sector? WaterControlSector;

    public int Health;
    public int MoveCount;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Entity? Target() => m_target != null && m_target.Id == m_targetId ? m_target : null;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Entity? Tracer() => m_tracer != null && m_tracer.Id == m_tracerId ? m_tracer : null;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Entity? Owner() => m_owner != null && m_owner.Id == m_ownerId ? m_owner : null;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Entity? OnEntity() => m_onEntity != null && m_onEntity.Id == m_onEntityId ? m_onEntity : null;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Entity? OverEntity() => m_overEntity != null && m_overEntity.Id == m_overEntityId ? m_overEntity : null;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Entity? LowestCeilingEntity() => LowestCeilingObject is Entity entity && entity.Id == m_lowCeilEntityId ? entity : null;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Entity? HighestFloorEntity() => HighestFloorObject is Entity entity && entity.Id == m_highFloorEntityId ? entity : null;

    public EntityDefinition Definition;
    public EntityProperties Properties;

    public Vec3D PrevPosition;
    public Vec3D SpawnPoint;

    public Vec3D CenterPoint => new(Position.X, Position.Y, Position.Z + (Height / 2));
    public Vec3D ProjectileAttackPos => new(Position.X, Position.Y, Position.Z + 32);
    public Vec3D HitscanAttackPos => new(Position.X, Position.Y, Position.Z + (Height / 2) + 8);

    /// <summary>
    /// How far above the actor's origin a camera looking through it sits, matching
    /// the reference's <c>AActor::GetCameraHeight</c>: the actor's
    /// <c>CameraHeight</c> property when the definition set one, otherwise half its
    /// height.
    /// </summary>
    public double GetCameraHeight() => Properties.CameraHeight ?? Height / 2;
    public Vec3D CalcLastVelocity() => Position - PrevPosition;
    public int FrozenTics;
    public int SectorId;
    public Sector Sector;
    public Sector HighestFloorSector;
    public Sector LowestCeilingSector;
    // The sector's properties to use for rendering a sprite (light level, color, fog, etc). Entity rendering currently cannot generate different vertical slices so one is picked.
    public Sector? LightSector3D;
    // Can be Sector or Entity
    public IFloorCeilingAnchor HighestFloorObject;
    public IFloorCeilingAnchor LowestCeilingObject;
    public double LowestCeilingZ;
    public double HighestFloorZ;
    public DynamicArray<IntersectSectorNode> IntersectSectors = new(16, arrayPool: true);
    public int Id;
    public int ThingId { get; private set; }
    // Index in Blockmap.BlockLines
    public int BlockingBlockLineIndex;
    public Entity? BlockingEntity;
    public SectorPlane? BlockingSectorPlane;
    public Sector3D? BlockingSector3D;

    // Values that are modified from EntityProperties
    public int Threshold;
    public int ReactionTime;

    public bool OnGround;
    public bool MoveLinked;
    public bool Respawn;
    public bool HadOnEntity;
    public bool StealthVisible;
    public bool HasMovementZ;
    public bool HasMovementXY;
    public bool SectorMovement3D;
    public bool IsBoomSentient;
    public float Alpha;
    public RenderStyle RenderStyle;

    /// <summary>
    /// Per entity render scale. Models multiply this with their own definition
    /// scale. Sprites do not use it yet.
    /// </summary>
    public Vec3D Scale = new(1, 1, 1);

    public ZDoomLineSpecialType Special;
    public SpecialArgs Args;

    public int LastRenderGametick;
    public double RenderDistanceSquared = double.MaxValue;
    public short SlowTickMultiplier = 1;
    public short ChaseFailureSkipCount;
    public double ClosetChaseSpeed = DefaultClosetChaseSpeed;
    public virtual SoundChannel WeaponSoundChannel => SoundChannel.Default;
    public virtual int ProjectileKickBack => Properties.ProjectileKickBack;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsBlocked() => BlockingEntity != null || BlockingBlockLineIndex != -1 || BlockingSectorPlane != null;
    public readonly DynamicArray<int> IntersectMidTexLines = new();
    public LinkableNode<Entity>? ThingIdNode;
    public bool IsDisposed;

    /// <summary>
    /// True while <see cref="EntityManager.Destroy"/> is running. It keeps a
    /// destroy hook that destroys its own entity from recursing, and it is reset
    /// when the entity is reused.
    /// </summary>
    internal bool IsBeingDestroyed;
    public bool WaitSoundDispose;

    /// <summary>
    /// True for a hidden inventory effect entity. It exists to tick a scripted
    /// item effect for its owner, so it does not render, collide or take damage,
    /// but it is still a normal entity in the thinker list and in saves.
    /// </summary>
    public bool IsInventoryEffect;

    /// <summary>The stack size of an inventory effect entity.</summary>
    public int InventoryEffectAmount;

    public ClosetFlags ClosetFlags;

    public double Height;
    public double Radius;
    public double Gravity;
    public int MaxTargetRange;
    public int MinMissileChance;
    public int MeleeThreshold;

    public MapUserProperties UserProperties;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsFrozen() => FrozenTics > 0;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsDead() => Health <= 0;
    public virtual double ViewZ => 8.0;
    public bool IsDeathStateFinished => IsDead() && FrameState.Frame.Ticks == -1;
    public virtual bool IsInvulnerable => Flags.Invulnerable();
    public virtual Player? PlayerObj => null;
    public virtual bool IsPlayer => false;
    public bool OnSectorFloorZ(Sector sector) => sector.ToFloorZ(Position) == Position.Z;

    // This follows the pattern from WeakEntity.cs. Unrolled the properties here to save the padding from the struct.
    private Entity? m_target;
    private Entity? m_tracer;
    private Entity? m_owner;
    private Entity? m_onEntity;
    private Entity? m_overEntity;
    private List<Entity>? m_inventoryEffects;

    private int m_targetId;
    private int m_tracerId;
    private int m_ownerId;
    private int m_onEntityId;
    private int m_overEntityId;
    private int m_lowCeilEntityId;
    private int m_highFloorEntityId;

    public Entity()
    {
        World = null!;
        Definition = null!;
        HighestFloorObject = null!;
        HighestFloorSector = null!;
        LowestCeilingObject = null!;
        LowestCeilingSector = null!;
        Sector = Sector.Default;
        SubsectorId = 0;
        Properties = null!;
        BlockRange.StartX = Constants.ClearBlock;
        BlockingBlockLineIndex = -1;
    }

    public void Set(int index, int id, int thingId, EntityDefinition definition, in Vec3D position, double angleRadians,
        Sector sector, IWorld world, in SpecialArgs args)
    {
        IsDisposed = false;
        IsBeingDestroyed = false;
        m_pendingScriptState = null;
        Health = definition.Properties.Health;

        World = world;
        Index = index;
        Id = id;
        world.EntityManager.SetThingId(this, thingId);
        Definition = definition;
        Flags = definition.Flags;
        Properties = definition.Properties;
        ReactionTime = Properties.ReactionTime;

        AngleRadians = angleRadians;
        PitchRadians = 0;
        PrevAngleRadians = angleRadians;
        PrevPitchRadians = 0;
        Height = definition.Properties.Height;
        Radius = definition.Properties.Radius;
        Position = position;
        PrevPosition = Position;
        Sector = sector;
        SectorId = sector.Id;
        LowestCeilingZ = sector.Ceiling.Z;
        HighestFloorZ = sector.Floor.Z;
        HighestFloorSector = sector;
        HighestFloorObject = sector;
        LowestCeilingSector = sector;
        LowestCeilingObject = sector;
        LightSector3D = null;
        CheckOnGround();

        Threshold = 0;
        Gravity = 1;

        Alpha = (float)Properties.Alpha;
        RenderStyle = Properties.RenderStyle;
        Scale = new Vec3D(1, 1, 1);
        IsInventoryEffect = false;
        InventoryEffectAmount = 0;
        MonsterMovementSpeed = Properties.MonsterMovementSpeed;
        MaxTargetRange = Properties.MaxTargetRange;
        MinMissileChance = Properties.MinMissileChance;
        MeleeThreshold = Properties.MeleeThreshold;
        IsBoomSentient = GetBoomSentient();

        FrameState = new(FrameStateOptions.DestroyOnStop);
        Args = args;
    }

    public void Set(int index, EntityModel entityModel, EntityDefinition definition, IWorld world)
    {
        World = world;
        Index = index;
        IsDisposed = false;
        IsBeingDestroyed = false;
        Id = entityModel.Id;
        world.EntityManager.SetThingId(this, entityModel.ThingId);
        Definition = definition;
        Flags = new EntityFlags(entityModel.Flags);
        Properties = definition.Properties;
        Threshold = entityModel.Threshold;
        ReactionTime = entityModel.ReactionTime;

        Health = entityModel.Health;

        AngleRadians = entityModel.AngleRadians;
        PitchRadians = 0;
        PrevAngleRadians = entityModel.AngleRadians;
        PrevPitchRadians = 0;

        Position = entityModel.Box.GetCenter();
        Height = entityModel.Box.Height;
        Radius = entityModel.Box.Radius;

        PrevPosition = entityModel.Box.GetCenter();
        Velocity.X = entityModel.VelocityX;
        Velocity.Y = entityModel.VelocityY;
        Velocity.Z = entityModel.VelocityZ;
        Sector = world.Sectors[entityModel.Sector];
        SectorId = Sector.Id;
                
        MoveLinked = entityModel.MoveLinked;
        Respawn = entityModel.Respawn;

        m_direction = (MoveDir)entityModel.MoveDir;
        Flags.SetInFloat(entityModel.BlockFloat);
        MoveCount = entityModel.MoveCount;
        FrozenTics = entityModel.FrozenTics;
        Gravity = entityModel.Gravity;

        HighestFloorSector = Sector;
        LowestCeilingSector = Sector;
        HighestFloorObject = Sector;
        LowestCeilingObject = Sector;
        LightSector3D = null;

        MonsterMovementSpeed = Properties.MonsterMovementSpeed;

        FrameState = new(this, entityModel.Frame);

        if (entityModel.OnGround.HasValue)
            OnGround = entityModel.OnGround.Value;

        Alpha = entityModel.Alpha ?? (float)Properties.Alpha;
        RenderStyle = (RenderStyle?)entityModel.RenderStyle ?? Properties.RenderStyle;
        Scale = new Vec3D(entityModel.ScaleX, entityModel.ScaleY, entityModel.ScaleZ);
        IsInventoryEffect = entityModel.IsInventoryEffect;
        InventoryEffectAmount = entityModel.InventoryEffectAmount;
        m_pendingScriptState = entityModel.ScriptState;
        MaxTargetRange = entityModel.MaxTargetRange ?? Properties.MaxTargetRange;
        MinMissileChance = entityModel.MinMissileChance ?? Properties.MinMissileChance;
        MeleeThreshold = entityModel.MeleeThreshold ?? Properties.MeleeThreshold;
        IsBoomSentient = GetBoomSentient();
        Args = entityModel.Args;

        if (entityModel.IsBlood.HasValue && entityModel.IsBlood.Value)
            Definition.Type = EntityType.Blood;

        if (Flags.Stealth())
            StealthVisible = IsDead();
    }

    private bool GetBoomSentient() => Definition.Properties.Health > 0 && Definition.SeeState.HasValue;

    public EntityModel ToEntityModel(EntityModel entityModel)
    {
        entityModel.Name = Definition.Name;
        entityModel.Id = Id;
        entityModel.ThingId = ThingId;
        entityModel.AngleRadians = AngleRadians;
        entityModel.SpawnPointX = SpawnPoint.X;
        entityModel.SpawnPointY = SpawnPoint.Y;
        entityModel.SpawnPointZ = SpawnPoint.Z;

        entityModel.Box.CenterX = Position.X;
        entityModel.Box.CenterY = Position.Y;
        entityModel.Box.CenterZ = Position.Z;
        entityModel.Box.Radius = Radius;
        entityModel.Box.Height = Height;

        entityModel.VelocityX = Velocity.X;
        entityModel.VelocityY = Velocity.Y;
        entityModel.VelocityZ = Velocity.Z;
        entityModel.Health = Health;
        entityModel.FrozenTics = FrozenTics;
        entityModel.MoveCount = MoveCount;
        entityModel.Owner = Owner()?.Id;
        entityModel.Target = Target()?.Id;
        entityModel.Tracer = Tracer()?.Id;
        entityModel.MoveLinked = MoveLinked;
        entityModel.Respawn = Respawn;
        entityModel.Sector = Sector.Id;
        entityModel.MoveDir = (int)m_direction;
        entityModel.BlockFloat = Flags.InFloat();

        entityModel.Frame.FrameIndex = FrameState.FrameIndex;
        entityModel.Frame.Tics = FrameState.CurrentTick;
        entityModel.Frame.Destroy = (FrameState.Options & FrameStateOptions.DestroyOnStop) != 0;
        entityModel.Frame.PlayerSprite = (FrameState.Options & FrameStateOptions.PlayerSprite) != 0;

        entityModel.Flags.Flags1 = Flags.Flags1;
        entityModel.Flags.Flags2 = Flags.Flags2;
        entityModel.Flags.Flags3 = Flags.Flags3;

        entityModel.Threshold = Threshold;
        entityModel.ReactionTime = ReactionTime;

        entityModel.HighSec = HighestFloorSector.Id;
        entityModel.LowSec = LowestCeilingSector.Id;

        entityModel.HighEntity = GetBoundingEntityForModel(HighestFloorObject, m_highFloorEntityId);
        entityModel.LowEntity = GetBoundingEntityForModel(LowestCeilingObject, m_lowCeilEntityId);
        entityModel.OnGround = OnGround;
        entityModel.Gravity = Gravity;
        entityModel.Alpha = Alpha;
        entityModel.RenderStyle = (int)RenderStyle;
        entityModel.ScaleX = Scale.X;
        entityModel.ScaleY = Scale.Y;
        entityModel.ScaleZ = Scale.Z;
        entityModel.IsInventoryEffect = IsInventoryEffect;
        entityModel.InventoryEffectAmount = IsInventoryEffect ? InventoryEffectAmount : 0;
        entityModel.ScriptState = ScriptBehavior?.SaveState();
        entityModel.MaxTargetRange = MaxTargetRange;
        entityModel.MinMissileChance = MinMissileChance;
        entityModel.MeleeThreshold = MeleeThreshold;
        entityModel.IsBlood = Definition.Type == EntityType.Blood;
        entityModel.Args = Args;
        return entityModel;
    }

    private static int? GetBoundingEntityForModel(IFloorCeilingAnchor obj, int validateEntityId)
    {
        if (obj is not Entity entity || entity.Id != validateEntityId)
            return null;

        if (entity.MidTexLine != null)
            return entity.MidTexLine.Id | EntityModel.MidTexEntityFlag;

        if (entity.Sector3D != null)
            return entity.Sector3D.SectorId | EntityModel.Sector3DEntityFlag;

        if (entity.Id < 0)
            return null;

        return entity.Id;
    }

    public virtual void CopyProperties(Entity entity)
    {
        Flags = entity.Flags;
        Health = entity.Health;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetTarget(Entity? entity)
    {
        m_target = entity;
        m_targetId = entity == null ? 0 : entity.Id;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetTracer(Entity? entity)
    {
        m_tracer = entity;
        m_tracerId = entity == null ? 0 : entity.Id;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetOnEntity(Entity? entity)
    {
        HadOnEntity = HadOnEntity || OnEntity() != null;
        m_onEntity = entity;
        m_onEntityId = entity == null ? 0 : entity.Id;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetOverEntity(Entity? entity)
    {
        m_overEntity = entity;
        m_overEntityId = entity == null ? 0 : entity.Id;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetOwner(Entity? entity)
    {
        m_owner = entity;
        m_ownerId = entity == null ? 0 : entity.Id;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetLowestCeilingEntity(Entity entity)
    {
        LowestCeilingObject = entity;
        m_lowCeilEntityId = entity.Id;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetHighestFloorEntity(Entity entity)
    {
        HighestFloorObject = entity;
        m_highFloorEntityId = entity.Id;
    }

    public double PitchTo(Entity entity) => Position.Pitch(entity.Position, Position.XY.Distance(entity.Position.XY));
    public double PitchTo(Vec3D start, Entity entity) => start.Pitch(entity.Position, Position.XY.Distance(entity.Position.XY));

    public EntityDefinition GetBloodDefinition()
    {
        if (Definition.DefinitionSet)
            return Definition.BloodDefinition;

        Definition.DefinitionSet = true;

        if (!string.IsNullOrEmpty(Definition.Properties.BloodType))
        {
            Definition.BloodDefinition = WorldStatic.EntityManager.DefinitionComposer.GetByNameOrDefault(Definition.Properties.BloodType);
            return Definition.BloodDefinition;
        }

        Definition.BloodDefinition = WorldStatic.EntityManager.DefinitionComposer.GetByNameOrDefault("BLOOD");
        return Definition.BloodDefinition;
    }

    /// <summary>
    /// Resets any interpolation tracking variables.
    /// </summary>
    /// <remarks>
    /// Intended to be used when we have some kind of movement which we do
    /// not want any interpolation with the previous spot being done in the
    /// renderer. An example of this would be going through a teleporter.
    /// </remarks>
    public virtual void ResetInterpolation()
    {
        PrevPosition = Position;
        PrevAngleRadians = AngleRadians;
        PrevPitchRadians = PitchRadians;
    }

    /// <summary>
    /// The floor the entity is currently standing over. This is the highest
    /// floor under the entity, matching ZScript's <c>FloorZ</c>.
    /// </summary>
    public double FloorZ => HighestFloorZ;

    /// <summary>
    /// The ceiling above the entity. This is the lowest ceiling over the entity,
    /// matching ZScript's <c>CeilingZ</c>.
    /// </summary>
    public double CeilingZ => LowestCeilingZ;

    /// <summary>
    /// Changes the collision size. A size change needs a relink, because the
    /// radius decides which blockmap blocks and sectors the entity occupies.
    /// </summary>
    /// <param name="linkToWorld">
    /// False for callers that are about to relink for another reason, such as a
    /// teleport that moves and resizes in one step.
    /// </param>
    public void SetSize(double radius, double height, bool linkToWorld = true)
    {
        if (!linkToWorld)
        {
            Radius = radius;
            Height = height;
            return;
        }

        // Unlink with the old size first: the block range and sector list are the
        // ones the old radius produced, and a relink has to start from nothing.
        UnlinkFromWorld();
        Radius = radius;
        Height = height;
        World.LinkClamped(this);
    }

    /// <summary>
    /// Moves the entity to a new position, optionally dropping it onto the floor
    /// of the destination sector. Interpolation is reset because a scripted move
    /// is a teleport, not a movement the renderer should smear across frames.
    /// </summary>
    public void SetOrigin(Vec3D position, bool onGround)
    {
        if (onGround)
        {
            Sector destination = World.ToSubsector(position.X, position.Y).Sector;
            position.Z = destination.Floor.Z;
        }

        UnlinkFromWorld();
        Position = position;
        PrevPosition = position;
        World.LinkClamped(this);
        CheckOnGround();
    }

    /// <summary>
    /// Gives this actor a scripted inventory effect. Only one effect entity
    /// exists per definition, so repeated gifts stack on it.
    /// </summary>
    /// <returns>False when the actor cannot hold an effect.</returns>
    public bool AddInventoryEffect(EntityDefinition definition, int amount)
    {
        if (amount <= 0 || IsDisposed)
            return false;

        Entity? existing = FindInventoryEffect(definition.Name);
        if (existing != null)
        {
            existing.InventoryEffectAmount += amount;
            return true;
        }

        // The entity is created as an effect from the start, so the no blockmap
        // flags are in place by the time it links itself and script code sees
        // its owner in PostBeginPlay.
        Entity effect = World.EntityManager.Create(definition, Position, 0, AngleRadians, 0, default,
            owner: this, inventoryEffect: true);
        effect.InventoryEffectAmount = amount;
        RegisterInventoryEffect(effect);
        return true;
    }

    /// <summary>
    /// Takes an inventory effect from this actor. The last unit destroys the
    /// effect entity, which runs the script's <c>OnDestroy</c> hook.
    /// </summary>
    /// <returns>False when the actor does not hold that item.</returns>
    public bool RemoveInventoryEffect(string itemName, int amount)
    {
        if (amount <= 0)
            return false;

        Entity? effect = FindInventoryEffect(itemName);
        if (effect == null)
            return false;

        effect.InventoryEffectAmount -= amount;
        if (effect.InventoryEffectAmount > 0)
            return true;

        World.EntityManager.Destroy(effect);
        return true;
    }

    /// <summary>The effect entity for a definition, or null when there is none.</summary>
    public Entity? FindInventoryEffect(string itemName)
    {
        if (m_inventoryEffects == null)
            return null;

        for (int i = 0; i < m_inventoryEffects.Count; i++)
        {
            Entity effect = m_inventoryEffects[i];
            if (!effect.IsDisposed &&
                effect.Definition.Name.Equals(itemName, StringComparison.OrdinalIgnoreCase))
            {
                return effect;
            }
        }

        return null;
    }

    internal void RegisterInventoryEffect(Entity effect)
    {
        m_inventoryEffects ??= [];
        if (!m_inventoryEffects.Contains(effect))
            m_inventoryEffects.Add(effect);
    }

    internal void ForgetInventoryEffect(Entity effect) => m_inventoryEffects?.Remove(effect);

    internal void DestroyInventoryEffects()
    {
        if (m_inventoryEffects == null)
            return;

        Entity[] effects = m_inventoryEffects.ToArray();
        m_inventoryEffects.Clear();

        foreach (Entity effect in effects)
            World.EntityManager.Destroy(effect);
    }

    /// <summary>
    /// Unlinks this entity from the world it is in, but not the entity
    /// list it belongs to.
    /// </summary>
    /// <remarks>
    /// When moving from position to position, we want to unlink from
    /// everything except the entity list (which should be unlinked from
    /// when the entity is fully removed from the world).
    /// </remarks>
    public void UnlinkFromWorld(bool unlinkBlockmapBlocks = true)
    {
        for (int i = IntersectSectors.Length - 1; i >= 0; i--)
        {
            IntersectSectors.Data[i].Node.Unlink();
            IntersectSectors.Data[i].Node = null!;
        }
        IntersectSectors.Clear();

        if (unlinkBlockmapBlocks)
            UnlinkBlockMapBlocks();

        if (RenderBlock != -1)
        {
            World.RenderBlockmap.RemoveRenderLink(this);
            RenderBlock = -1;
        }

        IntersectMidTexLines.Clear();
        BlockingBlockLineIndex = -1;
        BlockingEntity = null;
        BlockingSectorPlane = null;
        BlockingSector3D = null;
    }

    public void UnlinkBlockMapBlocks()
    {
        if (BlockRange.StartX == Constants.ClearBlock)
            return;

        for (var by = BlockRange.StartY; by <= BlockRange.EndY; by++)
        {
            for (var bx = BlockRange.StartX; bx <= BlockRange.EndX; bx++)
            {
                var blockIndex = by * World.Blockmap.Width + bx;
                ref var block = ref World.Blockmap.Entities[blockIndex];
                var data = block.EntityIndices;
                for (int index = block.EntityIndicesLength - 1; index >= 0; index--)
                {
                    if (data[index] == Index)
                    {
                        block.EntityIndicesLength--;
                        if (index < block.EntityIndicesLength)
                            Array.Copy(data, index + 1, data, index, block.EntityIndicesLength - index);
                        break;
                    }
                }
            }
        }

        BlockRange.StartX = Constants.ClearBlock;
    }

    /// <summary>
    /// A script's <c>Thing_Activate</c> reaches the actor through here. The default
    /// is the dormant monster wake the engine has always done; a camera path
    /// follower overrides it to start moving.
    /// </summary>
    public virtual void Activate(Entity activator) => Flags.ClearDormant();

    /// <summary>
    /// A script's <c>Thing_Deactivate</c> reaches the actor through here, the
    /// counterpart of <see cref="Activate"/>.
    /// </summary>
    public virtual void Deactivate(Entity activator) => Flags.SetDormant();

    public virtual void Tick()
    {
        PrevAngleRadians = AngleRadians;
        PrevPitchRadians = PitchRadians;

        Flags.ClearTeleported();

        if (Flags.Dormant())
            return;

        if (FrozenTics > 0)
            FrozenTics--;

        if (Flags.BossSpawnShot() && ReactionTime > 0)
            ReactionTime--;

        FrameState.TickEntity(this);

        if (IsDisposed)
            return;

        // Scripted classes run their Tick override after the state machine, the
        // same order the engine uses for native actor code. Unscripted entities
        // pay one null check. A scripted inventory effect runs DoEffect first,
        // which is where the engine ticks held items.
        if (ScriptBehavior != null)
        {
            // The profiler measures script work separately from the native tick.
            // The scope covers DoEffect and Tick; inline state code is measured at
            // the frame action, which runs earlier in the same tic.
            ProfilerStopwatch scriptTime = World.Profiler.World.TickScript;
            scriptTime.Start();

            try
            {
                if (IsInventoryEffect)
                    ScriptBehavior.DoEffect();

                ScriptBehavior.Tick();
            }
            finally
            {
                scriptTime.Stop();
            }
        }

        if (Flags.Stealth())
        {
            if (StealthVisible || Flags.Attacking())
            {
                Alpha += 2 / (float)Constants.TicksPerSecond;
                if (Alpha >= 1)
                {
                    Alpha = 1;
                    StealthVisible = false;
                }
            }
            else if (!IsDead())
            {
                Alpha -= 1.5f / (float)Constants.TicksPerSecond;
                if (Alpha < 0)
                    Alpha = 0;
            }
        }

        if (Flags.CountKill() && IsDeathStateFinished)
        {
            int checkCount = Properties.RespawnTicks ?? WorldStatic.RespawnTicks;
            if (checkCount == 0 || Flags.NoRespawn())
                return;

            MoveCount++;

            if (MoveCount < checkCount)
                return;

            if ((WorldStatic.World.LevelTime & 31) != 0)
                return;

            if (WorldStatic.Random.NextByte() > Properties.RespawnDice)
                return;

            Respawn = true;
        }

        RunDebugSanityChecks();
    }

    public bool AddHealth(int amount, int max)
    {
        if (IsDead())
            return false;

        if (amount < 0)
        {
            amount = max * -amount / 100;
            if (Health < amount)
            {
                Health = amount;
                return true;
            }
        }
        else if (Health < max)
        {
            Health = Math.Min(Health + amount, max);
            return true;
        }

        return false;
    }

    public void ForceGib() =>
        Damage(null, ForceGibDamage, false, DamageType.AlwaysApply);

    public void Kill(Entity? source) =>
        Damage(source, Health, false, DamageType.AlwaysApply);

    private void KillInternal(Entity? source, DamageType damageType)
    {
        if (Health > 0)
            Health = 0;

        bool gib = Health < -Properties.Health;
        Height = Definition.Properties.Height / 4.0;
        ClosetFlags = ClosetFlags.None;
        Flags.ClearAttacking();
        StealthVisible = true;

        if (WorldStatic.MirrorCorpse && IsDead() && Flags.IsMonster() && !Flags.DontMirrorCorpse() && (World.SecondaryRandom.NextByte() & 1) != 0)
            Flags.FlipMirror();

        if (gib && Definition.XDeathState != null)
            SetXDeathState(source, damageType);
        else
            SetDeathState(source, damageType);
    }

    public void SetSpawnState()
    {
        if (Definition.SpawnState != null)
            FrameState.SetFrameIndex(this, Definition.SpawnState.Value);
    }

    public void SetSeeState()
    {
        if (Definition.SeeState != null)
            FrameState.SetFrameIndex(this, Definition.SeeState.Value);
    }

    public void SetMissileState()
    {
        if (Definition.MissileState != null)
            FrameState.SetFrameIndex(this, Definition.MissileState.Value);
    }

    public void SetMeleeState()
    {
        if (Definition.MeleeState != null)
            FrameState.SetFrameIndex(this, Definition.MeleeState.Value);
    }

    public void SetDeathState(Entity? source, DamageType damageType)
    {
        // Doom didn't check null death states
        var deathState = Definition.DeathState ?? 0;       
        if (!IsDisposed)
            SetDeath(source, damageType, false);
                
        FrameState.SetFrameIndex(this, deathState);

        if (!IsDisposed)
            SetDeathRandomizeTicks();
    }

    public void SetXDeathState(Entity? source, DamageType damageType)
    {
        if (!IsDisposed)
            SetDeath(source, damageType, true);

        if (Definition.XDeathState.HasValue)
            FrameState.SetFrameIndex(this, Definition.XDeathState.Value);

        if (!IsDisposed)
            SetDeathRandomizeTicks();
    }

    private void SetDeathRandomizeTicks()
    {
        if (Flags.Missile())
        {
            if (Flags.RandomizeProjectile())
                SetRandomizeTicks();
            if (FrameState.CurrentTick < 1)
                FrameState.SetTics(1);
            return;
        }

        SetRandomizeTicks();
        if (FrameState.CurrentTick < 1)
            FrameState.SetTics(1);
    }

    public bool SetCrushState()
    {
        // Check if there is a Crush state, otherwise default to GenericCrush
        if (FrameState.SetState(this, Definition, Constants.FrameStates.Crush, warn: false) ||
            FrameState.SetState(this, Definition, Constants.FrameStates.GenericCrush, warn: false))
        {
            Flags.SetDontGib();
            Flags.ClearSolid();
            Height = 0.0;
            return true;
        }

        return false;
    }

    public virtual void SetRaiseState(bool restoreFlags = true)
    {        
        if (Definition.RaiseState != null)
        {
            FrameState.SetFrameIndex(this, Definition.RaiseState.Value);
            Health = Definition.Properties.Health;
            Height = Definition.Properties.Height;
            Flags.ClearCrushGiblets();
            if (restoreFlags)
                Flags = Definition.Flags;
        }
    }

    public void SetHealState() =>
        FrameState.SetState(this, Definition, Constants.FrameStates.Heal);

    public void PlaySeeSound(SoundContext ctx = default)
    {
        if (Definition.Properties.SeeSound.Length == 0)
            return;

        Attenuation attenuation = (Flags.FullVolSee() || Flags.Boss()) ? Attenuation.None : Attenuation.Default;
        WorldStatic.SoundManager.CreateSoundOn(this, Definition.Properties.SeeSound,
            new SoundParams(this, attenuation: attenuation, type: SoundType.See, context: ctx));
    }

    public void PlayDeathSound()
    {
        if (Definition.Properties.DeathSound.Length == 0)
            return;

        Attenuation attenuation = (Flags.FullVolDeath() || Flags.Boss()) ? Attenuation.None : Attenuation.Default;
        WorldStatic.SoundManager.CreateSoundOn(this, Definition.Properties.DeathSound,
            new SoundParams(this, attenuation: attenuation));
    }

    public void PlayAttackSound()
    {
        if (Properties.AttackSound.Length > 0)
            WorldStatic.SoundManager.CreateSoundOn(this, Definition.Properties.AttackSound, new SoundParams(this));
    }

    public void PlayActiveSound()
    {
        if (Properties.ActiveSound.Length > 0)
            WorldStatic.SoundManager.CreateSoundOn(this, Definition.Properties.ActiveSound,
                new SoundParams(this, type: SoundType.Active));
    }

    public string GetSpeciesName()
    {
        if (Definition.MonsterSpeciesDefinition != null)
            return Definition.MonsterSpeciesDefinition.Name;

        // In decorate the lowest class that is a monster is the definition of the species
        EntityDefinition speciesDef = Definition;
        for (int i = 0; i < Definition.ParentClassNames.Count; i++)
        {
            var def = WorldStatic.EntityManager.DefinitionComposer.GetByName(Definition.ParentClassNames[i]);
            if (def == null || !def.Flags.IsMonster())
                continue;

            speciesDef = def;
            break;
        }

        Definition.MonsterSpeciesDefinition = speciesDef;
        return speciesDef.Name;
    }

    public virtual bool CanDamage(Entity source, DamageType damageType)
    {
        Entity damageSource = source.Owner() ?? source;
        if (damageSource.IsPlayer)
            return true;

        if (WorldStatic.World.MapInfo.HasOption(MapOptions.TotalInfighting))
            return true;
        if (WorldStatic.World.MapInfo.HasOption(MapOptions.NoInfighting))
            return false;

        if (damageType == DamageType.AlwaysApply)
            return true;

        if (Properties.ProjectileGroup.HasValue)
            return !ProjectileGroupEquals(Properties.ProjectileGroup, damageSource.Properties.ProjectileGroup);

        if (GetSpeciesName().EqualsIgnoreCase(damageSource.GetSpeciesName()) && !Flags.DoHarmSpecies())
            return false;

        return true;
    }

    public bool CanApplyRadiusExplosionDamage(Entity source) =>
        !Properties.SplashGroup.HasValue || !Properties.SplashGroup.NullableEquals(source.Properties.SplashGroup);

    private static bool ProjectileGroupEquals(int? thisGroup, int? otherGroup)
    {
        if (thisGroup < 0)
            return false;

        return thisGroup.NullableEquals(otherGroup);
    }

    public virtual bool Damage(Entity? source, int damage, bool setPainState, DamageType damageType, DamageEntityOptions options = DamageEntityOptions.Default)
    {
        if (damage <= 0 || Flags.Invulnerable())
            return false;

        Entity? damageSource = source;
        bool canRetaliate = false;
        bool willRetaliate = false;
        if (source != null)
        {
            damageSource = source.Owner();
            if (damageSource == null && (options & DamageEntityOptions.IgnoreNullDamageSource) == 0)
                damageSource = source;

            if (!CanDamage(source, damageType))
                return false;

            if (damageSource != null)
            {
                canRetaliate = CanRetaliateFrom(source, damageSource);
                willRetaliate = canRetaliate && damageSource != Target();
                if (willRetaliate && !damageSource.Flags.NoTarget() && !IsFriend(damageSource))
                    SetTarget(damageSource);
            }
        }

        if (damage == ForceGibDamage)
        {
            // Smooth Doom 21 has A_JumpIfHealthBelow that relies on instant kill sectors setting health very negative
            Health = -10000;
        }
        else if (damage == KillDamage)
        {
            Health = 0;
        }
        else
        {
            Health -= damage;
        }

        if (Flags.Stealth())
            StealthVisible = true;

        ReactionTime = 0;

        if (Health <= 0)
        {
            KillInternal(source, damageType);
            return true;
        }
        else if (setPainState && !Flags.Skullfly() && Definition.PainState != null)
        {
            Flags.SetJustHit();
            FrameState.SetFrameIndex(this, Definition.PainState.Value);
        }

        // Skullfly is not turned off here as the original game did not do this
        if (Flags.Skullfly())
            Velocity = Vec3D.Zero;

        if (damageSource != null && canRetaliate && !Flags.QuickToRetaliate())
            Threshold = Properties.DefThreshold;
        if (damageSource != null && willRetaliate)
        {
            if (Definition.SeeState != null && Definition.SpawnState != null && FrameState.FrameIndex == Definition.SpawnState.Value)
                SetSeeState();
        }

        return true;
    }

    public void SetRandomizeTicks(int opAnd = 3) =>
        FrameState.SetTics(FrameState.CurrentTick - (WorldStatic.Random.NextByte() & opAnd));

    protected static bool IsWeapon(EntityDefinition definition) => definition.IsType(Inventory.WeaponClassName);
    protected static bool IsAmmo(EntityDefinition definition) => definition.IsType(Inventory.AmmoClassName);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsCrushing() => LowestCeilingZ - HighestFloorZ < Height;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CheckOnGround() => OnGround = HighestFloorZ >= Position.Z;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsFriend(Entity entity) => Flags.Friendly() && entity.Flags.Friendly();

    public bool CanBlockEntity(Entity other)
    {
        if (this == other || Owner() == other || other.Flags.NoClip() || Flags.Ripper())
            return false;

        return Flags.Missile() ? other.Flags.Shootable() || other.Flags.Solid() :
            other.Flags.Solid();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double GetMaxStepHeight()
    {
        if (Flags.Missile())
            return Flags.StepMissile() ? Properties.MaxStepHeight : 0.0;

        return Properties.MaxStepHeight;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ShouldApplyGravity()
    {
        return
            !Flags.NoGravity() &
            !(WaterSubmersionLevel >= SubmersionLevel.MoreThanHalf & HasMovementZ) &
            !OnGround;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ShouldApplyFriction()
    {
        // Need to apply friction for player fly
        return
            !Flags.NoFriction() &&
            !Flags.Missile() &&
            !Flags.Skullfly() &&
            (OnGround || Flags.Fly() || WaterSubmersionLevel > SubmersionLevel.None);
    }

    /// <summary>
    /// Validates ClippedWithEntity. Iterates through the intersecting entities in the sector.
    /// </summary>
    public bool IsClippedWithEntity()
    {
        if (!Flags.Solid())
            return false;

        DynamicArray<Entity> entities = WorldStatic.DataCache.GetEntityList();
        WorldStatic.World.BlockmapTraverser.GetSolidEntityIntersections2D(this, entities);
        for (int i = entities.Length - 1; i >= 0; i--)
        {
            if (entities[i].OverlapsZ(this))
            {
                WorldStatic.DataCache.FreeEntityList(entities);
                return true;
            }
        }

        WorldStatic.DataCache.FreeEntityList(entities);
        return false;
    }

    const int DropOffFlags = EntityFlags.FloatFlag | EntityFlags.DropOffFlag;

    public bool CheckDropOff(TryMoveData tryMove)
    {
        if (((Flags.Flags1 & DropOffFlags) == 0) &&
            !(WorldStatic.AllowItemDropoff && !IsBoomSentient) &&
            ((IsBoomSentient && Flags.MonsterMove()) || !Flags.IgnoreDropOff()))
        {
            var maxStepHeight = GetMaxStepHeight();
            var dropOffZ = tryMove.DropOffZ;
            // Walking on things test
            Entity? highestWalk = null;
            for (int i = tryMove.IntersectEntities2D.Length - 1; i >= 0; i--)
                highestWalk = GetHighestWalkEntity(tryMove, highestWalk, tryMove.IntersectEntities2D.Data[i], maxStepHeight, ref dropOffZ);

            for (int i = tryMove.IntersectMidTexLines.Length - 1; i >= 0; i--)
                highestWalk = GetHighestWalkEntity(tryMove, highestWalk, World.Lines[tryMove.IntersectMidTexLines.Data[i]].GetMidTexEntity(World), maxStepHeight, ref dropOffZ);

            if (WorldStatic.Sector3D)
            {
                // TODO this could be removed if the move crossed lines.
                WorldStatic.CheckCounter++;
                for (int i = tryMove.IntersectSectors.Length - 1; i >= 0; i--)
                    highestWalk = GetHighestWalkEntitySector3D(tryMove, maxStepHeight, highestWalk, tryMove.IntersectSectors.Data[i], ref dropOffZ);

                if (tryMove.Subsector != null)
                    highestWalk = GetHighestWalkEntitySector3D(tryMove, maxStepHeight, highestWalk, tryMove.Subsector.Sector, ref dropOffZ);

                if (tryMove.HasDropOff3D)
                    dropOffZ = tryMove.DropOffZ_3D;
            }

            tryMove.DropOffZ = dropOffZ;
            if (highestWalk != null && !highestWalk.Flags.ActLikeBridge() &&
                highestWalk.Position.Z + highestWalk.Height > tryMove.DropOffZ &&
                highestWalk.Position.Z + highestWalk.Height <= Position.Z)
                return false;

            // Entities can walk over the edge of another entity unlike normal sector lines.
            // Check drop off from the entity they are on.
            var onEntity = highestWalk ?? OnEntity();
            if (onEntity != null && onEntity.Flags.ActLikeBridge())
                return onEntity.Position.Z + onEntity.Height - dropOffZ <= maxStepHeight;

            return tryMove.HighestFloorZ - dropOffZ <= maxStepHeight;
        }

        return true;
    }

    private Entity? GetHighestWalkEntitySector3D(TryMoveData tryMove, double maxStepHeight, Entity? highestWalk, Sector sector, ref double dropOffZ)
    {
        if (sector.CheckCount == WorldStatic.CheckCounter)
            return highestWalk;

        sector.CheckCount = WorldStatic.CheckCounter;
        for (int i = 0; i < sector.Sectors3D.Length; i++)
            highestWalk = GetHighestWalkEntity(tryMove, highestWalk, sector.Sectors3D[i].GetSectorEntity3D(), maxStepHeight, ref dropOffZ);

        return highestWalk;
    }

    private Entity? GetHighestWalkEntity(TryMoveData tryMove, Entity? highestWalk, Entity entity, double maxStepHeight, ref double dropOffZ)
    {
        var topZ = entity.Position.Z + entity.Height;

        if (CanBlockEntity(entity) && topZ >= dropOffZ)
        {
            // Ignore if can't step up / step down
            if ((topZ > Position.Z && topZ - Position.Z > maxStepHeight) || (topZ < Position.Z && Position.Z - topZ > maxStepHeight))
                return highestWalk;

            // ActLikeBridge takes precedence when z is equal
            if (topZ == dropOffZ)
            {
                if (highestWalk == null || !highestWalk.Flags.ActLikeBridge())
                    highestWalk = entity;
            }
            else
            {
                highestWalk = entity;
            }

            if (entity.Flags.ActLikeBridge())
                dropOffZ = topZ;
        }

        return highestWalk;
    }

    public virtual void Hit(in Vec3D velocity)
    {
        if (Flags.Skullfly())
        {
            if (BlockingEntity != null)
            {
                int damage = Properties.Damage.Get(WorldStatic.Random);
                WorldStatic.World.DamageEntity(BlockingEntity, this, damage, DamageType.AlwaysApply, Thrust.Horizontal);
            }

            // Bounce off plane if it's the only thing blocking
            if (BlockingSectorPlane != null && BlockingBlockLineIndex == -1 && BlockingEntity == null)
            {
                Velocity = velocity;
                Velocity.Z = -velocity.Z;
            }
            else
            {
                Flags.ClearSkullfly();
                Velocity = Vec3D.Zero;
                SetSpawnState();
            }
        }
        else if (Flags.MbfBouncer())
        {
            if (BlockingSectorPlane != null)
            {
                Velocity.Z = -velocity.Z * GetBounceDecay();
                if (Math.Abs(Velocity.Z) <= GetMbfBouncerGravity(4))
                    Velocity.Z = 0;
            }

            if (!Flags.Missile() && BlockingBlockLineIndex != -1)
            {
                var bounceVelocity = MathHelper.BounceVelocity(velocity.XY, World.Blockmap.BlockLines[BlockingBlockLineIndex].Segment);
                Velocity.X = bounceVelocity.X;
                Velocity.Y = bounceVelocity.Y;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double GetMbfBouncerGravity(int factor)
    {
        return Properties.Mass * (World.Gravity * Properties.Gravity * Sector.Gravity * Gravity * factor / 256);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private double GetBounceDecay()
    {
        if (Flags.NoGravity())
            return 1.0;

        if (Flags.Float())
        {
            if (Flags.Dropoff())
                return 0.85;
            return 0.7;
        }

        return 0.45;
    }

    public bool ShouldDieOnCollision()
    {
        if (Flags.MbfBouncer() && Flags.Missile())
            return BlockingEntity != null || BlockingBlockLineIndex != -1;

        return Flags.Missile();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetTranslationColorMap()
    {
        // Player colormaps start index 0 (green)
        if (PlayerObj != null)
            return PlayerObj.PlayerNumber % ((int)TranslateColor.Count + 1);

        return (Flags.Flags3 & EntityFlags.TranslationFlag) >> 11;
    }

    public void SetSectorProperties3D()
    {
        Sector.GetSectorProperties3D(this, out var waterHeight, out var waterSector, out var lightSector3D);
        LightSector3D = lightSector3D;

        if (waterSector == null)
        {
            WaterControlSector = null;
            WaterSubmersionLevel = SubmersionLevel.None;
            return;
        }

        WaterControlSector = waterSector.ControlSector;
        var depth = waterHeight - Position.Z;
        if (depth <= 0)
        {
            WaterSubmersionLevel = SubmersionLevel.None;
            return;
        }

        if (depth > Height / 2)
        {
            if (depth >= Height || (PlayerObj != null && depth >= PlayerObj.ViewHeight))
                WaterSubmersionLevel = SubmersionLevel.Full;
            else
                WaterSubmersionLevel = SubmersionLevel.MoreThanHalf;
        }
        else
        {
            WaterSubmersionLevel = SubmersionLevel.LessThanHalf;
        }
    }

    public bool IsNormalByContext(double heightZ, SolidContext context)
    {
        if (!WorldStatic.Sector3D)
            return true;

        var sector3d = GetSectorByHeight3D(heightZ);
        if (sector3d == null)
            return true;

        if (context == SolidContext.LineOfSight)
            return (sector3d.Flags & SectorFlags3D.SightInvert) == 0;

        return (sector3d.Flags & SectorFlags3D.ShootInvert) == 0;
    }

    public Sector3D? GetSectorByHeight3D(double heightZ)
    {
        for (int i = 0; i < Sector.Sectors3D.Length; i++)
        {
            var sector3d = Sector.Sectors3D[i];
            if (sector3d.ControlTop.Z < heightZ || sector3d.ControlBottom.Z > heightZ)
                continue;

            return sector3d;
        }

        return null;
    }

    public void Dispose()
    {
        if (IsDisposed)
            return;

        // Effects belong to their owner, so dropping an actor drops the scripted
        // items it holds.
        DestroyInventoryEffects();

        if (IsInventoryEffect)
        {
            // The destroy path already ran the item's OnDestroy hook while the
            // handle was valid; here the owner just drops its reference.
            Owner()?.ForgetInventoryEffect(this);
        }

        // Drop the script behavior before the id is invalidated so a running
        // behavior cannot accidentally resolve itself during teardown.
        DisposeScriptBehavior();
        m_pendingScriptState = null;

        // The sound has a reference back to this entity to update based on position it can't be reused until the sound is complete.
        WaitSoundDispose = AudioSource != null;

        // If the sound looping then kill it since it will play indefinitely.
        if (AudioSource != null && AudioSource.AudioDataRef().Loop)
        {
            WaitSoundDispose = false;
            World.SoundManager.StopSoundBySource(this, AudioSource.AudioDataRef().SoundChannelType, AudioSource.AudioDataRef().SoundInfo.Name);
        }        

        Id = int.MinValue;
        IsDisposed = true;
        ThingId = EntityManager.NoTid;
        UnlinkFromWorld();
        Unlink();

        FrameState.SetFrameIndex(this, Constants.NullFrameIndex);

        IntersectSectors.Clear();
        IntersectMidTexLines.Clear();

        m_target = null;
        m_targetId = 0;

        m_tracer = null;
        m_tracerId = 0;

        m_owner = null;
        m_ownerId = 0;

        m_onEntity = null;
        m_onEntityId = 0;

        m_overEntity = null;
        m_overEntityId = 0;

        m_lowCeilEntityId = 0;
        m_highFloorEntityId = 0;

        if (!WaitSoundDispose)
            FreeToDataCache();

        Velocity = Vec3D.Zero;

        OnGround = false;
        MoveCount = 0;
        FrozenTics = 0;
        MoveLinked = false;
        Respawn = false;
        HadOnEntity = false;
        ClosetFlags = ClosetFlags.None;
        BlockingBlockLineIndex = -1;
        BlockingEntity = null;
        BlockingSectorPlane = null;
        BlockingSector3D = null;
        Sector = Sector.Default;
        SubsectorId = 0;
        SectorId = 0;
        HighestFloorObject = Sector.Default;
        LowestCeilingObject = Sector.Default;
        HighestFloorSector = Sector.Default;
        LowestCeilingSector = Sector.Default;
        SlowTickMultiplier = 1;
        ChaseFailureSkipCount = 0;
        ClosetChaseSpeed = DefaultClosetChaseSpeed;
        Special = ZDoomLineSpecialType.None;
        WaterSubmersionLevel = SubmersionLevel.None;
        WaterControlSector = null;
        UserProperties = new();
    }

    private void FreeToDataCache()
    {
        if (Index > 0 && World.DataCache.FreeEntity(this))
            Definition = null!;
    }

    private void Unlink()
    {
        if (this == WorldStatic.EntityManager.Head)
        {
            WorldStatic.EntityManager.Head = Next;
            if (WorldStatic.EntityManager.Head != null)
                WorldStatic.EntityManager.Head.Previous = null;
            Next = null;
            Previous = null;
            return;
        }

        if (Next != null)
            Next.Previous = Previous;
        if (Previous != null)
            Previous.Next = Next;

        Next = null;
        Previous = null;
    }

    protected virtual void SetDeath(Entity? source, DamageType damageType, bool gibbed)
    {
        if (Flags.Missile())
        {
            PlayDeathSound();
            Flags.ClearMissile();
            Velocity = Vec3D.Zero;
        }
        else
        {
            Flags.SetCorpse();
            Flags.SetDropoff();
            Flags.ClearSkullfly();
            Flags.ClearShootable();
            if (!Flags.DontFall())
                Flags.ClearNoGravity();
        }

        WorldStatic.World.HandleEntityDeath(this, source, damageType, gibbed);
    }

    [Conditional("DEBUG")]
    private void RunDebugSanityChecks()
    {
        if (Position.Z < PhysicsManager.LowestPossibleZ)
            Fail($"Entity #{Id} ({Definition.Name}) has fallen too far, did you forget +NOGRAVITY with something like +NOSECTOR/+NOBLOCKMAP?");
    }

    public override string ToString()
    {
        return $"Id:{Id} [{Definition}] [{Position}] Tid:{ThingId}";
    }

    public double GetDistanceSquaredFrom(Entity listenerEntity)
    {
        return Position.DistanceSquared(listenerEntity.Position);
    }

    public virtual void SoundCreated(SoundInfo soundInfo, IAudioSource? audioSource, SoundChannel channel)
    {
        AudioSource = audioSource;
    }

    public virtual bool TryClearSound(string sound, SoundChannel channel, out IAudioSource? clearedSound)
    {
        clearedSound = AudioSource;
        AudioSource = null;

        if (IsDisposed && WaitSoundDispose)
        {
            WaitSoundDispose = false;
            FreeToDataCache();
        }

        return clearedSound != null;
    }

    public virtual bool HasSound(string sound, SoundChannel channel)
    {
        return AudioSource != null && AudioSource.AudioDataRef().SoundInfo.Name.EqualsIgnoreCase(sound);
    }

    public virtual void ClearSound(IAudioSource audioSource, SoundChannel channel)
    {
        AudioSource = null;
    }

    public Vec3D? GetSoundPosition(Entity listenerEntity)
    {
        return Position;
    }

    public Vec3D? GetSoundVelocity()
    {
        return Velocity;
    }

    public virtual bool CanMakeSound() => true;

    public float GetSoundRadius() => (float)Radius + 16;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool CanRetaliateFrom(Entity source, Entity? damageSource)
    {
        damageSource ??= source;
        return (damageSource.IsPlayer || !Properties.InfightingGroup.NullableEquals(damageSource.Properties.InfightingGroup)) && Threshold <= 0 && !damageSource.IsDead() && damageSource != this;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetThingIdWithoutAddingToList(int thingId)
    {
        ThingId = thingId;
    }
}
