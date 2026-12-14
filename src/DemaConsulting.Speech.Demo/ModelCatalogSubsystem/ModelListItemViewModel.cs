using CommunityToolkit.Mvvm.ComponentModel;
using DemaConsulting.Speech.ModelManagementSubsystem;

namespace DemaConsulting.Speech.Demo.ModelCatalogSubsystem;

/// <summary>
///     Presentation state for one row of the demo's model-catalog list.
/// </summary>
/// <remarks>
///     A model's identity is fixed once the catalog reports it, but its install state and download
///     progress change while the user watches, so those live here as observable properties rather
///     than being re-projected from an immutable descriptor on every change. Keeping this per-row
///     state in its own object is what lets the list update one row's progress bar without
///     rebuilding, and losing the scroll position of, the whole list.
///     <para>
///     Not thread-safe: expected to be mutated from the UI thread only.
///     </para>
/// </remarks>
public sealed partial class ModelListItemViewModel : ObservableObject
{
    /// <summary>
    ///     Gets the library identifier used to request this model's download.
    /// </summary>
    public string Id { get; }

    /// <summary>
    ///     Gets the human-readable model name shown in the list.
    /// </summary>
    public string DisplayName { get; }

    /// <summary>
    ///     Gets whether this model performs recognition or synthesis.
    /// </summary>
    public SpeechModelRole Role { get; }

    /// <summary>
    ///     Gets or sets this model's current install state as last reported or observed.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(CanDownload))]
    [NotifyPropertyChangedFor(nameof(IsDownloading))]
    [NotifyPropertyChangedFor(nameof(ActionText))]
    public partial SpeechModelState State { get; set; }

    /// <summary>
    ///     Gets or sets a value indicating whether this model is installed but out of date (the
    ///     library pins a newer bundle than the installed copy), so an update is available.
    /// </summary>
    /// <remarks>
    ///     An out-of-date model stays <see cref="SpeechModelState.Downloaded"/> and fully usable;
    ///     this flag only adds the offer to update it. While an update is downloading the flag
    ///     stays set so a failed or canceled update can restore the row.
    /// </remarks>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(CanDownload))]
    [NotifyPropertyChangedFor(nameof(ActionText))]
    public partial bool IsUpdateAvailable { get; set; }

    /// <summary>
    ///     Gets or sets the fraction of this model's download that has completed, from
    ///     <c>0.0</c> to <c>1.0</c>, or <see langword="null"/> when no measurable progress is
    ///     available (no download in flight, or a server that did not report a content length).
    /// </summary>
    [ObservableProperty]
    public partial double? ProgressFraction { get; set; }

    /// <summary>
    ///     Gets or sets the explanation of the most recent failed download attempt, or
    ///     <see langword="null"/> when the last attempt did not fail.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFailureMessage))]
    public partial string? FailureMessage { get; set; }

    /// <summary>
    ///     Gets a value indicating whether a failure explanation is available to display.
    /// </summary>
    public bool HasFailureMessage => !string.IsNullOrEmpty(FailureMessage);

    /// <summary>
    ///     Gets a value indicating whether a download may be started for this model right now.
    /// </summary>
    /// <remarks>
    ///     A model that is already installed and up to date, or already downloading, must not be
    ///     re-requested; a previously failed one must be, since retrying is the natural user
    ///     response to a transient network failure; an installed model with an update available
    ///     may be requested again to update it.
    /// </remarks>
    public bool CanDownload =>
        !IsUnavailable
        && (State is SpeechModelState.NotDownloaded or SpeechModelState.FailedOrCorrupt
            || (State == SpeechModelState.Downloaded && IsUpdateAvailable));

    /// <summary>
    ///     Gets why this model's install state could not be read when the catalog reported it (for example a locked
    ///     active-bundle pointer), or <see langword="null"/> when it could.
    /// </summary>
    public string? UnavailableReason { get; }

    /// <summary>
    ///     Gets a value indicating whether the catalog could not determine this model's install state; such a row
    ///     offers no download or update, because the install's real state is unknown.
    /// </summary>
    public bool IsUnavailable => UnavailableReason is not null;

    /// <summary>
    ///     Gets the caption of the row's download button: <c>Update</c> for an installed model
    ///     with an update available, otherwise <c>Download</c>.
    /// </summary>
    public string ActionText => State == SpeechModelState.Downloaded && IsUpdateAvailable ? "Update" : "Download";

    /// <summary>
    ///     Gets a value indicating whether a download is currently in flight for this model.
    /// </summary>
    public bool IsDownloading => State == SpeechModelState.Downloading;

    /// <summary>
    ///     Gets the human-readable description of this model's current state.
    /// </summary>
    public string StatusText
    {
        get
        {
            if (IsUnavailable)
            {
                return "Unavailable";
            }

            return State switch
            {
                SpeechModelState.NotDownloaded => "Not downloaded",
                SpeechModelState.Downloading => IsUpdateAvailable ? "Updating" : "Downloading",
                SpeechModelState.Downloaded => IsUpdateAvailable ? "Installed (update available)" : "Installed",
                SpeechModelState.FailedOrCorrupt => "Failed or corrupt",
                _ => State.ToString(),
            };
        }
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="ModelListItemViewModel"/> class from a
    ///     catalog descriptor.
    /// </summary>
    /// <param name="descriptor">
    ///     The library descriptor supplying this row's identity and initial state. Must not be
    ///     <see langword="null"/>.
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="descriptor"/> is <see langword="null"/>.
    /// </exception>
    public ModelListItemViewModel(SpeechModelDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        Id = descriptor.Id;
        DisplayName = descriptor.DisplayName;
        Role = descriptor.Role;
        State = descriptor.State;
        IsUpdateAvailable = descriptor.IsUpdateAvailable;
        UnavailableReason = descriptor.UnavailableReason;

        // The row's existing failure line shows the reason, so the user sees why the model is unavailable
        FailureMessage = descriptor.UnavailableReason;
    }
}
