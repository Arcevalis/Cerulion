using System;
using System.Linq;
using System.Reflection;
using Cerulion.Models;
using Cerulion.Resources.IWad;
using Cerulion.World.Impl.SinglePlayer;
using Cerulion.ZSharp.Runtime;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ZScript;

/// <summary>
/// MAPINFO event handler lists, end to end. The fixture declares two handlers and a
/// map that lists one of them (plus a subclass that shares its generated type), so
/// the world has to instantiate what the map asked for and nothing else.
/// </summary>
[Collection("GameActions")]
public class ZScriptEventHandlers
{
    private const string Resource = "Resources/zshandlers.zip";

    private const string Mod = "zshandlers.pk3";

    private static SinglePlayerWorld LoadWorld(string testKey, WorldModel? worldModel = null) =>
        WorldAllocator.LoadMap(Resource, "box.WAD", "MAP01", testKey, _ => { }, IWadType.Doom2, cacheWorld: false,
            extraFiles: [Mod], worldModel: worldModel);

    /// <summary>The handler's first script field, the tic counter the fixture increments.</summary>
    private static int Tics(ZEventHandler handler)
    {
        string slot = handler.GetType().Name.Replace("ZsClass", string.Empty, StringComparison.Ordinal);
        FieldInfo? field = handler.GetType().GetField($"F{slot}_0",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        field.Should().NotBeNull();
        return (int)field!.GetValue(handler)!;
    }

    [Fact(DisplayName = "Only the event handlers a map lists run")]
    public void OnlyListedHandlersRun()
    {
        var world = LoadWorld(nameof(OnlyListedHandlersRun));
        var runtime = world.ArchiveCollection.Definitions.ZScript.Runtime;

        // All three classes compiled; the one that declares nothing shares its base
        // class's generated type, so it is an alias rather than a second type.
        runtime.EventHandlers.Keys.Should().BeEquivalentTo("ZsListedHandler", "ZsUnlistedHandler");
        runtime.EventHandlerAliases.Should().ContainKey("ZsDerivedHandler")
            .WhoseValue.Should().Be("ZsListedHandler");

        world.MapInfo.EventHandlers.Should().Equal("ZsListedHandler", "ZsDerivedHandler");
        world.ScriptEventHandlers.Should().ContainSingle()
            .Which.ScriptClassName.Should().Be("ZsListedHandler");
    }

    [Fact(DisplayName = "A listed handler ticks and an unlisted one does not")]
    public void ListedHandlerTicks()
    {
        var world = LoadWorld(nameof(ListedHandlerTicks));
        ZEventHandler handler = world.ScriptEventHandlers.Should().ContainSingle().Subject;

        GameActions.TickWorld(world, 3);

        Tics(handler).Should().Be(3);
        handler.IsFaulted.Should().BeFalse();
    }

    [Fact(DisplayName = "A listed handler's fields survive saving and loading")]
    public void HandlerStateSurvivesSaveLoad()
    {
        var world = LoadWorld(nameof(HandlerStateSurvivesSaveLoad));
        GameActions.TickWorld(world, 4);
        int tics = Tics(world.ScriptEventHandlers[0]);

        WorldModel model = world.ToWorldModel();
        var reloaded = LoadWorld(nameof(HandlerStateSurvivesSaveLoad) + "Reloaded", model);

        // The reloaded map lists the same handler, so its saved fields come back and
        // the unlisted class still does not run.
        reloaded.ScriptEventHandlers.Should().ContainSingle()
            .Which.ScriptClassName.Should().Be("ZsListedHandler");
        Tics(reloaded.ScriptEventHandlers[0]).Should().Be(tics);
    }
}
