using System;
using Cerulion.Geometry.Vectors;
using Cerulion.Resources.IWad;
using Cerulion.World;
using Cerulion.World.Entities.Players;
using Cerulion.World.Geometry.Lines;
using Cerulion.World.Geometry.Sectors;
using Cerulion.World.Impl.SinglePlayer;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction;

/// <summary>
/// A trace that leaves a sector through its sky ceiling at a two-sided line. The reference stops
/// on the sky plane there, not on the wall (<c>p_trace.cpp:452-480</c>), and its
/// <c>TRACE_NoSky</c> then drops the hit (<c>p_trace.cpp:1005-1013</c>).
/// </summary>
[Collection("GameActions")]
public class SkyLineTraceTests : IDisposable
{
    private const string Resource = "Resources/skyshowcase.zip";

    private const string MapWad = "skyshowcase.WAD";

    private readonly SinglePlayerWorld World;

    public SkyLineTraceTests()
    {
        World = WorldAllocator.LoadMap(Resource, MapWad, "MAP01", GetType().Name, _ => { }, IWadType.Doom2,
            cacheWorld: false);
    }

    public void Dispose() => GameActions.DestroyCreatedEntities(World);

    private Player Player => World.Player;

    private bool IsSky(SectorPlane plane) =>
        World.ArchiveCollection.TextureManager.IsSkyTexture(plane.TextureHandle);

    [Fact(DisplayName = "A trace that passes over a two-sided sky line meets the plane, not the wall")]
    public void StopsOnSkyPlane()
    {
        // The map has to have a two-sided line whose own side sees sky, because that is the
        // only way the traversal's sky clip can fire.
        Line? found = null;
        foreach (Line candidate in World.Lines)
        {
            if (candidate.Back == null)
                continue;

            if (IsSky(candidate.Front.Sector.Ceiling) && !IsSky(candidate.Back.Sector.Ceiling))
            {
                found = candidate;
                break;
            }
        }

        found.Should().NotBeNull("the sky fixture has a two-sided line whose front sector is the sky one");
        Line line = found!;
        Sector skySector = line.Front.Sector;

        // Start inside the sky sector, 40 units in front of the line, 20 below its ceiling.
        Vec2D mid = (line.Segment.Start + line.Segment.End) * 0.5;
        Vec2D delta = line.Segment.End - line.Segment.Start;
        Vec2D normal = new Vec2D(-delta.Y, delta.X).Unit();
        Vec2D side = mid + (normal * 40);
        if (line.Segment.PerpDot(side) > 0)
            side = mid - (normal * 40);

        double ceilingZ = skySector.Ceiling.Z;
        var start = new Vec3D(side.X, side.Y, ceilingZ - 20);

        // Aim at a point 20 above the line's own ceiling, so the ray is above the ceiling by the
        // time it gets there and has to cross the plane before it.
        Vec2D horizontal = mid - new Vec2D(side.X, side.Y);
        double angle = Math.Atan2(horizontal.Y, horizontal.X);
        double pitch = Math.Atan2((ceilingZ + 20) - start.Z, horizontal.Length());
        double distance = (horizontal.Length() / Math.Cos(pitch)) + 64;

        var data = new LineTraceData();
        bool hit = World.TraceLine(Player, angle, distance, pitch, LineTraceOptions.AbsolutePosition, start.Z,
            start.X, start.Y, data);

        hit.Should().BeTrue();
        data.HitType.Should().Be(LineTraceHitType.Ceiling);
        data.SectorPlane.Should().Be(1);
        data.HitSector.Should().Be(skySector);
        data.HitLocation.Z.Should().BeApproximately(ceilingZ, 1e-6);
        data.Distance.Should().BeApproximately(20 / Math.Sin(pitch), 1e-6);
        World.ArchiveCollection.TextureManager.IsSkyTexture(data.TextureHandle).Should().BeTrue();

        // The same ray with the no-sky rule is a miss.
        bool noSky = World.TraceLine(Player, angle, distance, pitch, LineTraceOptions.AbsolutePosition | LineTraceOptions.NoSky,
            start.Z, start.X, start.Y, data);

        noSky.Should().BeFalse();
        data.HitType.Should().Be(LineTraceHitType.None);
        data.SectorPlane.Should().Be(0, "a filtered sky hit reports no plane, as the reference does");
    }
}
