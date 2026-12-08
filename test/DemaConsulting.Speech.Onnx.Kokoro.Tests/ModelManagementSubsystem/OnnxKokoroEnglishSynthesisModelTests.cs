using System.IO.Compression;
using System.Text.Json;
using DemaConsulting.Speech.AudioSubsystem;
using DemaConsulting.Speech.ModelManagementSubsystem;
using DemaConsulting.Speech.Onnx.Kokoro.ModelManagementSubsystem;
using DemaConsulting.Speech.Onnx.Kokoro.SynthesisSubsystem;
using DemaConsulting.Speech.Onnx.OnnxRuntimeSubsystem;
using DemaConsulting.Speech.SynthesisSubsystem;
using DemaConsulting.Speech.Text.En.AnalysisSubsystem;
using Microsoft.ML.OnnxRuntime;

namespace DemaConsulting.Speech.Onnx.Kokoro.Tests.ModelManagementSubsystem;

/// <summary>
///     Unit tests for <see cref="OnnxKokoroEnglishSynthesisModel"/>, proving its declared catalog
///     metadata, its <c>models</c>-release bundle and the bundle's 30 pinned vendor files, speaker-id
///     resolution, and
///     <see cref="OnnxKokoroEnglishSynthesisModel.CreateBackend"/> wiring - the latter against a
///     tiny, hand-built ONNX test fixture and synthetic voice style-vector files, never the real
///     ~88 MiB production model/voices download.
/// </summary>
public sealed class OnnxKokoroEnglishSynthesisModelTests : IDisposable
{
    /// <summary>
    ///     This package's own declared voice subset, in bundle-contents
    ///     /speaker-id order, reproduced here (not reflected out of the production class) so a
    ///     test failure clearly shows which declared order assumption broke.
    /// </summary>
    private static readonly string[] ExpectedVoiceOrder =
    [
        "af_heart", "af_alloy", "af_aoede", "af_bella", "af_jessica", "af_kore", "af_nicole",
        "af_nova", "af_river", "af_sarah", "af_sky", "af",
        "am_adam", "am_echo", "am_eric", "am_fenrir", "am_liam", "am_michael", "am_onyx",
        "am_puck", "am_santa",
        "bf_alice", "bf_emma", "bf_isabella", "bf_lily",
        "bm_daniel", "bm_fable", "bm_george", "bm_lewis",
    ];

    /// <summary>A scratch root directory unique to this test instance, cleaned up on dispose.</summary>
    private readonly string _testRoot;

    /// <summary>Initializes a fresh, unique scratch directory for each test.</summary>
    public OnnxKokoroEnglishSynthesisModelTests()
    {
        _testRoot = Path.Join(Path.GetTempPath(), "DemaConsulting.Speech.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testRoot);
    }

    /// <summary>Deletes the scratch directory tree created for this test instance.</summary>
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testRoot))
            {
                Directory.Delete(_testRoot, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup only; a leftover temp directory does not fail the test.
        }
    }

    /// <summary>
    ///     Proves this model declares its expected, stable catalog identity: id, display name,
    ///     synthesis role, and no audio-tag support.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_Identity_DeclaresExpectedValues()
    {
        // Arrange
        var model = new OnnxKokoroEnglishSynthesisModel();

        // Act & Assert
        Assert.Equal("kokoro-onnx-v1_0-en", model.Id);
        Assert.Equal(OnnxKokoroEnglishSynthesisModel.ModelId, model.Id);
        Assert.Equal("Kokoro v1.0 English (int8, 29 voices)", model.DisplayName);
        Assert.Equal(SpeechModelRole.Synthesis, model.Role);
        Assert.Equal(SpeechModelAudioTagSupport.None, model.AudioTagSupport);
    }

    /// <summary>
    ///     Proves this model declares its Apache-2.0 license name and canonical license URL.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_License_DeclaresApache2()
    {
        // Arrange
        var model = new OnnxKokoroEnglishSynthesisModel();

        // Act & Assert
        Assert.Equal("Apache-2.0", model.LicenseName);
        Assert.Equal(new Uri("https://www.apache.org/licenses/LICENSE-2.0"), model.LicenseUrl);
    }

    /// <summary>
    ///     Proves this model declares its one voice-selection <see cref="ChoiceParameter"/> with
    ///     all 29 declared English voices, in declaration order, and the expected default.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_VoiceParameter_Declares29VoicesWithDefault()
    {
        // Arrange
        var model = new OnnxKokoroEnglishSynthesisModel();

        // Act
        var parameter = Assert.Single(model.Parameters);
        var choice = Assert.IsType<ChoiceParameter>(parameter);
        Assert.Equal(OnnxKokoroEnglishSynthesisModel.VoiceParameterId, choice.Id);
        Assert.Equal(29, choice.Options.Count);
        Assert.Equal("af_heart", choice.Default);
        Assert.Equal(ExpectedVoiceOrder, choice.Options.Select(option => option.Value));
    }

    /// <summary>
    ///     Proves that this model's bundle holds exactly 30 vendor files (one ONNX model graph plus
    ///     29 voice style-vector files) at the paths
    ///     <see cref="OnnxKokoroEnglishSynthesisModel.CreateBackend"/> resolves.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_BundleContents_DeclaresModelGraphAndEveryVoiceFile()
    {
        // Arrange
        var bundle = Assert.Single(OnnxKokoroEnglishSynthesisModel.Bundles);

        // Act
        var files = bundle.Contents.Files;

        // Assert
        Assert.Equal(30, files.Count);
        Assert.Contains(files, file => file.RelativeInstallPath == "onnx/model_quantized.onnx");
        foreach (var voice in ExpectedVoiceOrder)
        {
            Assert.Contains(files, file => file.RelativeInstallPath == $"voices/{voice}.bin");
        }
    }

    /// <summary>
    ///     Proves that every vendor file of the bundle records its original HTTPS source on the
    ///     <c>onnx-community/Kokoro-82M-v1.0-ONNX</c> repository, carries a well-formed
    ///     64-character hexadecimal SHA-256 pin, and has a unique relative install path.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_BundleContents_PinsEveryVendorFile()
    {
        // Arrange
        var bundle = Assert.Single(OnnxKokoroEnglishSynthesisModel.Bundles);

        // Act
        var files = bundle.Contents.Files;

        // Assert
        foreach (var file in files)
        {
            Assert.Equal("https", file.Uri.Scheme);
            Assert.StartsWith(
                "https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/",
                file.Uri.AbsoluteUri,
                StringComparison.Ordinal);
            Assert.Equal(64, file.Sha256Checksum.Length);
            Assert.True(file.Sha256Checksum.All(char.IsAsciiHexDigit));
        }

        Assert.Equal(files.Count, files.Select(file => file.RelativeInstallPath).Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    ///     Proves that the model downloads exactly one zip, the pinned
    ///     <c>kokoro-en-v1.0-int8-b2.zip</c> asset on the project's <c>models</c> release.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_DownloadDescriptor_IsModelsReleaseBundle()
    {
        // Arrange
        var model = new OnnxKokoroEnglishSynthesisModel();

        // Act
        var file = Assert.Single(model.DownloadDescriptor.Files);

        // Assert
        var bundle = Assert.Single(OnnxKokoroEnglishSynthesisModel.Bundles);
        Assert.Equal("kokoro-en-v1.0-int8-b2", bundle.Name);
        Assert.Equal(OnnxKokoroEnglishSynthesisModel.BundleName, bundle.Name);
        Assert.Equal(
            new Uri("https://github.com/demaconsulting/Speech/releases/download/models/kokoro-en-v1.0-int8-b2.zip"),
            file.Uri);
        Assert.Equal("ee3c2fbf27414fd22879cea596751197b2ad021930d7972dce9aad824e2cf361", file.Sha256Checksum);
        Assert.Equal("kokoro-en-v1.0-int8-b2.zip", file.RelativeInstallPath);
    }

    /// <summary>
    ///     Proves that the shipped model graph is a derived file with its own pin, that the upstream graph it is derived
    ///     from is declared as provenance with the original pin, and that both share the original URL and install path
    ///     (so a re-install replaces the file in place); no network is involved.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_BundleContents_ModelGraphIsDerivedFromPinnedUpstreamGraph()
    {
        // Arrange
        var bundle = Assert.Single(OnnxKokoroEnglishSynthesisModel.Bundles);
        var shipped = bundle.Contents.Files.Single(file => file.RelativeInstallPath == "onnx/model_quantized.onnx");
        var upstream = OnnxKokoroEnglishSynthesisModel.UpstreamModelFile;

        // Assert: the upstream graph is the original onnx-community file (92,361,116 bytes)
        Assert.Equal("fbae9257e1e05ffc727e951ef9b9c98418e6d79f1c9b6b13bd59f5c9028a1478", upstream.Sha256Checksum);
        Assert.Equal(
            new Uri("https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/onnx/model_quantized.onnx"),
            upstream.Uri);

        // Assert: the shipped graph differs from it by pin only
        Assert.Equal("b78235830c1c4b0b3e61ff4f6610f81012bbd39e9235d5eb567a40c7ab4c6bdd", shipped.Sha256Checksum);
        Assert.Equal(OnnxKokoroEnglishSynthesisModel.DerivedModelSha256, shipped.Sha256Checksum);
        Assert.NotEqual(upstream.Sha256Checksum, shipped.Sha256Checksum);
        Assert.Equal(upstream.Uri, shipped.Uri);
        Assert.Equal(upstream.RelativeInstallPath, shipped.RelativeInstallPath);
    }

    /// <summary>
    ///     Proves that installing a well-formed bundle whose vendor bytes do not match the compiled
    ///     pins throws <see cref="InvalidDataException"/>, so a tampered bundle is never installed.
    /// </summary>
    [Fact]
    public async Task OnnxKokoroEnglishSynthesisModel_InstallAsync_BundleWithWrongFile_Throws()
    {
        // Arrange: stage the model's bundle with every vendor file replaced by other bytes
        var model = new OnnxKokoroEnglishSynthesisModel();
        var stagingDirectory = Path.Join(_testRoot, "staging");
        StageBundleWithWrongFiles(Assert.Single(OnnxKokoroEnglishSynthesisModel.Bundles), stagingDirectory);

        // Act / Assert: verification rejects the extracted bytes
        await Assert.ThrowsAsync<InvalidDataException>(
            () => model.InstallAsync(stagingDirectory, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Proves that this model exposes its best-effort preferred mono playback format, matching
    ///     <see cref="OnnxKokoroSynthesisEngine.SampleRate"/>.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_PreferredAudioFormat_IsMono24000()
    {
        // Arrange
        ISynthesisModel model = new OnnxKokoroEnglishSynthesisModel();

        // Act
        var preferredFormat = model.PreferredAudioFormat;

        // Assert
        Assert.Equal(new AudioFormat(24000, 1), preferredFormat);
    }

    /// <summary>
    ///     Proves that the model supplies the English text analysis, shared by every instance, and that the
    ///     analysis chooses different readings for the noun and the verb <c>record</c>, so the session can
    ///     hand them to the annotated engine.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_TextAnalyzer_IsSharedAndClassifiesHeteronyms()
    {
        // Arrange
        ISynthesisModel first = new OnnxKokoroEnglishSynthesisModel();
        ISynthesisModel second = new OnnxKokoroEnglishSynthesisModel();

        // Act
        var analyzer = first.TextAnalyzer;
        var result = analyzer?.Analyze("They record the song. The record broke.", CancellationToken.None);

        // Assert
        Assert.NotNull(analyzer);
        Assert.Same(analyzer, second.TextAnalyzer);
        Assert.NotNull(result);
        var readings = result.Annotations.Where(annotation => annotation.Kind == "en.reading").Select(annotation => annotation.Value).ToList();
        Assert.Equal(2, readings.Count);
        Assert.NotEqual(readings[0], readings[1]);
    }

    /// <summary>
    ///     Proves the model declares a capability profile of its own (not the library's default) that speaks a sentence as one
    ///     segment: the clause pieces the core chunker makes (one per comma, semicolon and colon) are joined with one space, the
    ///     text-analysis annotations move with their clause and still cover the same words, and a sentence end stays a boundary;
    ///     the library's default profile on the same spans gives the clause pieces separately (the flagged sentence
    ///     <c>In 6 years, he had heard it 11 times.</c> would leave a gap of about 0.9 s at its comma).
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_CapabilityProfile_SentenceClauses_AreOneSegmentWithTheirAnnotations()
    {
        // Arrange
        var model = new OnnxKokoroEnglishSynthesisModel();
        var profile = ((ISynthesisModel)model).CapabilityProfile;
        var analyzer = model.TextAnalyzer!;

        // Act: the flagged sentence (two numbers, one comma), then clauses with an abbreviation, then a second sentence
        const string text = "In 6 years, he had heard it 11 times. Wait for 5 minutes, then ask Dr. Smith; he will know.";
        var analysis = analyzer.Analyze(text, CancellationToken.None);
        IReadOnlyList<TaggedTextSpan> spans = [TaggedTextSpan.PlainText(text, analysis.Annotations, analysis.SentenceBreaks)];
        var plan = profile.Render(spans, model);
        var defaultPlan = DefaultModelCapabilityProfile.Instance.Render(spans, model);

        // Assert: the profile is not the default; two sentence segments (the default profile has one per clause), commas kept in place, the same words in the same order
        Assert.NotSame(DefaultModelCapabilityProfile.Instance, profile);
        Assert.Equal(["In 6 years, he had heard it 11 times.", "Wait for 5 minutes, then ask Dr. Smith; he will know."], plan.Segments.Select(s => s.Text));
        Assert.True(defaultPlan.Segments.Count >= 4);
        Assert.Equal(string.Join(' ', defaultPlan.Segments.Select(s => s.Text)), string.Join(' ', plan.Segments.Select(s => s.Text)));

        // Assert: every annotation of the joined segments covers the very text the same annotation covered in its clause piece
        var covered = defaultPlan.Segments.SelectMany(s => s.Annotations.Select(a => (a.Kind, a.Value, Text: s.Text.Substring(a.Start, a.Length))));
        var joinedCovered = plan.Segments.SelectMany(s => s.Annotations.Select(a => (a.Kind, a.Value, Text: s.Text.Substring(a.Start, a.Length))));
        Assert.NotEmpty(covered);
        Assert.Equal(covered, joinedCovered);
        Assert.Contains(plan.Segments[0].Annotations, a => plan.Segments[0].Text.Substring(a.Start, a.Length) == "11");
    }

    /// <summary>
    ///     Proves what keeps two pieces apart: a pause between them, a different set of parameter overrides, silence after the
    ///     first, a first piece that ends a sentence, a joined text beyond the utterance budget, and nothing at all to join; and that
    ///     a piece that ends in a clause mark, a dash or a word (a long clause the core chunker cut) is joined to the next.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_CapabilityProfile_JoinsOnlyWhereNothingSetsTheClausesApart()
    {
        // Arrange
        var slow = new Dictionary<string, object> { ["speed"] = 0.8 };
        var slowToo = new Dictionary<string, object> { ["speed"] = 0.8 };
        var fast = new Dictionary<string, object> { ["speed"] = 1.2 };
        var longClause = new string('a', (KokoroCapabilityProfile.MaxJoinedLength / 2) + 10);

        // Act and assert: joined, with the silences and overrides of the pair
        var joined = Assert.Single(KokoroCapabilityProfile.JoinClauses([
            new SpeechSegment("One,", 7, 0, slow),
            new SpeechSegment("two;", 0, 0, slowToo),
            new SpeechSegment("three:", 0, 0, slow),
            new SpeechSegment("four.", 0, 9, slow),
        ]));
        Assert.Equal("One, two; three: four.", joined.Text);
        Assert.Equal(7, joined.PreSilenceMs);
        Assert.Equal(9, joined.PostSilenceMs);
        Assert.Same(slow, joined.ParameterOverrides);

        // Assert: a piece cut at a dash (a double hyphen, a spaced hyphen or an em dash) or inside a clause is the start of the same utterance
        Assert.Equal("the task before us -- that from these dead we take devotion", Assert.Single(KokoroCapabilityProfile.JoinClauses([
            new SpeechSegment("the task before us --", 0, 0, null),
            new SpeechSegment("that from these dead", 0, 0, null),
            new SpeechSegment("we take devotion", 0, 0, null),
        ])).Text);
        Assert.Equal("the task before us - that from these dead", Assert.Single(KokoroCapabilityProfile.JoinClauses([
            new SpeechSegment("the task before us -", 0, 0, null),
            new SpeechSegment("that from these dead", 0, 0, null),
        ])).Text);
        Assert.Single(KokoroCapabilityProfile.JoinClauses([new SpeechSegment("the task before us \u2014", 0, 0, null), new SpeechSegment("that from these dead", 0, 0, null)]));
        Assert.Equal("the task before us- that from these dead", Assert.Single(KokoroCapabilityProfile.JoinClauses([
            new SpeechSegment("the task before us-", 0, 0, null),
            new SpeechSegment("that from these dead", 0, 0, null),
        ])).Text);
        Assert.Single(KokoroCapabilityProfile.JoinClauses([new SpeechSegment("the task before us\u2013", 0, 0, null), new SpeechSegment("that from these dead", 0, 0, null)]));
        Assert.Single(KokoroCapabilityProfile.JoinClauses([new SpeechSegment("the task before us\u2012", 0, 0, null), new SpeechSegment("that from these dead", 0, 0, null)]));
        Assert.Single(KokoroCapabilityProfile.JoinClauses([new SpeechSegment("the task before us\u2015", 0, 0, null), new SpeechSegment("that from these dead", 0, 0, null)]));

        // Assert: kept apart
        Assert.Equal(2, KokoroCapabilityProfile.JoinClauses([new SpeechSegment("One,", 0, 0, slow), new SpeechSegment("two.", 0, 0, fast)]).Count);
        Assert.Equal(2, KokoroCapabilityProfile.JoinClauses([new SpeechSegment("One,", 0, 0, slow), new SpeechSegment("two.", 0, 0, null)]).Count);
        Assert.Equal(2, KokoroCapabilityProfile.JoinClauses([new SpeechSegment("One,", 0, 300, null), new SpeechSegment("two.", 0, 0, null)]).Count);
        Assert.Equal(2, KokoroCapabilityProfile.JoinClauses([new SpeechSegment("One,", 0, 0, null), new SpeechSegment("two.", 300, 0, null)]).Count);
        Assert.Equal(2, KokoroCapabilityProfile.JoinClauses([new SpeechSegment("One.", 0, 0, null), new SpeechSegment("Two.", 0, 0, null)]).Count);
        Assert.Equal(2, KokoroCapabilityProfile.JoinClauses([new SpeechSegment("Is it?", 0, 0, null), new SpeechSegment("Two", 0, 0, null)]).Count);
        Assert.Equal(2, KokoroCapabilityProfile.JoinClauses([new SpeechSegment("One,", 0, 0, null), new SpeechSegment(string.Empty, 0, 300, null)]).Count);
        Assert.Equal(2, KokoroCapabilityProfile.JoinClauses([new SpeechSegment(longClause + ",", 0, 0, null), new SpeechSegment(longClause + ".", 0, 0, null)]).Count);
        Assert.Empty(KokoroCapabilityProfile.JoinClauses([]));
        Assert.Throws<ArgumentNullException>(() => KokoroCapabilityProfile.JoinClauses(null!));
    }

    /// <summary>
    ///     Proves a pause tag stays a boundary through the whole profile (the silence is its own segment, the clause before and after
    ///     it are not joined across it) and that invalid arguments are rejected.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_CapabilityProfile_PauseTag_StaysABoundary()
    {
        // Arrange
        var model = new OnnxKokoroEnglishSynthesisModel();
        var profile = ((ISynthesisModel)model).CapabilityProfile;
        IReadOnlyList<TaggedTextSpan> spans =
        [
            TaggedTextSpan.PlainText("Wait here, please,"),
            TaggedTextSpan.TagSpan(NaturalLanguageAudioTag.ShortPause),
            TaggedTextSpan.PlainText("then go, quickly."),
        ];

        // Act
        var plan = profile.Render(spans, model);

        // Assert: text, silence, text; the clauses on either side are joined within themselves only
        Assert.Equal(3, plan.Segments.Count);
        Assert.Equal("Wait here, please,", plan.Segments[0].Text);
        Assert.Equal(string.Empty, plan.Segments[1].Text);
        Assert.Equal(DefaultModelCapabilityProfile.ShortPauseMilliseconds, plan.Segments[1].PostSilenceMs);
        Assert.Equal("then go, quickly.", plan.Segments[2].Text);
        Assert.Throws<ArgumentNullException>(() => profile.Render(null!, model));
        Assert.Throws<ArgumentNullException>(() => profile.Render(spans, null!));
    }

    /// <summary>
    ///     Proves an analyzer sentence boundary stays a boundary even when the sentence before it ends in a clause mark: the sentence
    ///     <c>Consider this:</c> is not joined to the paragraph that follows it, while the clause pieces inside each sentence still
    ///     join, and the annotations of both sentences stay on their own words.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_CapabilityProfile_AnalyzerSentenceBreakAfterClauseMark_StaysABoundary()
    {
        // Arrange
        var model = new OnnxKokoroEnglishSynthesisModel();
        var profile = ((ISynthesisModel)model).CapabilityProfile;
        const string text = "Consider 5 options:\n\nShould we pick 7, or wait?";
        var analysis = model.TextAnalyzer!.Analyze(text, CancellationToken.None);
        IReadOnlyList<TaggedTextSpan> spans = [TaggedTextSpan.PlainText(text, analysis.Annotations, analysis.SentenceBreaks)];

        // Act
        var plan = profile.Render(spans, model);
        var defaultPlan = DefaultModelCapabilityProfile.Instance.Render(spans, model);

        // Assert: the analyzer put a break between the two sentences, the profile kept it, and joined the clauses of the second
        Assert.NotNull(analysis.SentenceBreaks);
        Assert.Contains(21, analysis.SentenceBreaks);
        Assert.Equal(["Consider 5 options:", "Should we pick 7, or wait?"], plan.Segments.Select(s => s.Text));
        Assert.Equal(3, defaultPlan.Segments.Count);

        // Assert: the replacements (the two numbers) stay on their own words in their own sentence, and every word's part of
        // speech stays inside its sentence
        var covered = plan.Segments.Select(s => s.Annotations.Where(a => a.Kind != TextEnAnnotations.PartOfSpeech).Select(a => s.Text.Substring(a.Start, a.Length)).ToArray()).ToArray();
        Assert.Equal(["5"], covered[0]);
        Assert.Equal(["7"], covered[1]);
        Assert.All(plan.Segments, s => Assert.All(s.Annotations, a => Assert.InRange(a.Start + a.Length, 1, s.Text.Length)));
    }

    /// <summary>
    ///     Proves an analyzer break that falls right after a tag (where no text holds it) is kept too, that a stripped tag inside a
    ///     sentence does not separate its clauses, and that a long sentence is still delivered in budget-sized segments.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_CapabilityProfile_TagsAndLongSentences_KeepTheBoundariesAndTheBudget()
    {
        // Arrange
        var model = new OnnxKokoroEnglishSynthesisModel();
        var profile = ((ISynthesisModel)model).CapabilityProfile;
        var withBreak = TaggedTextSpan.TagSpan(NaturalLanguageAudioTag.Excited) with { SentenceBreaks = [1] };
        IReadOnlyList<TaggedTextSpan> spans =
        [
            TaggedTextSpan.PlainText("First we wait,", [], []),
            withBreak,
            TaggedTextSpan.PlainText("Then we go, quickly.", [], []),
            TaggedTextSpan.TagSpan(NaturalLanguageAudioTag.Excited),
            TaggedTextSpan.PlainText(" and, again.", [], []),
        ];
        var longSentence = string.Join(", ", Enumerable.Repeat("one clause of some length", 12)) + ".";
        IReadOnlyList<TaggedTextSpan> longSpans = [TaggedTextSpan.PlainText(longSentence, [], [])];

        // Act
        var plan = profile.Render(spans, model);
        var longPlan = profile.Render(longSpans, model);

        // Assert: the break after the first tag is kept (the stripped tag adds no text); the second tag sits mid-sentence and joins
        Assert.Equal(["First we wait,", "Then we go, quickly. and, again."], plan.Segments.Select(s => s.Text));
        Assert.True(longPlan.Segments.Count > 1);
        Assert.All(longPlan.Segments, s => Assert.True(s.Text.Length <= KokoroCapabilityProfile.MaxJoinedLength));
        Assert.Equal(longSentence, string.Join(' ', longPlan.Segments.Select(s => s.Text)));
    }

    /// <summary>
    ///     Proves that <see cref="ISynthesisModel.ResolveSpeakerId"/> resolves every one of the 29
    ///     declared voice values to its own <see cref="OnnxKokoroEnglishSynthesisModel"/>
    ///     declaration-order index.
    /// </summary>
    [Theory]
    [MemberData(nameof(VoiceIdTestCases))]
    public void OnnxKokoroEnglishSynthesisModel_ResolveSpeakerId_KnownVoice_ReturnsDeclarationOrderIndex(string voice, int expectedId)
    {
        // Arrange
        ISynthesisModel model = new OnnxKokoroEnglishSynthesisModel();
        IReadOnlyDictionary<string, object> parameterValues = new Dictionary<string, object>
        {
            [OnnxKokoroEnglishSynthesisModel.VoiceParameterId] = voice,
        };

        // Act
        var speakerId = model.ResolveSpeakerId(parameterValues);

        // Assert
        Assert.Equal(expectedId, speakerId);
    }

    /// <summary>Supplies every declared voice/expected-speaker-id pair for the theory above.</summary>
    public static TheoryData<string, int> VoiceIdTestCases()
    {
        TheoryData<string, int> testCases = [];
        for (var i = 0; i < ExpectedVoiceOrder.Length; i++)
        {
            testCases.Add(ExpectedVoiceOrder[i], i);
        }

        return testCases;
    }

    /// <summary>
    ///     Proves that an unrecognized voice value falls back to the default voice's speaker id
    ///     rather than throwing.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_ResolveSpeakerId_UnknownVoice_ReturnsDefaultId()
    {
        // Arrange
        ISynthesisModel model = new OnnxKokoroEnglishSynthesisModel();
        IReadOnlyDictionary<string, object> parameterValues = new Dictionary<string, object>
        {
            [OnnxKokoroEnglishSynthesisModel.VoiceParameterId] = "not-a-real-voice",
        };

        // Act
        var speakerId = model.ResolveSpeakerId(parameterValues);

        // Assert: "af_heart" (id 0) is the declared default.
        Assert.Equal(0, speakerId);
    }

    /// <summary>
    ///     Proves that a <see langword="null"/> parameter value bag falls back to the default
    ///     voice's speaker id rather than throwing.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_ResolveSpeakerId_NullBag_ReturnsDefaultId()
    {
        // Arrange
        ISynthesisModel model = new OnnxKokoroEnglishSynthesisModel();

        // Act
        var speakerId = model.ResolveSpeakerId(null);

        // Assert
        Assert.Equal(0, speakerId);
    }

    /// <summary>
    ///     Proves that a bag missing the declared voice key falls back to the default voice's
    ///     speaker id rather than throwing.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_ResolveSpeakerId_MissingKey_ReturnsDefaultId()
    {
        // Arrange
        ISynthesisModel model = new OnnxKokoroEnglishSynthesisModel();
        IReadOnlyDictionary<string, object> parameterValues = new Dictionary<string, object>
        {
            ["some-other-parameter"] = "value",
        };

        // Act
        var speakerId = model.ResolveSpeakerId(parameterValues);

        // Assert
        Assert.Equal(0, speakerId);
    }

    /// <summary>
    ///     Proves that <see cref="OnnxKokoroEnglishSynthesisModel.CreateBackend"/> throws
    ///     <see cref="ArgumentException"/> for a null or empty installed directory, before
    ///     attempting to load any model or voice file.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_CreateBackend_EmptyDirectory_ThrowsArgumentException()
    {
        // Arrange
        var model = new OnnxKokoroEnglishSynthesisModel();

        // Act & Assert
        Assert.Throws<ArgumentException>(() => model.CreateBackend(string.Empty));
    }

    /// <summary>
    ///     Proves that <see cref="OnnxKokoroEnglishSynthesisModel.CreateBackend"/> loads the ONNX
    ///     model graph (via <see cref="Onnx.OnnxRuntimeSubsystem.OnnxExecutionProviderSelector"/>,
    ///     probed with <see cref="OnnxKokoroSynthesisEngine.RunProbeInference"/>) and every
    ///     declared voice's style-vector file, and that the constructed engine's
    ///     <see cref="ISynthesisBackend.Generate"/> selects and forwards the requested voice's own
    ///     style vector - against a tiny, hand-built ONNX test fixture
    ///     (<c>TestData/fake-kokoro-model.onnx</c>) whose single node forwards its <c>style</c>
    ///     input straight through as the output, and synthetic per-voice <c>.bin</c> files filled
    ///     with that voice's own declaration-order index, never the real production model/voices.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_CreateBackend_ValidModelAndVoices_GeneratesUsingSelectedVoiceStyle()
    {
        // Arrange
        var onnxDirectory = Path.Join(_testRoot, "onnx");
        Directory.CreateDirectory(onnxDirectory);
        var fixtureModelPath = Path.Combine(AppContext.BaseDirectory, "TestData", "fake-kokoro-model.onnx");
        File.Copy(fixtureModelPath, Path.Join(onnxDirectory, "model_quantized.onnx"));

        var voicesDirectory = Path.Join(_testRoot, "voices");
        Directory.CreateDirectory(voicesDirectory);
        for (var speakerId = 0; speakerId < ExpectedVoiceOrder.Length; speakerId++)
        {
            var styleRow = Enumerable.Repeat((float)speakerId, 256).ToArray();
            var bytes = new byte[styleRow.Length * sizeof(float)];
            Buffer.BlockCopy(styleRow, 0, bytes, 0, bytes.Length);
            File.WriteAllBytes(Path.Join(voicesDirectory, $"{ExpectedVoiceOrder[speakerId]}.bin"), bytes);
        }

        var model = new OnnxKokoroEnglishSynthesisModel();

        // Act
        using var backend = model.CreateBackend(_testRoot);
        var audio = backend.Generate("cat", 1.0f, speakerId: 5);

        // Assert: the fake model's single Identity(style) node forwards the requested voice's
        // (af_kore, declaration-order index 5) own style vector straight through as output.
        Assert.NotEmpty(audio.Samples);
        Assert.All(audio.Samples, sample => Assert.Equal(5.0f, sample));
        Assert.Equal(OnnxKokoroSynthesisEngine.SampleRate, audio.SampleRate);
    }

    /// <summary>
    ///     Proves that when a declared voice's style-vector file is missing - a failure that
    ///     occurs only after <see cref="OnnxKokoroEnglishSynthesisModel.CreateBackend"/> has
    ///     already created its ONNX <see cref="InferenceSession"/> - the method releases that
    ///     session itself before rethrowing, rather than leaking the native session handle,
    ///     since no <see cref="OnnxKokoroSynthesisEngine"/> is ever constructed to take ownership
    ///     of it on this path.
    /// </summary>
    [Fact]
    public void OnnxKokoroEnglishSynthesisModel_CreateBackend_MissingVoiceFile_DisposesSessionAndThrows()
    {
        // Arrange: a valid ONNX model, but no voices directory at all, so reading the first
        // declared voice's style file fails.
        var onnxDirectory = Path.Join(_testRoot, "onnx");
        Directory.CreateDirectory(onnxDirectory);
        var fixtureModelPath = Path.Combine(AppContext.BaseDirectory, "TestData", "fake-kokoro-model.onnx");
        File.Copy(fixtureModelPath, Path.Join(onnxDirectory, "model_quantized.onnx"));

        var model = new OnnxKokoroEnglishSynthesisModel();

        // The seam substitutes a session that records its own disposal; only sessions opened for
        // this test's own scratch directory are tracked, so tests running in parallel are unaffected.
        var tracked = new List<DisposalTrackingInferenceSession>();
        OnnxKokoroEnglishSynthesisModel.SessionFactory = (path, providerNames, validateSession) =>
        {
            if (!path.StartsWith(_testRoot, StringComparison.Ordinal))
            {
                return OnnxExecutionProviderSelector.Create(path, providerNames, validateSession);
            }

            var session = new DisposalTrackingInferenceSession(path);
            lock (tracked)
            {
                tracked.Add(session);
            }

            return session;
        };
        try
        {
            // Act & Assert: the missing file is reported and the session that was opened is released
            Assert.Throws<DirectoryNotFoundException>(() => model.CreateBackend(_testRoot));

            var session = Assert.Single(tracked);
            Assert.True(session.WasDisposed);
        }
        finally
        {
            OnnxKokoroEnglishSynthesisModel.SessionFactory = null;
        }
    }

    /// <summary>
    ///     Stages a well-formed bundle zip for <paramref name="bundle"/> whose <c>model.json</c>
    ///     declares every vendor file at its compiled pin, but whose vendor entries hold other
    ///     bytes - so only the extracted-bytes verification can reject it.
    /// </summary>
    /// <param name="bundle">The bundle to imitate.</param>
    /// <param name="directory">The staging directory to write <c>{bundle.FileName}</c> into.</param>
    private static void StageBundleWithWrongFiles(SpeechModelBundle bundle, string directory)
    {
        var wrongBytes = "these are not the vendor bytes"u8.ToArray();
        var manifest = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = 1,
            bundle = bundle.Name,
            files = bundle.Contents.Files
                .Select(file => new { path = file.RelativeInstallPath, size = wrongBytes.Length, sha256 = file.Sha256Checksum })
                .ToArray(),
        });

        Directory.CreateDirectory(directory);
        using var archive = ZipFile.Open(Path.Join(directory, bundle.FileName), ZipArchiveMode.Create);
        WriteEntry(archive, "README.txt", "Test bundle."u8.ToArray());
        WriteEntry(archive, "LICENSE", "Test license."u8.ToArray());
        WriteEntry(archive, "model.json", manifest);
        foreach (var file in bundle.Contents.Files)
        {
            WriteEntry(archive, file.RelativeInstallPath, wrongBytes);
        }
    }

    /// <summary>Writes one stored entry into a zip being created.</summary>
    /// <param name="archive">The archive in create mode.</param>
    /// <param name="name">The entry name.</param>
    /// <param name="content">The entry bytes.</param>
    private static void WriteEntry(ZipArchive archive, string name, byte[] content)
    {
        using var stream = archive.CreateEntry(name, CompressionLevel.NoCompression).Open();
        stream.Write(content, 0, content.Length);
    }
}
