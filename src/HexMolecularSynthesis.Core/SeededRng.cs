namespace HexMolecularSynthesis.Core;

/// <summary>
/// Deterministic SplitMix64-backed PRNG so board seeding and cannon draws
/// are reproducible from a single integer seed.
/// </summary>
public sealed class SeededRng
{
    private ulong _state;

    public SeededRng(int seed)
    {
        _state = unchecked((ulong)seed) ^ 0x9E3779B97F4A7C15UL;
        if (_state == 0)
        {
            _state = 0x9E3779B97F4A7C15UL;
        }
    }

    public ulong NextUInt64()
    {
        ulong z = (_state += 0x9E3779B97F4A7C15UL);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    public float NextFloat()
    {
        return (NextUInt64() >> 40) / (float)(1UL << 24);
    }

    public float NextRange(float min, float max)
    {
        return min + (max - min) * NextFloat();
    }

    public int NextInt(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive)
        {
            return minInclusive;
        }

        ulong range = (ulong)(maxExclusive - minInclusive);
        return minInclusive + (int)(NextUInt64() % range);
    }
}
