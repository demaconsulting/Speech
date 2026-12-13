using System.Runtime.CompilerServices;

namespace DemaConsulting.Speech.ModelManagementSubsystem;

/// <summary>
///     A catalog read-model pairing one <see cref="ISpeechModel"/> with its current
///     <see cref="SpeechModelState"/>, as returned by <see cref="SpeechModelCatalog.Enumerate"/>.
/// </summary>
/// <remarks>
///     This type is a pure, immutable snapshot: it does not itself query
///     <see cref="SpeechModelStore"/> or <see cref="SpeechModelDownloader"/> and never changes
///     after construction. A host wanting an up-to-date state calls
///     <see cref="SpeechModelCatalog.Enumerate"/> again, which builds a fresh snapshot. An installed model whose
///     install is older than its download descriptor stays <see cref="SpeechModelState.Downloaded"/> and loadable;
///     <see cref="IsUpdateAvailable"/> flags that an update exists.
/// </remarks>
public sealed record SpeechModelDescriptor
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="SpeechModelDescriptor"/> record for a model with no update
    ///     available; equivalent to the three-argument constructor with <c>isUpdateAvailable</c> <see langword="false"/>.
    /// </summary>
    /// <param name="model">The model this descriptor describes. Must not be null.</param>
    /// <param name="state">The model's install state at the moment this descriptor was built.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="model"/> is <see langword="null"/>.</exception>
    /// <remarks>Kept as its own overload (not an optional parameter) so already-compiled callers keep binding to it.</remarks>
    public SpeechModelDescriptor(ISpeechModel model, SpeechModelState state)
        : this(model, state, isUpdateAvailable: false)
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="SpeechModelDescriptor"/> record, optionally flagging that an
    ///     installed model was installed from older pins than its descriptor now declares.
    /// </summary>
    /// <param name="model">The model this descriptor describes. Must not be null.</param>
    /// <param name="state">The model's install state at the moment this descriptor was built.</param>
    /// <param name="isUpdateAvailable">
    ///     <see langword="true"/> when the model is installed (and loadable) but an upgrade is available. Only valid
    ///     together with <see cref="SpeechModelState.Downloaded"/>.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="model"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="isUpdateAvailable"/> is <see langword="true"/> and <paramref name="state"/> is
    ///     not <see cref="SpeechModelState.Downloaded"/>: only an installed model can have an update.
    /// </exception>
    public SpeechModelDescriptor(ISpeechModel model, SpeechModelState state, bool isUpdateAvailable)
    {
        ArgumentNullException.ThrowIfNull(model);

        // An update can only be offered for something installed; reject the contradiction at construction
        if (isUpdateAvailable && state != SpeechModelState.Downloaded)
        {
            throw new ArgumentException(
                "An update can only be available for a model whose state is Downloaded.",
                nameof(isUpdateAvailable));
        }

        Model = model;
        State = state;
        IsUpdateAvailable = isUpdateAvailable;
    }

    /// <summary>Gets the model this descriptor describes.</summary>
    public ISpeechModel Model { get; }

    /// <summary>Gets the model's install state at the moment this descriptor was built.</summary>
    public SpeechModelState State { get; }

    /// <summary>
    ///     Gets a value indicating whether the model is installed (<see cref="State"/> is
    ///     <see cref="SpeechModelState.Downloaded"/>, so it stays loadable) but was installed from older pins than its
    ///     download descriptor now declares, so <see cref="SpeechModelCatalog.DownloadAsync"/> would install the new
    ///     bundle beside it and switch to it.
    ///     Always <see langword="false"/> for a descriptor built with the two-argument constructor.
    /// </summary>
    public bool IsUpdateAvailable { get; }

    /// <summary>Gets the model's stable identifier. Equivalent to <c>Model.Id</c>.</summary>
    public string Id => Model.Id;

    /// <summary>Gets the model's human-readable display name. Equivalent to <c>Model.DisplayName</c>.</summary>
    public string DisplayName => Model.DisplayName;

    /// <summary>Gets which speech capability the model provides. Equivalent to <c>Model.Role</c>.</summary>
    public SpeechModelRole Role => Model.Role;

    /// <summary>Gets the model's declared license name or identifier. Equivalent to <c>Model.LicenseName</c>.</summary>
    public string LicenseName => Model.LicenseName;

    /// <summary>Gets the canonical URL to the full text of the model's declared license, when known. Equivalent to <c>Model.LicenseUrl</c>.</summary>
    public Uri? LicenseUrl => Model.LicenseUrl;

    /// <summary>
    ///     Determines whether another descriptor describes the very same model instance in the same state.
    /// </summary>
    /// <param name="other">The descriptor to compare with.</param>
    /// <returns>
    ///     <see langword="true"/> when <paramref name="other"/> is not null, holds the same <see cref="Model"/>
    ///     instance (reference identity, regardless of any equality the model type defines) and has the same
    ///     <see cref="State"/> and <see cref="IsUpdateAvailable"/> flag; otherwise <see langword="false"/>.
    /// </returns>
    public bool Equals(SpeechModelDescriptor? other) =>
        other is not null && ReferenceEquals(Model, other.Model) && State == other.State
        && IsUpdateAvailable == other.IsUpdateAvailable;

    /// <summary>Returns a hash code consistent with <see cref="Equals(SpeechModelDescriptor?)"/>.</summary>
    /// <returns>A hash code combining the model's reference identity, the state and the update flag.</returns>
    public override int GetHashCode() => HashCode.Combine(RuntimeHelpers.GetHashCode(Model), State, IsUpdateAvailable);
}
