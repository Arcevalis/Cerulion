using Cerulion.Maps.Specials;
using Cerulion.Maps.Specials.ZDoom;
using Cerulion.Resources.IWad;
using Cerulion.Tests.Unit.GameAction.Util;
using Cerulion.Util;
using Cerulion.World.Entities;
using Cerulion.World.Entities.Players;
using Cerulion.World.Impl.SinglePlayer;
using FluentAssertions;
using System;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ACS;

/// <summary>
/// Camera control from a script. The map places a MapSpot with tid 80; the ENTER script
/// points the view at it with <c>ChangeCamera</c>, proves <c>CheckPlayerCamera</c> reports
/// it by renaming the player, then hands the view back. The rest of the class drives the
/// special directly so the who/revert rules are covered without a script timeline.
/// </summary>
[Collection("GameActions")]
public class AcsCameraTests
{
    private const int CameraTid = 80;
    private readonly SinglePlayerWorld World;
    private Player Player => World.Player;

    public AcsCameraTests()
    {
        World = WorldAllocator.LoadMap("Resources/acs-camera.zip", "acs-camera.wad", "MAP01", GetType().Name,
            _ => { }, IWadType.Doom2, cacheWorld: false);
    }

    private Entity CameraSpot => GameActions.GetEntityByTid(World, CameraTid);

    private bool ChangeCamera(Entity activator, int tid, int who, int revert) =>
        World.SpecialManager.AddActivatedLineSpecial(activator, ZDoomLineSpecialType.ChangeCamera,
            new SpecialArgs(tid, who, revert, 0, 0));

    [Fact(DisplayName = "ACS camera: ChangeCamera draws the view through the actor with that tid")]
    public void ScriptPointsTheViewAtTheCameraActor()
    {
        // 10 tics is past the script's Delay(5) and well before its hand-back.
        GameActions.TickWorld(World, 10);

        Entity spot = CameraSpot;
        Player.CameraActor.Should().BeSameAs(spot);
        Player.ViewEntity.Should().BeSameAs(spot);
        Player.IsChaseCamera().Should().BeFalse();

        // CheckPlayerCamera(0) returned 80, which the script proved by renaming the
        // player to 1234.
        Player.ThingId.Should().Be(1234);

        // The view is the actor's origin plus its camera height: a MapSpot has no
        // CameraHeight, so the reference's default of half its height applies.
        spot.GetCameraHeight().Should().BeApproximately(spot.Height / 2, 0.001);
        var camera = Player.GetCamera(0);
        camera.PositionInterpolated.X.Should().BeApproximately((float)spot.Position.X, 0.01f);
        camera.PositionInterpolated.Y.Should().BeApproximately((float)spot.Position.Y, 0.01f);
        camera.PositionInterpolated.Z.Should().BeApproximately((float)(spot.Position.Z + spot.GetCameraHeight()), 0.01f);
        MathHelper.GetPositiveAngle(camera.YawRadians).Should()
            .BeApproximately(MathHelper.GetPositiveAngle(spot.AngleRadians), 0.001);

        // The sound field travels with the view camera.
        World.GetListener().Entity.Should().BeSameAs(spot);
    }

    [Fact(DisplayName = "ACS camera: ChangeCamera(0, ...) hands the view back to the player")]
    public void ScriptRevertsTheView()
    {
        // The script's second ChangeCamera runs after its Delay(30), at tic 35.
        GameActions.TickWorld(World, 40);

        Player.CameraActor.Should().BeNull();
        Player.RevertCamera.Should().BeFalse();
        Player.ViewEntity.Should().BeSameAs(Player);

        var camera = Player.GetCamera(0);
        camera.PositionInterpolated.X.Should().BeApproximately((float)Player.Position.X, 0.01f);
        camera.PositionInterpolated.Z.Should().BeApproximately((float)Player.GetViewPosition().Z, 0.01f);

        World.GetListener().Entity.Should().BeSameAs(Player);
    }

    [Fact(DisplayName = "ACS camera: a tid that names nothing puts the view back")]
    public void UnknownTidReverts()
    {
        ChangeCamera(Player, CameraTid, who: 0, revert: 0).Should().BeTrue();
        Player.CameraActor.Should().NotBeNull();

        // The reference resolves an unknown tid to no camera at all, which reverts.
        ChangeCamera(Player, tid: 9999, who: 0, revert: 0).Should().BeTrue();
        Player.CameraActor.Should().BeNull();
    }

    [Fact(DisplayName = "ACS camera: who 0 with a non-player activator still reaches every player")]
    public void WhoReachesEveryPlayerWhenTheActivatorHasNone()
    {
        // A thing special activated by a script with no player still takes the
        // every-player branch, as the reference's `!it->player` does.
        Entity activator = CameraSpot;
        activator.PlayerObj.Should().BeNull();

        ChangeCamera(activator, CameraTid, who: 0, revert: 0).Should().BeTrue();
        Player.CameraActor.Should().BeSameAs(activator);

        ChangeCamera(activator, tid: 0, who: 0, revert: 0).Should().BeTrue();
        Player.CameraActor.Should().BeNull();
    }

    [Fact(DisplayName = "ACS camera: the revert argument arms a hand-back on the first move")]
    public void RevertArgumentArmsTheMoveHandBack()
    {
        ChangeCamera(Player, CameraTid, who: 0, revert: 1).Should().BeTrue();
        Player.CameraActor.Should().NotBeNull();
        Player.RevertCamera.Should().BeTrue();

        // A command with no movement leaves the view alone.
        World.SetTickCommand(Player, new TestTickCommand());
        Player.HandleTickCommand();
        Player.CameraActor.Should().NotBeNull();

        TestTickCommand forward = new();
        forward.Add(TickCommands.Forward);
        World.SetTickCommand(Player, forward);
        Player.HandleTickCommand();

        Player.CameraActor.Should().BeNull();
        Player.RevertCamera.Should().BeFalse();
    }

    [Fact(DisplayName = "ACS camera: a later ChangeCamera without revert keeps an armed hand-back")]
    public void RevertFlagIsSticky()
    {
        ChangeCamera(Player, CameraTid, who: 0, revert: 1).Should().BeTrue();
        Player.RevertCamera.Should().BeTrue();

        // The reference only ever sets CF_REVERTPLEASE for a nonzero revert argument, so
        // a zero leaves the armed hand-back alone.
        ChangeCamera(Player, CameraTid, who: 0, revert: 0).Should().BeTrue();
        Player.CameraActor.Should().NotBeNull();
        Player.RevertCamera.Should().BeTrue();

        // Handing the view back clears it.
        ChangeCamera(Player, tid: 0, who: 0, revert: 0).Should().BeTrue();
        Player.RevertCamera.Should().BeFalse();
    }

    [Fact(DisplayName = "ACS camera: a definition's CameraHeight sets the eye height")]
    public void CameraHeightComesFromTheDefinition()
    {
        // The fixture's PathCamera declares CameraHeight 24; the MapSpot the script uses
        // has none and falls back to half its height.
        Entity fixedCamera = GameActions.GetEntityByTid(World, 81);
        fixedCamera.Definition.Properties.CameraHeight.Should().Be(24);
        fixedCamera.GetCameraHeight().Should().Be(24);

        ChangeCamera(Player, 81, who: 0, revert: 0).Should().BeTrue();

        Player.GetCamera(0).PositionInterpolated.Z.Should()
            .BeApproximately((float)(fixedCamera.Position.Z + 24), 0.01f);
    }

    [Fact(DisplayName = "ACS camera: CheckPlayerCamera reports only a script camera")]
    public void CheckPlayerCameraReportsOnlyAScriptCamera()
    {
        uint[] playerZero = [0];
        uint[] playerTwo = [2];

        // No camera at all.
        World.AcsExecutor.CF_CheckPlayerCamera(default, playerZero).Should().Be(-1);

        Player.SetCamera(CameraSpot, false);
        World.AcsExecutor.CF_CheckPlayerCamera(default, playerZero).Should().Be(CameraTid);

        // A player number that is not in the game.
        World.AcsExecutor.CF_CheckPlayerCamera(default, playerTwo).Should().Be(-1);

        // Another player's body is not a script camera.
        Player.SetCamera(Player, false);
        World.AcsExecutor.CF_CheckPlayerCamera(default, playerZero).Should().Be(-1);

        // ... and the view itself is still the player's own view, not a plain actor's.
        Player.GetCamera(0).PositionInterpolated.Z.Should()
            .BeApproximately((float)Player.GetViewPosition().Z, 0.01f);

        // A destroyed camera is no camera, not a crash.
        Player.SetCamera(CameraSpot, false);
        World.EntityManager.Destroy(CameraSpot);
        Player.CameraActor.Should().BeNull();
    }

    [Fact(DisplayName = "ACS camera: CheckPlayerCamera rejects an out-of-range player number")]
    public void CheckPlayerCameraRejectsOutOfRangePlayers()
    {
        // The argument arrives as a uint, so a script's -1 reaches the executor as
        // 0xFFFFFFFF; the reference's `playernum >= MAXPLAYERS` test rejects it, and the
        // player table must not be indexed with it.
        uint[] negative = [unchecked((uint)-1)];
        World.AcsExecutor.CF_CheckPlayerCamera(default, negative).Should().Be(-1);

        uint[] tooHigh = [32];
        World.AcsExecutor.CF_CheckPlayerCamera(default, tooHigh).Should().Be(-1);
    }

    [Fact(DisplayName = "ACS camera: a save keeps the view camera and the revert flag")]
    public void SaveKeepsTheCamera()
    {
        GameActions.TickWorld(World, 10);
        Player.CameraActor.Should().NotBeNull();
        Player.SetCamera(CameraSpot, revert: true);

        var reloaded = Reload();

        reloaded.Player.CameraActor.Should().NotBeNull();
        reloaded.Player.CameraActor!.ThingId.Should().Be(CameraTid);
        reloaded.Player.RevertCamera.Should().BeTrue();
        reloaded.Player.ViewEntity.ThingId.Should().Be(CameraTid);
    }

    [Fact(DisplayName = "ACS camera: a save taken before a camera was set loads without one")]
    public void SaveWithoutACameraLoadsWithoutOne()
    {
        // No tick, so the ENTER script has not run and no camera was ever set.
        Player.CameraActor.Should().BeNull();

        var reloaded = Reload();

        reloaded.Player.CameraActor.Should().BeNull();
        reloaded.Player.RevertCamera.Should().BeFalse();
        reloaded.Player.ViewEntity.Should().BeSameAs(reloaded.Player);
    }

    private SinglePlayerWorld Reload()
    {
        var model = World.ToWorldModel();
        return WorldAllocator.LoadMap("Resources/acs-camera.zip", "acs-camera.wad", "MAP01", Guid.NewGuid().ToString(),
            _ => { }, IWadType.Doom2, worldModel: model, cacheWorld: false);
    }
}
