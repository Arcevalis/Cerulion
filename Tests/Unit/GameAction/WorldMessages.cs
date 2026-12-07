using System;
using Cerulion.Graphics;
using Cerulion.Resources.IWad;
using Cerulion.World;
using Cerulion.World.Impl.SinglePlayer;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction;

/// <summary>
/// The engine to console bridge that scripted <c>Console.Printf</c> uses.
/// </summary>
[Collection("GameActions")]
public class WorldMessages
{
    private const string Resource = "Resources/box.zip";
    private const string File = "box.WAD";

    private static SinglePlayerWorld LoadWorld() =>
        WorldAllocator.LoadMap(Resource, File, "MAP01", Guid.NewGuid().ToString(), _ => { }, IWadType.Doom2);

    [Fact(DisplayName = "World print message raises the player message with its colour")]
    public void PrintMessageRaisesEvent()
    {
        var world = LoadWorld();
        PlayerMessageEvent captured = default;
        bool raised = false;
        world.PlayerMessage += (_, e) =>
        {
            captured = e;
            raised = true;
        };

        world.PrintMessage("hello", Color.Red);

        raised.Should().BeTrue();
        captured.Args.Message.Should().Be("hello");
        captured.Args.Color.Should().Be(Color.Red);
        captured.Args.IsCentered.Should().BeFalse();
        captured.Player.Should().Be(world.Player);
    }

    [Fact(DisplayName = "World print message ignores an empty line")]
    public void EmptyMessageIsIgnored()
    {
        var world = LoadWorld();
        bool raised = false;
        world.PlayerMessage += (_, _) => raised = true;

        world.PrintMessage(string.Empty);

        raised.Should().BeFalse();
    }
}
