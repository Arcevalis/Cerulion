using Cerulion.Util.RandomGenerators;
using Cerulion.World;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The randomness natives behind <c>random()</c>, <c>Random</c>, <c>FRandom</c>,
/// <c>RandomPick</c> and friends. Each call names a stream and the generated code
/// passes that name as the first argument, so the binder never has to thread it
/// through a call site at run time.
/// </summary>
/// <remarks>
/// The streams belong to the world and are separate from the engine's Doom
/// generator: a mod calling <c>Random(1, 6)</c> must not move the generator that
/// drives monster behaviour and demo playback. The <c>C</c> prefixes name the
/// client side streams, which exist so HUD randomness cannot affect the simulation
/// and are not saved.
/// </remarks>
public static class ZRandom
{
    public static int Random(string stream, int min, int max) => Simulation(stream).GenInt32Range(min, max);

    public static int CRandom(string stream, int min, int max) => Client(stream).GenInt32Range(min, max);

    public static double FRandom(string stream, double min, double max) =>
        Simulation(stream).RandomFloat(min, max);

    public static double CFRandom(string stream, double min, double max) => Client(stream).RandomFloat(min, max);

    public static int Random2(string stream, int mask) => Simulation(stream).Random2(mask);

    public static int CRandom2(string stream, int mask) => Client(stream).Random2(mask);

    /// <summary>
    /// One of the given values, chosen with the stream. The reference picks an index
    /// and jumps to that argument rather than picking between indices, so the result
    /// is the value, not a position.
    /// </summary>
    public static int RandomPick(string stream, object[] choices) => PickInt(Simulation(stream), choices);

    public static int CRandomPick(string stream, object[] choices) => PickInt(Client(stream), choices);

    public static double FRandomPick(string stream, object[] choices) => PickDouble(Simulation(stream), choices);

    public static double CFRandomPick(string stream, object[] choices) => PickDouble(Client(stream), choices);

    /// <summary>Seeds one stream, leaving every other stream alone.</summary>
    public static void SetRandomSeed(string stream, int seed) => Simulation(stream).Reseed((uint)seed, NameCrc(stream));

    public static void CSetRandomSeed(string stream, int seed) => Client(stream).Reseed((uint)seed, NameCrc(stream));

    private static int PickInt(PcgRandom random, object[] choices)
    {
        if (choices.Length == 0)
            return 0;

        return choices[random.GenInt32Range(0, choices.Length - 1)] switch
        {
            int value => value,
            double value => (int)value,
            _ => 0
        };
    }

    private static double PickDouble(PcgRandom random, object[] choices)
    {
        if (choices.Length == 0)
            return 0;

        return choices[random.GenInt32Range(0, choices.Length - 1)] switch
        {
            int value => value,
            double value => value,
            _ => 0.0
        };
    }

    private static uint NameCrc(string stream) => PcgRandom.NameCrc(stream);

    private static PcgRandom Simulation(string stream) => Streams().Get(stream);

    private static PcgRandom Client(string stream) => (WorldStatic.World ??
        throw new ZSharpScriptException("Randomness was used outside a world")).ClientRandom.Get(stream);

    private static RandomStreams Streams() => (WorldStatic.World ??
        throw new ZSharpScriptException("Randomness was used outside a world")).ScriptRandom;
}
