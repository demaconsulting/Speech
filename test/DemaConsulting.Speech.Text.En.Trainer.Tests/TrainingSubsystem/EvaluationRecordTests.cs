using DemaConsulting.Speech.Text.En.Trainer.TrainingSubsystem;

namespace DemaConsulting.Speech.Text.En.Trainer.Tests.TrainingSubsystem;

/// <summary>
///     Unit tests for <see cref="EvaluationRecord"/>: the deterministic tab-separated record files, their exact
///     content for a hand-built evaluation, and the comparison with a folder.
/// </summary>
public sealed class EvaluationRecordTests : IDisposable
{
    /// <summary>A temporary folder for record files.</summary>
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "texten-record-" + Guid.NewGuid().ToString("N"));

    /// <summary>A hand-built evaluation: one natural holdout set, gated at 94.00%, with three rows of readings, and a ten-refit margin.</summary>
    private static readonly EvaluationReport Sample = new(
        "abc123",
        EvaluationSettings.Default with { GateThresholds = [new GateThreshold("holdout-natural", 9400)] },
        [
            new SetEvaluation(
                "holdout-natural",
                1167,
                1167,
                10,
                1167,
                1100,
                1058,
                800,
                790,
                [new GroupTally("harvest-masc", 358, 340, 330), new GroupTally("harvest-masc-llm", 148, 135, 100)],
                [new GroupTally("read.past", 20, 12, 20), new GroupTally("record.noun", 30, 30, 29)],
                [new GroupTally("<0.600", 40, 20, 0), new GroupTally("0.600-0.899", 100, 80, 0), new GroupTally(">=0.900", 1027, 1000, 0), new GroupTally("none", 0, 0, 0)],
                new BootstrapInterval(266, 360, 150, 580, true),
                new ParityCounts(1167, 0, 0),
                new BootstrapInterval(266, 9426, 9300, 9550, true),
                [new RowReading("h-2", "read.past", "read.past"), new RowReading("h-1", "read.past", "read.present"), new RowReading("h-3", "bass.fish", "bass.music")]),
        ],
        Margin: new MarginReport(10, 7, [new MarginSetResult("holdout-natural", 1167, 9400, [1090, 1095, 1100, 1105, 1110, 1100, 1100, 1100, 1100, 1100])]));

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    /// <summary>Proves the summary row holds the exact integer figures and basis-point ratios of the evaluation.</summary>
    [Fact]
    public void EvaluationRecord_Render_Summary_HasExactFigures()
    {
        // Act
        var files = EvaluationRecord.Render(Sample);

        // Assert: 1100/1167 = 94.26%, 1058/1167 = 90.66%, 800/1167 = 68.55%, 790/1167 = 67.69%
        var lines = files[EvaluationRecord.SummaryFile].Split('\n');
        Assert.StartsWith("set\trows\taligned", lines[0], StringComparison.Ordinal);
        Assert.Equal("holdout-natural\t1167\t1167\t10\t1167\t1100\t9426\t1058\t9066\t800\t6855\t790\t6769\t360\t150\t580\tyes\t266\t1167\t0\t0", lines[1]);
        Assert.Equal(string.Empty, lines[2]);
    }

    /// <summary>Proves the gate file holds per gate set the counts, the accuracy interval, the threshold, the flips and the decision, then the verdict.</summary>
    [Fact]
    public void EvaluationRecord_Render_Gate_HasPerSetFiguresAndVerdict()
    {
        // Act
        var gate = EvaluationRecord.Render(Sample)[EvaluationRecord.GateFile];

        // Assert: 1100/1167 = 94.26% reaches 94.00%
        Assert.StartsWith("key\tvalue\nimage_sha256\tabc123\nprevious_image_sha256\tabc123\nconfidence_percent\t95\n", gate, StringComparison.Ordinal);
        Assert.Contains("holdout-natural_rows\t1167\nholdout-natural_clusters\t266\nholdout-natural_correct\t1100\nholdout-natural_accuracy_bp\t9426\n", gate);
        Assert.Contains("holdout-natural_ci_lower_bp\t9300\nholdout-natural_ci_upper_bp\t9550\nholdout-natural_threshold_bp\t9400\n", gate);
        Assert.Contains("holdout-natural_fixed\t0\nholdout-natural_broken\t0\nholdout-natural_pass\tyes\n", gate);
        Assert.EndsWith("verdict\tpass\n", gate, StringComparison.Ordinal);
    }

    /// <summary>Proves the verdict is fail when a set is below its threshold and not evaluated when a gate set is missing.</summary>
    [Fact]
    public void EvaluationRecord_Render_Gate_FailAndNotEvaluated()
    {
        // Arrange
        var weak = Sample with { Sets = [Sample.Sets[0] with { Correct = 1000 }] };
        var none = Sample with { Sets = [] };

        // Act
        var failing = EvaluationRecord.Render(weak)[EvaluationRecord.GateFile];
        var skipped = EvaluationRecord.Render(none)[EvaluationRecord.GateFile];

        // Assert
        Assert.Contains("holdout-natural_pass\tno\n", failing);
        Assert.EndsWith("verdict\tfail\n", failing, StringComparison.Ordinal);
        Assert.EndsWith("verdict\tnot evaluated\n", skipped, StringComparison.Ordinal);
    }

    /// <summary>Proves a first write lists every gate row ordered by id with the previous reading equal to the current one, so the flip report is empty.</summary>
    [Fact]
    public void EvaluationRecord_Write_FirstWrite_PreviousEqualsCurrentAndNoFlips()
    {
        // Act
        EvaluationRecord.Write(Sample, _directory);

        // Assert
        Assert.Equal(
            "set\tid\tgold\tprevious\tcurrent\n"
            + "holdout-natural\th-1\tread.past\tread.present\tread.present\n"
            + "holdout-natural\th-2\tread.past\tread.past\tread.past\n"
            + "holdout-natural\th-3\tbass.fish\tbass.music\tbass.music\n",
            File.ReadAllText(Path.Combine(_directory, EvaluationRecord.GateRowsFile)));
        Assert.Equal("set\tid\tgold\tprevious\tcurrent\tchange\n", File.ReadAllText(Path.Combine(_directory, EvaluationRecord.FlipsFile)));
        Assert.Empty(EvaluationRecord.Compare(Sample, _directory));
    }

    /// <summary>Proves a folder without the two gate files has no committed state (a first write), and that the state a write leaves reads back as the rows and images it holds.</summary>
    [Fact]
    public void EvaluationRecord_ReadCommitted_MissingOrWrittenFiles_AreNoStateOrTheRecordedState()
    {
        // Arrange
        EvaluationRecord.Write(Sample, _directory);

        // Act
        var state = EvaluationRecord.ReadCommitted(_directory);

        // Assert
        Assert.Null(EvaluationRecord.ReadCommitted(Path.Combine(_directory, "nothing-here")));
        Assert.NotNull(state);
        Assert.Equal("abc123", state.ImageSha256);
        Assert.Equal("abc123", state.PreviousImageSha256);
        Assert.Equal(3, state.Rows.Count);
        Assert.Equal("read.present", state.Rows[("holdout-natural", "h-1")].Current);
    }

    /// <summary>
    ///     Proves the committed gate state is read only in the one text the tool writes: a defect that keeps every value (a carriage
    ///     return, a byte order mark, a missing or extra line feed, an empty line, a blank around a cell, a repeated or reordered row or
    ///     key, another header, an invalid byte sequence) makes the read throw instead of using the file, as the previous column of the
    ///     next record rotates from it.
    /// </summary>
    /// <param name="defect">The defect and the file it is made in, as <c>file:defect</c>.</param>
    [Theory]
    [InlineData("rows:crlf")]
    [InlineData("rows:byte-order-mark")]
    [InlineData("rows:no-final-newline")]
    [InlineData("rows:empty-line")]
    [InlineData("rows:blank-around-cell")]
    [InlineData("rows:repeated-row")]
    [InlineData("rows:unordered-rows")]
    [InlineData("rows:four-cells")]
    [InlineData("rows:other-header")]
    [InlineData("rows:empty-cell")]
    [InlineData("rows:invalid-utf8")]
    [InlineData("gate:crlf")]
    [InlineData("gate:byte-order-mark")]
    [InlineData("gate:no-final-newline")]
    [InlineData("gate:empty-line")]
    [InlineData("gate:blank-around-cell")]
    [InlineData("gate:repeated-key")]
    [InlineData("gate:images-reordered")]
    [InlineData("gate:other-header")]
    [InlineData("gate:three-cells")]
    [InlineData("gate:invalid-utf8")]
    public void EvaluationRecord_ReadCommitted_NotCanonicalFile_ThrowsInvalidDataException(string defect)
    {
        // Arrange
        EvaluationRecord.Write(Sample, _directory);
        var (file, kind) = (defect[..defect.IndexOf(':', StringComparison.Ordinal)], defect[(defect.IndexOf(':', StringComparison.Ordinal) + 1)..]);
        var path = Path.Combine(_directory, file == "rows" ? EvaluationRecord.GateRowsFile : EvaluationRecord.GateFile);
        var good = File.ReadAllText(path);
        var lines = good[..^1].Split('\n').ToList();
        var bytes = kind switch
        {
            "crlf" => Utf8(good.Replace("\n", "\r\n", StringComparison.Ordinal)),
            "byte-order-mark" => [0xEF, 0xBB, 0xBF, .. Utf8(good)],
            "no-final-newline" => Utf8(good[..^1]),
            "empty-line" => Utf8(string.Join('\n', lines.Take(2)) + "\n\n" + string.Join('\n', lines.Skip(2)) + "\n"),
            "blank-around-cell" => Utf8(good.Replace("h-2\t", "h-2 \t", StringComparison.Ordinal).Replace("abc123\n", "abc123 \n", StringComparison.Ordinal)),
            "repeated-row" => Utf8(good + lines[^1] + "\n"),
            "unordered-rows" => Utf8(string.Join('\n', [lines[0], lines[2], lines[1], .. lines.Skip(3)]) + "\n"),
            "four-cells" => Utf8(good.Replace("\th-3\t", "\th-3\tx\t", StringComparison.Ordinal)),
            "other-header" => Utf8(good.Replace(file == "rows" ? "set\tid" : "key\tvalue", file == "rows" ? "set\tname" : "key\tdata", StringComparison.Ordinal)),
            "empty-cell" => Utf8(good.Replace("\tread.present\tread.present\n", "\t\tread.present\n", StringComparison.Ordinal)),
            "repeated-key" => Utf8(good + "confidence_percent\t95\n"),
            "images-reordered" => Utf8(string.Join('\n', [lines[0], lines[2], lines[1], .. lines.Skip(3)]) + "\n"),
            "three-cells" => Utf8(good.Replace("image_sha256\tabc123\n", "image_sha256\tabc123\textra\n", StringComparison.Ordinal)),
            _ => [0xFF, 0xFE, 0xFD],
        };
        Assert.NotEqual(Utf8(good), bytes);
        File.WriteAllBytes(path, bytes);

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => EvaluationRecord.ReadCommitted(_directory));

        // Assert: the message names the file, and the write refuses to rotate from it as well
        Assert.Contains(Path.GetFileName(path), exception.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => EvaluationRecord.Write(Sample, _directory));
    }

    /// <summary>Encodes a text as UTF-8 without a byte order mark.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Utf8(string text) => new System.Text.UTF8Encoding(false).GetBytes(text);

    /// <summary>Proves a rewrite with the same model image keeps the committed previous column and image, and a new row gets '-'.</summary>
    [Fact]
    public void EvaluationRecord_Write_SameModel_KeepsThePreviousColumn()
    {
        // Arrange: a committed record of the model before, then the current model, then the current model with one row more
        var before = WithReadings(Sample with { ImageSha256 = "old" }, ("h-1", "read.past"), ("h-2", "read.past"), ("h-3", "bass.music"));
        EvaluationRecord.Write(before, _directory);
        EvaluationRecord.Write(Sample, _directory);
        var grown = WithReadings(Sample, ("h-1", "read.present"), ("h-2", "read.past"), ("h-3", "bass.music"), ("h-4", "read.past"));

        // Act
        EvaluationRecord.Write(grown, _directory);

        // Assert: the previous column and image stay those of the model before; h-4 is new
        var rows = File.ReadAllText(Path.Combine(_directory, EvaluationRecord.GateRowsFile));
        Assert.Contains("holdout-natural\th-1\tread.past\tread.past\tread.present\n", rows);
        Assert.Contains("holdout-natural\th-4\tread.past\t-\tread.past\n", rows);
        Assert.Contains("previous_image_sha256\told\n", File.ReadAllText(Path.Combine(_directory, EvaluationRecord.GateFile)));
        Assert.Equal(
            "set\tid\tgold\tprevious\tcurrent\tchange\nholdout-natural\th-1\tread.past\tread.past\tread.present\tbroken\n",
            File.ReadAllText(Path.Combine(_directory, EvaluationRecord.FlipsFile)));
    }

    /// <summary>Proves a write with a new model image rotates: the committed current column becomes the previous one, and the flips and their counts follow.</summary>
    [Fact]
    public void EvaluationRecord_Write_NewModel_RotatesAndReportsFlips()
    {
        // Arrange
        EvaluationRecord.Write(Sample, _directory);
        var retrained = WithReadings(Sample with { ImageSha256 = "def456" }, ("h-1", "read.past"), ("h-2", "none"), ("h-3", "bass.music"));

        // Act
        EvaluationRecord.Write(retrained, _directory);

        // Assert
        Assert.Equal(
            "set\tid\tgold\tprevious\tcurrent\tchange\n"
            + "holdout-natural\th-1\tread.past\tread.present\tread.past\tfixed\n"
            + "holdout-natural\th-2\tread.past\tread.past\tnone\tbroken\n",
            File.ReadAllText(Path.Combine(_directory, EvaluationRecord.FlipsFile)));
        var gate = File.ReadAllText(Path.Combine(_directory, EvaluationRecord.GateFile));
        Assert.Contains("image_sha256\tdef456\nprevious_image_sha256\tabc123\n", gate);
        Assert.Contains("holdout-natural_fixed\t1\nholdout-natural_broken\t1\n", gate);
        Assert.Empty(EvaluationRecord.Compare(retrained, _directory));
    }

    /// <summary>Proves the group files list every group of every set with its basis-point accuracy.</summary>
    [Fact]
    public void EvaluationRecord_Render_Groups_ListEveryGroup()
    {
        // Act
        var files = EvaluationRecord.Render(Sample);

        // Assert
        Assert.Equal(
            "set\tsource\trows\tcorrect\taccuracy_bp\tupos_baseline_correct\nholdout-natural\tharvest-masc\t358\t340\t9497\t330\nholdout-natural\tharvest-masc-llm\t148\t135\t9122\t100\n",
            files[EvaluationRecord.BySourceFile]);
        Assert.Equal(
            "set\treading\trows\tcorrect\taccuracy_bp\tupos_baseline_correct\nholdout-natural\tread.past\t20\t12\t6000\t20\nholdout-natural\trecord.noun\t30\t30\t10000\t29\n",
            files[EvaluationRecord.ByReadingFile]);
        Assert.Contains("holdout-natural\t>=0.900\t1027\t1000\t9737\t0\n", files[EvaluationRecord.ConfidenceFile]);
    }

    /// <summary>Proves the margin file lists per gate set the floor, the shipped accuracy, the refit statistics in basis points and every refit's count.</summary>
    [Fact]
    public void EvaluationRecord_Render_Margin_HasFloorShippedAndStatistics()
    {
        // Act
        var margin = EvaluationRecord.Render(Sample)[EvaluationRecord.MarginFile];

        // Assert: mean 1100 of 1167 = 9426; sd 5.27 = 45; mean - 2 sd = 1089.46 = 9335 (rounded down); the shipped model 1100 of 1167 = 9426
        Assert.Equal(
            "set\trows\tfloor_bp\tshipped_correct\tshipped_bp\trefits\tseed\tmean_bp\tsd_bp\tmean_minus_2sd_bp\tmin_correct\tmax_correct\tcounts\n"
            + "holdout-natural\t1167\t9400\t1100\t9426\t10\t7\t9426\t45\t9335\t1090\t1110\t1090,1095,1100,1105,1110,1100,1100,1100,1100,1100\n",
            margin);
    }

    /// <summary>Proves the margin file holds its header only when the study was not run.</summary>
    [Fact]
    public void EvaluationRecord_Render_MarginNotRun_HasHeaderOnly()
    {
        // Act
        var margin = EvaluationRecord.Render(Sample with { Margin = null })[EvaluationRecord.MarginFile];

        // Assert
        Assert.Single(margin.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.StartsWith("set\trows\tfloor_bp\t", margin, StringComparison.Ordinal);
    }

    /// <summary>Proves the overlays are appended after the data sets, leaving every line of the data sets unchanged, and are listed per row and per slice with and without the cue priors.</summary>
    [Fact]
    public void EvaluationRecord_Render_Overlays_AppendedWithRowsAndCuratedAblation()
    {
        // Arrange: a generalization overlay of two rows in one family; the cue priors fix one row
        var shipped = new SetEvaluation(
            "generalization",
            2,
            2,
            0,
            2,
            2,
            1,
            1,
            1,
            [new GroupTally("generalization/novel-vocabulary/cue-solvable", 2, 2, 1)],
            [new GroupTally("lead.noun", 2, 2, 1)],
            [new GroupTally("<0.600", 0, 0, 0), new GroupTally("0.600-0.899", 1, 1, 0), new GroupTally(">=0.900", 1, 1, 0), new GroupTally("none", 0, 0, 0)],
            new BootstrapInterval(1, 5000, 5000, 5000, true),
            new ParityCounts(2, 0, 0),
            new BootstrapInterval(1, 10000, 10000, 10000, true));
        OverlayRow Row(string id) => new(
            new LabeledRow(id, "lead.noun", "The lead pipe.", 4, 8, "generalization/novel-vocabulary/cue-solvable"),
            "family:lead:metal",
            "lead:metal",
            "novel-vocabulary",
            "-",
            false,
            ["all", "family:lead:metal"]);
        var overlay = new OverlayEvaluation(
            shipped,
            [new OverlayRowOutcome(Row("gen-0001"), "lead.noun", "lead.noun", false), new OverlayRowOutcome(Row("gen-0002"), "lead.noun", "lead.verb", true)],
            [new OverlaySlice("all", 2, 2, new BootstrapInterval(1, 10000, 10000, 10000, true), 1, new BootstrapInterval(1, 5000, 5000, 5000, true), new BootstrapInterval(1, 5000, 5000, 5000, true), 1, 1)],
            0);
        var report = Sample with { Sets = [.. Sample.Sets, shipped], Overlays = [overlay] };

        // Act
        var plain = EvaluationRecord.Render(Sample);
        var files = EvaluationRecord.Render(report);

        // Assert: the data-set lines are a byte-identical prefix and the overlay lines follow
        foreach (var name in new[] { EvaluationRecord.SummaryFile, EvaluationRecord.BySourceFile, EvaluationRecord.ByReadingFile, EvaluationRecord.ConfidenceFile })
        {
            Assert.StartsWith(plain[name], files[name], StringComparison.Ordinal);
            Assert.StartsWith("generalization\t", files[name][plain[name].Length..], StringComparison.Ordinal);
        }

        Assert.Equal(plain[EvaluationRecord.GateFile], files[EvaluationRecord.GateFile]);
        Assert.Equal(plain[EvaluationRecord.MarginFile], files[EvaluationRecord.MarginFile]);

        // Assert: the per-row and the per-slice files
        Assert.Equal(
            "set\tid\tgroup\tkind\tseen_in_training\tcue_unsolvable\tgold\tshipped\tmodel_only\tcue_fired\n"
            + "generalization\tgen-0001\tlead:metal\tnovel-vocabulary\t-\tno\tlead.noun\tlead.noun\tlead.noun\tno\n"
            + "generalization\tgen-0002\tlead:metal\tnovel-vocabulary\t-\tno\tlead.noun\tlead.noun\tlead.verb\tyes\n",
            files[EvaluationRecord.OverlayRowsFile]);
        var ablation = files[EvaluationRecord.CuratedAblationFile].Split('\n');
        Assert.StartsWith("set\tslice\trows\tclusters\tshipped_correct\tshipped_bp", ablation[0], StringComparison.Ordinal);
        Assert.Equal("generalization\tall\t2\t1\t2\t10000\t10000\t10000\t1\t5000\t5000\t5000\t5000\t5000\t5000\t1\t1", ablation[1]);
        Assert.Equal(string.Empty, ablation[2]);

        // Assert: without overlays both files have their header only
        Assert.Single(plain[EvaluationRecord.OverlayRowsFile].Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Single(plain[EvaluationRecord.CuratedAblationFile].Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Proves rendering is deterministic, in ordinal file-name order, with line feeds only.</summary>
    [Fact]
    public void EvaluationRecord_Render_IsDeterministicWithLineFeedsOnly()
    {
        // Act
        var first = EvaluationRecord.Render(Sample);
        var second = EvaluationRecord.Render(Sample);

        // Assert
        Assert.Equal(first.Keys, second.Keys);
        Assert.Equal(first.Keys.Order(StringComparer.Ordinal), first.Keys);
        Assert.All(first, pair =>
        {
            Assert.Equal(pair.Value, second[pair.Key]);
            Assert.DoesNotContain('\r', pair.Value);
            Assert.EndsWith("\n", pair.Value, StringComparison.Ordinal);
        });
    }

    /// <summary>Proves a written record compares as current, and an edited, deleted or never written file is named as stale.</summary>
    [Fact]
    public void EvaluationRecord_WriteThenCompare_DetectsEditedAndMissingFiles()
    {
        // Arrange
        EvaluationRecord.Write(Sample, _directory);
        var current = EvaluationRecord.Compare(Sample, _directory);
        File.AppendAllText(Path.Combine(_directory, EvaluationRecord.SummaryFile), "extra\n");
        File.Delete(Path.Combine(_directory, EvaluationRecord.MarginFile));

        // Act
        var stale = EvaluationRecord.Compare(Sample, _directory);

        // Assert
        Assert.Empty(current);
        Assert.Equal([EvaluationRecord.MarginFile, EvaluationRecord.SummaryFile], stale);
    }

    /// <summary>Proves the declared file set of the record is exactly what is rendered, and the files of the earlier layout are not part of it.</summary>
    [Fact]
    public void EvaluationRecord_RecordFiles_AreExactlyTheRenderedFiles()
    {
        // Act
        var rendered = EvaluationRecord.Render(Sample).Keys.Order(StringComparer.Ordinal).ToArray();

        // Assert
        Assert.Equal(rendered, EvaluationRecord.RecordFiles.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(["seeds.tsv"], EvaluationRecord.ObsoleteFiles);
        Assert.Empty(EvaluationRecord.RecordFiles.Intersect(EvaluationRecord.ObsoleteFiles));
    }

    /// <summary>Proves a folder with exactly the record files is current, also with its README and the external record folder, and a folder that is not there holds nothing unexpected.</summary>
    [Fact]
    public void EvaluationRecord_Unexpected_RecordReadmeAndExternalFolder_AreAllowed()
    {
        // Arrange
        EvaluationRecord.Write(Sample, _directory);
        File.WriteAllText(Path.Combine(_directory, "README.md"), "# Record\n");
        Directory.CreateDirectory(Path.Combine(_directory, "external"));
        File.WriteAllText(Path.Combine(_directory, "external", "summary.tsv"), "not looked at\n");

        // Act / Assert
        Assert.Empty(EvaluationRecord.Compare(Sample, _directory));
        Assert.Empty(EvaluationRecord.Unexpected(_directory));
        Assert.Empty(EvaluationRecord.Unexpected(Path.Combine(_directory, "nothing-here")));
    }

    /// <summary>
    ///     Proves a seeds.tsv left behind by the earlier layout is reported (the record files alone are current, which is the defect), and
    ///     <c>Write</c> deletes it and says so, leaves the record files, the README and the external folder alone, and a second write has nothing to delete.
    /// </summary>
    [Fact]
    public void EvaluationRecord_WriteAfterSeedsFile_DeletesTheObsoleteFileOnly()
    {
        // Arrange
        EvaluationRecord.Write(Sample, _directory);
        File.WriteAllText(Path.Combine(_directory, "seeds.tsv"), "old\n");
        File.WriteAllText(Path.Combine(_directory, "README.md"), "# Record\n");
        Directory.CreateDirectory(Path.Combine(_directory, "external"));
        var stale = EvaluationRecord.Compare(Sample, _directory);
        var before = EvaluationRecord.Unexpected(_directory);

        // Act
        var removed = EvaluationRecord.Write(Sample, _directory);
        var again = EvaluationRecord.Write(Sample, _directory);

        // Assert
        Assert.Empty(stale);
        Assert.Equal(["seeds.tsv"], before);
        Assert.Equal(["seeds.tsv"], removed);
        Assert.Empty(again);
        Assert.False(File.Exists(Path.Combine(_directory, "seeds.tsv")));
        Assert.True(File.Exists(Path.Combine(_directory, "README.md")));
        Assert.True(Directory.Exists(Path.Combine(_directory, "external")));
        Assert.Empty(EvaluationRecord.Unexpected(_directory));
        Assert.Empty(EvaluationRecord.Compare(Sample, _directory));
    }

    /// <summary>Proves any other file or folder is reported in name order, only <c>Write</c>'s own obsolete names are ever deleted, and another letter case of a record file name is that file exactly when the file system says so.</summary>
    [Fact]
    public void EvaluationRecord_Unexpected_OtherFilesAndFolders_AreReportedAndNeverDeleted()
    {
        // Arrange
        EvaluationRecord.Write(Sample, _directory);
        File.WriteAllText(Path.Combine(_directory, "notes.txt"), "mine\n");
        File.WriteAllText(Path.Combine(_directory, "README.txt"), "not the README\n");
        Directory.CreateDirectory(Path.Combine(_directory, "old-run"));
        Directory.CreateDirectory(Path.Combine(_directory, "README.md.d"));

        // Act
        var reported = EvaluationRecord.Unexpected(_directory);
        var removed = EvaluationRecord.Write(Sample, _directory);

        // Assert
        Assert.Equal(["README.md.d", "README.txt", "notes.txt", "old-run"], reported);
        Assert.Empty(removed);
        Assert.Equal(reported, EvaluationRecord.Unexpected(_directory));

        // Another case of a record file name is that file when the file system ignores case
        File.Delete(Path.Combine(_directory, EvaluationRecord.MarginFile));
        File.WriteAllText(Path.Combine(_directory, "MARGIN.TSV"), "x\n");
        var upperIsTheFile = File.Exists(Path.Combine(_directory, EvaluationRecord.MarginFile));
        Assert.Equal(!upperIsTheFile, EvaluationRecord.Unexpected(_directory).Contains("MARGIN.TSV"));
    }

    /// <summary>
    ///     Returns a report whose holdout-natural set has the given current readings, labeled as in <see cref="Sample"/>
    ///     (a new id is labeled <c>read.past</c>).
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="readings">The id and the emitted reading of every row.</param>
    /// <returns>The report with the readings.</returns>
    private static EvaluationReport WithReadings(EvaluationReport report, params (string Id, string Emitted)[] readings)
    {
        var gold = report.Sets[0].RowReadings!.ToDictionary(static row => row.Id, static row => row.Gold, StringComparer.Ordinal);
        var rows = readings.Select(reading => new RowReading(reading.Id, gold.GetValueOrDefault(reading.Id, "read.past"), reading.Emitted)).ToList();
        return report with { Sets = [report.Sets[0] with { RowReadings = rows }] };
    }

    /// <summary>Proves percentages format from basis points with two decimals and an optional sign.</summary>
    [Theory]
    [InlineData(9312, false, "93.12%")]
    [InlineData(246, true, "+2.46%")]
    [InlineData(-5, true, "-0.05%")]
    public void EvaluationRecord_FormatPercent_FormatsBasisPoints(int basisPoints, bool signed, string expected)
    {
        // Act / Assert
        Assert.Equal(expected, EvaluationRecord.FormatPercent(basisPoints, signed));
    }
}
