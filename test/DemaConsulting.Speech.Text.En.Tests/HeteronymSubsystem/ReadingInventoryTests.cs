using System.Globalization;
using DemaConsulting.Speech.Text.En.HeteronymSubsystem;

namespace DemaConsulting.Speech.Text.En.Tests.HeteronymSubsystem;

/// <summary>
///     Unit tests for <see cref="ReadingInventory"/> and the reading-id grammar it shares with the
///     override validation and the typed annotation reader.
/// </summary>
public sealed class ReadingInventoryTests
{
    /// <summary>The header line of a readings table.</summary>
    private const string ReadingsHeader = "reading_id\tlemma\tpos_hint\tdescription\tstatus\n";

    /// <summary>The header line of a forms table.</summary>
    private const string FormsHeader = "form\treading_id\tkind\n";

    /// <summary>A valid two-reading table with one ambiguous form (<c>wind</c>) and one single-candidate form (<c>winds</c>).</summary>
    private const string ValidReadings = ReadingsHeader + "wind.air\twind\tNOUN\td\tactive\nwind.coil\twind\tVERB\td\tactive\n";

    /// <summary>The forms of <see cref="ValidReadings"/>.</summary>
    private const string ValidForms = FormsHeader + "wind\twind.air\torigin\nwind\twind.coil\torigin\nwinds\twind.air\tinflection\n";

    /// <summary>Proves the inventory shipped with the assembly loads at the pinned version (a data change needs a deliberate version decision) and is at least as large as the released revision.</summary>
    [Fact]
    public void ReadingInventory_Default_EmbeddedTables_MatchPinnedVersionAndCounts()
    {
        // Act
        var inventory = ReadingInventory.Default;

        // Assert: revision 2 (inventory v1.1) had 395 readings and 501 distinct forms, 350 of them ambiguous; revision 3 adds the
        // three readings of the lemma id (398); the inventory only grows, and every added reading needs a new revision
        Assert.Equal(3, inventory.Version);
        Assert.True(inventory.ReadingIds.Count >= 398, "The inventory lost readings.");
        Assert.True(inventory.FormCount >= 501, "The inventory lost forms.");
        var ambiguous = 0;
        for (var form = 0; form < inventory.FormCount; form++)
        {
            ambiguous += inventory.GetCandidates(form).Length > 1 ? 1 : 0;
        }

        Assert.True(ambiguous >= 350, "The inventory lost ambiguous forms.");
    }

    /// <summary>Proves the inventory is available from the assembly alone, with the candidate readings of well-known heteronyms and its version.</summary>
    [Fact]
    public void ReadingInventory_Default_ShippedWithAssembly_ProvidesCandidateReadingsOfKnownHeteronyms()
    {
        // Act
        var inventory = ReadingInventory.Default;
        var record = inventory.TryFindForm("record", out var recordForm);
        var read = inventory.TryFindForm("READ", out var readForm);

        // Assert
        Assert.True(record);
        Assert.Equal(["record.noun", "record.verb"], inventory.GetCandidates(recordForm).ToArray().Select(inventory.ReadingIdAt));
        Assert.True(read);
        Assert.Equal(["read.past", "read.present"], inventory.GetCandidates(readForm).ToArray().Select(inventory.ReadingIdAt));
        Assert.True(inventory.Contains("record.verb"));
        Assert.Equal(ReadingInventory.CurrentVersion, inventory.Version);
    }

    /// <summary>Proves every reading id of the embedded inventory satisfies the id grammar, is contained and the list is sorted by ordinal comparison.</summary>
    [Fact]
    public void ReadingInventory_ReadingIds_AllSatisfyGrammarAndAreOrdinalSorted()
    {
        // Arrange
        var inventory = ReadingInventory.Default;

        // Act
        var ids = inventory.ReadingIds.ToArray();

        // Assert
        Assert.All(ids, id =>
        {
            Assert.True(ReadingIdSyntax.IsValid(id), id);
            Assert.True(inventory.Contains(id));
        });
        Assert.Equal(ids.OrderBy(id => id, StringComparer.Ordinal), ids);
        Assert.Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>Proves the candidates of a form keep the row order of the table and the lookup folds ASCII case only.</summary>
    [Theory]
    [InlineData("READ", new[] { "read.past", "read.present" })]
    [InlineData("reread", new[] { "read.past", "read.present" })]
    [InlineData("Misread", new[] { "read.past", "read.present" })]
    [InlineData("PROOFREAD", new[] { "read.past", "read.present" })]
    [InlineData("record", new[] { "record.noun", "record.verb" })]
    public void ReadingInventory_CandidatesFor_AsciiFold_ReturnsRowOrder(string form, string[] expected)
    {
        // Act
        var candidates = ReadingInventory.Default.CandidatesFor(form);

        // Assert
        Assert.Equal(expected, candidates);
    }

    /// <summary>Proves anything that is not exactly an inventory form has no candidates: unknown words, empty text, compounds, spaces, non-ASCII letters and the Kelvin sign.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("elephant")]
    [InlineData("rereading")]
    [InlineData("unread")]
    [InlineData("reader")]
    [InlineData(" record")]
    [InlineData("\u212A")]
    public void ReadingInventory_CandidatesFor_NotAForm_ReturnsEmpty(string form)
    {
        // Act
        var candidates = ReadingInventory.Default.CandidatesFor(form);

        // Assert
        Assert.Empty(candidates);
    }

    /// <summary>Proves null arguments are rejected by the public lookups and by the table parser.</summary>
    [Fact]
    public void ReadingInventory_PublicLookups_NullArgument_ThrowsArgumentNullException()
    {
        // Arrange
        var inventory = ReadingInventory.Default;

        // Act / Assert
        Assert.Throws<ArgumentNullException>(() => inventory.CandidatesFor(null!));
        Assert.Throws<ArgumentNullException>(() => inventory.Contains(null!));
        Assert.Throws<ArgumentNullException>(() => ReadingInventory.Parse(null!, new StringReader(ValidForms), 1));
        Assert.Throws<ArgumentNullException>(() => ReadingInventory.Parse(new StringReader(ValidReadings), null!, 1));
    }

    /// <summary>Proves Contains is exact: ids are compared ordinally, including case.</summary>
    [Fact]
    public void ReadingInventory_Contains_ExactId_ComparesOrdinally()
    {
        // Arrange
        var inventory = ReadingInventory.Default;

        // Act / Assert
        Assert.True(inventory.Contains("record.noun"));
        Assert.False(inventory.Contains("Record.noun"));
        Assert.False(inventory.Contains("record"));
        Assert.False(inventory.Contains("record.ghost"));
    }

    /// <summary>Proves the public collections cannot be changed through a cast.</summary>
    [Fact]
    public void ReadingInventory_ReadingIdsAndCandidates_AreReadOnly()
    {
        // Arrange
        var inventory = ReadingInventory.Default;

        // Act
        var ids = (ICollection<string>)inventory.ReadingIds;
        var candidates = (IList<string>)inventory.CandidatesFor("record");

        // Assert
        Assert.True(ids.IsReadOnly);
        Assert.True(candidates.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => ids.Add("x.y"));
        Assert.Throws<NotSupportedException>(() => candidates[0] = "x.y");
    }

    /// <summary>Proves the headword groups of the embedded inventory: lemmas that share a form are one group (<i>wound</i> with <i>wind</i>), every form's candidates lie in one group, the groups are named by their smallest lemma and numbered in name order, and every reading has a role.</summary>
    [Fact]
    public void ReadingInventory_Groups_EmbeddedTables_JoinLemmasThatShareAFormAndNameGroupsBySmallestLemma()
    {
        // Act
        var inventory = ReadingInventory.Default;
        Assert.True(inventory.TryGetReadingIndex("wind.coil", out var windCoil));
        Assert.True(inventory.TryGetReadingIndex("wound.injury", out var woundInjury));
        Assert.True(inventory.TryGetReadingIndex("record.noun", out var recordNoun));

        // Assert: the pinned shape of the group structure of revision 3
        Assert.Equal(196, inventory.GroupCount);
        Assert.Equal(inventory.GroupOf(windCoil), inventory.GroupOf(woundInjury));
        Assert.NotEqual(inventory.GroupOf(windCoil), inventory.GroupOf(recordNoun));
        Assert.Equal("wind", inventory.GroupName(inventory.GroupOf(woundInjury)));
        Assert.Equal("record", inventory.GroupName(inventory.GroupOf(recordNoun)));

        // Assert: the candidates of every form are in one group, the groups are in ordinal name order and every group has a reading
        for (var form = 0; form < inventory.FormCount; form++)
        {
            var candidates = inventory.GetCandidates(form).ToArray();
            Assert.All(candidates, reading => Assert.Equal(inventory.GroupOf(candidates[0]), inventory.GroupOf(reading)));
        }

        var names = Enumerable.Range(0, inventory.GroupCount).Select(inventory.GroupName).ToArray();
        Assert.Equal(names.Order(StringComparer.Ordinal), names);
        Assert.Equal(inventory.GroupCount, Enumerable.Range(0, inventory.ReadingCount).Select(inventory.GroupOf).Distinct().Count());
        Assert.Equal("noun", inventory.RoleOf(recordNoun));
        Assert.Equal("injury", inventory.RoleOf(woundInjury));
    }

    /// <summary>Proves the groups depend on the shared forms only, not on the order of the tables: a chain of lemmas joined through two forms is one group whatever the row order, and a lemma with no shared form is a group of its own.</summary>
    [Fact]
    public void ReadingInventory_Groups_HandBuiltTables_AreTheConnectedComponentsOfSharedForms()
    {
        // Arrange: a joins b through "ab", b joins c through "bc"; d stands alone
        var readings = ReadingsHeader + "c.x\tc\tNOUN\td\tactive\nb.x\tb\tNOUN\td\tactive\nb.y\tb\tVERB\td\tactive\na.x\ta\tNOUN\td\tactive\nd.x\td\tNOUN\td\tactive\n";
        var forms = FormsHeader + "bc\tc.x\torigin\nbc\tb.x\torigin\nab\ta.x\torigin\nab\tb.y\torigin\nd\td.x\torigin\n";
        var reversed = ReadingsHeader + "d.x\td\tNOUN\td\tactive\na.x\ta\tNOUN\td\tactive\nb.y\tb\tVERB\td\tactive\nb.x\tb\tNOUN\td\tactive\nc.x\tc\tNOUN\td\tactive\n";

        // Act
        var inventory = Parse(readings, forms);
        var other = Parse(reversed, forms);

        // Assert: groups a (with b and c) and d, named by the smallest lemma
        Assert.Equal(2, inventory.GroupCount);
        Assert.Equal(["a", "d"], Enumerable.Range(0, inventory.GroupCount).Select(inventory.GroupName));
        foreach (var id in new[] { "a.x", "b.x", "b.y", "c.x" })
        {
            Assert.True(inventory.TryGetReadingIndex(id, out var reading));
            Assert.Equal(0, inventory.GroupOf(reading));
            Assert.True(other.TryGetReadingIndex(id, out var otherReading));
            Assert.Equal(0, other.GroupOf(otherReading));
        }

        Assert.True(inventory.TryGetReadingIndex("d.x", out var alone));
        Assert.Equal(1, inventory.GroupOf(alone));
    }

    /// <summary>Proves a hand-built valid table parses, with one ambiguous and one single-candidate form and the supplied version.</summary>
    [Fact]
    public void ReadingInventory_Parse_ValidTables_BuildsInventory()
    {
        // Act
        var inventory = Parse(ValidReadings, ValidForms, version: 7);

        // Assert
        Assert.Equal(7, inventory.Version);
        Assert.Equal(["wind.air", "wind.coil"], inventory.ReadingIds);
        Assert.Equal(["wind.air", "wind.coil"], inventory.CandidatesFor("WIND"));
        Assert.Equal(["wind.air"], inventory.CandidatesFor("winds"));
        Assert.Equal(2, inventory.FormCount);
    }

    /// <summary>Proves a deprecated reading is parsed and reported inactive.</summary>
    [Fact]
    public void ReadingInventory_Parse_DeprecatedStatus_IsInactive()
    {
        // Arrange
        var readings = ReadingsHeader + "wind.air\twind\tNOUN\td\tactive\nwind.coil\twind\tVERB\td\tdeprecated\n";

        // Act
        var inventory = Parse(readings, ValidForms);

        // Assert
        Assert.True(inventory.TryGetReadingIndex("wind.air", out var air));
        Assert.True(inventory.TryGetReadingIndex("wind.coil", out var coil));
        Assert.True(inventory.IsActive(air));
        Assert.False(inventory.IsActive(coil));
    }

    /// <summary>Proves each defect of the readings table is rejected with the table name, the line number and a fixed reason.</summary>
    /// <param name="readings">The readings table text.</param>
    /// <param name="expected">The text the message must contain.</param>
    [Theory]
    [InlineData("\uFEFF" + "reading_id\tlemma\tpos_hint\tdescription\tstatus\n", "readings.tsv line 1: a byte-order mark is not allowed")]
    [InlineData("id\tlemma\tpos_hint\tdescription\tstatus\n", "readings.tsv line 1: the header is not the expected one")]
    [InlineData("", "readings.tsv line 1: the table is empty")]
    [InlineData(ReadingsHeader + "wind.air\twind\tNOUN\tactive\n", "readings.tsv line 2: the row does not have the expected number of columns")]
    [InlineData(ReadingsHeader + "wind.air\twind\tNOUN\td\tactive\textra\n", "readings.tsv line 2: the row does not have the expected number of columns")]
    [InlineData(ReadingsHeader + "Wind.air\twind\tNOUN\td\tactive\n", "readings.tsv line 2: the reading id is not well-formed")]
    [InlineData(ReadingsHeader + "wind.air\twind\tNOUN\td\tretired\n", "readings.tsv line 2: the status must be 'active' or 'deprecated'")]
    [InlineData(ReadingsHeader + "wind.air\twind\tNOUN\td\tactive\nwind.air\twind\tNOUN\td\tactive\n", "readings.tsv line 3: duplicate reading id")]
    public void ReadingInventory_Parse_MalformedReadings_ThrowsInvalidDataExceptionWithLineAndReason(string readings, string expected)
    {
        // Act
        var exception = Assert.Throws<InvalidDataException>(() => Parse(readings, ValidForms));

        // Assert
        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves each defect of the forms table is rejected with the table name, the line number and a fixed reason.</summary>
    /// <param name="forms">The forms table text.</param>
    /// <param name="expected">The text the message must contain.</param>
    [Theory]
    [InlineData("form\treading_id\tkind\r\n", "forms.tsv line 1: a carriage return is not allowed")]
    [InlineData(FormsHeader + "wind\twind.ghost\torigin\n", "forms.tsv line 2: the row names a reading that is not in the readings table")]
    [InlineData(FormsHeader + "Wind\twind.air\torigin\n", "forms.tsv line 2: the form must be 1 to 32 ASCII lower-case letters")]
    [InlineData(FormsHeader + "wind\twind.air\t\n", "forms.tsv line 2: the kind is empty")]
    [InlineData(FormsHeader + "wind\twind.air\torigin\nwind\twind.air\torigin\n", "forms.tsv line 3: duplicate form and reading pair")]
    public void ReadingInventory_Parse_MalformedForms_ThrowsInvalidDataExceptionWithLineAndReason(string forms, string expected)
    {
        // Act
        var exception = Assert.Throws<InvalidDataException>(() => Parse(ValidReadings, forms));

        // Assert
        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves the messages never contain the offending data, only fixed text.</summary>
    [Fact]
    public void ReadingInventory_Parse_Malformed_MessageNeverContainsTheData()
    {
        // Arrange
        var forms = FormsHeader + "Sentinel\twind.air\torigin\n";

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => Parse(ValidReadings, forms));

        // Assert
        Assert.DoesNotContain("Sentinel", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves a form with more than 16 candidates is rejected at the seventeenth.</summary>
    [Fact]
    public void ReadingInventory_Parse_SeventeenCandidates_IsRejected()
    {
        // Arrange: 17 readings of one lemma, all candidates of the same form
        var readings = ReadingsHeader + string.Concat(Enumerable.Range(1, 17).Select(i => $"x.a{i}\tx\tNOUN\td\tactive\n"));
        var forms = FormsHeader + string.Concat(Enumerable.Range(1, 17).Select(i => $"x\tx.a{i}\torigin\n"));

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => Parse(readings, forms));

        // Assert
        Assert.Contains("forms.tsv line 18: the form has too many candidate readings", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves sixteen candidates are accepted.</summary>
    [Fact]
    public void ReadingInventory_Parse_SixteenCandidates_IsAccepted()
    {
        // Arrange
        var readings = ReadingsHeader + string.Concat(Enumerable.Range(1, 16).Select(i => $"x.a{i}\tx\tNOUN\td\tactive\n"));
        var forms = FormsHeader + string.Concat(Enumerable.Range(1, 16).Select(i => $"x\tx.a{i}\torigin\n"));

        // Act
        var inventory = Parse(readings, forms);

        // Assert
        Assert.Equal(16, inventory.CandidatesFor("x").Count);
    }

    /// <summary>Proves an over-long line is rejected without reading the rest of it.</summary>
    [Fact]
    public void ReadingInventory_Parse_OverLongLine_IsRejected()
    {
        // Arrange
        var readings = ReadingsHeader + "wind.air\twind\tNOUN\t" + new string('d', 1_100) + "\tactive\n";

        // Act
        var exception = Assert.Throws<InvalidDataException>(() => Parse(readings, ValidForms));

        // Assert
        Assert.Contains("readings.tsv line 2: the line is too long", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves more rows than the limit are rejected in both tables.</summary>
    [Fact]
    public void ReadingInventory_Parse_TooManyRows_IsRejected()
    {
        // Arrange: 5,001 readings rows, and 5,001 forms rows (each a distinct all-letter form)
        var readings = ReadingsHeader + string.Concat(Enumerable.Range(1, 5_001).Select(i => $"w.a{i}\tw\tNOUN\td\tactive\n"));
        var forms = FormsHeader + string.Concat(Enumerable.Range(1, 5_001).Select(i => $"{Letters(i)}\twind.air\tk\n"));

        // Act
        var readingsException = Assert.Throws<InvalidDataException>(() => Parse(readings, ValidForms));
        var formsException = Assert.Throws<InvalidDataException>(() => Parse(ValidReadings, forms));

        // Assert
        Assert.Contains("the table has too many rows", readingsException.Message, StringComparison.Ordinal);
        Assert.Contains("the table has too many rows", formsException.Message, StringComparison.Ordinal);
    }

    /// <summary>Proves the reading-id grammar accepts exactly two or three well-formed dot-separated segments.</summary>
    /// <param name="id">The candidate id.</param>
    /// <param name="valid">Whether it is valid.</param>
    [Theory]
    [InlineData("abstract.adj-noun", true)]
    [InlineData("a.b.c", true)]
    [InlineData("record", false)]
    [InlineData("a.b.c.d", false)]
    [InlineData("Record.noun", false)]
    [InlineData("record.", false)]
    [InlineData("a-.b", false)]
    [InlineData("\u0430.b", false)]
    public void ReadingIdSyntax_IsValid_Grammar_AcceptsOnlyWellFormedIds(string id, bool valid)
    {
        // Act / Assert
        Assert.Equal(valid, ReadingIdSyntax.IsValid(id));
    }

    /// <summary>Proves the id length limit is 64 characters.</summary>
    [Fact]
    public void ReadingIdSyntax_IsValid_LengthLimit_Is64()
    {
        // Arrange
        var atLimit = new string('a', 60) + ".bbb";
        var overLimit = new string('a', 61) + ".bbb";

        // Act / Assert
        Assert.Equal(64, atLimit.Length);
        Assert.True(ReadingIdSyntax.IsValid(atLimit));
        Assert.False(ReadingIdSyntax.IsValid(overLimit));
    }

    /// <summary>Proves the lookup behaves the same under cultures whose case rules differ (Turkish dotted I).</summary>
    [Fact]
    public void ReadingInventory_CandidatesFor_TurkishCulture_FoldsAsciiOnly()
    {
        // Arrange
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            // Act
            var upper = ReadingInventory.Default.CandidatesFor("RECORD");

            // Assert: ASCII capitals fold; the dotted capital I is not an ASCII letter and never matches
            Assert.Equal(["record.noun", "record.verb"], upper);
            Assert.Empty(ReadingInventory.Default.CandidatesFor("REC\u0130"));
            Assert.Empty(ReadingInventory.Default.CandidatesFor("m\u0130nd"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    ///     Writes a positive number as a string of lower-case letters (base 26), so each number is a distinct valid form.
    /// </summary>
    /// <param name="number">The number, at least 1.</param>
    /// <returns>The letters.</returns>
    private static string Letters(int number)
    {
        var letters = new System.Text.StringBuilder();
        while (number > 0)
        {
            number--;
            letters.Insert(0, (char)('a' + (number % 26)));
            number /= 26;
        }

        return letters.ToString();
    }

    /// <summary>
    ///     Parses two table texts.
    /// </summary>
    /// <param name="readings">The readings table text.</param>
    /// <param name="forms">The forms table text.</param>
    /// <param name="version">The version to assign.</param>
    /// <returns>The inventory.</returns>
    private static ReadingInventory Parse(string readings, string forms, int version = 1) =>
        ReadingInventory.Parse(new StringReader(readings), new StringReader(forms), version);

    /// <summary>
    ///     Proves the inventory tells an adjective reading from the others by its part-of-speech hint: a hint that is
    ///     <c>ADJ</c> alone or one tag of several (<c>ADJ|NOUN</c>) marks an adjective, any other hint does not.
    /// </summary>
    [Fact]
    public void ReadingInventory_IsAdjective_ReadsThePartOfSpeechHint()
    {
        // Arrange
        var inventory = ReadingInventory.Default;

        // Act
        bool Adjective(string id) => inventory.TryGetReadingIndex(id, out var index) && inventory.IsAdjective(index);

        // Assert
        Assert.True(Adjective("minute.tiny"));
        Assert.True(Adjective("close.adj-noun"));
        Assert.True(Adjective("content.satisfied"));
        Assert.False(Adjective("minute.time"));
        Assert.False(Adjective("close.verb"));
        Assert.False(Adjective("record.noun"));
    }

    /// <summary>
    ///     Proves the inventory tells an auxiliary reading from the others by its part-of-speech hint: <c>AUX|VERB</c> marks
    ///     an auxiliary (<c>do.verb</c>), a noun hint (<c>doe.plural</c>) or a hint without <c>AUX</c> does not, and a
    ///     hand-built table is read by the same rule.
    /// </summary>
    [Fact]
    public void ReadingInventory_IsAuxiliary_ReadsThePartOfSpeechHint()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var built = Parse(
            "reading_id\tlemma\tpos_hint\tdescription\tstatus\nmay.aux\tmay\tAUX\tcan\tactive\nmay.noun\tmay\tNOUN\tthe month\tactive\n",
            "form\treading_id\tkind\nmay\tmay.aux\textension\nmay\tmay.noun\textension\n");

        // Act
        bool Auxiliary(ReadingInventory source, string id) => source.TryGetReadingIndex(id, out var index) && source.IsAuxiliary(index);

        // Assert
        Assert.True(Auxiliary(inventory, "do.verb"));
        Assert.False(Auxiliary(inventory, "doe.plural"));
        Assert.False(Auxiliary(inventory, "minute.tiny"));
        Assert.False(Auxiliary(inventory, "record.verb"));
        Assert.True(Auxiliary(built, "may.aux"));
        Assert.False(Auxiliary(built, "may.noun"));
    }

    /// <summary>Proves a reading is a proper-name use exactly when its part-of-speech hint includes PROPN.</summary>
    [Fact]
    public void ReadingInventory_IsProperNoun_ReadsThePartOfSpeechHint()
    {
        // Arrange
        var inventory = ReadingInventory.Default;
        var built = Parse(
            "reading_id\tlemma\tpos_hint\tdescription\tstatus\nmay.name\tmay\tPROPN|NOUN\ta name\tactive\nmay.aux\tmay\tAUX\tcan\tactive\n",
            "form\treading_id\tkind\nmay\tmay.name\textension\nmay\tmay.aux\textension\n");

        // Act
        bool Proper(ReadingInventory source, string id) => source.TryGetReadingIndex(id, out var index) && source.IsProperNoun(index);

        // Assert
        Assert.True(Proper(inventory, "mobile.city"));
        Assert.True(Proper(inventory, "august.month"));
        Assert.False(Proper(inventory, "mobile.movable"));
        Assert.False(Proper(inventory, "august.majestic"));
        Assert.False(Proper(inventory, "present.verb"));
        Assert.True(Proper(built, "may.name"));
        Assert.False(Proper(built, "may.aux"));
    }

    /// <summary>Proves a form is the base form of a reading exactly when its text is the reading's lemma, never for an inflected form or a form of another lemma.</summary>
    [Fact]
    public void ReadingInventory_IsBaseForm_IsTrueOnlyForTheLemmaItself()
    {
        // Arrange
        var inventory = ReadingInventory.Default;

        // Act
        bool Base(string form, string id) =>
            inventory.TryFindForm(form, out var formIndex) && inventory.TryGetReadingIndex(id, out var index) && inventory.IsBaseForm(formIndex, index);

        // Assert
        Assert.True(Base("present", "present.verb"));
        Assert.True(Base("present", "present.adj-noun"));
        Assert.False(Base("presents", "present.verb"));
        Assert.False(Base("presents", "present.adj-noun"));
        Assert.True(Base("close", "close.adj-noun"));
        Assert.False(Base("wound", "wind.coil"));
        Assert.True(Base("wound", "wound.injury"));
    }
}
