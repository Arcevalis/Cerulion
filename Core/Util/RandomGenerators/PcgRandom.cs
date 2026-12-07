namespace Cerulion.Util.RandomGenerators;

/// <summary>
/// The generator the reference port uses for the randomness a script asks for:
/// PCG-XSH-RR over one 64-bit state, seeded per named stream from a global seed
/// and a CRC of the stream's name.
/// </summary>
/// <remarks>
/// This is deliberately not <see cref="IRandom"/>. That interface describes the
/// Doom and Boom generators, whose whole state is the small index a save game
/// carries; a PCG stream carries 64 bits and is restored through
/// <see cref="State"/>. Streams are owned by a world and reached through
/// <c>RandomStreams</c>, never through <see cref="WorldStatic"/>.
/// </remarks>
public sealed class PcgRandom
{
    private const ulong Multiplier = 6364136223846793005UL;

    private const ulong Increment = 0xda3e39cb94b95bdbUL;

    /// <summary>
    /// The seed a world uses when nothing overrides it. The reference varies the
    /// seed per new game; this engine keeps it fixed so a demo replays the same
    /// script randomness without the demo having to carry a seed.
    /// </summary>
    public const uint DefaultSeed = 1993;

    /// <summary>The 64-bit PCG state. Saved and restored as two 32-bit halves.</summary>
    public ulong State { get; set; }

    public PcgRandom(uint seed, uint nameCrc)
    {
        Reseed(seed, nameCrc);
    }

    private PcgRandom(ulong state)
    {
        State = state;
    }

    /// <summary>Restores a stream from a saved state without reseeding it.</summary>
    public static PcgRandom FromState(ulong state) => new(state);

    /// <summary>
    /// Seeds the stream the way the reference does: the global seed and the name
    /// CRC form one 64-bit value, which one SplitMix64 step expands, and two
    /// warming PCG steps mix it into the state. Seeding from the name means a new
    /// stream cannot shift the sequence of any other stream.
    /// </summary>
    public void Reseed(uint seed, uint nameCrc)
    {
        ulong combined = ((ulong)seed << 32) + nameCrc;
        ulong initState = SplitMix64(ref combined);

        State = 0;
        GenRand32();
        State += initState;
        GenRand32();
    }

    /// <summary>One PCG-XSH-RR output word.</summary>
    public uint GenRand32()
    {
        ulong oldState = State;
        State = oldState * Multiplier + Increment;

        uint xorshifted = (uint)(((oldState >> 18) ^ oldState) >> 27);
        int rotation = (int)(oldState >> 59);
        return (xorshifted >> rotation) | (xorshifted << ((-rotation) & 31));
    }

    /// <summary>
    /// An unbiased value in <c>[0, bound)</c>, by rejection sampling. <paramref name="bound"/>
    /// must not be 0.
    /// </summary>
    public uint GenUInt32BoundExclusive(uint bound)
    {
        if (bound == 0)
            return 0;

        // 2^32 % bound, computed without 64-bit arithmetic: -bound is 2^32 - bound
        // in unsigned arithmetic and subtracting bound does not change it modulo bound.
        uint threshold = unchecked(0u - bound) % bound;

        while (true)
        {
            uint value = GenRand32();
            if (value >= threshold)
                return value % bound;
        }
    }

    /// <summary>
    /// An unbiased value in <c>[min, max]</c>. The arguments may arrive in either
    /// order, and the arithmetic is unsigned internally so the full 32-bit range
    /// works without overflowing a signed difference.
    /// </summary>
    public int GenInt32Range(int min, int max)
    {
        if (min == max)
            return min;

        if (min > max)
            (min, max) = (max, min);

        unchecked
        {
            uint low = (uint)min;
            uint high = (uint)max;
            uint bound = high - low + 1;

            // The bound only collapses when the range is the entire 32-bit space.
            if (bound == 0)
                return (int)GenRand32();

            return (int)(GenUInt32BoundExclusive(bound) + low);
        }
    }

    /// <summary>A value in <c>[0, 1)</c>.</summary>
    public double RandomFloat() => GenRand32() * (1.0 / 4294967296.0);

    /// <summary>A value in <c>[min, max]</c>, as the reference's FRandom builds it.</summary>
    public double RandomFloat(double min, double max)
    {
        double t = RandomFloat();
        return min * (1.0 - t) + max * t;
    }

    /// <summary>The reference's Random2: the difference of two masked bytes.</summary>
    public int Random2(int mask)
    {
        uint bits = (uint)mask & 255u;
        int first = (int)(GenRand32() & bits);
        int second = (int)(GenRand32() & bits);
        return first - second;
    }

    /// <summary>The low byte of one output word, for callers that want a Doom style value.</summary>
    public int NextByte() => (int)(GenRand32() & 255u);

    /// <summary>The stream key for <paramref name="name"/>, which is its CRC-32.</summary>
    public static uint NameCrc(string name) => Crc32.Compute(name);

    private static ulong SplitMix64(ref ulong state)
    {
        state += 0x9e3779b97f4a7c15UL;
        ulong value = state;
        value = (value ^ (value >> 30)) * 0xbf58476d1ce4e5b9UL;
        value = (value ^ (value >> 27)) * 0x94d049bb133111ebUL;
        return value ^ (value >> 31);
    }
}

/// <summary>
/// CRC-32 (the reflected IEEE polynomial), used only to derive a stream name's
/// seeding key. An empty name hashes to 0, which is the default stream.
/// </summary>
internal static class Crc32
{
    private static readonly uint[] Table = BuildTable();

    public static uint Compute(string text)
    {
        uint crc = 0xFFFFFFFFu;

        foreach (char character in text)
        {
            // Stream names are ASCII identifiers. A non-ASCII character contributes
            // its low byte, which keeps two names distinct often enough for a seed
            // and never throws.
            byte value = (byte)character;
            crc = (crc >> 8) ^ Table[(crc ^ value) & 0xFF];
        }

        return crc ^ 0xFFFFFFFFu;
    }

    private static uint[] BuildTable()
    {
        uint[] table = new uint[256];

        for (uint i = 0; i < table.Length; i++)
        {
            uint value = i;
            for (int bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;

            table[i] = value;
        }

        return table;
    }
}
