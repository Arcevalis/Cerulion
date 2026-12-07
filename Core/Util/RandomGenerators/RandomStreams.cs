using System;
using System.Collections.Generic;

namespace Cerulion.Util.RandomGenerators;

/// <summary>
/// The named random streams a world gives to scripts. A name is created on first
/// use and seeded from the world's seed and the name's CRC, so asking for a new
/// stream never shifts the sequence of an existing one.
/// </summary>
/// <remarks>
/// A stream is simulation state, so the world owns it and a save game carries its
/// state. It is not a <c>static</c>: two worlds in one process (a test suite loads
/// many) must not share a sequence, and a stream must not outlive its map.
/// </remarks>
public sealed class RandomStreams
{
    private readonly Dictionary<string, PcgRandom> m_streams = new(StringComparer.Ordinal);
    private readonly uint m_seed;

    public RandomStreams(uint seed)
    {
        m_seed = seed;
    }

    /// <summary>The seed every stream was derived from, for diagnostics and tests.</summary>
    public uint Seed => m_seed;

    /// <summary>The stream called <paramref name="name"/>, created on first use.</summary>
    public PcgRandom Get(string name)
    {
        if (m_streams.TryGetValue(name, out PcgRandom? stream))
            return stream;

        stream = new PcgRandom(m_seed, PcgRandom.NameCrc(name));
        m_streams[name] = stream;
        return stream;
    }

    /// <summary>True when the stream already exists, without creating it.</summary>
    public bool Contains(string name) => m_streams.ContainsKey(name);

    /// <summary>
    /// Puts a stream back to the state a save game recorded. A name that is not in
    /// the save keeps the state it would have had, which only happens when a load
    /// is followed by script code the save predates.
    /// </summary>
    public void Restore(string name, ulong state)
    {
        if (m_streams.TryGetValue(name, out PcgRandom? stream))
            stream.State = state;
        else
            m_streams[name] = PcgRandom.FromState(state);
    }

    /// <summary>Re-seeds every existing stream, the reference's StaticClearRandom.</summary>
    public void Reset()
    {
        foreach (KeyValuePair<string, PcgRandom> pair in m_streams)
            pair.Value.Reseed(m_seed, PcgRandom.NameCrc(pair.Key));
    }

    /// <summary>The streams and their states, for the save model.</summary>
    public IReadOnlyDictionary<string, PcgRandom> Streams => m_streams;
}
