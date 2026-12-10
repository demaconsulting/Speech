using System.Runtime.CompilerServices;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     The hashed bucket scoring of the interim perceptron trainer: the weight of a (feature, reading) pair is one slot
///     of a hashed table, selected through a salt of the reading.
/// </summary>
/// <remarks>
///     <para>
///     <b>Interim.</b> Model format 2 stores exact per-headword weights and has no hashed table, so the runtime no longer
///     contains this scoring; it moved here, unchanged, so the perceptron that the trainer still runs keeps working until the
///     per-headword trainer replaces it. The perceptron learns in this hashed table and
///     <see cref="ModelSelection"/> lays the learned weights out as per-headword dictionaries for the model writer. Nothing
///     outside the trainer may depend on this type.
///     </para>
/// </remarks>
internal static class LegacyHashing
{
    /// <summary>The label salts of the readings of an inventory, by inventory.</summary>
    private static readonly ConditionalWeakTable<ReadingInventory, uint[]> Salts = new();

    /// <summary>
    ///     A source of integer bucket weights that <see cref="ScoreCandidate{TWeights}"/> can score.
    /// </summary>
    internal interface IWeightSource
    {
        /// <summary>
        ///     Gets the weight of a bucket.
        /// </summary>
        /// <param name="bucket">The bucket, already masked.</param>
        /// <returns>The integer weight; 0 for a bucket without one.</returns>
        int GetWeight(uint bucket);
    }

    /// <summary>
    ///     Computes the table bucket a feature key selects for one salt.
    /// </summary>
    /// <param name="featureKey">The feature key.</param>
    /// <param name="salt">The label salt of a reading.</param>
    /// <param name="mask">The bucket mask, <c>2^hashBits - 1</c>.</param>
    /// <returns>The bucket, from 0 to <paramref name="mask"/>.</returns>
    internal static uint Bucket(uint featureKey, uint salt, uint mask) => FeatureHashing.Mix(featureKey, salt) & mask;

    /// <summary>
    ///     Gets the label salt of a reading of an inventory: the FNV-1a hash of <c>L:</c> and the reading id.
    /// </summary>
    /// <param name="inventory">The inventory.</param>
    /// <param name="readingIndex">The reading's table index.</param>
    /// <returns>The salt that binds a feature to this exact reading.</returns>
    internal static uint LabelSalt(ReadingInventory inventory, int readingIndex) => Salts.GetValue(inventory, CreateSalts)[readingIndex];

    /// <summary>
    ///     Computes the integer score of one candidate reading: the sum of the weights of the buckets its features select.
    /// </summary>
    /// <typeparam name="TWeights">The weight source; a struct, so the call is specialized and allocation-free.</typeparam>
    /// <param name="weights">The weights of the buckets.</param>
    /// <param name="features">The feature keys of the row.</param>
    /// <param name="labelSalt">The candidate's label salt.</param>
    /// <param name="mask">The bucket mask of the weights.</param>
    /// <returns>The score; a duplicated key counts once per occurrence.</returns>
    internal static int ScoreCandidate<TWeights>(TWeights weights, ReadOnlySpan<uint> features, uint labelSalt, uint mask)
        where TWeights : struct, IWeightSource
    {
        var score = 0;
        foreach (var feature in features)
        {
            score += weights.GetWeight(Bucket(feature, labelSalt, mask));
        }

        return score;
    }

    /// <summary>
    ///     Computes the label salts of every reading of an inventory.
    /// </summary>
    /// <param name="inventory">The inventory.</param>
    /// <returns>The salts by reading index.</returns>
    private static uint[] CreateSalts(ReadingInventory inventory)
    {
        var salts = new uint[inventory.ReadingCount];
        for (var i = 0; i < salts.Length; i++)
        {
            var hash = FeatureHashing.Update(FeatureHashing.FnvOffsetBasis, 'L');
            hash = FeatureHashing.Update(hash, ':');
            foreach (var unit in inventory.ReadingIdAt(i))
            {
                hash = FeatureHashing.Update(hash, unit);
            }

            salts[i] = hash;
        }

        return salts;
    }
}
