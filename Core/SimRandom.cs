using System;
using System.Text;

namespace Luminology.Core;

/// <summary>Creates random streams for systems.</summary>
public static class WorldRandom
{
    /// <summary>
    /// A random stream of its own for one system, such as "weather". The same world seed and
    /// name always give the same numbers. Use a different name for every stream.
    /// </summary>
    public static SimRandom CreateRandom(this World world, string stream) =>
        new(world.Seed, stream);
}

/// <summary>
/// A random stream that gives the same numbers on every machine and every .NET version.
/// Create one for each system with <see cref="WorldRandom.CreateRandom"/>.
/// </summary>
/// <remarks>
/// The algorithm is SplitMix64. Its math wraps on purpose, so it runs unchecked.
/// It does not use System.Random, because that algorithm can change between major .NET
/// versions, and then saved worlds would replay differently.
/// </remarks>
/// <seealso href="https://doi.org/10.1145/2714064.2660195">
/// Steele, Lea and Flood, "Fast Splittable Pseudorandom Number Generators", OOPSLA 2014.
/// </seealso>
/// <seealso href="https://prng.di.unimi.it/splitmix64.c">
/// Vigna, the SplitMix64 reference code. The constants and shifts here come from it.
/// </seealso>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.random">
/// Microsoft, Random class. Its implementation is not guaranteed across major .NET versions.
/// </seealso>
public sealed class SimRandom
{
    /// <summary>The SplitMix64 step, 2^64 divided by the golden ratio.</summary>
    private const ulong Gamma = 0x9E3779B97F4A7C15;

    private ulong _state;

    /// <summary>
    /// Mixes the world seed with the stream name, so two streams of one world never mirror
    /// each other. Slay the Spire seeded all its streams with the same seed, and they rolled
    /// matching values.
    /// </summary>
    /// <seealso href="https://forgottenarbiter.github.io/Correlated-Randomness/">
    /// "Correlated Randomness in Slay the Spire".
    /// </seealso>
    internal SimRandom(int worldSeed, string stream)
    {
        unchecked
        {
            _state = Mix(Mix((ulong)worldSeed) ^ StableHash(stream));
        }
    }

    /// <summary>The next 64 random bits.</summary>
    public ulong NextUInt64()
    {
        unchecked
        {
            _state += Gamma;
            return Mix(_state);
        }
    }

    /// <summary>A whole number from 0 to <paramref name="maxExclusive"/> - 1.</summary>
    /// <remarks>
    /// It keeps the top half of a 128-bit product, the mapping from Lemire's paper, so it
    /// needs no division. It skips the paper's rejection step, so a small bias remains.
    /// The bias is at most maxExclusive in 2^64, which is below 1 in 8 billion for any int.
    /// </remarks>
    /// <seealso href="https://arxiv.org/abs/1805.10941">
    /// Lemire, "Fast Random Integer Generation in an Interval", ACM TOMACS 29(1), 2019.
    /// </seealso>
    public int Next(int maxExclusive)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxExclusive);
        var high = Math.BigMul(NextUInt64(), (ulong)maxExclusive, out _);
        return (int)high;
    }

    /// <summary>The SplitMix64 output mixer.</summary>
    /// <seealso href="https://prng.di.unimi.it/splitmix64.c">
    /// Vigna, the SplitMix64 reference code.
    /// </seealso>
    private static ulong Mix(ulong value)
    {
        unchecked
        {
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EB;
            return value ^ (value >> 31);
        }
    }

    /// <summary>
    /// 64-bit FNV-1a over the UTF-8 bytes of the text. string.GetHashCode cannot seed
    /// anything, because it can change between two runs of the same program.
    /// </summary>
    /// <seealso href="https://www.isthe.com/chongo/tech/comp/fnv/index.html">
    /// Fowler, Noll and Vo, the FNV hash. The offset basis and prime here come from it.
    /// </seealso>
    /// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.string.gethashcode">
    /// Microsoft, String.GetHashCode. Hash codes can differ between runs of a program.
    /// </seealso>
    private static ulong StableHash(string text)
    {
        unchecked
        {
            var hash = 14695981039346656037;
            foreach (var octet in Encoding.UTF8.GetBytes(text))
            {
                hash ^= octet;
                hash *= 1099511628211;
            }

            return hash;
        }
    }
}