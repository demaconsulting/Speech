using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     What a feature is: the template that produced it and the template's two arguments.
/// </summary>
/// <param name="Template">The template number; <see cref="HeteronymFeatureExtractor.ConceptTemplate"/> for a concept.</param>
/// <param name="First">The first template argument; the concept index for a concept.</param>
/// <param name="Second">The second template argument; 0 for a concept.</param>
internal readonly record struct FeatureIdentity(uint Template, uint First, uint Second);

/// <summary>
///     One feature of one row as the extractor wrote it: its key and its identity.
/// </summary>
/// <param name="Key">The 32-bit feature key.</param>
/// <param name="Identity">What the feature is.</param>
internal readonly record struct RecordedFeature(uint Key, FeatureIdentity Identity);

/// <summary>
///     An <see cref="IFeatureObserver"/> that keeps the features of one extraction, in the order they are written.
/// </summary>
/// <remarks>
///     A struct (so extraction stays specialized) that reaches its state through the list it holds; the extractor copies the
///     struct, the list is shared. Not thread-safe; one instance belongs to one extraction.
/// </remarks>
/// <param name="Features">The list that receives the features. Must not be null.</param>
internal readonly record struct FeatureRecorder(List<RecordedFeature> Features) : IFeatureObserver
{
    /// <inheritdoc/>
    public void Observe(uint key, uint template, uint first, uint second) =>
        Features.Add(new RecordedFeature(key, new FeatureIdentity(template, first, second)));
}

/// <summary>
///     Checks that no two different features of one headword group share a 32-bit key, and remembers what each key means.
/// </summary>
/// <remarks>
///     <para>
///     <b>Why.</b> A model stores a weight per reading and 32-bit key, so two different features with the same key would be one
///     feature to the model: it would learn and apply one weight for both. The chance is about one in 2^32 per pair of
///     features of a group, so it is not expected, but "not expected" is not a guarantee; the trainer refuses to train a group in
///     which it happens, so that a collision is a visible failure with the two features named and never a silent change of the
///     model. The check is per group because the model keeps one dictionary per group.
///     </para>
///     <para>
///     The audit also gives the feature <see cref="FeatureKind"/> of each key, which decides how strongly the key's weights
///     are regularized. Not thread-safe; one instance audits one group.
///     </para>
/// </remarks>
internal sealed class FeatureKeyAudit
{
    /// <summary>What is known of each key seen so far.</summary>
    private readonly Dictionary<uint, FeatureIdentity> _identities = [];

    /// <summary>The name of what is audited, shown in the message of a collision.</summary>
    private readonly string _scope;

    /// <summary>
    ///     Initializes an empty audit.
    /// </summary>
    /// <param name="scope">The name shown in a collision message, such as the group name. Must not be null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is null.</exception>
    public FeatureKeyAudit(string scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
    }

    /// <summary>Gets the number of distinct keys seen.</summary>
    public int KeyCount => _identities.Count;

    /// <summary>
    ///     Records a feature and checks it against the ones seen before.
    /// </summary>
    /// <param name="feature">The feature.</param>
    /// <exception cref="InvalidDataException">An earlier feature with the same key is a different feature; the message names the audit scope, the key and both features.</exception>
    public void Add(RecordedFeature feature)
    {
        if (_identities.TryGetValue(feature.Key, out var known))
        {
            if (known != feature.Identity)
            {
                throw new InvalidDataException(
                    $"headword group '{_scope}': two different features share the key 0x{feature.Key:X8} "
                    + $"(template {known.Template} arguments {known.First}, {known.Second} and template {feature.Identity.Template} "
                    + $"arguments {feature.Identity.First}, {feature.Identity.Second}); change the feature hashing before training");
            }

            return;
        }

        _identities.Add(feature.Key, feature.Identity);
    }

    /// <summary>
    ///     Gets the family of the feature a key stands for.
    /// </summary>
    /// <param name="key">A key that was added.</param>
    /// <returns>The family of the feature's template.</returns>
    /// <exception cref="KeyNotFoundException">The key was not added.</exception>
    public FeatureKind KindOf(uint key) => HeteronymFeatureExtractor.KindOf(_identities[key].Template);
}
