using Cerulion.Util;
using System;
using System.Collections;
using System.Collections.Generic;

namespace Cerulion.Resources.Definitions.MapInfo;

public class MapInfoDef : ICloneable
{
    private BitArray m_levelOptions = new(Enum.GetValues<MapOptions>().Length);
    private bool m_hasOptions;

    public List<string> PrecacheSounds { get; set; } = [];
    public List<string> PrecacheTextures { get; set; } = [];

    /// <summary>
    /// The world event handler classes this map runs, in declaration order. The
    /// reference only instantiates a handler a mod lists here (or in the gameinfo
    /// block), so a declared but unlisted class does nothing. A map's own list is
    /// appended to the one it inherits from <c>defaultmap</c>, because the map
    /// definition starts as a copy of it.
    /// </summary>
    public List<string> EventHandlers { get; set; } = [];

    public string Map { get; set; } = string.Empty;
    public string MapName { get; set; } = string.Empty;
    public string? DisplayName { get; set; }
    public string? DisplayNameWithPrefix { get; set; }
    public string TitlePatch { get; set; } = string.Empty;
    public string Next { get; set; } = string.Empty;
    public string SecretNext { get; set; } = string.Empty;
    public SkyDef Sky1 { get; set; } = new();
    public SkyDef Sky2 { get; set; } = new();
    public string Music { get; set; } = string.Empty;
    public string LookupName { get; set; } = string.Empty;
    public string NiceName { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public int LevelNumber { get; set; }
    public int Cluster { get; set; }
    public int ParTime { get; set; }
    public int SuckTime { get; set; }
    public MapSpecial MapSpecial { get; set; }
    public MapSpecialAction MapSpecialAction { get; set; }
    public EndGameDef? EndGame { get; set; }
    public EndGameDef? EndGameSecret { get; set; }
    public string EnterPic { get; set; } = string.Empty;
    public string ExitPic { get; set; } = string.Empty;
    public string EndPic { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public List<BossAction> BossActions { get; set; } = [];
    public ClusterDef? ClusterDef { get; set; }
    public bool IsEndGame => EndGame != null || MapInfo.EndGameMaps.Contains(Next);

    /// <summary>
    /// How long a player can stay submerged, in tics. MAPINFO writes it in seconds
    /// and the parser converts; zero or less means the level never drowns anyone,
    /// which is the reference's rule for <c>airsupply 0</c>.
    /// </summary>
    public int AirSupply { get; set; } = 20 * (int)Constants.TicksPerSecond;

    public bool HasOption(MapOptions option) => m_levelOptions[(int)option];
    public void SetOption(MapOptions option, bool set)
    {
        if (set)
            m_hasOptions = true;
        m_levelOptions[(int)option] = set;
    }
    public bool HasOptions() => m_hasOptions;
    public void SetOptions(MapInfoDef mapInfo) => m_levelOptions = (BitArray)mapInfo.m_levelOptions.Clone();

    public object Clone()
    {
        return new MapInfoDef
        {
            Map = Map,
            MapName = MapName,
            TitlePatch = TitlePatch,
            Next = Next,
            SecretNext = SecretNext,
            Music = Music,
            LookupName = LookupName,
            LevelNumber = LevelNumber,
            Cluster = Cluster,
            ParTime = ParTime,
            SuckTime = SuckTime,
            MapSpecial = MapSpecial,
            MapSpecialAction = MapSpecialAction,
            m_levelOptions = (BitArray)m_levelOptions.Clone(),
            m_hasOptions = m_hasOptions,
            EndGame = EndGame,
            EndGameSecret = EndGameSecret,
            EnterPic = EnterPic,
            ExitPic = ExitPic,
            EndPic = EndPic,
            Author = Author,
            AirSupply = AirSupply,

            Sky1 = (SkyDef)Sky1.Clone(),
            Sky2 = (SkyDef)Sky2.Clone(),

            BossActions = [.. BossActions],
            ClusterDef = ClusterDef,

            // List valued options are inherited from the default map, the same way
            // the reference seeds a level from its defaultinfo.
            PrecacheSounds = [.. PrecacheSounds],
            PrecacheTextures = [.. PrecacheTextures],
            EventHandlers = [.. EventHandlers],
        };
    }

    public override bool Equals(object? obj)
    {
        if (obj is MapInfoDef map && map.MapName.Equals(MapName, StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    public override int GetHashCode()
    {
        return MapName.GetHashCode(StringComparison.OrdinalIgnoreCase);
    }
}
