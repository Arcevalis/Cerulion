using System;
using System.Collections.Generic;

namespace Cerulion.Resources.Definitions.MapInfo;

public class GameInfoDef
{
    public IList<string> CreditPages { get; set; } = Array.Empty<string>();
    public IList<string> QuitMessages { get; set; } = Array.Empty<string>();
    public IList<string> FinalePages { get; set; } = Array.Empty<string>();
    public IList<string> InfoPages { get; set; } = Array.Empty<string>();
    public Dictionary<int, List<string>> WeaponSlots { get; set; } = new Dictionary<int, List<string>>();

    /// <summary>
    /// The world event handler classes every map runs, in declaration order. Both
    /// gameinfo keys append: <c>AddEventHandlers</c> and <c>EventHandlers</c> are the
    /// reference's two spellings of one list, and neither clears it.
    /// </summary>
    public List<string> EventHandlers { get; set; } = [];
    public string TitleMusic { get; set; } = string.Empty;
    public string FinaleMusic { get; set; } = string.Empty;
    public string FinaleFlat { get; set; } = string.Empty;
    public string QuitSound { get; set; } = string.Empty;
    public string BorderFlat { get; set; } = string.Empty;
    public string IntermissionMusic { get; set; } = string.Empty;
    public int TitleTime { get; set; } = 5;
    public int PageTime { get; set; } = 5;
    public bool DrawReadThis { get; set; }
    public int DefKickBack { get; set; } = 100;
    public string SkyFlatName { get; set; } = "F_SKY1";
    public string TitlePage { get; set; } = "TITLEPIC";
    public string ChatSound { get; set; } = "misc/chat";
    public bool IntermissionCounter { get; set; } = true;
    public int AdvisoryTime { get; set; }
    public int TelefogHeight { get; set; }

}
