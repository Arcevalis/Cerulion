using System.Linq;
using System.Text.Json;
using Cerulion.Models;
using Cerulion.Util.SerializationContexts;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.Util.Serialization;

/// <summary>
/// The save model is written through a source generated JSON context, so a member the
/// context cannot see would only be missed when a player actually saves. These round
/// trips pin the player sprite layers and the script random stream state, which is a
/// 64 bit value that a lossy number conversion would silently truncate.
/// </summary>
public class WorldModelJsonTests
{
    [Fact(DisplayName = "Player sprite layers survive the save model round trip")]
    public void PSpriteLayersRoundTrip()
    {
        WorldModel model = new()
        {
            Players =
            [
                new PlayerModel
                {
                    Number = 1,
                    PSprites =
                    [
                        new PSpriteModel
                        {
                            Id = 1,
                            Definition = "Pistol",
                            FrameIndex = 3,
                            Tics = 4,
                            X = 1,
                            Y = 32,
                            Alpha = 1,
                            ScaleX = 1,
                            ScaleY = 1,
                            Flags = 3
                        },
                        new PSpriteModel
                        {
                            Id = 1001,
                            Definition = "ZsOverlayPlayer",
                            FrameIndex = 42,
                            Tics = 2,
                            X = 10,
                            Y = 20,
                            Alpha = 0.5,
                            ScaleX = 2,
                            ScaleY = 2,
                            Flags = 7
                        }
                    ]
                }
            ]
        };

        WorldModel? loaded = RoundTrip(model);

        loaded.Should().NotBeNull();
        loaded!.Players.Should().HaveCount(1);

        PSpriteModel overlay = loaded.Players[0].PSprites.Single(layer => layer.Id == 1001);
        overlay.Definition.Should().Be("ZsOverlayPlayer");
        overlay.FrameIndex.Should().Be(42);
        overlay.Tics.Should().Be(2);
        overlay.X.Should().Be(10);
        overlay.Y.Should().Be(20);
        overlay.Alpha.Should().Be(0.5);
        overlay.ScaleX.Should().Be(2);
        overlay.ScaleY.Should().Be(2);
        overlay.Flags.Should().Be(7);

        PSpriteModel weapon = loaded.Players[0].PSprites.Single(layer => layer.Id == 1);
        weapon.Definition.Should().Be("Pistol");
        weapon.Y.Should().Be(32);
    }

    [Fact(DisplayName = "Script random stream state survives the save model round trip")]
    public void RandomStreamsRoundTrip()
    {
        const ulong state = 0xFEDCBA9876543210;

        WorldModel model = new()
        {
            RandomStreams = [new RandomStreamModel { Name = "Loot", State = state }]
        };

        WorldModel? loaded = RoundTrip(model);

        loaded.Should().NotBeNull();
        loaded!.RandomStreams.Should().HaveCount(1);
        loaded.RandomStreams[0].Name.Should().Be("Loot");
        loaded.RandomStreams[0].State.Should().Be(state);
    }

    private static WorldModel? RoundTrip(WorldModel model)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(model, WorldModelSerializationContext.Default.WorldModel);
        return JsonSerializer.Deserialize(json, WorldModelSerializationContext.Default.WorldModel);
    }
}
