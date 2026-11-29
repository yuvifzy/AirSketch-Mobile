using System.Runtime.CompilerServices;

namespace AirSketch.Sim.Core
{
    /// <summary>
    /// Deterministic pseudo-random number generator based on PCG32
    /// (Melissa O'Neill, pcg-random.org). No dependence on System.Random,
    /// UnityEngine.Random, or any external clock.
    ///
    /// Rules:
    /// - Same seed → same sequence, forever.
    /// - Fork(subSeed) derives an independent stream that is stable across
    ///   changes to the parent stream's position.
    /// - No per-call allocations.
    /// </summary>
    public sealed class Rng
    {
        // PCG32 internal state
        private ulong _state;
        private ulong _inc;      // must be odd; encodes the stream

        // PCG32 constants
        private const ulong Multiplier = 6364136223846793005UL;
        private const ulong DefaultInc  = 1442695040888963407UL;

        // ── Construction ──────────────────────────────────────────────────────

        /// <summary>
        /// Create an Rng from a 64-bit seed.
        /// <paramref name="seed"/> drives the initial state;
        /// <paramref name="stream"/> selects the sequence (stream); default 0.
        /// </summary>
        public Rng(ulong seed, ulong stream = 0)
        {
            _inc = (stream << 1) | 1UL;    // stream selector; must be odd
            _state = 0UL;
            Advance();                      // warm-up: mix seed in
            _state += seed;
            Advance();
        }

        /// <summary>Convenience constructor for a plain int seed.</summary>
        public Rng(int seed) : this((ulong)(seed < 0 ? (uint)seed : (ulong)seed)) { }

        // ── Core PCG32 step ───────────────────────────────────────────────────

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private uint NextUInt32()
        {
            ulong oldState = _state;
            _state = oldState * Multiplier + _inc;
            uint xorShifted = (uint)(((oldState >> 18) ^ oldState) >> 27);
            int rot = (int)(oldState >> 59);
            return (xorShifted >> rot) | (xorShifted << ((-rot) & 31));
        }

        /// <summary>Advance state one step without returning a value (used in init).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Advance() => NextUInt32();

        // ── Public API ────────────────────────────────────────────────────────

        /// <summary>Returns a non-negative int in [0, int.MaxValue].</summary>
        public int NextInt() => (int)(NextUInt32() >> 1);

        /// <summary>Returns an int in [min, max) — exclusive upper bound.</summary>
        public int NextInt(int min, int max)
        {
            if (max <= min) return min;
            uint range = (uint)(max - min);
            // rejection-sample to avoid modulo bias
            uint threshold = (uint)((0x1_0000_0000UL % range));
            uint r;
            do { r = NextUInt32(); } while (r < threshold);
            return min + (int)(r % range);
        }

        /// <summary>Returns a float in [0, 1).</summary>
        public float NextFloat() => (NextUInt32() >> 8) * (1f / (1 << 24));

        /// <summary>Returns a float in [min, max).</summary>
        public float NextFloat(float min, float max) => min + NextFloat() * (max - min);

        /// <summary>Returns a bool with the given probability of being true.</summary>
        public bool NextBool(float probability = 0.5f) => NextFloat() < probability;

        /// <summary>
        /// Fork a fully independent Rng whose sequence depends only on
        /// <paramref name="subSeed"/> and the parent's initial seed/stream —
        /// NOT on how many values the parent has drawn. This guarantees stable
        /// child streams even if the parent call order changes.
        /// </summary>
        public Rng Fork(ulong subSeed)
        {
            // Derive a new stream index by mixing the parent's stream with subSeed.
            ulong parentStream = (_inc - 1UL) >> 1;   // recover original stream value
            ulong childStream  = Mix64(parentStream ^ subSeed);
            ulong childSeed    = Mix64(subSeed + 0x9e3779b97f4a7c15UL);
            return new Rng(childSeed, childStream);
        }

        /// <summary>Convenience Fork for int sub-seeds.</summary>
        public Rng Fork(int subSeed) => Fork((ulong)(subSeed < 0 ? (uint)subSeed : (ulong)subSeed));

        // ── Internal helpers ──────────────────────────────────────────────────

        /// <summary>Bijective 64-bit mixing function (finalizer from MurmurHash3).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong Mix64(ulong x)
        {
            x = (x ^ (x >> 30)) * 0xbf58476d1ce4e5b9UL;
            x = (x ^ (x >> 27)) * 0x94d049bb133111ebUL;
            return x ^ (x >> 31);
        }
    }
}
