using FluentAssertions;
using Cerulion.Maps.Specials.ZDoom;
using Cerulion.Resources.Definitions.MapInfo;
using Xunit;

namespace Cerulion.Tests.Unit.ParseMapInfo;

public class ZMapInfo
{
    [Fact(DisplayName ="Special Action")]
    public void SpecialAction()
    {
		string data = @"MAP MAP30
{
	SpecialAction = ""Deh_Actor_163"", ""Floor_LowerToHighest"", 176, 8, 420, 69, 70
	SpecialAction = ""Deh_Actor_161"", ""Door_Open"", 183, 16, 100, 101, 102
}";
        MapInfoDefinition def = new();
        def.Parse(new MockPathResolver(), data, false);

		def.MapInfo.Maps.Count.Should().Be(1);
		var map = def.MapInfo.Maps[0];
		map.BossActions.Count.Should().Be(2);

		AssertBossAction(map.BossActions[0], "Deh_Actor_163", ZDoomLineSpecialType.FloorLowerToHighest, 176, 8, 420, 69, 70);
        AssertBossAction(map.BossActions[1], "Deh_Actor_161", ZDoomLineSpecialType.DoorOpenStay, 183, 16, 100, 101, 102);
    }

    [Fact(DisplayName = "Map event handlers")]
    public void MapEventHandlers()
    {
        string data = @"MAP MAP01
{
	EventHandlers = ""ZsOneHandler"", ""ZsTwoHandler""
}";
        MapInfoDefinition def = new();
        def.Parse(new MockPathResolver(), data, false);

        MapInfoDef map = def.MapInfo.GetMap("MAP01").MapInfo!;
        map.EventHandlers.Should().Equal("ZsOneHandler", "ZsTwoHandler");
    }

    [Fact(DisplayName = "GameInfo event handlers append")]
    public void GameInfoEventHandlers()
    {
        // Both gameinfo keys append: they are two spellings of one list, and neither
        // clears what came before it. A second lump therefore adds to the first.
        string data = @"GAMEINFO
{
	AddEventHandlers = ""ZsGlobalHandler""
	EventHandlers = ""ZsOnlyHandler"", ""ZsSecondHandler""
	AddEventHandlers = ""ZsLateHandler""
}";
        MapInfoDefinition def = new();
        def.Parse(new MockPathResolver(), data, false);

        def.GameDefinition.EventHandlers.Should().Equal("ZsGlobalHandler", "ZsOnlyHandler",
            "ZsSecondHandler", "ZsLateHandler");

        string second = @"GAMEINFO
{
	EventHandlers = ""ZsModHandler""
}";
        def.Parse(new MockPathResolver(), second, false);

        def.GameDefinition.EventHandlers.Should().Equal("ZsGlobalHandler", "ZsOnlyHandler",
            "ZsSecondHandler", "ZsLateHandler", "ZsModHandler");
    }

    [Fact(DisplayName = "Default map event handlers are inherited and appended to")]
    public void DefaultMapEventHandlersInherited()
    {
        string data = @"DEFAULTMAP
{
	EventHandlers = ""ZsDefaultHandler""
	PrecacheTextures = ""TEXTA""
	PrecacheSounds = ""snd/one""
}

MAP MAP01
{
}

MAP MAP02
{
	EventHandlers = ""ZsMapHandler""
}";
        MapInfoDefinition def = new();
        def.Parse(new MockPathResolver(), data, false);

        MapInfoDef map = def.MapInfo.GetMap("MAP01").MapInfo!;
        map.EventHandlers.Should().Equal("ZsDefaultHandler");
        map.PrecacheTextures.Should().Equal("TEXTA");
        map.PrecacheSounds.Should().Equal("snd/one");

        // The map definition starts as a copy of the defaultmap and the reference
        // pushes onto it, so a map's own handler does not drop the inherited one.
        MapInfoDef own = def.MapInfo.GetMap("MAP02").MapInfo!;
        own.EventHandlers.Should().Equal("ZsDefaultHandler", "ZsMapHandler");
    }

	private static void AssertBossAction(BossAction action, string actor, ZDoomLineSpecialType type, params int[] args)
	{
		action.ActorName.Should().Be(actor);
		action.ZDoomAction.Should().Be(type);

		for (int i = 0; i < args.Length; i++)
		{
			switch (i)
			{
				case 0:
					action.ZDoomSpecialArgs.Arg0.Should().Be(args[i]);
					break;
                case 1:
                    action.ZDoomSpecialArgs.Arg1.Should().Be(args[i]);
                    break;
                case 2:
                    action.ZDoomSpecialArgs.Arg2.Should().Be(args[i]);
                    break;
                case 3:
                    action.ZDoomSpecialArgs.Arg3.Should().Be(args[i]);
                    break;
                case 4:
                    action.ZDoomSpecialArgs.Arg4.Should().Be(args[i]);
                    break;
            }
		}
	}
}
