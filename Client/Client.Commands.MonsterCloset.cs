using Cerulion.Util.Consoles.Commands;
using Cerulion.Util.Consoles;
using Cerulion.World.Geometry.Islands;
using Cerulion.World.Geometry.Sectors;
using System.Collections.Generic;
using System.Linq;
using Cerulion.Util.Loggers;
using Cerulion.World;
using Cerulion.World.Impl.SinglePlayer;

namespace Cerulion.Client;

public partial class Client
{
    enum ClosetType
    {
        Monster,
        VooDoo
    }

    [ConsoleCommand("voodooclosets", "Prints the voodoo doll closets in the map.")]
    private void PrintVooDooClosets(ConsoleCommandEventArgs args)
    {
        PrintClosets(ClosetType.VooDoo);
    }

    [ConsoleCommand("monsterclosets", "Prints the monster closets in the map.")]
    private void PrintMonsterClosets(ConsoleCommandEventArgs args)
    {
        PrintClosets(ClosetType.Monster);
    }

    private void PrintClosets(ClosetType type)
    {
        if (m_layerManager.WorldLayer == null)
            return;

        var world = m_layerManager.WorldLayer.World;
        var islands = m_layerManager.WorldLayer.World.Geometry.IslandGeometry.Islands;
        List<MonsterClosetInfo> infoList = [];

        int count = 0;
        foreach (var island in islands)
        {
            if (type == ClosetType.Monster && !island.IsMonsterCloset)
                continue;

            if (type == ClosetType.VooDoo && !island.IsVooDooCloset)
                continue;

            IEnumerable<Sector> sectors = island.Subsectors.Select(x => world.Sectors[x.Sector.Id]).Distinct()!;
            infoList.Add(new(count, CountEntities(world, island), island.Box,
                string.Join(", ", sectors.Select(x => x.Id))));
            count++;
        }

        string stringType = type == ClosetType.Monster ? "monster" : "voodoo";

        CerulionLog.Info($"Total {stringType} closets: {count}");
        if (type == ClosetType.Monster)
            CerulionLog.Info($"Total monsters: {infoList.Sum(x => x.MonsterCount)}");

        foreach (var info in infoList)
        {
            CerulionLog.Info($"{stringType} closet {info.Id}");
            if (type == ClosetType.Monster)
                CerulionLog.Info($"Monster count: {info.MonsterCount}");
            CerulionLog.Info($"Bounds: {info.Box}");
            CerulionLog.Info($"Sectors: {info.Sectors}");
        }
    }

    static int CountEntities(SinglePlayerWorld world, Island island)
    {
        int count = 0;
        for (var entity = world.EntityManager.Head; entity != null; entity = entity.Next)
        {
            var islandId = world.Geometry.SubsectorToIslandId[entity.SubsectorId];
            if (islandId == island.Id)
                count++;
        }
        return count;
    }
}
