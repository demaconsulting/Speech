namespace DemaConsulting.Speech.Text.En.HeteronymSubsystem;

/// <summary>
///     The deterministic hash functions of the heteronym feature set: FNV-1a over UTF-16 code
///     units and a Murmur3-style combiner that builds the 32-bit key of a feature.
/// </summary>
/// <remarks>
///     Every function is a pure integer computation over code units, so a result never depends on
///     the operating system, the runtime, the current culture or the process (nothing here calls
///     <see cref="string.GetHashCode()"/>, a culture-aware comparison or a case-mapping API). The
///     case folding is ASCII only: <c>A</c> to <c>Z</c> become <c>a</c> to <c>z</c> and no other
///     character changes, so the Turkish dotted capital I and the Kelvin sign never fold into
///     ASCII letters. The trainer and the runtime call these same functions, which is what keeps
///     a model trained offline valid for the analyzer. The type is static and thread-safe.
/// </remarks>
internal static class FeatureHashing
{
    /// <summary>The FNV-1a 32-bit offset basis.</summary>
    internal const uint FnvOffsetBasis = 2166136261u;

    /// <summary>The FNV-1a 32-bit prime.</summary>
    internal const uint FnvPrime = 16777619u;

    /// <summary>The seed every feature hash starts from; part of the feature-set definition.</summary>
    private const uint FeatureSeed = 0x5EEDu;

    /// <summary>
    ///     Computes the FNV-1a hash of UTF-16 code units, unchanged.
    /// </summary>
    /// <param name="text">The code units.</param>
    /// <returns>The hash; <see cref="FnvOffsetBasis"/> for an empty span.</returns>
    internal static uint Fnv1a(ReadOnlySpan<char> text)
    {
        var hash = FnvOffsetBasis;
        foreach (var unit in text)
        {
            hash = Update(hash, unit);
        }

        return hash;
    }

    /// <summary>
    ///     Computes the FNV-1a hash of UTF-16 code units after folding ASCII capitals to lower case.
    /// </summary>
    /// <param name="text">The code units.</param>
    /// <returns>The hash of the ASCII-folded text.</returns>
    internal static uint Fnv1aFolded(ReadOnlySpan<char> text)
    {
        var hash = FnvOffsetBasis;
        foreach (var unit in text)
        {
            hash = Update(hash, FoldAscii(unit));
        }

        return hash;
    }

    /// <summary>
    ///     Folds one ASCII capital letter to lower case and leaves every other code unit unchanged.
    /// </summary>
    /// <param name="unit">The code unit.</param>
    /// <returns>The folded code unit.</returns>
    internal static char FoldAscii(char unit) => unit is >= 'A' and <= 'Z' ? (char)(unit + ('a' - 'A')) : unit;

    /// <summary>
    ///     Feeds one code unit to a running FNV-1a hash.
    /// </summary>
    /// <param name="hash">The running hash.</param>
    /// <param name="unit">The code unit; its 16 bits are XORed in whole.</param>
    /// <returns>The new running hash.</returns>
    internal static uint Update(uint hash, char unit) => (hash ^ unit) * FnvPrime;

    /// <summary>
    ///     Combines a running hash with a value (Murmur3 key mix, round and finalizer).
    /// </summary>
    /// <param name="hash">The running hash.</param>
    /// <param name="value">The value to fold in.</param>
    /// <returns>The mixed hash; a good spread of every input bit over the output.</returns>
    internal static uint Mix(uint hash, uint value)
    {
        value *= 0xcc9e2d51u;
        value = (value << 15) | (value >> 17);
        value *= 0x1b873593u;
        hash ^= value;
        hash = (hash << 13) | (hash >> 19);
        hash = (hash * 5) + 0xe6546b64u;
        hash ^= hash >> 16;
        hash *= 2246822507u; // the first Murmur3 finalizer multiplier
        hash ^= hash >> 13;
        hash *= 0xc2b2ae35u;
        hash ^= hash >> 16;
        return hash;
    }

    /// <summary>
    ///     Computes the hash of one feature from its template number and up to two arguments.
    /// </summary>
    /// <param name="template">The feature template number.</param>
    /// <param name="first">The first argument, or 0.</param>
    /// <param name="second">The second argument, or 0.</param>
    /// <returns>The 32-bit feature key: the key of the feature in the per-word dictionaries of a model.</returns>
    internal static uint Feature(uint template, uint first, uint second) =>
        Mix(Mix(Mix(FeatureSeed, template), first), second);
}
