using Cerulion.Audio;
using Cerulion.Geometry.Boxes;
using Cerulion.Geometry.Segments;
using Cerulion.Geometry.Vectors;
using Cerulion.Maps.Specials;
using Cerulion.Maps.Specials.ZDoom;
using Cerulion.Models;
using Cerulion.Render.Common.World;
using Cerulion.Render.OpenGL.Context;
using Cerulion.Render.OpenGL.Renderers.Legacy.World.Shader;
using Cerulion.Render.OpenGL.Shared;
using Cerulion.Resources.Definitions.MapInfo;
using Cerulion.Resources.Definitions.SoundInfo;
using Cerulion.Util;
using Cerulion.Util.Config.Components;
using Cerulion.Util.Configs.Components;
using Cerulion.Util.Extensions;
using Cerulion.Util.RandomGenerators;
using Cerulion.World.Cheats;
using Cerulion.World.Entities.Definition;
using Cerulion.World.Entities.Definition.Composer;
using Cerulion.World.Entities.Definition.Flags;
using Cerulion.World.Entities.Definition.Properties;
using Cerulion.World.Entities.Definition.Properties.Components;
using Cerulion.World.Entities.Definition.States;
using Cerulion.World.Entities.Inventories;
using Cerulion.World.Entities.Inventories.Powerups;
using Cerulion.World.Geometry.Sectors;
using Cerulion.World.Physics;
using Cerulion.World.Sound;
using Cerulion.World.StatusBar;
using NLog;
using System;
using System.Collections.Generic;
using System.Linq;
using static Cerulion.Util.Assertion.Assert;
using static Cerulion.World.Entities.EntityManager;

namespace Cerulion.World.Entities.Players;

public class Player : Entity
{
    public const double MaxMovement = 30.0;
    public const double ForwardMovementSpeedWalk = 0.78125;
    public const double ForwardMovementSpeedRun = 1.5625;
    public const double SideMovementSpeedWalk = 0.75;
    public const double SideMovementSpeedRun = 1.25;
    public const double AirControl = 0.00390625;
    private const double PlayerViewDivider = 8.0;
    private const double ViewHeightMin = 4.0;
    private const double DeathHeight = 8.0;
    public const double FastTurnSpeed = 7.03125 / 180 * Math.PI;
    private const double SlowTurnSpeed = 1.7578125 / 180 * Math.PI;
    private const double NormalTurnSpeed = 3.515625 / 180 * Math.PI;
    private const int JumpDelayTicks = 7;
    private const int SlowTurnTicks = 6;
    private const double MaxPitch = Camera.MaxPitch;
    public const double WaterJumpSpeed = 3.5;
    private static readonly PowerupType[] PowerupsWithBrightness = [PowerupType.LightAmp, PowerupType.Invulnerable];
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    // These are set instantly from mouse movement.
    // They are added when rendering so the view does not need to be interpolated.
    public double ViewAngleRadians;
    public double ViewPitchRadians;

    public int PlayerNumber;
    public double PrevAngle;
    public int DamageCount;
    public int BonusCount;
    public int Armor;
    public TickCommand TickCommand = new();
    public int ExtraLight;
    public int TurnTics;
    public EntityProperties? ArmorProperties => ArmorDefinition?.Properties;
    public EntityDefinition? ArmorDefinition;
    public PlayerState PlayerState;
    public PlayerStats PlayerStats;

    protected double m_prevPitch;
    protected double m_viewZ;
    protected double m_prevViewZ;
    protected bool m_interpolateAngle;

    private bool m_isJumping;
    private bool m_hasNewWeapon;
    private bool m_strafeCommand;
    private int m_jumpTics;
    private int m_deathTics;
    private double m_viewBob;
    private double m_jumpStartZ = double.MaxValue;
    private WeakEntity m_killer = WeakEntity.Default;

    private Vec3D m_quake;
    Vec3D m_chaseCam;
    Vec3D m_prevChaseCam;
    private int m_lastQuakeTick;

    private readonly OldCamera m_camera = new(Vec3F.Zero, Vec3F.Zero, 0, 0);

    /// <summary>
    /// The actor the rendered view comes from, or null for the player's own body.
    /// This is the reference's <c>player_t::camera</c>: a script sets it with
    /// <c>ChangeCamera</c> and the view follows that actor, while input, the HUD,
    /// messages and the status bar stay on this player.
    /// </summary>
    public Entity? CameraActor { get; private set; }

    /// <summary>
    /// The reference's <c>CF_REVERTPLEASE</c>: the first tic the player actually
    /// moves puts the view back in their own head.
    /// </summary>
    public bool RevertCamera;

    /// <summary>
    /// The entity the view is drawn from: the script camera when one is set and
    /// still alive, otherwise this player.
    /// </summary>
    public Entity ViewEntity => ActiveCameraActor ?? this;

    private Entity? ActiveCameraActor => CameraActor is { IsDisposed: false } actor ? actor : null;

    /// <summary>
    /// The saved camera entity id, held until every restored entity is linked. Zero
    /// when there is nothing to resolve.
    /// </summary>
    private int m_pendingCameraId;

    public IAudioSource?[] SoundChannels = new IAudioSource[Constants.MaxSoundChannels];

    public Inventory Inventory;
    public Weapon? Weapon;
    public Weapon? PendingWeapon;
    public Weapon? AnimationWeapon;

    /// <summary>
    /// The player's sprite layers: the weapon, its flash and whatever a mod adds with
    /// <c>A_Overlay</c>. It owns the animation of all of them, so the weapon has no
    /// frame state of its own.
    /// </summary>
    public PSpriteTable PSprites { get; private set; } = null!;
    public int WeaponSlot;
    public int WeaponSubSlot;
    public Vec2D PrevWeaponOffset;
    public Vec2D WeaponOffset;
    public Vec2D PrevWeaponBobOffset;
    public Vec2D WeaponBobOffset;
    public WeakEntity Attacker = WeakEntity.Default;
    public WeakEntity CrosshairTarget = WeakEntity.Default;
    public PlayerStatusBar StatusBar;
    public PlayerCheats Cheats = new();
    public PlayerInfo Info = new();
    public PlayerTracers Tracers = new();
    public bool IsVooDooDoll;
    public bool IsSyncVooDoo;
    public bool Refire;
    public bool AttackDown;
    public double DeltaViewHeight;
    public double ViewHeight;
    public bool WeaponFlashState;

    /// <summary>
    /// PROP_FROZEN: the player can look and fire, but cannot move.
    /// </summary>
    public bool Frozen;

    /// <summary>
    /// PROP_TOTALLYFROZEN: only +use survives, as the reference's CheckFrozen leaves it. A script
    /// uses this to hold the player still while it plays an intro, and clears it when it is over. Not
    /// saved, unlike the reference's cheat flags.
    /// </summary>
    public bool TotallyFrozen;

    /// <summary>
    /// Applies an ACS <c>SetPlayerProperty</c>, returning false for a property this engine does not
    /// implement so the caller can report it instead of silently doing nothing.
    /// </summary>
    /// <remarks>
    /// Only the cheat-style flags a script can meaningfully set here are implemented: frozen,
    /// totally frozen and god mode. The powerup properties are left out because a script gives a
    /// powerup with <c>GiveInventory</c>, and the movement flags (fly, noclip) are engine cheats with
    /// their own state that a script would fight with. Unlike the reference, these flags are not
    /// saved: a save taken mid intro reloads the map's script thread but not the freeze, which is
    /// why the HUD state below is deliberately not saved either.
    /// </remarks>
    public bool SetPlayerProperty(int property, bool on)
    {
        switch (property)
        {
            case 0: // PROP_FROZEN
                Frozen = on;
                return true;
            case 4: // PROP_TOTALLYFROZEN
                TotallyFrozen = on;
                return true;
            case 21: // PROP_GODMODE
                // Set, not toggle: the cheat path flips the flag and prints the cheat message, so a
                // script that sets god mode twice would turn it off.
                if (on)
                    Cheats.SetCheatActive(CheatType.God);
                else
                    Cheats.SetCheatInactive(CheatType.God);

                Flags.SetInvulnerable(on);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// The definition whose frame is being dispatched right now, and the caller that
    /// pointed the layer it belongs to (null when the player pawn is the caller, as
    /// the reference's <c>DPSprite.Caller</c> stores the pawn). They describe the
    /// frame action that is running, not the player, so they are never saved; a
    /// frame action reads them to pick the behaviour and the <c>invoker</c>.
    /// </summary>
    internal EntityDefinition? StateDefinition;
    internal Weapon? StateCallerWeapon;

    // Possible line with middle texture clipping player's view.
    public bool ViewLineClip;
    public bool ViewPlaneClip;
    public int AirSupplyTicks;
    public int AirTicks;

    public override Player? PlayerObj => this;
    public override bool IsPlayer => true;

    /// <summary>The layer the weapon is drawn and advanced through, or null when none is up.</summary>
    public PSprite? WeaponSprite => PSprites.Find(PSpriteLayers.Weapon);

    /// <summary>The frame the weapon layer is on, or null when no weapon is up.</summary>
    public EntityFrame? WeaponFrame => WeaponSprite?.State.Frame;

    /// <summary>
    /// The layer a mod asked for. A layer that does not exist has not been created by
    /// <c>A_Overlay</c> yet, so null is a legitimate answer a script tests with
    /// <c>if (psp)</c>.
    /// </summary>
    public PSprite? FindPSprite(int layer) => PSprites.Find(layer);

    /// <summary>True when the weapon layer is sitting on the state <paramref name="label"/> starts.</summary>
    public bool IsWeaponState(string label)
    {
        PSprite? sprite = WeaponSprite;
        if (sprite?.Definition is not { } definition)
            return false;

        return definition.States.Labels.TryGetValue(label, out int index) && sprite.State.FrameIndex == index;
    }
    public override int ProjectileKickBack => Weapon == null ? WorldStatic.World.GameInfo.DefKickBack : Weapon.KickBack;
    public virtual bool IsCamera => false;

    public virtual bool DrawFullBright()
    {
        if (WorldStatic.World.Config.Render.Fullbright)
            return true;

        foreach (PowerupType powerupType in PowerupsWithBrightness)
        {
            if (powerupType == PowerupType.Invulnerable && WorldStatic.World.Config.Render.AlternativeInvulnerabilityOverlay)
                continue;

            IPowerup? powerup = Inventory.GetPowerup(powerupType);
            if (powerup != null)
                return powerup.DrawPowerupEffect;
        }

        return false;
    }

    public bool HasLightAmp() => Inventory.GetPowerup(PowerupType.LightAmp) != null;

    public bool DrawInvulnerableColorMap() => 
        !WorldStatic.World.Config.Render.AlternativeInvulnerabilityOverlay &&
        Inventory.PowerupEffectColorMap is { DrawPowerupEffect: true };
    public int GetExtraLightRender() => WorldStatic.World.Config.Render.ExtraLight + (ExtraLight * Constants.ExtraLightFactor);

    public override double ViewZ => m_viewZ;
    public override SoundChannel WeaponSoundChannel => SoundChannel.Weapon;
    public override bool IsInvulnerable => Flags.Invulnerable() || Inventory.IsPowerupActive(PowerupType.Invulnerable);
    public override bool CanMakeSound() => !IsVooDooDoll;

    public Player()
    {
        Inventory = null!;
        StatusBar = null!;
    }

    public void Set(int index, int id, int thingId, EntityDefinition definition, in Vec3D position, double angleRadians,
        Sector sector, IWorld world, int playerNumber)
    {
        Precondition(playerNumber >= 0, "Player number should not be negative");
        base.Set(index, id, thingId, definition, position, angleRadians, sector, world, default);

        PlayerNumber = playerNumber;
        // Going to default to true for players, otherwise jumping without moving X/Y can allow for clipping through ceilings
        // See PhysicsManager.MoveZ
        MoveLinked = true;
        PSprites = new PSpriteTable(this);
        Inventory = new Inventory(this, world.EntityManager.DefinitionComposer);

        PrevAngle = AngleRadians;
        ViewHeight = definition.Properties.Player.ViewHeight;
        m_viewZ = m_prevViewZ = Definition.Properties.Player.ViewHeight;

        WeaponOffset.Y = Constants.WeaponBottom;
        PrevWeaponOffset.Y = Constants.WeaponBottom;

        StatusBar = new PlayerStatusBar(this);
        SetPlayerInfo();
        SetupEvents();
        ResetAirSupply(false);
    }

    public void Set(int index, PlayerModel playerModel, Dictionary<int, EntityModelPair> entities, EntityDefinition definition, IWorld world)
    {
        Precondition(playerModel.Number >= 0, "Player number should not be negative");
        Set(index, playerModel, definition, world);
        PSprites = new PSpriteTable(this);

        PlayerNumber = playerModel.Number;
        AngleRadians = playerModel.AngleRadians;
        PitchRadians = playerModel.PitchRadians;
        m_pendingCameraId = playerModel.Camera ?? 0;
        RevertCamera = playerModel.RevertCamera ?? false;
        DamageCount = playerModel.DamageCount;
        BonusCount = playerModel.BonusCount;
        ExtraLight = playerModel.ExtraLight;
        m_isJumping = playerModel.IsJumping;
        m_jumpTics = playerModel.JumpTics;
        m_deathTics = playerModel.DeathTics;
        ViewHeight = playerModel.ViewHeight;
        m_viewZ = playerModel.ViewZ;
        DeltaViewHeight = playerModel.DeltaViewHeight;
        WeaponSlot = playerModel.WeaponSlot;
        WeaponSubSlot = playerModel.WeaponSubSlot;
        AttackDown = playerModel.AttackDown;
        Refire = playerModel.Refire;
        Armor = playerModel.Armor;
        PlayerStats = playerModel.PlayerStats;

        Inventory = new Inventory(playerModel, this, world.EntityManager.DefinitionComposer);

        if (playerModel.ArmorDefinition != null)
            ArmorDefinition = WorldStatic.EntityManager.DefinitionComposer.GetByName(playerModel.ArmorDefinition);

        if (playerModel.Weapon != null)
            Weapon = Inventory.Weapons.GetWeapon(playerModel.Weapon);
        if (playerModel.PendingWeapon != null)
            PendingWeapon = Inventory.Weapons.GetWeapon(playerModel.PendingWeapon);
        if (playerModel.AnimationWeapon != null)
            AnimationWeapon = Inventory.Weapons.GetWeapon(playerModel.AnimationWeapon);

        // The layers need the animation weapon to resolve their definition, and the
        // weapon offset comes back with layer 1's saved offset.
        RestorePSprites(playerModel.PSprites);

        if (playerModel.Attacker.HasValue && entities.TryGetValue(playerModel.Attacker.Value, out var attacker))
            SetAttacker(attacker.Entity);
        if (playerModel.Killer.HasValue && entities.TryGetValue(playerModel.Killer.Value, out var killer))
            m_killer = new WeakEntity(killer.Entity);

        if (playerModel.AirTicks.HasValue)
            AirTicks = playerModel.AirTicks.Value;
        else
            ResetAirSupply();

        PrevAngle = AngleRadians;
        m_prevPitch = PitchRadians;
        m_prevViewZ = m_viewZ;

        m_viewBob = playerModel.Bob;
        if (playerModel.WeaponBobX.HasValue && playerModel.WeaponBobY.HasValue)
        {
            WeaponBobOffset.X = playerModel.WeaponBobX.Value;
            WeaponBobOffset.Y = playerModel.WeaponBobY.Value;
            PrevWeaponBobOffset = WeaponBobOffset;
        }

        StatusBar = new PlayerStatusBar(this);

        for (int i = 0; i < playerModel.Cheats.Count; i++)
            Cheats.SetCheatActive((CheatType)playerModel.Cheats[i]);

        SetPlayerInfo();
        SetupEvents();
    }

    private void SetupEvents()
    {
        Inventory.Weapons.WeaponsCleared += Inventory_WeaponsCleared;
        Inventory.Weapons.WeaponRemoved += Weapons_WeaponRemoved;
    }

    private void Weapons_WeaponRemoved(object? sender, Weapon removeWeapon)
    {
        if (ReferenceEquals(Weapon, removeWeapon))
        {
            ForceLowerWeapon(setTop: false);
            ForceSwitchWeapon();
        }

        if (ReferenceEquals(PendingWeapon, removeWeapon))
        {
            ForceLowerWeapon(setTop: false);
            ForceSwitchWeapon();
        }

        // The removed weapon no longer exists for a script layer: the reference's
        // Caller pointer clears with the actor, so its overlays keep animating but
        // stop resolving an invoker that needs the weapon's holder.
        PSprites.ClearCaller(removeWeapon);
    }

    private void Inventory_WeaponsCleared(object? sender, EventArgs e)
    {
        if (Weapon != null || PendingWeapon != null)
            ForceLowerWeapon(setTop: false);
        PendingWeapon = null;
        PSprites.ClearCaller(null);
    }

    public void SetAttacker(Entity? entity) =>
        Attacker = new WeakEntity(entity);

    public void SetCrosshairTarget(Entity? entity) =>
        CrosshairTarget = new WeakEntity(entity);

    private void SetPlayerInfo()
    {
        Info.Name = WorldStatic.World.Config.Player.Name;
        Info.Gender = WorldStatic.World.Config.Player.Gender;
    }

    public PlayerModel ToPlayerModel(PlayerModel playerModel)
    {
        playerModel.Number = PlayerNumber;
        playerModel.PitchRadians = PitchRadians;
        playerModel.Camera = CameraActor?.Id;
        playerModel.RevertCamera = RevertCamera;
        playerModel.DamageCount = DamageCount;
        playerModel.BonusCount = BonusCount;
        playerModel.ExtraLight = ExtraLight;
        playerModel.IsJumping = m_isJumping;
        playerModel.JumpTics = m_jumpTics;
        playerModel.DeathTics = m_deathTics;
        playerModel.ViewHeight = ViewHeight;
        playerModel.ViewZ = ViewZ;
        playerModel.DeltaViewHeight = DeltaViewHeight;
        playerModel.Bob = m_viewBob;
        playerModel.WeaponBobX = WeaponBobOffset.X;
        playerModel.WeaponBobY = WeaponBobOffset.Y;
        playerModel.Killer = m_killer.Get()?.Id;
        playerModel.Attacker = Attacker.Get()?.Id;
        playerModel.Weapon = Weapon?.Definition.Name;
        playerModel.PendingWeapon = PendingWeapon?.Definition.Name;
        playerModel.AnimationWeapon = AnimationWeapon?.Definition.Name;
        playerModel.WeaponSlot = WeaponSlot;
        playerModel.WeaponSubSlot = WeaponSubSlot;
        playerModel.PSprites = GetPSpriteModels();
        playerModel.AttackDown = AttackDown;
        playerModel.Refire = Refire;
        playerModel.ArmorDefinition = ArmorDefinition?.Name;
        playerModel.Armor = Armor;
        playerModel.PlayerStats = PlayerStats;
        playerModel.AirTicks = AirTicks;

        Inventory.ToInventoryModel(playerModel.Inventory);

        playerModel.Cheats.Clear();
        var cheats = Cheats.GetActiveCheats();
        for (int i = 0; i < cheats.Count; i++)
            playerModel.Cheats.Add((int)cheats[i]);

        ToEntityModel(playerModel);
        return playerModel;
    }

    /// <summary>
    /// Writes every sprite layer for the save. Layer 1's offset is the player's weapon
    /// offset and travels with it, so the saved picture and the saved weapon position
    /// cannot disagree.
    /// </summary>
    private List<PSpriteModel> GetPSpriteModels()
    {
        List<PSpriteModel> models = new(PSprites.Count);

        foreach (PSprite sprite in PSprites.Layers)
        {
            models.Add(new PSpriteModel
            {
                Id = sprite.Id,
                Definition = sprite.Definition?.Name ?? string.Empty,
                Caller = sprite.Caller?.Definition.Name ?? string.Empty,
                FrameIndex = sprite.State.FrameIndex,
                Tics = sprite.State.CurrentTick,
                X = sprite.X,
                Y = sprite.Y,
                Alpha = sprite.Alpha,
                ScaleX = sprite.Scale.X,
                ScaleY = sprite.Scale.Y,
                Flags = sprite.Flags
            });
        }

        return models;
    }

    /// <summary>
    /// Rebuilds the layers from the save. A layer whose definition no longer exists is
    /// dropped, which is what a mod that changed between the save and the load needs.
    /// </summary>
    private void RestorePSprites(List<PSpriteModel> models)
    {
        for (int i = 0; i < models.Count; i++)
        {
            PSpriteModel model = models[i];

            EntityDefinition? definition =
                WorldStatic.EntityManager.DefinitionComposer.GetByName(model.Definition);

            if (definition == null)
                continue;

            if (model.FrameIndex < 0 || model.FrameIndex >= WorldStatic.Frames.Count)
                continue;

            PSprite? sprite = PSprites.GetOrCreate(model.Id);
            if (sprite == null)
                continue;

            sprite.Definition = definition;
            sprite.Caller = ResolveRestoredCaller(model);
            sprite.State = new FrameState(this, new FrameStateModel
            {
                FrameIndex = model.FrameIndex,
                Tics = model.Tics,
                PlayerSprite = model.Id == PSpriteLayers.Weapon
            });

            sprite.Alpha = model.Alpha;
            sprite.Scale = (model.ScaleX, model.ScaleY);
            sprite.Flags = model.Flags;
            sprite.X = model.X;
            sprite.Y = model.Y;
            sprite.ResetInterpolation();
        }

        // A save written before the layer table existed, or one whose weapon layer no
        // longer resolves, has no layer 1. Without one nothing raises, fires or draws
        // the weapon again, so put the current weapon back on its Select state instead
        // of leaving the player permanently unarmed.
        if (AnimationWeapon != null && PSprites.Find(PSpriteLayers.Weapon) == null)
        {
            WeaponOffset = new Vec2D(1, Constants.WeaponBottom);
            PrevWeaponOffset = WeaponOffset;
            SetWeaponFrameState(AnimationWeapon, Constants.FrameStates.Select);
        }
    }

    /// <summary>
    /// The weapon a restored layer was pointed by. A name that is no longer owned
    /// cannot be resolved, so the layer keeps no caller and its block reads the pawn
    /// as <c>invoker</c>; the reference's pointer would have been null in that case
    /// too. A save written before the caller was saved carries none at all.
    /// </summary>
    private Weapon? ResolveRestoredCaller(PSpriteModel model)
    {
        if (model.Caller.Length == 0)
            return null;

        Weapon? weapon = Inventory.Weapons.GetWeapon(model.Caller);
        if (weapon == null)
        {
            Log.Info("ZScript: sprite layer {0} was pointed by '{1}', which this save no longer owns; it starts without a caller",
                model.Id, model.Caller);
        }

        return weapon;
    }

    /// <summary>
    /// Gives every owned weapon with a script class the hidden entity that runs it.
    /// A save written before weapon behaviours existed has none, and a restored one
    /// is found instead of duplicated. Called once the world is linked and its
    /// inventory effects are registered, so <c>FindInventoryEffect</c> sees them.
    /// </summary>
    internal void EnsureWeaponScriptEntities()
    {
        foreach (Weapon weapon in Inventory.Weapons.GetOwnedWeapons())
            weapon.EnsureScriptEntity();
    }

    public void VoodooSync(Player player)
    {
        Armor = player.Armor;
        ArmorDefinition = player.ArmorDefinition;
        base.CopyProperties(player);
        // NoClip did not apply to the player
        Flags.ClearNoClip();

        var items = player.Inventory.GetInventoryItems();
        for (int i = 0; i < items.Count; i++)
        {
            InventoryItem item = items[i];
            if (!Inventory.HasItem(item.Definition))
                Inventory.Add(item.Definition, item.Amount);
            else
                Inventory.SetAmount(item.Definition, item.Amount);
        }
    }

    public override void CopyProperties(Entity entity)
    {
        if (entity.PlayerObj != null)
        {
            Player player = entity.PlayerObj;
            foreach (InventoryItem item in player.Inventory.GetInventoryItems())
            {
                if (!Inventory.IsPowerup(item.Definition))
                    Inventory.Add(item.Definition, item.Amount);
            }

            foreach (Weapon weapon in player.Inventory.Weapons.GetWeaponsInSelectionOrder())
                GiveWeapon(weapon.Definition, giveDefaultAmmo: false, autoSwitch: false);

            if (player.Weapon != null)
            {
                Weapon? setWeapon = Inventory.Weapons.GetWeapon(player.Weapon.Definition.Name);
                if (setWeapon != null)
                    ChangeWeapon(setWeapon);
            }

            foreach (CheatType cheat in player.Cheats.GetActiveCheats())
                Cheats.SetCheatActive(cheat);

            ArmorDefinition = player.ArmorDefinition;
            Armor = player.Armor;
        }

        base.CopyProperties(entity);
        m_hasNewWeapon = false;
    }

    public void SetDefaultInventory()
    {
        EntityDefinition? startWeaponDef = null;
        foreach (var item in Properties.Player.StartItem)
        {
            GiveItem(item.Name, item.Amount, out EntityDefinition? definition);
            if (definition == null)
                Log.Error($"Invalid player start item: {item.Name}");
            else if (definition != null && IsWeapon(definition))
                startWeaponDef = definition;
        }

        if (startWeaponDef != null)
        {
            var weapon = Inventory.Weapons.GetWeapon(startWeaponDef.Name);
            if (weapon != null)
            {
                SetWeaponBottom();
                PendingWeapon = weapon;
                BringupWeapon();
            }
        }

        Health = Definition.Properties.Health;
        Armor = 0;

        m_hasNewWeapon = false;
    }

    private void GiveItem(string name, int amount, out EntityDefinition? definition)
    {
        definition = WorldStatic.EntityManager.DefinitionComposer.GetByName(name);
        if (definition == null)
            return;

        if (IsWeapon(definition))
            GiveWeapon(definition, null, giveDefaultAmmo: false, autoSwitch: false);
        else
            GiveItemBase(definition, null, false, amount);
    }

    public bool HasNewWeapon() => m_hasNewWeapon;

    public Vec3D GetViewPosition() =>
        new(Position.X, Position.Y, Position.Z + m_viewZ);

    public Vec3D GetPrevViewPosition() =>
        new(PrevPosition.X, PrevPosition.Y, PrevPosition.Z + m_prevViewZ);

    public void SetAndSmoothZ(double z)
    {
        if (Position.Z < z)
        {
            ViewHeight -= z - Position.Z;
            DeltaViewHeight = (Definition.Properties.Player.ViewHeight - ViewHeight) / PlayerViewDivider;
            SetViewHeight();
        }

        Position.Z = z;
    }

    public override void Hit(in Vec3D velocity)
    {
        if (velocity.Z < 0 && OnGround)
        {
            // If we're airborne and just landed on the ground, we need a delay
            // for jumping. This should only happen if we've coming down from a manual jump.
            if (m_isJumping)
                m_jumpTics = JumpDelayTicks;

            // Check if the player is landing where they started. Otherwise a normal jump would play the oof sound.
            bool hardHit = (WorldStatic.World.Gravity > 1 || Position.Z != m_jumpStartZ) && velocity.Z < -(WorldStatic.World.Gravity * 8);
            if (hardHit && !Flags.NoGravity() && !IsDead())
            {
                PlayLandSound();
                DeltaViewHeight = velocity.Z / PlayerViewDivider;
            }

            m_isJumping = false;
            m_jumpStartZ = double.MaxValue;
        }

        if (!Flags.NoGravity() && !Flags.NoClip() && !IsDead() && BlockingBlockLineIndex != -1 &&
            Sector.Friction > Constants.DefaultFriction && (Sector.SectorEffect & SectorEffect.Friction) != 0 &&
            Position.Z <= Sector.Floor.Z &&
            Math.Abs(velocity.X) + Math.Abs(velocity.Y) > 8 &&
            CheckIcyBounceLineAngle(World.Blockmap.BlockLines[BlockingBlockLineIndex].Segment, velocity))
        {
            var existingSound = SoundChannels[(int)SoundChannel.Default];
            if (existingSound == null || !existingSound.AudioDataRef().SoundInfo.Name.EndsWithIgnoreCase("*grunt"))
                PlayGruntSound();
            var bounceVelocity = MathHelper.BounceVelocity(velocity.XY);
            Velocity.X = bounceVelocity.X / 2;
            Velocity.Y = bounceVelocity.Y / 2;
        }

        base.Hit(velocity);
    }

    private bool CheckIcyBounceLineAngle(in Seg2D segment, in Vec3D velocity)
    {
        var onFront = segment.OnRight(Position);
        var velocityAngle = Math.Atan2(velocity.Y, velocity.X);
        var lineAngle = onFront ? segment.Start.Angle(segment.End) : segment.End.Angle(segment.Start);
        var bounceAngle = MathHelper.GetPositiveAngle(velocityAngle - lineAngle);

        return bounceAngle > MathHelper.QuarterPi && bounceAngle < MathHelper.HalfPi + MathHelper.QuarterPi;
    }

    public override void ResetInterpolation()
    {
        ViewHeight = Definition.Properties.Player.ViewHeight;
        m_prevViewZ = m_viewZ;
        PrevAngle = AngleRadians;
        m_prevPitch = PitchRadians;
        DeltaViewHeight = 0;
        PrevWeaponOffset = WeaponOffset;
        PrevWeaponBobOffset = WeaponBobOffset;
        m_prevChaseCam = m_chaseCam;

        ViewAngleRadians = 0;
        ViewPitchRadians = 0;

        base.ResetInterpolation();
    }

    public void ResetChaseCamInterpolation()
    {
        m_prevChaseCam = Vec3D.Zero;
    }

    public override void SetRaiseState(bool restoreFlags = true)
    {
        base.SetRaiseState();
        PendingWeapon = Weapon;
        BringupWeapon();
        m_killer = new WeakEntity(null);
    }

    public override bool CanDamage(Entity source, DamageType damageType)
    {
        // Always return true for now - this will likely change with multiplayer options
        return true;
    }

    public void AddToYaw(double delta, bool isMouse)
    {
        if (isMouse)
        {
            ViewAngleRadians += delta;
            return;
        }

        AngleRadians = MathHelper.GetPositiveAngle(AngleRadians + delta);
    }

    public void AddToPitch(double delta, bool isMouse)
    {
        if (isMouse)
        {
            ViewPitchRadians = AddPitch(ViewPitchRadians, delta);
            return;
        }

        PitchRadians = AddPitch(PitchRadians, delta);
    }

    private static double AddPitch(double pitch, double delta)
    {
        pitch = MathHelper.Clamp(pitch + delta, -MaxPitch, MaxPitch);
        return pitch;
    }

    private Vec3D CalculateChaseCamPos(Vec3D position, double angle, double pitch)
    {
        var unitBack = Vec3D.UnitSphere(angle, pitch) * World.Config.Game.ChaseDistance.Value;
        var unitLeft = Vec2D.UnitCircle(angle + MathHelper.QuarterPi) * World.Config.Game.ChaseOffset.Value;

        position -= unitBack;
        position.Z += World.Config.Game.ChaseHeight;

        position.X -= unitLeft.X;
        position.Y -= unitLeft.Y;

        return position;
    }

    private Vec3D ClampCameraPos(Vec3D playerPos, Vec3D cameraPos, double angle)
    {
        if (Flags.NoClip())
            return cameraPos;

        var distance = (double)World.Config.Game.ChaseDistance.Value;
        var testAngle = angle + MathHelper.Pi;
        // Need to recompute this for use with Math.Tan for slope space math. The world is using spherical coordinates and is not compatible.
        var pitch = Math.Atan((cameraPos.Z - playerPos.Z) / distance);
        var tanPitch = Math.Tan(pitch);
        var zOffset = tanPitch * distance;

        var intersect = Vec3D.Zero;
        var end = new Vec3D(cameraPos.X, cameraPos.Y, playerPos.Z + zOffset);

        var bi = World.FireHitScan(this, playerPos, end, testAngle, pitch, distance, Constants.HitscanTestDamage,
            HitScanOptions.PassThroughEntities | HitScanOptions.NoIgnoreSky, tanPitch, ref intersect, out var hitSector, out var hitPlane3D);

        if (bi.HasValue && bi.Value.GetIndex(out var blockLine) == Physics.Blockmap.IntersectType.Line)
        {
            ref var line = ref World.Blockmap.BlockLines[blockLine];
            var angleToWall = intersect.Angle(playerPos.XY);
            var unit = Vec2D.UnitCircle(angleToWall);
            cameraPos.X = intersect.X + unit.X;
            cameraPos.Y = intersect.Y + unit.Y;

            if (!ShaderVars.ReversedZ)
                cameraPos = PushFromWall(cameraPos, line.Segment);
        }

        if (hitSector != null && hitSector.Sector3D != null)
            hitPlane3D = hitSector.Floor;

        const double PlaneOffset = 4;
        if (hitPlane3D != null)
        {
            if (hitPlane3D.Facing == SectorPlaneFace.Floor)
                cameraPos.Z = Math.Min(hitPlane3D.Z - PlaneOffset, cameraPos.Z);
            else
                cameraPos.Z = Math.Min(hitPlane3D.Z + PlaneOffset, cameraPos.Z);
        }
        if (hitSector != null)
        {
            cameraPos.Z = Math.Max(hitSector.Floor.Z + PlaneOffset, cameraPos.Z);
            cameraPos.Z = Math.Min(hitSector.Ceiling.Z - PlaneOffset, cameraPos.Z);
        }
        else
        {
            cameraPos.Z = Math.Max(HighestFloorZ + PlaneOffset, cameraPos.Z);
            cameraPos.Z = Math.Min(LowestCeilingZ - PlaneOffset, cameraPos.Z);
        }

        if (hitSector == null && hitPlane3D == null)
        {
            var testEntity = World.TestClampEntity;
            testEntity.Radius = Radius;
            testEntity.Height = 1;
            testEntity.Position = cameraPos;
            testEntity.PrevPosition = cameraPos;

            World.Link(testEntity);

            var lowestCeilingZ = testEntity.LowestCeilingZ - PlaneOffset;
            var highestFloorZ = testEntity.HighestFloorZ + PlaneOffset;

            cameraPos.Z = Math.Max(highestFloorZ, cameraPos.Z);
            cameraPos.Z = Math.Min(lowestCeilingZ, cameraPos.Z);

            testEntity.UnlinkFromWorld();
        }

        return cameraPos;
    }

    private static Vec3D PushFromWall(Vec3D cameraPos, in Seg2D line)
    {
        var wallAngle = line.Start.Angle(line.End);
        var tx = Math.Cos(wallAngle);
        var ty = Math.Sin(wallAngle);
        var frontSide = line.OnRight(cameraPos);

        var normal = frontSide ? new Vec2D(ty, -tx) : new Vec2D(-ty, tx);
        normal.Normalize();

        cameraPos.X += normal.X * 8.0;
        cameraPos.Y += normal.Y * 8.0;
        return cameraPos;
    }

    public bool IsChaseCamera() =>
        ActiveCameraActor == null &&
        (World.Config.Game.Chase.Value || (World.Config.Game.DeathCamera.Value && IsDead()));

    /// <summary>
    /// Points the view at another actor, or back at this player when
    /// <paramref name="actor"/> is null. <paramref name="revert"/> arms the
    /// reference's <c>CF_REVERTPLEASE</c>, which puts the view back the first time the
    /// player moves; a false value leaves an already armed hand-back alone, which is
    /// what the reference's <c>if (arg2)</c> does.
    /// </summary>
    public void SetCamera(Entity? actor, bool revert)
    {
        if (actor == null)
        {
            ClearCamera();
            return;
        }

        CameraActor = actor;

        if (revert)
            RevertCamera = true;
    }

    /// <summary>
    /// Puts the view back in the player's own body.
    /// </summary>
    public void ClearCamera()
    {
        CameraActor = null;
        RevertCamera = false;
    }

    /// <summary>
    /// Rebinds the saved view camera once every entity is linked. The camera can be
    /// created after the player in the same save, so the id cannot be resolved while
    /// the player itself is restored.
    /// </summary>
    public void ResolveSavedCamera(Dictionary<int, EntityModelPair> entities)
    {
        if (m_pendingCameraId != 0 && entities.TryGetValue(m_pendingCameraId, out var camera))
            SetCamera(camera.Entity, RevertCamera);
        else
            ClearCamera();

        m_pendingCameraId = 0;
    }

    public OldCamera GetCamera(double t, CameraOptions options = CameraOptions.Default)
    {
        if (ActiveCameraActor is { } viewActor && !ReferenceEquals(viewActor, this))
        {
            // A camera that is a player's body uses that player's own view, exactly as
            // the reference's `camera->player` branch does; only a camera with no
            // player takes the plain actor path below.
            if (viewActor is Player viewPlayer)
                return viewPlayer.GetCamera(t, options);

            return GetActorCamera(viewActor, t);
        }

        var originalPos = GetViewPosition();
        var currentPos = originalPos;
        var prevPos = GetPrevViewPosition();

        var chase = IsChaseCamera() && !World.IsFreeCamMode;
        if (chase)
        {
            originalPos.Z -= m_viewBob;
            originalPos = CalculateChaseCamPos(originalPos, AngleRadians, PitchRadians);
            originalPos = ClampCameraPos(new Vec3D(Position.X, Position.Y, Position.Z + Height), originalPos, AngleRadians);
            currentPos = originalPos;

            if (m_prevChaseCam.X == 0 && m_prevChaseCam.Y == 0 && m_prevChaseCam.Z == 0)
                m_prevChaseCam = currentPos;

            m_chaseCam = currentPos;
            prevPos = m_prevChaseCam;
        }
        else
        {
            ResetChaseCamInterpolation();
        }

        if ((options & CameraOptions.EarthQuake) != 0)
            currentPos += UpdateQuake(t);

        var position = prevPos.Interpolate(currentPos, t);
        if (chase)
            position = ClampCameraPos(new Vec3D(Position.X, Position.Y, Position.Z + Height), position, AngleRadians);

        CheckLineClip(currentPos);
        position = CheckPlaneClip(currentPos, prevPos, position);
        if (!Flags.NoClip() && !chase)
        {
            if (position.Z <= HighestFloorZ)
                position.Z = HighestFloorZ + 1;
            if (!ShaderVars.ReversedZ && position.Z > LowestCeilingZ - 8)
                position.Z = LowestCeilingZ - 8;            
        }

        double playerAngle = AngleRadians;
        double playerPitch = PitchRadians;

        if (!m_strafeCommand && !WorldStatic.World.Config.ShouldInterpolateMouse() && !IsMaxFpsTickRate())
        {
            playerAngle += ViewAngleRadians;
            playerPitch = MathHelper.Clamp(playerPitch + ViewPitchRadians, -MaxPitch, MaxPitch);
        }

        // When rendering, we always want the most up-to-date values. We
        // would only want to interpolate here if looking at another player
        // and would likely need to add more logic for wrapping around if
        // the player rotates from 359 degrees -> 2 degrees since that will
        // interpolate in the wrong direction.
        if (m_interpolateAngle)
        {
            float yaw = (float)InterpolateAngle(PrevAngle, playerAngle, t);
            float pitch = (float)(m_prevPitch + t * (playerPitch - m_prevPitch));
            m_camera.Set(position.Float, originalPos.Float, yaw, pitch);
        }
        else
        {
            float yaw = (float)MathHelper.GetPositiveAngle(playerAngle);
            float pitch = (float)(playerPitch);
            m_camera.Set(position.Float, originalPos.Float, yaw, pitch);
        }

        return m_camera;
    }

    /// <summary>
    /// The view through another actor, which is what the reference's
    /// <c>R_SetupFrame</c> does for a camera that has no player: the actor's origin
    /// plus its camera height, its own angles, and none of the player-only terms
    /// (bob, quake, wall clipping, mouse look offsets).
    /// </summary>
    private OldCamera GetActorCamera(Entity actor, double t)
    {
        double height = actor.GetCameraHeight();
        var prevPos = new Vec3D(actor.PrevPosition.X, actor.PrevPosition.Y, actor.PrevPosition.Z + height);
        var currentPos = new Vec3D(actor.Position.X, actor.Position.Y, actor.Position.Z + height);

        // The camera actor has no player of its own, so the player's line clip must
        // not leak in from the frame it last drew itself.
        ViewLineClip = false;

        var position = prevPos.Interpolate(currentPos, t);

        // Keep the view between its own sector's floor and ceiling, the way
        // R_SetupFrame clamps every camera and not only a player's.
        Sector viewSector = World.ToSubsector(position.X, position.Y).Sector;
        double floorZ = viewSector.ToFloorZ(position) + 4;
        double ceilingZ = viewSector.ToCeilingZ(position) - 4;
        currentPos.Z = Math.Min(Math.Max(currentPos.Z, floorZ), ceilingZ);
        position.Z = Math.Min(Math.Max(position.Z, floorZ), ceilingZ);

        float yaw = (float)InterpolateAngle(actor.PrevAngleRadians, actor.AngleRadians, t);
        float pitch = (float)(actor.PrevPitchRadians + (t * (actor.PitchRadians - actor.PrevPitchRadians)));
        m_camera.Set(position.Float, currentPos.Float, yaw, pitch);
        return m_camera;
    }

    /// <summary>
    /// Interpolates a yaw along the shortest arc, so a turn from 359 degrees to 2
    /// degrees does not spin the view the long way round.
    /// </summary>
    private static double InterpolateAngle(double prevAngle, double currentAngle, double t)
    {
        double prev = MathHelper.GetPositiveAngle(prevAngle);
        double current = MathHelper.GetPositiveAngle(currentAngle);

        if (Math.Abs(prev - current) >= MathHelper.Pi)
        {
            if (prev > current)
                prev -= MathHelper.TwoPi;
            else
                current -= MathHelper.TwoPi;
        }

        return prev + (t * (current - prev));
    }

    private Vec3D UpdateQuake(double t)
    {
        // Update at 70 times per second instead of 35 so it's more smooth like my brain.
        var quakeTick = World.GameTicker * 2 + (t >= 0.5 ? 1 : 0);
        if (quakeTick != m_lastQuakeTick)
        {
            var quakeIntensity = World.SpecialManager.GetQuakeIntensity(this);
            if (quakeIntensity == Vec3D.Zero)
            {
                m_quake = Vec3D.Zero;
                return m_quake;
            }

            var angle = World.SecondaryRandom.NextAngle();
            var cos = Math.Cos(angle);
            var sin = Math.Sin(angle);
            m_quake.X = cos * quakeIntensity.X * 2;
            m_quake.Y = sin * quakeIntensity.Y * 2;
            m_quake.Z = sin * quakeIntensity.Z * 2;
            m_lastQuakeTick = quakeTick;
        }
        return m_quake;
    }

    private void CheckLineClip(in Vec3D pos)
    {
        if (ShaderVars.ReversedZ)
            return;

        ViewLineClip = false;
        var box = new Box2D(pos.X, pos.Y, Radius);
        var blockmap = WorldStatic.World.Blockmap;
        var blockLines = WorldStatic.World.Blockmap.BlockLines;
        var it = blockmap.CreateBoxIteration(box);
        for (int by = it.BlockStartY; by <= it.BlockEndY; by++)
        {
            for (int bx = it.BlockStartX; bx <= it.BlockEndX; bx++)
            {
                ref var block = ref WorldStatic.World.Blockmap.Lines[by * it.Width + bx];
                int count = block.BlockLineIndex + block.BlockLineCount;
                for (int i = count - 1; i >= block.BlockLineIndex; i--)
                {
                    ref var blockLine = ref blockLines[i];
                    if (!box.Intersects(blockLine.Segment))
                        continue;

                    var line = WorldStatic.World.Lines[blockLine.LineId];
                    if (line.Front.Middle.TextureHandle != Constants.NoTextureIndex ||
                        (line.Back != null && line.Back.Middle.TextureHandle != Constants.NoTextureIndex))
                    {
                        ViewLineClip = true;
                        return;
                    }
                }
            }
        }
    }

    public void SetInterpolation()
    {
        m_interpolateAngle = ShouldInterpolate();

        PrevPosition = Position;
        PrevAngle = AngleRadians;
        m_prevPitch = PitchRadians;
        m_prevViewZ = m_viewZ;
        m_prevChaseCam = m_chaseCam;
    }

    public void PlayerTick()
    {
        // Matching Doom behavior for A_Saw
        if (Flags.JustAttacked())
        {
            TickCommand.AngleTurn = 0;
            TickCommand.SideMoveSpeed = 0;
            TickCommand.ForwardMoveSpeed = 3.125;
            Flags.ClearJustAttacked();
        }

        PrevWeaponOffset = WeaponOffset;
        PrevWeaponBobOffset = WeaponBobOffset;

        Inventory.Tick();
        AnimationWeapon?.Tick();

        // The weapon advances layers 1 and 1000 itself, because the fire logic runs
        // between them; everything else is a mod's overlay.
        PSprites.TickOverlays();
        StatusBar.Tick();

        // Match Boom functionality that continually checks to change weapons in G_BuildTickCmd
        if (AttackDown && !CheckAmmo() && PendingWeapon == null)
            TrySwitchWeapon();

        if (m_jumpTics > 0)
            m_jumpTics--;

        ViewHeight += DeltaViewHeight;

        if (DamageCount > 0)
            DamageCount--;

        if (BonusCount > 0)
            BonusCount--;

        if (m_deathTics > 0)
        {
            m_deathTics--;
            if (ViewHeight > DeathHeight)
                ViewHeight -= 1.0;
            else
                m_deathTics = 0;
        }

        SetBob();
        SetViewHeight();
        SetRunningFrameState();
        CheckAirSupply();

        if (IsDead())
            DeathTick();

        m_hasNewWeapon = false;
    }

    private void CheckAirSupply()
    {
        // A supply of zero or less means the level never drowns the player, which is
        // the reference's rule for `airsupply 0`; the timer is left refreshed.
        if (World.MapInfo.AirSupply <= 0 || WaterSubmersionLevel < SubmersionLevel.Full || IsInvulnerable)
            ResetAirSupply();
        else
            AirTicks--;

        if (AirTicks < 0 && (World.Gametick & 31) == 0)
            World.DamageEntity(this, null, Math.Abs(AirTicks) / (int)Constants.TicksPerSecond, DamageType.Drowning, thrust: Thrust.None);
    }

    public void ResetAirSupply(bool playSound = true)
    {
        if (playSound && AirTicks < 0)
            World.SoundManager.CreateSoundOn(this, "*gasp", new(this));
        AirTicks = World.MapInfo.AirSupply;
    }

    public override void SoundCreated(SoundInfo soundInfo, IAudioSource? audioSource, SoundChannel channel)
    {
        SoundChannels[(int)channel] = audioSource;
    }

    public override bool TryClearSound(string sound, SoundChannel channel, out IAudioSource? clearedSound)
    {
        IAudioSource? audioSource = SoundChannels[(int)channel];
        if (audioSource != null)
        {
            clearedSound = audioSource;
            SoundChannels[(int)channel] = null;
            return true;
        }

        clearedSound = null;
        return false;
    }

    public override bool HasSound(string sound, SoundChannel channel)
    {
        var audioSource = SoundChannels[(int)channel];
        return audioSource != null && audioSource.AudioDataRef().SoundInfo.Name.EqualsIgnoreCase(sound);
    }

    public override void ClearSound(IAudioSource audioSource, SoundChannel channel)
    {
        SoundChannels[(int)channel] = null;
    }

    private Vec3D CheckPlaneClip(Vec3D pos, Vec3D prevPos, Vec3D interpolatedPos)
    {
        ViewPlaneClip = false;
        if (ShaderVars.ReversedZ || Sector.TransferHeights == null)
            return interpolatedPos;

        var transferView = TransferHeights.GetView(Sector, pos.Z);
        var prevTransferView = TransferHeights.GetView(Sector, prevPos.Z);
        var transferViewInterpolated = TransferHeights.GetView(Sector, interpolatedPos.Z);
        var sector = Sector.GetRenderSector(Sector, interpolatedPos.Z);

        double viewZ = interpolatedPos.Z;
        double viewClipZ = transferViewInterpolated == TransferHeightView.Middle ? sector.Floor.Z : sector.Ceiling.Z;
        double viewDiff = Math.Abs(viewZ - viewClipZ);
        if (viewDiff < 10)
            ViewPlaneClip = true;

        // Check for when the transfer height plane is really close to the player camera z
        // This forces the view to be +0.25 or -0.25 of the transfer heights floor
        // Otherwise the clip is too close and looks terrible
        const double MinPlaneView = 0.25;
        double viewOffsetZ = 0;
        if (viewDiff < MinPlaneView)
            viewOffsetZ = transferView == TransferHeightView.Middle ? MinPlaneView : -MinPlaneView;

        // Can't interpolate z if changing transfer heights views
        if (transferView != prevTransferView || viewOffsetZ != 0)
            return new Vec3D(interpolatedPos.X, interpolatedPos.Y, pos.Z + viewOffsetZ);

        interpolatedPos.Z += viewOffsetZ;
        return interpolatedPos;
    }

    private void SetRunningFrameState()
    {
        if (!Definition.SeeState.HasValue || IsDead())
            return;

        bool hasMoveSpeed = TickCommand.ForwardMoveSpeed > 0 || TickCommand.SideMoveSpeed > 0;

        // Toggle between spawn and see states (stopped and running) based on movement
        if (hasMoveSpeed && Definition.SpawnState.HasValue &&
            FrameState.Frame.MasterFrameIndex == Definition.SpawnState.Value &&
            Definition.SeeState.HasValue)
        {
            FrameState.SetFrameIndex(this, Definition.SeeState.Value);
        }
        else if (!hasMoveSpeed && Velocity == Vec3D.Zero && Definition.SpawnState.HasValue &&
            FrameState.Frame.MasterFrameIndex != Definition.SpawnState.Value &&
            // Doom hard-coded this to check for any of the 4 running states S_PLAY_RUN1 - S_PLAY_RUN4
            FrameState.Frame.MasterFrameIndex - Definition.SeeState.Value < 4)
        {
            FrameState.SetFrameIndex(this, Definition.SpawnState.Value);
        }
    }

    private static bool IsMaxFpsTickRate() =>
        WorldStatic.World.Config.Render.MaxFPS != 0 && WorldStatic.World.Config.Render.MaxFPS <= Constants.TicksPerSecond;

    protected bool ShouldInterpolate()
    {
        if (IsMaxFpsTickRate())
            return false;

        if (WorldStatic.World.Config.ShouldInterpolateMouse())
            return true;

        return TickCommand.AngleTurn != 0 || TickCommand.PitchTurn != 0 || IsDead() || WorldStatic.World.PlayingDemo;
    }

    public void HandleTickCommand()
    {
        m_strafeCommand = TickCommand.Has(TickCommands.Strafe);

        // PROP_TOTALLYFROZEN leaves only +use, exactly as the reference's CheckFrozen keeps BT_USE
        // and zeroes every other input, including looking and firing. Clearing the command is what
        // stops the weapon tick from seeing an attack button.
        if (TotallyFrozen)
        {
            if (TickCommand.Has(TickCommands.Use))
                WorldStatic.World.EntityUse(this);

            TickCommand.Clear();
            return;
        }

        if (TickCommand.Has(TickCommands.Use))
            WorldStatic.World.EntityUse(this);

        if (IsDead() || IsFrozen())
            return;

        if (TickCommand.AngleTurn != 0 && !m_strafeCommand)
            AddToYaw(TickCommand.AngleTurn, false);

        if (TickCommand.PitchTurn != 0)
            AddToPitch(TickCommand.PitchTurn, false);

        // PROP_FROZEN blocks movement but not looking or firing.
        if (Frozen)
        {
            TickCommand.ForwardMoveSpeed = 0;
            TickCommand.SideMoveSpeed = 0;
        }

        Vec3D movement = Vec3D.Zero;
        movement += CalculateForwardMovement(TickCommand.ForwardMoveSpeed);
        movement += CalculateStrafeMovement(TickCommand.SideMoveSpeed);

        if (TickCommand.ForwardMoveSpeed != 0 || TickCommand.SideMoveSpeed != 0)
        {
            var moveFactor = PhysicsManager.GetMoveFactor(this);
            movement.X *= moveFactor.Factor;
            movement.Y *= moveFactor.Factor;
        }

        if (TickCommand.Has(TickCommands.Jump))
        {
            if (Flags.NoGravity())
            {
                // This z velocity overrides z movement velocity
                movement.Z = 0;
                Velocity.Z = GetForwardMovementSpeed() * 2;
            }
            else
            {
                Jump();
            }
        }

        if (movement != Vec3D.Zero)
        {
            if (!OnGround && !Flags.NoGravity() && WaterSubmersionLevel == SubmersionLevel.None)
                movement *= AirControl;

            Velocity.X += MathHelper.Clamp(movement.X, -MaxMovement, MaxMovement);
            Velocity.Y += MathHelper.Clamp(movement.Y, -MaxMovement, MaxMovement);
            Velocity.Z += MathHelper.Clamp(movement.Z, -MaxMovement, MaxMovement);
        }

        // CF_REVERTPLEASE: the first tic the player actually moves puts the view back
        // in their own head, which is how a script hands control back without a
        // second ChangeCamera.
        if (RevertCamera && (TickCommand.ForwardMoveSpeed != 0 || TickCommand.SideMoveSpeed != 0))
            ClearCamera();

        if (TickCommand.WeaponScroll != 0)
        {
            var slot = Inventory.Weapons.GetNextSlot(this, TickCommand.WeaponScroll);
            ChangePlayerWeaponSlot(slot);
        }
        else if (TickCommand.Has(TickCommands.NextWeapon))
        {
            var slot = Inventory.Weapons.GetNextSlot(this);
            ChangePlayerWeaponSlot(slot);
        }
        else if (TickCommand.Has(TickCommands.PreviousWeapon))
        {
            var slot = Inventory.Weapons.GetPreviousSlot(this);
            ChangePlayerWeaponSlot(slot);
        }
        else if (GetWeaponSlotCommand(TickCommand) != TickCommands.None)
        {
            TickCommands weaponSlotCommand = GetWeaponSlotCommand(TickCommand);
            int slot = GetWeaponSlot(weaponSlotCommand);
            Weapon? weapon = null;
            if (WeaponSlot == slot)
            {
                var nextSlot = Inventory.Weapons.GetNextSubSlot(this);
                if (nextSlot.Slot != -1)
                    weapon = Inventory.Weapons.GetWeapon(nextSlot.Slot, nextSlot.SubSlot);
            }
            else
            {
                weapon = Inventory.Weapons.GetWeapon(slot, Inventory.Weapons.GetBestSubSlot(slot));
            }

            if (weapon != null)
                ChangeWeapon(weapon);
        }
        else if (GetWeaponGroupCommand(TickCommand) != TickCommands.None)
        {
            ExecuteWeaponGroup(TickCommand);
        }

        if (TickCommand.Has(TickCommands.CenterView))
            PitchRadians = 0;

        if (!m_strafeCommand)
        {
            AngleRadians += MathHelper.GetPositiveAngle(TickCommand.MouseAngle);
            PitchRadians = AddPitch(PitchRadians, TickCommand.MousePitch);
        }

        HasMovementXY = Math.Abs(movement.X) > 0 || Math.Abs(movement.Y) > 0;
        HasMovementZ = movement.Z > 0;
    }

    private Vec3D CalculateForwardMovement(double speed)
    {
        if (Flags.NoGravity() || WaterSubmersionLevel >= SubmersionLevel.MoreThanHalf)
            return Vec3D.UnitSphere(AngleRadians, PitchRadians) * speed;

        return new(Math.Cos(AngleRadians) * speed, Math.Sin(AngleRadians) * speed, 0);
    }

    private Vec3D CalculateStrafeMovement(double speed)
    {
        double rightRotateAngle = AngleRadians - MathHelper.HalfPi;
        double x = Math.Cos(rightRotateAngle) * speed;
        double y = Math.Sin(rightRotateAngle) * speed;

        return new Vec3D(x, y, 0);
    }

    private static int GetWeaponSlot(TickCommands tickCommand) =>
        (int)tickCommand - (int)TickCommands.WeaponSlot1 + 1;

    private static readonly TickCommands[] WeaponSlotCommands =
    [
        TickCommands.WeaponSlot1,
        TickCommands.WeaponSlot2,
        TickCommands.WeaponSlot3,
        TickCommands.WeaponSlot4,
        TickCommands.WeaponSlot5,
        TickCommands.WeaponSlot6,
        TickCommands.WeaponSlot7,
    ];

    private static TickCommands GetWeaponSlotCommand(TickCommand tickCommand)
    {
        for (int i = 0; i < WeaponSlotCommands.Length; i++)
        {
            if (tickCommand.Has(WeaponSlotCommands[i]))
                return WeaponSlotCommands[i];
        }
        return TickCommands.None;
    }

    private void ChangePlayerWeaponSlot(WeaponSlot slot)
    {
        if (slot.Slot != WeaponSlot || slot.SubSlot != WeaponSubSlot)
        {
            var weapon = Inventory.Weapons.GetWeapon(slot.Slot, slot.SubSlot);
            if (weapon != null)
                ChangeWeapon(weapon);
        }
    }

    private static int GetWeaponGroupIndex(TickCommands tickCommand) =>
        (int)tickCommand - (int)TickCommands.WeaponGroup1;
    
    private static readonly TickCommands[] WeaponGroupCommands =
    [
        TickCommands.WeaponGroup1,
        TickCommands.WeaponGroup2,
        TickCommands.WeaponGroup3,
        TickCommands.WeaponGroup4
    ];

    private static TickCommands GetWeaponGroupCommand(TickCommand tickCommand)
    {
        for (int i = 0; i < WeaponGroupCommands.Length; i++) {
            if (tickCommand.Has(WeaponGroupCommands[i]))
                return WeaponGroupCommands[i];
        }
        return TickCommands.None;
    }

    private readonly WeaponSlots[,] m_WeaponGroups = new WeaponSlots[4,3];
    private WeaponSlots[,] GetWeaponGroups()
    {
        m_WeaponGroups[0,0] = WorldStatic.World.Config.Player.Group1Weapon1;
        m_WeaponGroups[0,1] = WorldStatic.World.Config.Player.Group1Weapon2;
        m_WeaponGroups[0,2] = WorldStatic.World.Config.Player.Group1Weapon3;
        m_WeaponGroups[1,0] = WorldStatic.World.Config.Player.Group2Weapon1;
        m_WeaponGroups[1,1] = WorldStatic.World.Config.Player.Group2Weapon2;
        m_WeaponGroups[1,2] = WorldStatic.World.Config.Player.Group2Weapon3;
        m_WeaponGroups[2,0] = WorldStatic.World.Config.Player.Group3Weapon1;
        m_WeaponGroups[2,1] = WorldStatic.World.Config.Player.Group3Weapon2;
        m_WeaponGroups[2,2] = WorldStatic.World.Config.Player.Group3Weapon3;
        m_WeaponGroups[3,0] = WorldStatic.World.Config.Player.Group4Weapon1;
        m_WeaponGroups[3,1] = WorldStatic.World.Config.Player.Group4Weapon2;
        m_WeaponGroups[3,2] = WorldStatic.World.Config.Player.Group4Weapon3;
        return m_WeaponGroups;
    }
    private int m_CurrentGroup = -1;
    private int m_CurrentGroupIndex = -1;

    private void ExecuteWeaponGroup(TickCommand tickCommand)
    {
        var groupNumber = GetWeaponGroupIndex(GetWeaponGroupCommand(tickCommand));
        var weaponGroups = GetWeaponGroups();
        int currentIndex = -1;
        if (groupNumber == m_CurrentGroup) 
        {
            currentIndex = m_CurrentGroupIndex;
        }
        int resultingIndex = 0;
        Weapon? selectedWeapon = null;
        for (int slotIndex = 0; slotIndex < weaponGroups.GetLength(1); slotIndex++) 
        {
            var slot = weaponGroups[groupNumber,slotIndex];
            if (slot != WeaponSlots.None) 
            {
                Weapon? weapon = null;
                if (WeaponSlot == (int)slot)
                {
                    var nextSlot = Inventory.Weapons.GetNextSubSlot(this);
                    if (nextSlot.Slot != -1 && nextSlot.SubSlot != WeaponSubSlot)
                        weapon = Inventory.Weapons.GetWeapon(nextSlot.Slot, nextSlot.SubSlot);
                }
                else
                {
                    weapon = Inventory.Weapons.GetWeapon((int)slot, Inventory.Weapons.GetBestSubSlot((int)slot));
                }

                if (weapon != null) 
                {
                    if (slotIndex > currentIndex) 
                    {
                        selectedWeapon = weapon;
                        resultingIndex = slotIndex;
                        break;
                    } 
                    else if (selectedWeapon == null && slotIndex != currentIndex) // Only grab the first result before the current index
                    {
                        selectedWeapon = weapon;
                        resultingIndex = slotIndex;
                    }
                }
            }
        }
        if (selectedWeapon != null)
        {
            ChangeWeapon(selectedWeapon);
            m_CurrentGroup = groupNumber;
            m_CurrentGroupIndex = resultingIndex;
        }
    }

    private void DeathTick()
    {
        if (PitchRadians > 0.0)
        {
            PitchRadians -= Math.PI / Definition.Properties.Player.ViewHeight;
            if (PitchRadians < 0.0)
                PitchRadians = 0.0;
        }
        else if (PitchRadians < 0.0)
        {
            PitchRadians += Math.PI / Definition.Properties.Player.ViewHeight;
            if (PitchRadians > 0.0)
                PitchRadians = 0.0;
        }

        var killer = m_killer.Get();
        if (killer != null)
        {
            double angle = MathHelper.GetPositiveAngle(Position.Angle(killer.Position));
            double diff = angle - AngleRadians;
            double addAngle = 0.08726646; // 5 Degrees

            if (diff < addAngle && diff > -addAngle)
            {
                AngleRadians = angle;
            }
            else
            {
                if (MathHelper.GetPositiveAngle(diff) < Math.PI)
                    AngleRadians += addAngle;
                else
                    AngleRadians -= addAngle;

                AngleRadians = MathHelper.GetPositiveAngle(AngleRadians);
            }
        }
    }

    private void SetBob()
    {
        m_viewBob = CalculateBob(WorldStatic.World.Config.Hud.ViewBob);
        var weaponFireBob = WorldStatic.World.Config.Hud.WeaponFireBob.Value;
        // chainsaw is only ready to fire on tick 1 of its 4-tick A_WeaponReady -- this fixes the choppy bobbing
        if (Weapon != null && (weaponFireBob || Weapon.ReadyToFire || WeaponFrame?.ActionFunction == EntityActionFunctions.A_WeaponReady))
        {
            const double WeaponSwayMultiplier = Math.PI / 32;
            double value = WeaponSwayMultiplier * WorldStatic.World.LevelTime;
            var weaponBob = CalculateBob(WorldStatic.World.Config.Hud.WeaponBob);
            WeaponBobOffset = (weaponBob * Math.Cos(value % MathHelper.TwoPi), weaponBob * Math.Sin(value % MathHelper.Pi));
        }

        double angle = MathHelper.TwoPi / 20 * WorldStatic.World.LevelTime % MathHelper.TwoPi;
        m_viewBob = m_viewBob / 2 * Math.Sin(angle);
    }

    private double CalculateBob(double bobAmount) =>
        Math.Min(16, ((Velocity.X * Velocity.X) + (Velocity.Y * Velocity.Y)) / 4) * bobAmount;

    public bool HasItemOrWeapon(EntityDefinition definition)
    {
        if (Inventory.HasItem(definition))
            return true;

        return Inventory.Weapons.OwnsWeapon(definition);
    }

    public bool GiveItem(EntityDefinition definition, EntityFlags? flags, bool pickupFlash = true, int amount = -1)
    {
        if (IsDead())
            return false;

        bool success = definition.Properties.Inventory.NoItem || definition.Properties.Inventory.MessageOnly;
        if (!success)
            success = GiveWeapon(definition, flags);
        if (!success)
            success = GiveItemBase(definition, flags, amount: amount);

        if (success && pickupFlash)
            BonusCount = definition.Properties.Inventory.PickupBonusCount;

        return success;
    }

    private bool GiveItemBase(EntityDefinition definition, EntityFlags? flags, bool autoSwitchWeapon = true, int amount = -1)
    {
        var invData = definition.Properties.Inventory;
        bool isHealth = definition.IsType(Inventory.HealthClassName);
        bool isArmor = definition.IsType(Inventory.ArmorClassName);
        bool isAmmo = IsAmmo(definition);
        if (amount == -1)
            amount = invData.Amount;

        if (isHealth)
        {
            return AddHealthOrArmor(definition, flags, ref Health, amount, false);
        }
        else if (isArmor)
        {
            bool success = AddHealthOrArmor(definition, flags, ref Armor, definition.Properties.Armor.SaveAmount, true);
            if (success)
                ArmorDefinition = GetArmorDefinition(definition);
            return success;
        }

        if (IsWeapon(definition))
        {
            var ammoDef = WorldStatic.EntityManager.DefinitionComposer.GetByName(definition.Properties.Weapons.AmmoType);
            if (ammoDef == null)
                return false;

            int ammoGive = definition.Properties.Weapons.AmmoGive;
            if (flags.HasValue && (flags.Value.Dropped() || definition.Properties.Inventory.AmountModifier == AmountModifier.Dropped) && definition.Properties.Weapons.DroppedAmmoGive.HasValue)
            {
                ammoGive = definition.Properties.Weapons.DroppedAmmoGive.Value;
                flags = null;
            }

            if (definition.Properties.Weapons.DeathmatchAmmoGive.HasValue && definition.Properties.Inventory.AmountModifier == AmountModifier.Deathmatch)
            {
                ammoGive = definition.Properties.Weapons.DeathmatchAmmoGive.Value;
                flags = null;
            }

            return AddAmmo(ammoDef, definition, ammoGive, flags, autoSwitchWeapon);

        }

        if (definition.IsType(Inventory.BackPackBaseClassName))
        {
            Inventory.AddBackPackAmmo(WorldStatic.EntityManager.DefinitionComposer, flags.HasValue && flags.Value.Dropped());
            Inventory.Add(definition, invData.Amount, flags);
            return true;
        }

        if (isAmmo)
            return AddAmmo(definition, null, amount, flags, autoSwitchWeapon);

        // A scripted item needs a real entity for its DoEffect. The effect amount
        // follows what actually entered the inventory, so a full inventory does
        // not create a phantom effect that ticks with no item behind it.
        if (definition.ScriptBehavior != null)
        {
            int before = Inventory.Amount(definition);
            bool added = Inventory.Add(definition, amount, flags);
            int after = Inventory.Amount(definition);

            if (after > before)
                AddInventoryEffect(definition, after - before);

            return added;
        }

        return Inventory.Add(definition, amount, flags);
    }

    private bool AddAmmo(EntityDefinition ammoDef, EntityDefinition? weaponDef, int amount, EntityFlags? flags, bool autoSwitchWeapon)
    {
        var baseAmmoDef = Inventory.GetBaseAmmoDef(ammoDef);
        int giveAmount = Inventory.GetAmmoGiveAmount(ammoDef, baseAmmoDef, weaponDef, amount, flags);

        if (giveAmount == 0)
            return true;

        int oldCount = Inventory.Amount(baseAmmoDef);
        bool success = Inventory.Add(baseAmmoDef, giveAmount, flags);
        if (success && autoSwitchWeapon && ShouldSwitch(weaponDef))
            CheckAutoSwitchAmmo(baseAmmoDef, oldCount);
        return success;
    }

    public double GetForwardMovementSpeed()
    {
        if (TickCommand.IsFastSpeed(WorldStatic.World.Config.Game.AlwaysRun))
            return ForwardMovementSpeedRun * GetMoveSpeedFactor();

        return ForwardMovementSpeedWalk * GetMoveSpeedFactor();
    }

    public double GetSideMovementSpeed()
    {
        if (TickCommand.IsFastSpeed(WorldStatic.World.Config.Game.AlwaysRun))
            return SideMovementSpeedRun * GetMoveSpeedFactor();

        return SideMovementSpeedWalk * GetMoveSpeedFactor();
    }

    private double GetMoveSpeedFactor()
    {
        if (WaterSubmersionLevel == SubmersionLevel.None)
            return 1;

        return 0.5;
    }

    public double GetTurnAngle()
    {
        if (TurnTics < SlowTurnTicks)
            return SlowTurnSpeed;
        if (TickCommand.IsFastSpeed(WorldStatic.World.Config.Game.AlwaysRun))
            return FastTurnSpeed;

        return NormalTurnSpeed;
    }

    public void GiveAllWeapons(EntityDefinitionComposer definitionComposer)
    {
        foreach (string name in Inventory.Weapons.GetWeaponDefinitionNames())
        {
            var weapon = definitionComposer.GetByName(name);
            if (weapon != null)
                GiveWeapon(weapon, autoSwitch: false);
        }

        Inventory.GiveAllAmmo(definitionComposer);
    }

    private EntityDefinition? GetArmorDefinition(EntityDefinition definition)
    {
        bool isArmorBonus = definition.IsType(Inventory.BasicArmorBonusClassName);

        // Armor bonus keeps current property
        if (ArmorDefinition != null && isArmorBonus)
            return ArmorDefinition;

        // Find matching armor definition when picking up armor bonus with no armor
        if (ArmorDefinition == null && isArmorBonus)
        {
            IList<EntityDefinition> definitions = WorldStatic.EntityManager.DefinitionComposer.GetEntityDefinitions();
            EntityDefinition? armorDef = definitions.FirstOrDefault(x => x.Properties.Armor.SavePercent == definition.Properties.Armor.SavePercent &&
                x.IsType(Inventory.BasicArmorPickupClassName));

            if (armorDef != null)
                return armorDef;
        }

        return definition;
    }

    private bool AddHealthOrArmor(EntityDefinition definition, EntityFlags? flags, ref int value, int amount, bool isArmor)
    {
        int max = GetMaxAmount(definition, isArmor);
        if (flags != null && !flags.Value.InventoryAlwaysPickup() && value >= max)
            return false;

        value = MathHelper.Clamp(value + amount, 0, max);
        return true;
    }

    private int GetMaxAmount(EntityDefinition def, bool isArmor)
    {
        // I wish decorate made sense...
        if (isArmor)
        {
            if (def.Properties.Armor.MaxSaveAmount > 0)
                return def.Properties.Armor.MaxSaveAmount;
            else
                return def.Properties.Armor.SaveAmount;
        }

        if (def.Properties.Inventory.MaxAmount > 0)
            return Math.Max(def.Properties.Inventory.MaxAmount, Health);

        return Properties.Player.MaxHealth;
    }

    private void CheckAutoSwitchAmmo(EntityDefinition ammoDef, int oldCount)
    {
        if (Weapon != null && !Weapon.Definition.Flags.WeaponWimpyWeapon())
            return;

        string name = Inventory.GetBaseInventoryName(ammoDef);
        var weapons = Inventory.Weapons.GetWeaponsInSelectionOrder();
        Weapon? ammoWeapon = null;
        foreach (var weapon in weapons)
        {
            if (weapon.AmmoDefinition != null && weapon.AmmoDefinition.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                ammoWeapon = weapon;
                break;
            }
        }

        if (ammoWeapon != null)
        {
            if (CheckAmmo(ammoWeapon, oldCount))
                return;

            if (Weapon == null ||
                ammoWeapon.Definition.Properties.Weapons.SelectionOrder < Weapon.Definition.Properties.Weapons.SelectionOrder)
            {
                // Only switch to rocket launcher on fist.
                if (Weapon != null && !Weapon.Definition.Flags.WeaponWimpyWeapon() && ammoWeapon.Definition.Flags.WeaponNoAutoSwitch())
                    return;

                if (!Inventory.Weapons.CanSelectWeapon(ammoWeapon))
                    return;

                ChangeWeapon(ammoWeapon);
            }
        }
    }

    private void CheckAutoSwitchWeapon(EntityDefinition definition, bool ownedWeapon)
    {
        if (ownedWeapon)
            return;

        var newWeapon = Inventory.Weapons.GetWeapon(definition.Name);
        if (newWeapon == null)
            return;

        if (!Inventory.Weapons.CanSelectWeapon(newWeapon))
            return;

        if (!ShouldSwitch(definition))
            return;

        ChangeWeapon(newWeapon);
    }

    private bool ShouldSwitch(EntityDefinition? definition)
    {
        return World.Config.Weapons.SwitchPreference.Value switch
        {
            WeaponSwitch.Never => false,
            WeaponSwitch.AlwaysExceptAttack => !TickCommand.Has(TickCommands.Attack),
            WeaponSwitch.Preference => definition != null && ShouldSwitchPreference(definition),
            WeaponSwitch.PreferenceExceptAttack => !TickCommand.Has(TickCommands.Attack) && definition != null && ShouldSwitchPreference(definition),
            _ => true,
        };
    }

    private bool ShouldSwitchPreference(EntityDefinition definition)
    {
        var currentWeapon = PendingWeapon ?? Weapon;
        if (currentWeapon == null)
            return true;

        var currentPriority = World.Config.Weapons.GetWeaponPriority(currentWeapon.Definition);
        var pickupPriority = World.Config.Weapons.GetWeaponPriority(definition);
        return pickupPriority > currentPriority;
    }

    /// <summary>
    /// Switches to the best available weapon based on Definition.Properties.Weapons.SelectionOrder / has enough ammo to fire.
    /// </summary>
    public void TrySwitchWeapon()
    {
        var weapons = Inventory.Weapons.GetWeaponsInSelectionOrder();
        foreach (Weapon weapon in weapons)
        {
            if (weapon != Weapon && CheckAmmo(weapon) &&
                !weapon.Definition.Flags.WeaponNoAutoSwitch() && Inventory.Weapons.CanSelectWeapon(weapon))
            {
                ChangeWeapon(weapon);
                break;
            }
        }
    }

    public bool ForceSwitchWeapon()
    {
        Weapon? selectWeapon = null;
        var weapons = Inventory.Weapons.GetWeaponsInSelectionOrder();
        for (int i = 0; i < weapons.Count; i++)
        {
            var weapon = weapons[i];
            if (Inventory.Weapons.CanSelectWeapon(weapon))
            {
                selectWeapon = weapon;
                break;
            }
        }

        if (selectWeapon == null)
        {
            ForceLowerWeapon(setTop: false);
            return false;
        }

        ChangeWeapon(selectWeapon);
        return true;
    }

    public bool GiveWeapon(EntityDefinition definition, EntityFlags? flags = null, bool giveDefaultAmmo = true, bool autoSwitch = true)
    {
        if (IsWeapon(definition) && !Inventory.Weapons.OwnsWeapon(definition))
        {
            Weapon? addedWeapon = Inventory.Weapons.Add(definition, this, WorldStatic.EntityManager);
            if (giveDefaultAmmo)
                GiveItemBase(definition, flags, autoSwitch);

            if (addedWeapon != null)
            {
                // A scripted weapon's class runs on a hidden entity, so create it
                // before the weapon can be raised and its states can run.
                addedWeapon.EnsureScriptEntity();

                if (autoSwitch)
                    CheckAutoSwitchWeapon(definition, false);
                m_hasNewWeapon = true;
                return true;
            }
        }

        return false;
    }

    public bool ChangeWeapon(Weapon weapon)
    {
        if (!Inventory.Weapons.OwnsWeapon(weapon.Definition) || Weapon == weapon || AnimationWeapon == weapon || !Inventory.Weapons.CanSelectWeapon(weapon))
            return false;

        bool hadWeapon = Weapon != null;
        var slot = Inventory.Weapons.GetWeaponSlot(weapon.Definition);
        WeaponSlot = slot.Slot;
        WeaponSubSlot = slot.SubSlot;

        if (!hadWeapon && PendingWeapon == null)
        {
            Weapon = weapon;
            AnimationWeapon = weapon;
            WeaponOffset.Y = Constants.WeaponBottom;
        }

        PendingWeapon = weapon;
        LowerWeapon(hadWeapon);
        if (!hadWeapon)
            ForceLowerWeapon(setTop: false);

        return true;
    }

    public bool FireWeapon()
    {
        if (!CheckAmmo())
        {
            TrySwitchWeapon();
            return false;
        }

        if (PendingWeapon != null || Weapon == null || !Weapon.ReadyToFire)
            return false;

        SetWeaponTop(resetWeaponBob: !WorldStatic.World.Config.Hud.WeaponFireBob);
        Weapon.RequestFire();
        SetFireState();

        if (!Weapon.Definition.Flags.WeaponNoAlert())
            WorldStatic.World.NoiseAlert(this, this);

        return true;
    }

    public void SetFireState()
    {
        if (Weapon == null)
            return;

        if (Weapon.Definition.Flags.WeaponMeleeWeapon())
        {
            if (Definition.MissileState.HasValue)
                FrameState.SetFrameIndex(this, Definition.MissileState.Value);
            return;
        }

        if (Definition.MeleeState.HasValue)
            FrameState.SetFrameIndex(this, Definition.MeleeState.Value);
    }

    /// <summary>
    /// Checks if the player's current weapon has enough ammo to fire at least once.
    /// </summary>
    public bool CheckAmmo()
    {
        if (Weapon == null)
            return false;

        return CheckAmmo(Weapon);
    }

    /// <summary>
    /// Checks if the weapon has enough ammo to fire at least once.
    /// </summary>
    public bool CheckAmmo(Weapon weapon, int ammoCount = -1)
    {
        return Inventory.CheckAmmo(weapon, ammoCount);
    }

    public bool CanFireWeapon()
    {
        return !IsDead() && Weapon != null && TickCommand.Has(TickCommands.Attack) && CheckAmmo();
    }

    public void LowerWeapon(bool setTop = true)
    {
        if (Weapon == null)
            return;

        if (Weapon.ReadyState)
            ForceLowerWeapon(setTop);
    }

    public void ForceLowerWeapon(bool setTop)
    {
        if (Weapon != null)
        {
            if (setTop)
                SetWeaponTop();
            SetWeaponFrameState(Weapon, Constants.FrameStates.Deselect);
        }
    }

    public void ForceWeaponTop()
    {
        if (Weapon != null)
            SetWeaponTop();
    }

    private void SetWeaponTop(bool resetWeaponBob = true)
    {
        WeaponOffset.X = PrevWeaponOffset.X = 1;
        WeaponOffset.Y = PrevWeaponOffset.Y = Constants.WeaponTop;
        if (resetWeaponBob)
            WeaponBobOffset = PrevWeaponBobOffset = Vec2D.Zero;
    }

    private void SetWeaponBottom()
    {
        WeaponOffset.X = PrevWeaponOffset.X = 1;
        WeaponOffset.Y = PrevWeaponOffset.Y = Constants.WeaponBottom;
        WeaponBobOffset = PrevWeaponBobOffset = Vec2D.Zero;
    }

    public void BringupWeapon()
    {
        // The Weapon reference exists on clear inventory while lowering the weapon. Need to clear the reference if no longer owned.
        if (PendingWeapon == null && Weapon != null && !Inventory.Weapons.OwnsWeapon(Weapon.Definition))
        {
            Weapon = null;
            AnimationWeapon = null;
            return;
        }

        PendingWeapon ??= Weapon;

        if (PendingWeapon == null)
            return;

        if (PendingWeapon.Definition.Properties.Weapons.UpSound.Length > 0)
            WorldStatic.SoundManager.CreateSoundOn(this, PendingWeapon.Definition.Properties.Weapons.UpSound, new SoundParams(this, channel: SoundChannel.Weapon));

        AnimationWeapon = PendingWeapon;
        Weapon = PendingWeapon;

        // The flash belonged to the weapon that is going away. The reference clears it
        // in A_Lower and builds it again on the next shot, so a new weapon must not
        // inherit the previous one's flash layer.
        PSprites.Remove(PSpriteLayers.Flash);

        var slot = Inventory.Weapons.GetWeaponSlot(Weapon.Definition);
        WeaponSlot = slot.Slot;
        WeaponSubSlot = slot.SubSlot;

        PendingWeapon = null;
        WeaponOffset.Y = Constants.WeaponBottom;
        SetWeaponFrameState(AnimationWeapon, Constants.FrameStates.Select);
    }

    private void SetWeaponFrameState(Weapon weapon, string label)
    {
        // A weapon that is not the one being animated would resolve the label against
        // the wrong definition, so only the animated weapon (or the ready one when
        // nothing is animating) may set the layer.
        if (AnimationWeapon != null && !ReferenceEquals(weapon, AnimationWeapon))
            return;

        PSprites.SetState(PSpriteLayers.Weapon, label);
    }

    public void SetWeaponUp()
    {
        Weapon = AnimationWeapon;
    }

    public void DecreaseAmmoCompatibility(int amount = 0)
    {
        if (Weapon == null)
            return;

        // Doom hard coded the decrease amounts for each weapon fire. Have to check if ammo use was changed via dehacked.
        // Handles example case where weapon is rocket launcher but fire calls A_FireBFG.
        if (amount <= 0 || Weapon.Definition.Properties.Weapons.AmmoUseSet)
            amount = Weapon.Definition.Properties.Weapons.AmmoUse;

        Inventory.Remove(Weapon.Definition.Properties.Weapons.AmmoType, amount);
    }

    public void DecreaseAmmo(int amount)
    {
        if (Weapon == null)
            return;

        Inventory.Remove(Weapon.Definition.Properties.Weapons.AmmoType, amount);
    }

    public void AddAmmo(int amount)
    {
        if (Weapon == null)
            return;
        var weapon = Weapon.Definition.Properties.Weapons;
        if (weapon.AmmoTypeDef != null)
            Inventory.Add(weapon.AmmoTypeDef, amount);
    }

    public override bool Damage(Entity? source, int damage, bool setPainState, DamageType damageType, DamageEntityOptions options = DamageEntityOptions.Default)
    {
        if (Inventory.IsPowerupActive(PowerupType.Invulnerable))
            return false;

        if (Sector.SectorSpecialType == ZDoomSectorSpecialType.DamageEnd && damage >= Health)
            damage = Health - 1;

        if (damage < KillDamage)
        {
            damage = WorldStatic.World.SkillDefinition.GetDamage(damage);
            if (damageType != DamageType.Drowning)
                damage = ApplyArmorDamage(damage);
        }

        bool damageApplied = base.Damage(source, damage, setPainState, damageType, options);
        if (damageApplied)
        {
            SetAttacker(source?.Owner() ?? source);
            PlayPainSound(damage);
            DamageCount += damage;
            DamageCount = Math.Min(DamageCount, Definition.Properties.Health);
            DamageCount = (int)((float)DamageCount / Definition.Properties.Health * 100);
        }

        return damageApplied;
    }

    private void PlayPainSound(int damageAmount)
    {
        ushort effectIntensity = (ushort)Math.Min(ushort.MaxValue * damageAmount / 10, ushort.MaxValue);
        SoundContext context = new(SoundEventType.DamageReceived, effectIntensity, 0, Math.Clamp((uint)damageAmount * 10, 200, 1000));

        if (Health < 26)
            WorldStatic.SoundManager.CreateSoundOn(this, "*pain25", new SoundParams(this, context: context));
        else if (Health < 51)
            WorldStatic.SoundManager.CreateSoundOn(this, "*pain50", new SoundParams(this, context: context));
        else if (Health < 76)
            WorldStatic.SoundManager.CreateSoundOn(this, "*pain75", new SoundParams(this, context: context));
        else
            WorldStatic.SoundManager.CreateSoundOn(this, "*pain100", new SoundParams(this, context: context));
    }

    public void PlayGruntSound()
    {
        WorldStatic.SoundManager.CreateSoundOn(this, "*grunt", new SoundParams(this));
    }

    public void PlayUseFailSound()
    {
        WorldStatic.SoundManager.CreateSoundOn(this, "*usefail", new SoundParams(this));
    }

    public void PlayLandSound()
    {
        WorldStatic.SoundManager.CreateSoundOn(this, "*land", new SoundParams(this));
    }

    protected override void SetDeath(Entity? source, DamageType damageType, bool gibbed)
    {
        PlayerStats.DeathCount++;
        base.SetDeath(source, damageType, gibbed);
        m_deathTics = MathHelper.Clamp((int)(Definition.Properties.Player.ViewHeight - DeathHeight), 0, (int)Definition.Properties.Player.ViewHeight);

        if (source != null)
            m_killer = new WeakEntity(source.Owner() ?? source);
        if (m_killer.Get() == this)
            m_killer = new WeakEntity(null);

        ForceLowerWeapon(true);
    }

    private int ApplyArmorDamage(int damage)
    {
        if (ArmorProperties == null || Armor == 0 || damage <= 0)
            return damage;
        if (ArmorProperties.Armor.SavePercent == 0)
            return damage;

        int armorDamage = (int)(damage * (ArmorProperties.Armor.SavePercent / 100.0));
        if (Armor < armorDamage)
            armorDamage = Armor;

        Armor -= armorDamage;
        damage = MathHelper.Clamp(damage - armorDamage, 0, damage);

        if (Armor <= 0)
            ArmorDefinition = null;

        return damage;
    }

    public void Jump()
    {
        if (AbleToJump())
        {
            m_jumpStartZ = Position.Z;
            m_isJumping = true;

            if (WaterSubmersionLevel == SubmersionLevel.None)
            {
                Velocity.Z = Properties.Player.JumpZ;
                return;
            }    

            Velocity.Z = WaterJumpSpeed;
        }
    }

    private void SetViewHeight()
    {
        double playerViewHeight = IsDead() && m_deathTics == 0 ? DeathHeight : Definition.Properties.Player.ViewHeight;
        double halfPlayerViewHeight = playerViewHeight / 2;

        if (ViewHeight > playerViewHeight)
        {
            DeltaViewHeight = 0;
            ViewHeight = playerViewHeight;
        }

        if (m_deathTics == 0)
        {
            if (ViewHeight < halfPlayerViewHeight)
            {
                ViewHeight = halfPlayerViewHeight;
                if (DeltaViewHeight < 0)
                    DeltaViewHeight = 0;
            }

            if (ViewHeight < playerViewHeight)
                DeltaViewHeight += 0.25;
        }

        m_viewZ = MathHelper.Clamp(ViewHeight + m_viewBob, ViewHeightMin, LowestCeilingZ - HighestFloorZ - ViewHeightMin);
    }

    private bool AbleToJump() => 
         WaterSubmersionLevel > SubmersionLevel.LessThanHalf ||
        (OnGround && Velocity.Z == 0 && m_jumpTics == 0 && !WorldStatic.World.MapInfo.HasOption(MapOptions.NoJump) && !IsClippedWithEntity());

    public override bool Equals(object? obj)
    {
        if (obj is not Player player)
            return false;

        return player.PlayerNumber == PlayerNumber &&
            player.PitchRadians == PitchRadians &&
            player.DamageCount == DamageCount &&
            player.BonusCount == BonusCount &&
            player.ExtraLight == ExtraLight &&
            player.PlayerStats == PlayerStats &&
            player.m_isJumping == m_isJumping &&
            player.m_jumpTics == m_jumpTics &&
            player.m_deathTics == m_deathTics &&
            player.ViewHeight == ViewHeight &&
            player.m_viewZ == m_viewZ &&
            player.DeltaViewHeight == DeltaViewHeight &&
            player.m_viewBob == m_viewBob &&
            player.m_killer.Get()?.Id == m_killer.Get()?.Id;
    }

    public override int GetHashCode()
    {
        return base.GetHashCode();
    }
}
