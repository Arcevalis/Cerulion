using Cerulion.Maps.Specials;
using Cerulion.Maps.Specials.ZDoom;
using Cerulion.Resources.IWad;
using Cerulion.Util;
using Cerulion.World.Entities;
using Cerulion.World.Entities.Cameras;
using Cerulion.World.Entities.Players;
using Cerulion.World.Impl.SinglePlayer;
using FluentAssertions;
using System;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ACS;

/// <summary>
/// A camera that flies a path. MAP02 places a MovingCamera (tid 90) on five
/// InterpolationPoints (91 to 95); the ENTER script points the view at it, starts it with
/// <c>Thing_Activate</c>, proves <c>CheckPlayerCamera</c> reports it and hands the view
/// back after the path. The path runs two 35-tic segments after activation and stops on
/// node 94, which is the last node a spline can draw a segment towards.
/// </summary>
[Collection("GameActions")]
public class AcsCameraPathTests
{
    private const int CameraTid = 90;
    private readonly SinglePlayerWorld World;
    private Player Player => World.Player;

    public AcsCameraPathTests()
    {
        World = WorldAllocator.LoadMap("Resources/acs-camera.zip", "acs-camera.wad", "MAP02", GetType().Name,
            _ => { }, IWadType.Doom2, cacheWorld: false);
    }

    private MovingCamera CameraEntity => (MovingCamera)GameActions.GetEntityByTid(World, CameraTid);

    private bool Activate(int tid) =>
        World.SpecialManager.AddActivatedLineSpecial(Player, ZDoomLineSpecialType.ThingActivate,
            new SpecialArgs(tid, 0, 0, 0, 0));

    [Fact(DisplayName = "ACS camera path: Thing_Activate starts the path on its second node")]
    public void ActivationStartsOnTheSecondNode()
    {
        // The ENTER script activates the camera after its Delay(5), so 8 tics is past
        // the jump to the start node and a couple of interpolation steps into it.
        GameActions.TickWorld(World, 8);

        CameraEntity.Active.Should().BeTrue();

        // A spline starts on the second node, so the camera is already past (80, 0).
        CameraEntity.Position.X.Should().BeGreaterThan(80).And.BeLessThan(100);
        CameraEntity.Position.Y.Should().BeApproximately(0, 0.01);

        // CheckPlayerCamera(0) returned 90, which the script proved by renaming the player.
        Player.ThingId.Should().Be(1234);
    }

    [Fact(DisplayName = "ACS camera path: node pitch follows the reference's positive-down degrees")]
    public void NodePitchIsConvertedToTheEngineSign()
    {
        // The nodes ask for 30 degrees down (node 92) and 120 down (node 94), which the
        // reference clamps to 89. The engine stores positive up, so both come out negative.
        // The chain, and with it each node's pitch, is built when the path is activated.
        GameActions.TickWorld(World, 8);

        var downNode = (InterpolationPoint)GameActions.GetEntityByTid(World, 92);
        var clampedNode = (InterpolationPoint)GameActions.GetEntityByTid(World, 94);

        downNode.PitchRadians.Should().BeApproximately(-MathHelper.ToRadians(30), 0.001);
        clampedNode.PitchRadians.Should().BeApproximately(-MathHelper.ToRadians(89), 0.001);

        // The camera interpolates the node pitches, so its view is pitched down (negative)
        // a little past 30 degrees once it has started.
        CameraEntity.PitchRadians.Should().BeNegative().And.BeInRange(-0.6, -0.45);
        Player.GetCamera(0).PitchRadians.Should().BeApproximately((float)CameraEntity.PrevPitchRadians, 0.001f);
    }

    [Fact(DisplayName = "ACS camera path: the spline carries the camera to its last drawn node")]
    public void PathEndsOnTheLastDrawnNode()
    {
        GameActions.TickWorld(World, 80);

        // The path draws two segments (92 -> 93 -> 94) and stops on the tic that would
        // pass node 94 at (240, 0). The last sample is one step short of it, exactly as
        // the reference's accumulating time does, so the tolerance covers one step.
        CameraEntity.Active.Should().BeFalse();
        CameraEntity.Position.X.Should().BeGreaterThan(235).And.BeLessThanOrEqualTo(240);
        CameraEntity.Position.Y.Should().BeApproximately(0, 1);

        // The script has not handed the view back yet, so it is still the camera.
        Player.CameraActor.Should().BeSameAs(CameraEntity);
    }

    [Fact(DisplayName = "ACS camera path: the view follows the moving camera")]
    public void ViewFollowsTheCamera()
    {
        GameActions.TickWorld(World, 25);

        var camera = Player.GetCamera(0);
        camera.PositionInterpolated.X.Should().BeApproximately((float)CameraEntity.PrevPosition.X, 0.01f);
        // The camera actor has CameraHeight 0 and sits on the floor, so the view is its
        // origin lifted to the sector's floor + 4 clamp.
        camera.PositionInterpolated.Z.Should().BeApproximately(4f, 0.01f);

        // And it keeps moving with the path.
        GameActions.TickWorld(World, 20);
        Player.GetCamera(0).PositionInterpolated.X.Should().BeGreaterThan(120);
    }

    [Fact(DisplayName = "ACS camera path: one node's octics are the time its segment takes")]
    public void SegmentTimingComesFromTheNode()
    {
        // The ENTER script activates at tic 6 and every node asks for 8 octics, which is
        // 35 tics per segment, so tic 25 is in the first segment and tic 50 in the second.
        GameActions.TickWorld(World, 25);
        CameraEntity.Position.X.Should().BeInRange(100, 150);

        GameActions.TickWorld(World, 25);
        CameraEntity.Active.Should().BeTrue();
        CameraEntity.Position.X.Should().BeInRange(160, 240);
    }

    [Fact(DisplayName = "ACS camera path: the script hands the view back after the path")]
    public void ScriptRevertsAfterThePath()
    {
        // The path finishes at tic 76 and the script's second ChangeCamera runs at 86.
        GameActions.TickWorld(World, 95);

        Player.CameraActor.Should().BeNull();
        Player.ViewEntity.Should().BeSameAs(Player);
    }

    [Fact(DisplayName = "ACS camera path: a camera that names a tracer aims at it")]
    public void TracerCameraAimsAtItsTarget()
    {
        var tracking = (MovingCamera)GameActions.GetEntityByTid(World, 95);

        Activate(95).Should().BeTrue();
        GameActions.TickWorld(World, 3);

        tracking.Active.Should().BeTrue();

        // The tracked MapSpot sits 200 units north of the camera's two-node path and its
        // middle is 8 units up, so the camera looks north and slightly up (the engine
        // stores pitch positive up; the reference's script value would be negative).
        MathHelper.GetPositiveAngle(tracking.AngleRadians).Should().BeApproximately(MathHelper.HalfPi, 0.01);
        tracking.PitchRadians.Should().BeApproximately(Math.Atan2(8, 200), 0.01);
    }

    [Fact(DisplayName = "ACS camera path: a broken path leaves the camera where it is")]
    public void BrokenPathsDoNotMove()
    {
        var missing = (MovingCamera)GameActions.GetEntityByTid(World, 98);
        var tooShort = (MovingCamera)GameActions.GetEntityByTid(World, 99);

        Activate(98).Should().BeTrue();
        Activate(99).Should().BeTrue();
        GameActions.TickWorld(World, 3);

        // A first node that names nothing, and a spline on a two-node path, both log and
        // leave the follower inactive where it spawned.
        missing.Active.Should().BeFalse();
        missing.Position.X.Should().Be(0);
        tooShort.Active.Should().BeFalse();
        tooShort.Position.X.Should().Be(-100);
    }
}
