using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;
using DemaConsulting.Speech.Text.En.Trainer.TrainingDataSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

/// <summary>
///     One weight of the shared concept prior: how much a concept adds to every reading of a role.
/// </summary>
/// <param name="Role">The role: the text after the first dot of a reading id, such as <c>noun</c>.</param>
/// <param name="Concept">The name of the concept (a row of the concept catalog).</param>
/// <param name="Weight">The stored integer weight, on the scale of the model's weights; never zero and never -32768.</param>
internal readonly record struct PriorWeight(string Role, string Concept, short Weight);

/// <summary>
///     The frozen, shared layer of the model: the weight each shared-scope concept adds to the readings of each role that
///     several lemmas have, fitted once from all headwords and then held fixed while every headword is fitted.
/// </summary>
/// <remarks>
///     <para>
///     <b>Why it is frozen.</b> Every headword's fit takes this layer's score as a fixed offset. If it were refitted with the
///     rows, an edit to one word would move the prior and so every word's weights; because it is an input file, a headword's
///     weights depend on that headword's rows and on this file and on nothing else. Only the <c>train-prior</c> step writes it,
///     deliberately, and the trained model records its hash.
///     </para>
///     <para>
///     <b>File.</b> UTF-8 without a byte order mark, LF line ends, a final LF. Fifteen lines of metadata, each as
///     <c>name TAB value</c>, in this order: <c># concept-prior</c> (the format version, 2), <c># scale</c>, <c># temperature</c>,
///     <c># concepts-sha256</c>, then the provenance (<see cref="PriorProvenance"/>): <c># concepts-version</c>,
///     <c># tagger-version</c>, <c># feature-set-version</c>, <c># trainer-version</c>, <c># lambda-prior</c>,
///     <c># prune-threshold</c>, <c># natural-weight</c>, <c># data-sha256</c>, <c># lemma-cv-correct</c>, <c># lemma-cv-rows</c> and
///     <c># lemma-cv-bp</c>; the header <c>role TAB concept TAB weight</c>; then one line per weight, ordered by role and then
///     concept name (ordinal), without repeats. Concepts are named, never numbered, so reordering the catalog changes nothing; the
///     hash of the catalog's tables is recorded and must match, so a prior is never applied to a catalog it was not fitted with.
///     The weights are the stored integers: the file is the exact artifact the model image takes, with no rounding in between.
///     </para>
///     <para>
///     <b>Provenance.</b> The file carries what it was fitted with and from (the recipe, the data hash, the held-out-lemma
///     cross-validation of those rows), written by <c>train-prior</c> together with the weights and read strictly: an unknown,
///     repeated, missing or reordered metadata line, or a value that is not in its canonical text, is refused. Version 1 files (no
///     provenance) are refused and must be fitted again. A prior that has no provenance exists only in memory (for the fit that
///     produces it); it cannot be saved, and its bytes are not a valid file.
///     </para>
///     <para>
///     Immutable and thread-safe.
///     </para>
/// </remarks>
internal sealed class ConceptPrior
{
    /// <summary>The version of the file layout.</summary>
    public const int FileVersion = 2;

    /// <summary>The number of metadata lines before the table header.</summary>
    public const int MetadataLineCount = 15;

    /// <summary>The metadata marker that starts the first line.</summary>
    private const string VersionLine = "# concept-prior";

    /// <summary>The name of the scale metadata line.</summary>
    private const string ScaleLine = "# scale";

    /// <summary>The name of the temperature metadata line.</summary>
    private const string TemperatureLine = "# temperature";

    /// <summary>The name of the catalog hash metadata line.</summary>
    private const string CatalogLine = "# concepts-sha256";

    /// <summary>The header of the weight table.</summary>
    private const string Header = "role\tconcept\tweight";

    /// <summary>The names of the provenance metadata lines, in file order.</summary>
    private static readonly string[] ProvenanceLines =
    [
        "# concepts-version",
        "# tagger-version",
        "# feature-set-version",
        "# trainer-version",
        "# lambda-prior",
        "# prune-threshold",
        "# natural-weight",
        "# data-sha256",
        "# lemma-cv-correct",
        "# lemma-cv-rows",
        "# lemma-cv-bp",
    ];

    /// <summary>The strict UTF-8 decoder; invalid bytes throw and a byte order mark is kept so the parser rejects it.</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>The catalog the weights name concepts of.</summary>
    private readonly ConceptCatalog _catalog;

    /// <summary>The weights in file order.</summary>
    private readonly PriorWeight[] _weights;

    /// <summary>True for a prior with a usable scale and temperature; false only for the in-memory prior of <see cref="None"/>.</summary>
    private readonly bool _stored;

    /// <summary>The weight of each concept index, by role.</summary>
    private readonly Dictionary<string, short[]> _byRole = new(StringComparer.Ordinal);

    /// <summary>The bytes of the file this prior was read from, or null for a prior that was built in memory.</summary>
    private byte[]? _fileBytes;

    /// <summary>
    ///     Initializes a prior.
    /// </summary>
    /// <param name="catalog">The concept catalog the weights refer to. Must not be null.</param>
    /// <param name="scale">The fixed-point scale the weights are stored on; at least 1, also for a prior without weights.</param>
    /// <param name="temperature">The calibration temperature the weights are stored with; finite and greater than zero, also for a prior without weights.</param>
    /// <param name="weights">The weights, in any order. Must not be null.</param>
    /// <param name="provenance">What the prior was fitted with and from, or null for a prior that exists only in memory (it cannot be saved).</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="provenance"/> is null.</exception>
    /// <exception cref="InvalidDataException">
    ///     A weight names a concept the catalog does not have or a concept of word scope (a word-scope concept has no shared
    ///     weight), has an empty or ill-formed role, is zero or -32768, or repeats a (role, concept) pair; or the scale or
    ///     temperature is unusable; or the provenance is not valid (<see cref="PriorProvenance.Validate"/>).
    /// </exception>
    public ConceptPrior(ConceptCatalog catalog, int scale, float temperature, IEnumerable<PriorWeight> weights, PriorProvenance? provenance = null)
        : this(catalog, scale, temperature, weights, stored: true, provenance)
    {
    }

    /// <summary>
    ///     Initializes a prior, either one that is stored with a scale and a temperature or the never-fitted one of <see cref="None"/>.
    /// </summary>
    /// <param name="catalog">The concept catalog the weights refer to. Must not be null.</param>
    /// <param name="scale">The fixed-point scale the weights are stored on.</param>
    /// <param name="temperature">The calibration temperature the weights are stored with.</param>
    /// <param name="weights">The weights, in any order. Must not be null.</param>
    /// <param name="stored">
    ///     True when the scale and the temperature must be usable, with or without a weight (a prior that is read from or
    ///     written to a file is always stored with the settings it was made for); false only for the in-memory prior of
    ///     <see cref="None"/>, which has no weight and never reaches a file.
    /// </param>
    /// <param name="provenance">What the prior was fitted with and from, or null; only a stored prior can have it.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidDataException">See the public constructor.</exception>
    private ConceptPrior(ConceptCatalog catalog, int scale, float temperature, IEnumerable<PriorWeight> weights, bool stored, PriorProvenance? provenance = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(weights);
        _catalog = catalog;
        _stored = stored;
        Scale = scale;
        Temperature = temperature;
        Provenance = provenance;
        _weights = [.. weights.Order(WeightComparer.Instance)];

        // Validate the settings the prior is stored with (a prior without weights too: an empty file is still a statement about
        // the settings of the recipe, and a zero scale or a not-a-number temperature must never pass as one), then each weight
        // against the catalog.
        if (stored && (scale < 1 || !float.IsFinite(temperature) || temperature <= 0))
        {
            throw new InvalidDataException("the concept prior needs a scale of at least 1 and a finite temperature greater than zero");
        }

        if (!stored && (_weights.Length > 0 || scale != 0 || temperature != 0f || provenance is not null))
        {
            throw new InvalidDataException("a concept prior that is not stored has no weight, no scale or temperature and no provenance");
        }

        provenance?.Validate();

        var indexOf = IndexOfConcepts(catalog);
        PriorWeight? previous = null;
        foreach (var weight in _weights)
        {
            // The role must satisfy the reading-id grammar the model writer and the runtime loader enforce (a role is the text
            // after the first dot of a reading id), so a malformed role is refused here, not later while the model is written.
            if (string.IsNullOrEmpty(weight.Role) || !ReadingIdSyntax.IsValid("a." + weight.Role))
            {
                throw new InvalidDataException("a concept prior weight has an empty or ill-formed role (a role is lower-case letters, digits and hyphens in one or two dot-separated segments)");
            }

            if (!indexOf.TryGetValue(weight.Concept, out var concept))
            {
                throw new InvalidDataException($"the concept prior names '{weight.Concept}', which is not a concept of the catalog");
            }

            if (catalog.Concepts[concept].IsWordScope)
            {
                throw new InvalidDataException($"the concept prior names '{weight.Concept}', a word-scope concept, which has no shared weight");
            }

            if (weight.Weight == 0 || weight.Weight == short.MinValue)
            {
                throw new InvalidDataException($"the concept prior weight of '{weight.Role}' and '{weight.Concept}' is zero or -32768");
            }

            if (previous is { } last && last.Role == weight.Role && last.Concept == weight.Concept)
            {
                throw new InvalidDataException($"the concept prior has two weights for '{weight.Role}' and '{weight.Concept}'");
            }

            previous = weight;
            if (!_byRole.TryGetValue(weight.Role, out var byConcept))
            {
                byConcept = new short[catalog.Count];
                _byRole.Add(weight.Role, byConcept);
            }

            byConcept[concept] = weight.Weight;
        }
    }

    /// <summary>Gets the fixed-point scale the weights are stored on (0 only for the in-memory <see cref="None"/> prior).</summary>
    public int Scale { get; }

    /// <summary>Gets the calibration temperature the weights are stored with (0 only for the in-memory <see cref="None"/> prior).</summary>
    public float Temperature { get; }

    /// <summary>Gets the weights ordered by role and then concept name (ordinal).</summary>
    public IReadOnlyList<PriorWeight> Weights => _weights;

    /// <summary>Gets the number of weights.</summary>
    public int Count => _weights.Length;

    /// <summary>Gets what the prior was fitted with and from, or null for a prior that exists only in memory and cannot be saved.</summary>
    public PriorProvenance? Provenance { get; }

    /// <summary>Gets the SHA-256 of the file bytes as lower-case hex; the identity the trained model records.</summary>
    /// <remarks>
    ///     For a prior read from a file it is the hash of the bytes as they were loaded (<see cref="Parse"/> accepts only bytes that
    ///     are the canonical rendering, so these are also the bytes of <see cref="Serialize"/>). For a prior without a file it is the hash
    ///     of <see cref="Serialize"/>, which for one without provenance can never equal the hash of a file.
    /// </remarks>
    public string Sha256 => Convert.ToHexString(SHA256.HashData(_fileBytes ?? Serialize())).ToLowerInvariant();

    /// <summary>
    ///     Creates the in-memory prior with no weight and no recipe: every headword is then fitted without any shared layer.
    /// </summary>
    /// <remarks>
    ///     This prior is for code that fits with the layer switched off and never stores it: it has no scale or temperature,
    ///     so it accepts any settings, and its bytes are not a valid prior file (<see cref="Parse"/> refuses them). The prior
    ///     that a <c>concept-prior.tsv</c> holds for the switched-off layer is made by
    ///     <see cref="ConceptPriorTrainer.Empty"/>, stored with the settings of the recipe.
    /// </remarks>
    /// <param name="catalog">The concept catalog. Must not be null.</param>
    /// <returns>The empty prior.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="catalog"/> is null.</exception>
    public static ConceptPrior None(ConceptCatalog catalog) => new(catalog, 0, 0f, [], stored: false);

    /// <summary>
    ///     Gives the prior the provenance it is saved with.
    /// </summary>
    /// <param name="provenance">What the prior was fitted with and from. Must not be null and valid.</param>
    /// <returns>A prior with the same weights, scale and temperature and this provenance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="provenance"/> is null.</exception>
    /// <exception cref="InvalidDataException">The provenance is not valid, or this is the never-fitted <see cref="None"/> prior.</exception>
    public ConceptPrior WithProvenance(PriorProvenance provenance)
    {
        ArgumentNullException.ThrowIfNull(provenance);
        return new ConceptPrior(_catalog, Scale, Temperature, _weights, _stored, provenance);
    }

    /// <summary>
    ///     Describes the prior for the training record: its hash, its size, its settings and its provenance, copied from the file.
    /// </summary>
    /// <returns>The record block.</returns>
    /// <exception cref="InvalidOperationException">The prior has no provenance (it never came from a file or from <c>train-prior</c>).</exception>
    public PriorRecord ToRecord() =>
        Provenance is { } provenance
            ? new PriorRecord(Sha256, Count, Scale, Temperature, provenance)
            : throw new InvalidOperationException("a concept prior without provenance cannot be described for the training record");

    /// <summary>
    ///     Adds up the weights of a role for the concepts that hold.
    /// </summary>
    /// <param name="role">The role of a reading.</param>
    /// <param name="active">The active concepts, one bit per catalog concept.</param>
    /// <returns>The sum of the stored weights, in the integer units the classifier adds; 0 when the role has no weight.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="role"/> is null.</exception>
    public int Sum(string role, UInt128 active)
    {
        ArgumentNullException.ThrowIfNull(role);
        if (!_byRole.TryGetValue(role, out var byConcept))
        {
            return 0;
        }

        var sum = 0;
        var low = (ulong)active;
        var high = (ulong)(active >> 64);
        while (low != 0)
        {
            sum += byConcept[BitOperations.TrailingZeroCount(low)];
            low &= low - 1;
        }

        while (high != 0)
        {
            sum += byConcept[64 + BitOperations.TrailingZeroCount(high)];
            high &= high - 1;
        }

        return sum;
    }

    /// <summary>
    ///     Checks that the weights were stored with the scale and temperature a fit uses.
    /// </summary>
    /// <param name="settings">The fit settings. Must not be null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is null.</exception>
    /// <exception cref="InvalidDataException">
    ///     The prior is stored with another scale or temperature, with or without weights (only the in-memory
    ///     <see cref="None"/> prior has nothing to check).
    /// </exception>
    public void RequireStoredWith(FitSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (_stored && (Scale != settings.Scale || BitConverter.SingleToInt32Bits(Temperature) != BitConverter.SingleToInt32Bits(settings.Temperature)))
        {
            throw new InvalidDataException(
                $"the concept prior was stored with scale {Scale} and temperature {Temperature.ToString("R", CultureInfo.InvariantCulture)}, "
                + $"not the scale {settings.Scale} and temperature {settings.Temperature.ToString("R", CultureInfo.InvariantCulture)} of the settings; run train-prior again");
        }
    }

    /// <summary>
    ///     Gets the weights as the input of the model writer.
    /// </summary>
    /// <returns>One input per weight, keyed by the concept's feature key, in file order.</returns>
    public IReadOnlyList<ModelPriorInput> ToModelInput()
    {
        var indexOf = IndexOfConcepts(_catalog);
        return [.. _weights.Select(weight => new ModelPriorInput(weight.Role, _catalog.FeatureKey(indexOf[weight.Concept]), weight.Weight))];
    }

    /// <summary>
    ///     Renders the file bytes: the one canonical text of this prior.
    /// </summary>
    /// <returns>
    ///     The UTF-8 bytes, LF line ends, ending with a line feed. A prior without provenance renders without its provenance lines:
    ///     that text identifies the in-memory prior (<see cref="Sha256"/>) but is not a file (<see cref="Save"/> refuses it and
    ///     <see cref="Parse"/> rejects it).
    /// </returns>
    public byte[] Serialize()
    {
        var c = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        text.Append(VersionLine).Append('\t').Append(FileVersion.ToString(c)).Append('\n');
        text.Append(ScaleLine).Append('\t').Append(Scale.ToString(c)).Append('\n');
        text.Append(TemperatureLine).Append('\t').Append(Temperature.ToString("R", c)).Append('\n');
        text.Append(CatalogLine).Append('\t').Append(_catalog.Sha256Hex).Append('\n');
        if (Provenance is { } p)
        {
            string[] values =
            [
                p.ConceptsVersion.ToString(c),
                p.TaggerVersion,
                p.FeatureSetVersion.ToString(c),
                p.TrainerVersion.ToString(c),
                p.Lambda.ToString("R", c),
                p.PruneThreshold.ToString(c),
                p.NaturalWeight.ToString(c),
                p.DataSha256,
                p.LemmaCvCorrect.ToString(c),
                p.LemmaCvRows.ToString(c),
                p.LemmaCvBasisPoints.ToString(c),
            ];
            for (var i = 0; i < ProvenanceLines.Length; i++)
            {
                text.Append(ProvenanceLines[i]).Append('\t').Append(values[i]).Append('\n');
            }
        }

        text.Append(Header).Append('\n');
        foreach (var weight in _weights)
        {
            text.Append(weight.Role).Append('\t').Append(weight.Concept).Append('\t').Append(weight.Weight.ToString(c)).Append('\n');
        }

        return new UTF8Encoding(false).GetBytes(text.ToString());
    }

    /// <summary>
    ///     Reads a prior from its file bytes, strictly.
    /// </summary>
    /// <param name="bytes">The file bytes. Must not be null.</param>
    /// <param name="catalog">The concept catalog the prior must have been fitted with. Must not be null.</param>
    /// <returns>The prior, with its provenance.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidDataException">
    ///     The file is not valid UTF-8, has a byte order mark or a carriage return, lacks a final line feed, is of another file
    ///     version (a version 1 file has no provenance and must be fitted again), lacks one of the fifteen metadata lines or has
    ///     one that is unknown, repeated, reordered or not <c>name TAB value</c>, has a value that is not in its canonical text,
    ///     has a scale below 1 or a temperature that is not finite and greater than zero (also without a weight), has a provenance
    ///     that is not valid (<see cref="PriorProvenance.Validate"/>), names another catalog (by hash), has a weight line that is
    ///     not three cells with an integer weight, is not ordered or repeats a pair, or a weight is rejected by
    ///     <see cref="ConceptPrior(ConceptCatalog, int, float, IEnumerable{PriorWeight}, PriorProvenance)"/>, or whose text is not exactly
    ///     the canonical rendering (<see cref="Serialize"/>) of the values it holds (a number in another spelling of the same value, such
    ///     as a scale of <c>064</c>, other white space or another ordering).
    ///     The message names the line and a fixed reason.
    /// </exception>
    public static ConceptPrior Parse(byte[] bytes, ConceptCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(catalog);
        string text;
        try
        {
            text = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException("the concept prior is not valid UTF-8");
        }

        if (text.Contains('\r') || text.Length == 0 || text[^1] != '\n' || text[0] == '\uFEFF')
        {
            throw new InvalidDataException("the concept prior must use LF line ends, end with a line feed and have no byte order mark");
        }

        // The format version first, so a file of the old format is told apart from a damaged one.
        var lines = text[..^1].Split('\n');
        var version = Metadata(lines[0], VersionLine, 1);
        if (version != FileVersion.ToString(CultureInfo.InvariantCulture))
        {
            throw new InvalidDataException($"the concept prior has file version '{version}', not {FileVersion} (a prior without provenance must be fitted again with train-prior)");
        }

        if (lines.Length < MetadataLineCount + 1)
        {
            throw new InvalidDataException($"the concept prior has fewer than the {MetadataLineCount + 1} header lines");
        }

        // The fifteen metadata lines, each in its place, and the table header.
        var scaleText = Metadata(lines[1], ScaleLine, 2);
        var temperatureText = Metadata(lines[2], TemperatureLine, 3);
        var catalogText = Metadata(lines[3], CatalogLine, 4);
        var provenanceText = new string[ProvenanceLines.Length];
        for (var i = 0; i < ProvenanceLines.Length; i++)
        {
            provenanceText[i] = Metadata(lines[4 + i], ProvenanceLines[i], 5 + i);
        }

        if (lines[MetadataLineCount] != Header)
        {
            throw new InvalidDataException($"line {MetadataLineCount + 1} of the concept prior is not the table header");
        }

        if (!TsvTable.TryParseCanonicalInt32(scaleText, allowNegative: false, out var scale)
            || !float.TryParse(temperatureText, NumberStyles.Float, CultureInfo.InvariantCulture, out var temperature)
            || temperature.ToString("R", CultureInfo.InvariantCulture) != temperatureText)
        {
            throw new InvalidDataException("the scale or the temperature of the concept prior is not in the canonical form");
        }

        if (catalogText != catalog.Sha256Hex)
        {
            throw new InvalidDataException("the concept prior was fitted with a different concept catalog than the embedded one; run train-prior again");
        }

        var provenance = ParseProvenance(provenanceText);

        // The weights, which must already be in the canonical order.
        var first = MetadataLineCount + 1;
        var weights = new List<PriorWeight>(lines.Length - first);
        for (var i = first; i < lines.Length; i++)
        {
            var cells = lines[i].Split('\t');
            if (cells.Length != 3
                || !short.TryParse(cells[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var weight)
                || weight.ToString(CultureInfo.InvariantCulture) != cells[2])
            {
                throw new InvalidDataException($"line {i + 1} of the concept prior is not a role, a concept and an integer weight");
            }

            var entry = new PriorWeight(cells[0], cells[1], weight);
            if (weights.Count > 0 && WeightComparer.Instance.Compare(weights[^1], entry) >= 0)
            {
                throw new InvalidDataException($"line {i + 1} of the concept prior is not in the canonical order");
            }

            weights.Add(entry);
        }

        return new ConceptPrior(catalog, scale, temperature, weights, provenance).RequireCanonical(bytes);
    }

    /// <summary>
    ///     Requires that the bytes a prior was read from are exactly its one canonical rendering, and keeps them as the identity of the
    ///     artifact.
    /// </summary>
    /// <param name="bytes">The file bytes the prior was read from.</param>
    /// <returns>This prior, whose <see cref="Sha256"/> is now the hash of <paramref name="bytes"/>.</returns>
    /// <exception cref="InvalidDataException">The bytes differ from <see cref="Serialize"/>; the message names the first differing line.</exception>
    private ConceptPrior RequireCanonical(byte[] bytes)
    {
        var canonical = Serialize();
        if (!canonical.AsSpan().SequenceEqual(bytes))
        {
            var actualLines = StrictUtf8.GetString(bytes).Split('\n');
            var canonicalLines = StrictUtf8.GetString(canonical).Split('\n');
            var line = 0;
            while (line < actualLines.Length && line < canonicalLines.Length && string.Equals(actualLines[line], canonicalLines[line], StringComparison.Ordinal))
            {
                line++;
            }

            throw new InvalidDataException(
                $"the concept prior is not in its canonical text form (it differs from the rendering of its own values at line {line + 1}: "
                + "a number with a leading zero, a sign, an exponent or a fraction, other white space, line ends or ordering); "
                + "only train-prior writes the prior, so fit it again instead of editing it");
        }

        // The identity of the artifact is the bytes that were read (the same as the rendering, which was just compared).
        _fileBytes = (byte[])bytes.Clone();
        return this;
    }

    /// <summary>
    ///     Reads a prior from a file.
    /// </summary>
    /// <param name="path">The file path. Must not be null.</param>
    /// <param name="catalog">The concept catalog the prior must have been fitted with. Must not be null.</param>
    /// <returns>The prior.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidDataException">The file is missing or rejected by <see cref="Parse"/>.</exception>
    public static ConceptPrior Load(string path, ConceptCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(catalog);
        if (!File.Exists(path))
        {
            throw new InvalidDataException("the concept prior file is missing");
        }

        return Parse(File.ReadAllBytes(path), catalog);
    }

    /// <summary>
    ///     Writes the prior to a file, replacing it.
    /// </summary>
    /// <param name="path">The file path. Must not be null; its folder must exist.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The prior has no provenance, so its bytes are not a valid prior file.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public void Save(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (Provenance is null)
        {
            throw new InvalidOperationException("a concept prior without provenance is not a valid file; give it its provenance (WithProvenance) before it is saved");
        }

        File.WriteAllBytes(path, Serialize());
    }

    /// <summary>
    ///     Reads the provenance values of a file, each in its canonical text.
    /// </summary>
    /// <param name="values">The texts of the provenance lines, in file order.</param>
    /// <returns>The provenance, validated.</returns>
    /// <exception cref="InvalidDataException">A value is not in its canonical text or the provenance is not valid.</exception>
    private static PriorProvenance ParseProvenance(string[] values)
    {
        var c = CultureInfo.InvariantCulture;
        string Fail(int index) => $"line {5 + index} of the concept prior has a {ProvenanceLines[index][2..]} that is not in the canonical form";

        int Whole(int index)
        {
            return int.TryParse(values[index], NumberStyles.None, c, out var number) && number.ToString(c) == values[index]
                ? number
                : throw new InvalidDataException(Fail(index));
        }

        var trainer = uint.TryParse(values[3], NumberStyles.None, c, out var trainerVersion) && trainerVersion.ToString(c) == values[3]
            ? trainerVersion
            : throw new InvalidDataException(Fail(3));
        var lambda = double.TryParse(values[4], NumberStyles.Float, c, out var strength) && strength.ToString("R", c) == values[4]
            ? strength
            : throw new InvalidDataException(Fail(4));
        var provenance = new PriorProvenance(Whole(0), values[1], Whole(2), trainer, lambda, Whole(5), Whole(6), values[7], Whole(8), Whole(9), Whole(10));
        provenance.Validate();
        return provenance;
    }

    /// <summary>
    ///     Maps the concept names of a catalog to their indexes.
    /// </summary>
    /// <param name="catalog">The catalog.</param>
    /// <returns>The index of each name (names are unique in a valid catalog).</returns>
    private static Dictionary<string, int> IndexOfConcepts(ConceptCatalog catalog)
    {
        var map = new Dictionary<string, int>(catalog.Count, StringComparer.Ordinal);
        for (var i = 0; i < catalog.Count; i++)
        {
            map[catalog.Concepts[i].Name] = i;
        }

        return map;
    }

    /// <summary>
    ///     Reads the value of one metadata line.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="name">The name it must start with.</param>
    /// <param name="number">The 1-based line number for the message.</param>
    /// <returns>The text after the tab.</returns>
    /// <exception cref="InvalidDataException">The line is not <c>name TAB value</c>.</exception>
    private static string Metadata(string line, string name, int number)
    {
        var prefix = name + "\t";
        if (!line.StartsWith(prefix, StringComparison.Ordinal) || line.Length == prefix.Length || line.IndexOf('\t', prefix.Length) >= 0)
        {
            throw new InvalidDataException($"line {number} of the concept prior is not '{name}' and a value");
        }

        return line[prefix.Length..];
    }

    /// <summary>The canonical order of the weights: role, then concept name, both ordinal.</summary>
    private sealed class WeightComparer : IComparer<PriorWeight>
    {
        /// <summary>Gets the one instance.</summary>
        public static WeightComparer Instance { get; } = new();

        /// <inheritdoc/>
        public int Compare(PriorWeight x, PriorWeight y)
        {
            var byRole = string.CompareOrdinal(x.Role, y.Role);
            return byRole != 0 ? byRole : string.CompareOrdinal(x.Concept, y.Concept);
        }
    }
}
