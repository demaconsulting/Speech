using System.Globalization;
using System.Text;
using DemaConsulting.Speech.Proofreader.Session;
using DemaConsulting.Speech.Proofreader.Settings;
using DemaConsulting.Speech.Proofreader.Synthesis;

namespace DemaConsulting.Speech.Proofreader;

/// <summary>
///     Session save and load and the TSV export (see <see cref="MainViewModel"/>).
/// </summary>
internal sealed partial class MainViewModel
{
    /// <summary>Gets or sets the folder the loaded text (or session) came from, or <see langword="null"/> for pasted text.</summary>
    internal string? SourceFolder { get; set; }

    /// <summary>
    ///     Gets the file name the TSV export suggests:
    ///     <c>&lt;source&gt;-&lt;model&gt;-flags-&lt;yyyyMMdd-HHmmss&gt;.tsv</c>, where the model is the one audible
    ///     (or <c>A-vs-B</c> models in A/B mode) and the time is the local time of the clock. The time contains no
    ///     colon, so the name is valid on every platform. When a file of that name already exists in
    ///     <see cref="SourceFolder"/> (a second export in the same second), a numeric suffix (<c>-2</c>, <c>-3</c>,
    ///     and so on) is appended, so a suggested name never replaces an earlier export.
    /// </summary>
    internal string SuggestedExportFileName
    {
        get
        {
            var model = AbMode ? $"{ShortModelName(SlotA)}-vs-{ShortModelName(SlotB)}" : ShortModelName(SlotNamed(ActiveSlotName));
            var stem = $"{FileNamePart(Path.GetFileNameWithoutExtension(SourceName))}-{model}-flags-{_time.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
            var name = $"{stem}.tsv";
            if (SourceFolder is null)
            {
                return name;
            }

            var suffix = 2;
            while (File.Exists(Path.Combine(SourceFolder, name)))
            {
                name = $"{stem}-{suffix}.tsv";
                suffix++;
            }

            return name;
        }
    }

    /// <summary>Gets or sets the path of the session file last saved or loaded, or <see langword="null"/>.</summary>
    internal string? SessionPath { get; set; }

    /// <summary>
    ///     Writes the session (text, model settings, device, current sentence, and flags) to a file.
    /// </summary>
    /// <param name="path">The destination file; an existing file is replaced.</param>
    internal void SaveSession(string path)
    {
        try
        {
            SessionFile.Save(BuildSession(), path);
            SessionPath = path;
            SetMessage($"Session saved to {path}.", false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetMessage($"The session could not be saved: {ex.Message}", true);
        }
    }

    /// <summary>
    ///     Loads a session: its text, model settings, device, current sentence, and flags.
    /// </summary>
    /// <param name="path">The session file.</param>
    /// <returns>A task that completes when the session is loaded (or the problem has been reported).</returns>
    internal async Task LoadSessionAsync(string path)
    {
        if (IsBusy)
        {
            return;
        }

        ProofreadSession session;
        try
        {
            session = SessionFile.Load(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            SetMessage($"The session could not be loaded: {ex.Message}", true);
            return;
        }

        StopPlayback();
        IsBusy = true;
        try
        {
            var sentences = await Task.Run(() => _splitter.Split(session.Text));
            ApplyText(session.Text, sentences, string.IsNullOrEmpty(session.SourceName) ? Path.GetFileName(path) : session.SourceName);
            RestoreSession(session, sentences.Select(sentence => sentence.Text).ToList(), path);
        }
        catch (Exception ex)
        {
            // Intentionally broad: splitting runs on the thread pool and must not leave the window half-loaded.
            SetMessage($"The session could not be loaded: {ex.Message}", true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    ///     Claims the single export slot. Only one export (file dialog and write) runs at a time, so two export
    ///     requests cannot compute the same suggested name before either file exists; a second request while one is
    ///     in progress is ignored, like the other commands while the window is busy.
    /// </summary>
    /// <returns><see langword="true"/> when the caller owns the slot and must call <see cref="EndExport"/>.</returns>
    internal bool TryBeginExport() => Interlocked.CompareExchange(ref _exportInProgress, 1, 0) == 0;

    /// <summary>Releases the export slot claimed by <see cref="TryBeginExport"/>.</summary>
    internal void EndExport() => Interlocked.Exchange(ref _exportInProgress, 0);

    /// <summary>
    ///     Writes the flags as tab-separated text.
    /// </summary>
    /// <param name="path">The destination file.</param>
    /// <param name="suggestedPath">
    ///     The full path the export suggested (the suggested file name in the source folder), or
    ///     <see langword="null"/> when there is none (pasted text has no folder). When <paramref name="path"/> is that
    ///     path, the file is created atomically and never replaces an existing one: on a collision the next free
    ///     numeric suffix (<c>-2</c>, <c>-3</c>, and so on) is used. Any other path, including the suggested name in
    ///     another folder, is a destination the user chose in the save dialog, which has already confirmed an
    ///     overwrite, so an existing file is replaced.
    /// </param>
    internal void ExportTsv(string path, string? suggestedPath = null)
    {
        try
        {
            var trusted = Flags.Where(item => !item.IsUntrusted).Select(item => item.Flag).ToList();
            var content = new UTF8Encoding(false).GetBytes(TsvExporter.Export(trusted));
            var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (suggestedPath is not null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(suggestedPath), comparison))
            {
                path = WriteNewFile(path, content);
            }
            else
            {
                File.WriteAllBytes(path, content);
            }

            var skipped = Flags.Count - trusted.Count;
            SetMessage(
                skipped == 0
                    ? $"Exported {trusted.Count} flag(s) to {path}."
                    : $"Exported {trusted.Count} flag(s) to {path}; {skipped} stale flag(s) that no longer match the text were not exported.",
                skipped > 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetMessage($"The export failed: {ex.Message}", true);
        }
    }

    /// <summary>
    ///     Gets the short, file-name-safe name of a slot's model.
    /// </summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The model id, or <c>no-model</c>.</returns>
    private static string ShortModelName(ModelSlotViewModel slot) =>
        slot.SelectedModel is { } choice ? FileNamePart(choice.Descriptor.Id) : "no-model";

    /// <summary>
    ///     Makes text safe as part of a file name: invalid characters and white space become hyphens.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The sanitized text, or <c>text</c> when nothing is left.</returns>
    private static string FileNamePart(string text)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string([.. text.Select(ch => char.IsWhiteSpace(ch) || invalid.Contains(ch) ? '-' : ch)]).Trim('-');
        return cleaned.Length == 0 ? "text" : cleaned;
    }

    /// <summary>Set to 1 while an export owns the export slot (see <see cref="TryBeginExport"/>).</summary>
    private int _exportInProgress;

    /// <summary>
    ///     Creates a file that does not exist yet, atomically, and writes the content to it. When the file exists
    ///     (or is created by another writer first), the next free numeric suffix is tried.
    /// </summary>
    /// <param name="path">The preferred path.</param>
    /// <param name="content">The file content.</param>
    /// <returns>The path of the file that was created.</returns>
    private static string WriteNewFile(string path, byte[] content)
    {
        var stem = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, Path.GetFileNameWithoutExtension(path));
        var extension = Path.GetExtension(path);
        var candidate = path;
        var suffix = 2;
        while (true)
        {
            try
            {
                using var stream = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.Write(content);
                return candidate;
            }
            catch (IOException) when (File.Exists(candidate))
            {
                // Taken by an earlier or concurrent export: never replace it, try the next name.
                candidate = $"{stem}-{suffix}{extension}";
                suffix++;
            }
        }
    }

    /// <summary>
    ///     Captures the current state as a session.
    /// </summary>
    /// <returns>The session.</returns>
    private ProofreadSession BuildSession() => new()
    {
        SourceName = SourceName,
        SourceSha256 = SessionFile.ComputeHash(_plainText),
        Text = _plainText,
        CurrentSentence = Math.Max(CurrentIndex, 0),
        AbMode = AbMode,
        SlotA = SlotA.CurrentSelection is { } a ? SessionModel.From(a) : null,
        SlotB = SlotB.CurrentSelection is { } b ? SessionModel.From(b) : null,
        PlaybackDevice = SelectedDevice?.Name,
        Flags = [.. Flags.Select(item => item.Flag)],
    };

    /// <summary>
    ///     Applies the configuration and flags of a loaded session to the (already split) text.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="sentenceTexts">The texts of the re-split sentences.</param>
    /// <param name="path">The session file path.</param>
    private void RestoreSession(ProofreadSession session, IReadOnlyList<string> sentenceTexts, string path)
    {
        var problems = new List<string>();

        // Models are restored by id; one that this machine does not register is reported, not guessed.
        if (!SlotA.Restore(session.SlotA))
        {
            problems.Add($"model A '{session.SlotA?.DisplayName}' is not registered");
        }

        if (!SlotB.Restore(session.SlotB))
        {
            problems.Add($"model B '{session.SlotB?.DisplayName}' is not registered");
        }

        AbMode = session.AbMode;
        if (session.PlaybackDevice is not null)
        {
            var device = PlaybackDevices.FirstOrDefault(choice => choice.Name == session.PlaybackDevice);
            if (device is null)
            {
                problems.Add($"playback device '{session.PlaybackDevice}' was not found (using the current device)");
            }
            else
            {
                SelectedDevice = device;
            }
        }

        // A flag whose stored sentence no longer equals the re-split sentence is untrusted: it stays
        // in the list (with its stored text, and in the saved session) so nothing is lost silently,
        // but it cannot be jumped to or exported until the user deletes it.
        Flags.Clear();
        var mismatched = session.FindMismatchedFlags(sentenceTexts).ToHashSet();
        foreach (var flag in session.Flags)
        {
            Flags.Add(new FlagItemViewModel(flag, mismatched.Contains(flag)));
        }

        foreach (var flag in mismatched)
        {
            problems.Add($"flag #{flag.Id} no longer matches sentence {flag.SentenceIndex + 1} of the text (marked stale; it is not exported)");
        }

        MarkFlaggedSentences();
        SessionPath = path;
        SourceFolder = Path.GetDirectoryName(Path.GetFullPath(path));
        // A session whose text yields no sentences has no current sentence (-1), not index 0.
        SetCurrent(sentenceTexts.Count == 0 ? -1 : Math.Clamp(session.CurrentSentence, 0, sentenceTexts.Count - 1));
        CurrentSentenceText = CurrentIndex >= 0 ? sentenceTexts[CurrentIndex] : string.Empty;
        RefreshDiagnostics(CurrentIndex, ActiveSlotName, null);

        SetMessage(
            problems.Count == 0
                ? $"Session loaded: {sentenceTexts.Count} sentences, {session.Flags.Count} flag(s)."
                : $"Session loaded with problems: {string.Join("; ", problems)}.",
            problems.Count > 0);
    }
}
