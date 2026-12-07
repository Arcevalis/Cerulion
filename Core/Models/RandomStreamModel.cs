namespace Cerulion.Models;

/// <summary>
/// One script random stream in a save game: the name it was created under and the
/// 64-bit PCG state it reached. A stream the mod never asked for is not present,
/// and is recreated from the world seed if the script asks for it after a load.
/// </summary>
public sealed class RandomStreamModel
{
    public string Name { get; set; } = string.Empty;

    public ulong State { get; set; }
}
