using Cerulion.Geometry.Vectors;
using Cerulion.Graphics;
using Cerulion.Graphics.Palettes;
using Cerulion.Maps;
using Cerulion.Maps.Components;
using Cerulion.Maps.Shared;
using Cerulion.Maps.Specials;
using Cerulion.Maps.Specials.ZDoom;
using Cerulion.Models;
using Cerulion.Render.OpenGL.Renderers.Legacy.World;
using Cerulion.Resources;
using Cerulion.Resources.Archives.Collection;
using Cerulion.Resources.Definitions.Compatibility;
using Cerulion.Resources.Definitions.MapInfo;
using Cerulion.Util;
using Cerulion.Util.Configs;
using Cerulion.Util.Container;
using Cerulion.Util.Profiling;
using Cerulion.Util.RandomGenerators;
using Cerulion.World.Blockmap;
using Cerulion.World.Bsp;
using Cerulion.World.Cheats;
using Cerulion.World.Entities;
using Cerulion.World.Entities.Definition;
using Cerulion.World.Entities.Definition.Flags;
using Cerulion.World.Entities.Definition.States;
using Cerulion.World.Entities.Players;
using Cerulion.World.Geometry;
using Cerulion.World.Geometry.Lines;
using Cerulion.World.Geometry.Sectors;
using Cerulion.World.Geometry.Sides;
using Cerulion.World.Geometry.Subsectors;
using Cerulion.World.Geometry.Walls;
using Cerulion.World.Impl.SinglePlayer;
using Cerulion.World.Physics;
using Cerulion.World.Physics.Blockmap;
using Cerulion.World.Sound;
using Cerulion.World.Special;
using Cerulion.World.Special.SectorMovement;
using Cerulion.World.Special.Specials;
using Cerulion.World.Stats;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Cerulion.World;

public delegate double GetTracerVelocityZ(Entity tracer, Entity target);

public interface IWorld : IDisposable
{
    event EventHandler<LevelChangeEvent>? LevelExit;
    event EventHandler? LevelExiting;
    event EventHandler? WorldPaused;
    event EventHandler? WorldResumed;
    event EventHandler? ClearConsole;
    event EventHandler? OnResetInterpolation;
    event EventHandler<SectorPlane>? SectorMoveStart;
    event EventHandler<SectorPlane>? SectorMoveComplete;
    event EventHandler<SectorPlane>? SectorMove;
    event EventHandler<SectorPlane>? SectorPlaneTransformed;
    event EventHandler<SideTextureEvent>? SideTextureChanged;
    event EventHandler<PlaneTextureEvent>? PlaneTextureChanged;
    event EventHandler<Sector>? SectorLightChanged;
    event EventHandler<Sector>? SectorColorMapChanged;
    event EventHandler<SectorFogEvent>? SectorFogColorChanged;
    event EventHandler<PlayerMessageEvent>? PlayerMessage;

    /// <summary>
    /// Prints a line to the console. Used by scripted <c>Console.Printf</c> and by
    /// anything in the engine that wants the player to see a message.
    /// </summary>
    void PrintMessage(string message, Graphics.Color? color = null, bool centered = false);
    event EventHandler<MusicChangeEvent>? OnMusicChanged;
    event EventHandler? OnTick;
    event EventHandler? OnDestroying;

    WorldType WorldType { get; }
    int Id { get; }
    string MapName { get; }
    // Increments every tick unless the game is paused.
    int Gametick { get; }
    // Increments every tick, even if the game is paused;
    int GameTicker { get; }
    int LevelTime { get; }

    /// <summary>
    /// True while the automap is shown. The world layer owns the toggle and mirrors
    /// it here so a script can read <c>automapactive</c>.
    /// </summary>
    bool ScriptAutomapActive { get; set; }
    double Gravity { get; }
    WorldState WorldState { get; }
    List<Line> Lines { get; }
    List<Side> Sides { get; }
    List<Sector> Sectors { get; }
    DynamicArray<StructLine> StructLines { get; }
    List<HighlightArea> HighlightAreas { get; }
    CompactBspTree BspTree { get; }
    IRandom Random { get; }
    // Used for randomization that should not affect demos
    IRandom SecondaryRandom { get; }

    /// <summary>
    /// The named streams a script's randomness uses, kept apart from the engine's
    /// generator so a mod cannot shift vanilla behaviour or demo playback.
    /// </summary>
    RandomStreams ScriptRandom { get; }

    /// <summary>The client side streams behind the <c>C*</c> random spellings.</summary>
    RandomStreams ClientRandom { get; }
    PhysicsManager PhysicsManager { get; }
    EntityManager EntityManager { get; }
    WorldSoundManager SoundManager { get; }

    /// <summary>
    /// Timers for the current frame. The script runtime measures its tick cost
    /// into this so the in-client profiler can show it next to the native tick.
    /// </summary>
    Profiler Profiler { get; }
    BlockmapTraverser BlockmapTraverser { get; }
    BlockMap Blockmap { get; }
    BlockMap RenderBlockmap { get; }
    SpecialManager SpecialManager { get; }
    TextureManager TextureManager { get; }
    IConfig Config { get; }
    SkillDef SkillDefinition { get; }
    SkillLevel SkillLevel { get; }
    ArchiveCollection ArchiveCollection { get; }
    MapInfoDef MapInfo { get; set; }
    GameInfoDef GameInfo { get; }
    LevelStats LevelStats { get; }
    bool Paused { get; }
    bool DrawPause { get; }
    bool PlayingDemo { get; }
    GlobalData GlobalData { get; }
    CheatManager CheatManager { get; }
    DataCache DataCache { get; }
    Player Player { get; }
    bool IsFastMonsters { get; }
    bool IsFreeCamMode { get; }
    bool DrawHud { get; }
    bool AnyLayerObscuring { get; set; }
    bool IsDisposed { get; }
    bool SameAsPreviousMap { get; set; }
    MarkSpecials MarkSpecials { get; }
    MapGeometry Geometry { get; }
    CompatibilityMapDefinition? CompatibilityMapDefinition { get; }
    MapType MapType { get; }
    ACS.WorldExecutor AcsExecutor { get; }

    /// <summary>
    /// The HUD a script owns: its font, its size, its screen fade and its messages. Never saved.
    /// </summary>
    Acs.AcsHud AcsHud { get; }
    byte[]? Behavior { get; }
    Entity TestClampEntity { get; }

    void Link(Entity entity);
    void LinkClamped(Entity entity);
    void Tick();
    void Pause(PauseOptions options = PauseOptions.None);
    void Resume();
    IList<Sector> FindBySectorTag(int tag);
    LinkableList<Entity> FindByTid(int tid);
    IEnumerable<Line> FindByLineId(int lineId);
    void SetLineId(Line line, int lineId);
    void ExitLevel(ExitLevelArgs args);
    Entity[] GetBossTargets();
    int CurrentBossTarget { get; set; }
    void TelefragBlockingEntities(Entity entity);
    bool EntityUse(Entity entity);
    void OnTryEntityUseLine(Entity entity, Line line);
    bool CanActivate(Entity entity, Line line, ActivationContext context, double originX, double originY);
    bool CanUnlock(Entity entity, ZDoomKeyType key, bool objectMessage);
    bool ActivateSpecialLine(Entity entity, Line line, ActivationContext context, double originX, double originY);
    bool GetAutoAimEntity(Entity startEntity, in Vec3D start, double angle, double distance, out double pitch, out Entity? entity);
    Entity? FireProjectile(Entity shooter, double angle, double pitch, double autoAimDistance, bool autoAim, EntityDefinition projectileDef, out Entity? autoAimEntity,
        double addAngle = 0, double addPitch = 0, double zOffset = 0);
    void FirePlayerHitscanBullets(Player shooter, int bulletCount, double spreadAngleRadians, double spreadPitchRadians, double pitch, double distance, bool autoAim,
        Func<DamageFuncParams, int>? damageFunc = null, DamageFuncParams damageParams = default);
    Entity? FireHitscan(Entity shooter, double angle, double pitch, double distance, int damage, HitScanOptions options = HitScanOptions.Default);
    BlockmapIntersect? FireHitScan(Entity shooter, Vec3D start, Vec3D end, double angle, double pitch, double distance, int damage,
        HitScanOptions options, double tanPitch, ref Vec3D intersect, out Sector? hitSector, out SectorPlane? hitPlane3D);

    /// <summary>
    /// Casts a ray from <paramref name="shooter"/> through the engine's own hit scan and
    /// describes what it hit. The angle and pitch are radians and the pitch is positive up,
    /// which is this engine's convention; <paramref name="result"/> may be null.
    /// </summary>
    bool TraceLine(Entity shooter, double angle, double distance, double pitch, LineTraceOptions options,
        double offsetZ, double offsetForward, double offsetSide, LineTraceData? result);
    bool DamageEntity(Entity target, Entity? source, int damage, DamageType damageType, Thrust thrust = Thrust.HorizontalAndVertical, 
        Sector? sectorSource = null, DamageEntityOptions options = DamageEntityOptions.Default);
    void ApplyVelocity(Entity entity, Vec3D velocity);
    bool SetPosition(Entity entity, Vec3D position, bool checkBlocking);
    bool GiveItem(Player player, Entity item, EntityFlags? flags, out EntityDefinition definition, bool pickupFlash = true);
    void PerformItemPickup(Entity entity, Entity item);
    void ClearInventory(Player player);
    bool GiveInventory(Player player, ReadOnlySpan<char> className, int amount);
    void TakeInventory(Player player, ReadOnlySpan<char> className, int amount);
    void HandleEntityHit(Entity entity, in Vec3D previousVelocity, TryMoveData? tryMove);
    void HandleEntityClipPlane(Entity entity, SectorPlane plane);
    void HandleEntityIntersections(Entity entity, in Vec3D previousVelocity, TryMoveData? tryMove);
    void HandleFinalizeEntityIntersections(Entity entity, TryMoveData? tryMove);
    bool CheckLineOfSight(Entity from, Entity to);
    bool InFieldOfView(Entity from, Entity to, double fieldOfViewRadians);
    void RadiusExplosion(Entity damageSource, Entity? attackSource, int radius, int maxDamage);
    SectorMoveStatus MoveSectorZ(double speed, double destZ, SectorMoveSpecial moveSpecial);

    /// <summary>
    /// One complete step of a plane move, which is what a script's <c>Sector.MoveFloor</c>
    /// and <see cref="Sector.MoveCeiling"/> are: <paramref name="destZ"/> is a target height
    /// on the plane's own axis, <paramref name="speed"/> a positive height per step, and
    /// <paramref name="direction"/> the sign of the step.
    /// </summary>
    /// <remarks>
    /// The step is clamped at the destination the way this engine's own movers clamp theirs,
    /// a floor cannot be raised through the ceiling and a ceiling cannot be lowered through the
    /// floor. The call is a complete move as far as the renderer is concerned (it starts and
    /// finishes the plane's movement), so a caller that drives a mover repeatedly gets one
    /// static rebuild per step.
    /// </remarks>
    SectorMoveStatus MoveSectorPlane(SectorPlane plane, MoveDirection direction, double speed, double destZ,
        CrushData? crush);

    void InvokeSectorMoveStart(SectorPlane sectorPlane);
    void InvokeSectorMove(SectorPlane sectorPlane);
    void HandleEntityDeath(Entity deathEntity, Entity? deathSource, DamageType damageType, bool gibbed);
    void DisplayMessage(string message, bool isCentered = false) => DisplayMessage(new DisplayMessageArgs(message, null, null, IsCentered: true));
    void DisplayMessage(Player? player, Player? other, string message, bool isCentered = false) => DisplayMessage(new DisplayMessageArgs(message, player, other, IsCentered: true));
    void DisplayMessage(DisplayMessageArgs args);
    // Checks if the entity will be blocked by another entity at the given position. Will use the entity definition's height and solid values.
    bool IsPositionBlockedByEntity(Entity entity, in Vec3D position);
    bool IsPositionBlocked(Entity entity, Vec3D position);
    bool IsPositionBlocked(Entity entity) => IsPositionBlocked(entity, entity.Position);
    void CreateTeleportFog(in Vec3D pos);
    void CreateTeleportFog(Entity entity);
    Entity? SpawnEntity(EntityDefinition definition, in Vec3D pos, int tid, double angle, in SpecialArgs args, bool teleportFog);
    void ActivateCheat(Player player, ICheat cheat);
    bool IsSectorIdValid(int sectorId) => sectorId >= 0 && sectorId < Sectors.Count;
    bool IsLineIdValid(int lineId) => lineId >= 0 && lineId < Lines.Count;
    int EntityCount(int entityDefinitionId);
    int EntityAliveCount(int entityDefinitionId, int tid, int sectorTag, Entity? ignoreEntity = null);
    bool AnyEntityAlive(int entityDefinitionId, int tid, int sectorTag, Entity? ignoreEntity = null);
    void NoiseAlert(Entity target, Entity source);
    void BossDeath(Entity entity);
    Player? GetLineOfSightPlayer(Entity entity, bool allAround);
    Player? GetFirstAlivePlayer();
    Entity? GetLineOfSightEnemy(Entity entity, bool allAround);
    bool HealChase(Entity entity, EntityFrame healState, string healSound);
    void TracerSeek(Entity entity, double threshold, double maxTurnAngle, GetTracerVelocityZ velocityZ);
    void SetNewTracerTarget(Entity entity, double fieldOfView, double radius);
    void SetSideTexture(Side side, WallLocation location, int textureHandle);
    void SetPlaneTexture(SectorPlane plane, int textureHandle);
    void SetSectorLightLevel(Sector sector, short lightLevel);
    void SetSectorFloorLightLevel(Sector sector, short lightLevel);
    void SetSectorCeilingLightLevel(Sector sector, short lightLevel);
    void SetSectorEffect(Sector sector, SectorEffect effect);
    void SetSectorKillEffect(Sector sector, InstantKillEffect effect);
    void SetSectorDamageSpecial(Sector sector, SectorDamageSpecial? special);
    void SetSectorColorMap(Sector sector, Colormap? colormap);
    void SetSectorFogColor(Sector sector, Color color, float density);
    void SetSectorPlaneAngle(SectorPlane plane, double angleRadians);
    void SetSectorPlaneOffset(SectorPlane plane, Vec2D offset);
    void SetSectorPlaneScale(SectorPlane plane, Vec2D scale);
    void SetSectorGravity(Sector sector, double gravity);
    void SetSectorSound(Sector sector, ReadOnlySpan<char> sound, float volume);
    void SetEntityPosition(Entity entity, Vec3D pos);
    void SetEntitySound(Entity entity, ReadOnlySpan<char> sound, float volume);

    /// <summary>
    /// Applies the per world music volume an ACS <c>SetMusicVolume</c> asked for, 0 to 1. It scales
    /// the configured volume instead of replacing it.
    /// </summary>
    void SetMusicVolume(double volume);
    void PlayStaticSound(Player? player, ReadOnlySpan<char> sound, float volume);
    void SetLineBlockFlags(int lineId, ZDoomLineBlockFlags setFlags, ZDoomLineBlockFlags clearFlags);
    void SetLineBlockFlags(Line line, in LineBlockFlags flags);
    void SetLineSpecial(Line line, ZDoomLineSpecialType type, in SpecialArgs args);
    void SetLineHealth(Line line, int health);
    void ToggleFreeCamMode();
    void SectorInstantKillEffect(Entity entity, InstantKillEffect effect);
    void ResetGametick();
    void EntityTeleported(Entity entity);
    bool PlayLevelMusic(string name, MusicFlags flags = MusicFlags.Loop, Entity? activator = null);
    void FindKeys();
    void FindKeyLines(FindKeyLineOptions options);
    void FindExits();
    bool SetSkillLevel(SkillLevel skill);
    void SetGravity(double gravity);

    Subsector ToSubsector(double x, double y);
    bool GetPickupPlayer(Entity entity, [NotNullWhen(true)] out Player? player);
    bool ShouldSpawn(IThing thing);
    bool ShouldItemStay(Entity entity);
    Player? RespawnPlayer(Player player);
    int KillAllMonsters(int sectorTag);
    Entity? Summon(Entity source, EntityDefinition definition, SummonOptions options);
    void AddEntityScrollAccumulator(Entity entity, double x, double y);
    bool UseAverageScrollCarry();
    bool SectorReturnStop();
    bool CrusherCompat();
    IEnumerable<string> GetPreCacheTextureNames();
    IEnumerable<string> GetPreCacheSoundNames();
    IBspHeuristics? GetBspHeuristics();

    WorldModel ToWorldModel();
    GameFilesModel GetGameFilesModel();
    Player GetCameraPlayer();
    ListenerParams GetListener();
}
