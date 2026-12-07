using Cerulion.Util.RandomGenerators;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.Util.RandomGenerators;

/// <summary>
/// The script random streams: the PCG sequence itself, its seeding by stream name,
/// and the range helpers the ZScript intrinsics are built on.
/// </summary>
public class PcgRandomTest
{
    [Fact(DisplayName = "PCG produces the reference sequence for a seeded stream")]
    public void ProducesKnownSequence()
    {
        PcgRandom random = new(PcgRandom.DefaultSeed, PcgRandom.NameCrc("Loot"));

        // The seeding (SplitMix64 over seed and name CRC, then two warming steps)
        // and the output function are the reference's, so these are its numbers.
        random.GenRand32().Should().Be(1575414592u);
        random.GenRand32().Should().Be(3655289183u);
        random.GenRand32().Should().Be(3838781503u);
    }

    [Fact(DisplayName = "Two stream names start from different states")]
    public void NamesSeedDifferently()
    {
        PcgRandom first = new(PcgRandom.DefaultSeed, PcgRandom.NameCrc("Loot"));
        PcgRandom second = new(PcgRandom.DefaultSeed, PcgRandom.NameCrc("Damage"));

        PcgRandom.NameCrc("Loot").Should().NotBe(PcgRandom.NameCrc("Damage"));
        first.GenRand32().Should().NotBe(second.GenRand32());
    }

    [Fact(DisplayName = "The empty stream name hashes to zero")]
    public void EmptyNameIsZero()
    {
        PcgRandom.NameCrc(string.Empty).Should().Be(0);
    }

    [Fact(DisplayName = "A reseeded stream repeats its sequence")]
    public void ReseedRepeats()
    {
        PcgRandom random = new(PcgRandom.DefaultSeed, PcgRandom.NameCrc("Loot"));
        uint first = random.GenRand32();
        random.GenRand32();

        random.Reseed(PcgRandom.DefaultSeed, PcgRandom.NameCrc("Loot"));
        random.GenRand32().Should().Be(first);
    }

    [Fact(DisplayName = "A stream restored from its state continues the sequence")]
    public void RestoresFromState()
    {
        PcgRandom random = new(PcgRandom.DefaultSeed, PcgRandom.NameCrc("Loot"));
        random.GenRand32();

        ulong state = random.State;
        uint expected = random.GenRand32();

        PcgRandom restored = PcgRandom.FromState(state);
        restored.GenRand32().Should().Be(expected);
    }

    [Fact(DisplayName = "GenInt32Range stays in range and reaches both ends")]
    public void RangeIsInclusiveAndBounded()
    {
        PcgRandom random = new(PcgRandom.DefaultSeed, PcgRandom.NameCrc("Range"));

        bool sawLow = false;
        bool sawHigh = false;

        for (int i = 0; i < 4096; i++)
        {
            int value = random.GenInt32Range(1, 6);
            value.Should().BeInRange(1, 6);

            sawLow |= value == 1;
            sawHigh |= value == 6;
        }

        sawLow.Should().BeTrue();
        sawHigh.Should().BeTrue();
    }

    [Fact(DisplayName = "GenInt32Range accepts a single value and a reversed range")]
    public void RangeHandlesEdges()
    {
        PcgRandom random = new(PcgRandom.DefaultSeed, PcgRandom.NameCrc("Range"));

        random.GenInt32Range(5, 5).Should().Be(5);
        random.GenInt32Range(6, 1).Should().BeInRange(1, 6);
    }

    [Fact(DisplayName = "GenInt32Range covers the whole 32-bit space")]
    public void RangeCoversFullSpace()
    {
        PcgRandom random = new(PcgRandom.DefaultSeed, PcgRandom.NameCrc("Range"));

        bool negative = false;
        bool positive = false;

        for (int i = 0; i < 256; i++)
        {
            int value = random.GenInt32Range(int.MinValue, int.MaxValue);
            negative |= value < 0;
            positive |= value > 0;
        }

        negative.Should().BeTrue();
        positive.Should().BeTrue();
    }

    [Fact(DisplayName = "RandomFloat stays in the unit interval")]
    public void FloatIsInRange()
    {
        PcgRandom random = new(PcgRandom.DefaultSeed, PcgRandom.NameCrc("Float"));

        for (int i = 0; i < 1024; i++)
            random.RandomFloat().Should().BeInRange(0.0, 0.9999999999999999);

        random.RandomFloat(2.5, 3.5).Should().BeInRange(2.5, 3.5);
    }

    [Fact(DisplayName = "Random2 stays inside the mask")]
    public void Random2IsMasked()
    {
        PcgRandom random = new(PcgRandom.DefaultSeed, PcgRandom.NameCrc("Random2"));

        for (int i = 0; i < 1024; i++)
            random.Random2(15).Should().BeInRange(-15, 15);

        random.Random2(0).Should().Be(0);
    }

    [Fact(DisplayName = "A bound exclusive draw stays below the bound")]
    public void BoundExclusiveIsBounded()
    {
        PcgRandom random = new(PcgRandom.DefaultSeed, PcgRandom.NameCrc("Bound"));

        for (int i = 0; i < 1024; i++)
            random.GenUInt32BoundExclusive(7).Should().BeInRange(0u, 6u);

        random.GenUInt32BoundExclusive(0).Should().Be(0u);
    }

    [Fact(DisplayName = "NextByte takes the low byte of an output word")]
    public void NextByteIsLowByte()
    {
        PcgRandom random = new(PcgRandom.DefaultSeed, PcgRandom.NameCrc("Byte"));
        uint word = random.GenRand32();

        PcgRandom copy = new(PcgRandom.DefaultSeed, PcgRandom.NameCrc("Byte"));
        copy.NextByte().Should().Be((int)(word & 255u));
    }
}
