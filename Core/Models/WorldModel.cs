using Cerulion.Maps.Shared;
using Cerulion.World;
using System;
using System.Collections.Generic;

namespace Cerulion.Models;

public class WorldModel
{
    public GameFilesModel Files { get; set; }
    public IList<ConfigValueModel> ConfigValues { get; set; } = Array.Empty<ConfigValueModel>();

    public string MapName { get; set; } = string.Empty;
    public WorldState WorldState { get; set; }
    public int Gametick { get; set; }
    public int LevelTime { get; set; }
    public int SoundCount { get; set; }
    public int RandomIndex { get; set; }

    /// <summary>
    /// The state of every named script random stream. The engine's own generator is
    /// restored from <see cref="RandomIndex"/>; a script stream carries 64 bits and
    /// so needs its own list.
    /// </summary>
    public IList<RandomStreamModel> RandomStreams { get; set; } = Array.Empty<RandomStreamModel>();
    public double Gravity { get; set; }
    public SkillLevel Skill { get; set; }
    public int CurrentBossTarget { get; set; }
    public IList<PlayerModel> Players { get; set; } = Array.Empty<PlayerModel>();
    public IList<EntityModel> Entities { get; set; } = Array.Empty<EntityModel>();
    public IList<ScriptHandlerStateModel> EventHandlerStates { get; set; } = Array.Empty<ScriptHandlerStateModel>();
    public IList<SectorModel> Sectors { get; set; } = Array.Empty<SectorModel>();
    public IList<SectorLinkModel> SectorLinks { get; set; } = Array.Empty<SectorLinkModel>();
    public IList<LineModel> Lines { get; set; } = Array.Empty<LineModel>();
    public IList<ISpecialModel> Specials { get; set; } = Array.Empty<ISpecialModel>();
    public IList<SectorMoveSpecialModel> MoveSpecials { get; set; } = Array.Empty<SectorMoveSpecialModel>();
    public IList<ScrollSpecialModel> ScrollSpecials { get; set; } = Array.Empty<ScrollSpecialModel>();
    public IList<LightChangeSpecialModel> LightChangeSpecials { get; set; } = Array.Empty<LightChangeSpecialModel>();
    public IList<LightFireFlickerDoomModel> LightFireFlickerDoomSpecials { get; set; } = Array.Empty<LightFireFlickerDoomModel>();
    public IList<LightFlickerDoomSpecialModel> LightFlickerDoomSpecials { get; set; } = Array.Empty<LightFlickerDoomSpecialModel>();
    public IList<LightPulsateSpecialModel> LightPulsateSpecials { get; set; } = Array.Empty<LightPulsateSpecialModel>();
    public IList<LightStrobeSpecialModel> LightStrobeSpecials { get; set; } = Array.Empty<LightStrobeSpecialModel>();
    public IList<PushSpecialModel> PushSpecials { get; set; } = Array.Empty<PushSpecialModel>();
    public IList<StairSpecialModel> StairSpecials { get; set; } = Array.Empty<StairSpecialModel>();
    public IList<ElevatorSpecialModel> ElevatorSpecials { get; set; } = Array.Empty<ElevatorSpecialModel>();
    public IList<SwitchChangeSpecialModel> SwitchSpecials { get; set; } = Array.Empty<SwitchChangeSpecialModel>();
    public IList<SectorDamageSpecialModel> DamageSpecials { get; set; } = Array.Empty<SectorDamageSpecialModel>();
    public IList<QuakeSpecialModel> QuakeSpecials { get; set; } = Array.Empty<QuakeSpecialModel>();
    public IList<string> VisitedMaps { get; set; } = Array.Empty<string>();
    public int TotalTime { get; set; }

    public int TotalMonsters { get; set; }
    public int TotalItems { get; set; }
    public int TotalSecrets { get; set; }

    public int KillCount { get; set; }
    public int ItemCount { get; set; }
    public int SecretCount { get; set; }

    public string? MusicName { get; set; }
    public ReadOnlyMemory<byte> AcsState { get; set; } = ReadOnlyMemory<byte>.Empty;
}
