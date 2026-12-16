using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     The facts the word rules of the decision table (groups T-09 to T-12 and T-14 to T-18) test: whether a word is a Roman numeral
///     that stays a letter, a shouted word of an ambiguous list, a text-speak form, an outline label, a bullet marker, a decade with an
///     apostrophe, and the symbol context of an operator or a hash. Each fact is a pure test over the <see cref="CueContext"/> or the
///     text of a piece that gives a condition of a rule its name, so a rule block of <see cref="DecisionTable"/> reads like the
///     catalog; a fact never builds a <see cref="Reading"/>. Stateless and thread-safe.
/// </summary>
internal static class WordFacts
{
    // ---- Roman numerals and words (T-09, T-10) ----------------------------------------------------------------------------

    /// <summary>
    ///     Tells whether a Roman numeral stays letters: a garment or product size (<c>size XL</c>, <c>XL shirt</c>) or a name whose letter stays a letter (<c>Malcolm X</c>, <c>Vitamin C</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the Roman piece.</param>
    /// <param name="context">The context the numeral stands in, or <see langword="null"/>.</param>
    /// <param name="lone">Whether the numeral is one letter.</param>
    internal static bool KeepsRomanLetters(CueContext cue, int index, RomanContextKind? context, bool lone) =>
        context == RomanContextKind.StaysLetters || (!lone && cue.NextIs(CueGroup.LabelNoun, index)) || (cue.Is(CueGroup.Size, index) && cue.IsExact(CueGroup.SizeHead, cue.Previous(index)));

    /// <summary>
    ///     Tells whether a Roman numeral is an outline label: it ends in a period and a capitalized word that is no initial follows, and no capital stands before it (<c>II. Methods</c>).
    ///     A lone C, D, L or M is a label only at the start of a sentence (<c>D. Methods</c>); after prose it is a letter name or an initial (<c>an unassuming D. But he</c>, <c>D. Harry</c>, R60).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the Roman piece.</param>
    internal static bool IsOutlineLabel(CueContext cue, int index)
    {
        var previous = cue.Previous(index);
        var next = WordReadings.WordAfter(cue, index + 2);
        var nextInitial = next >= 0 && cue[next].Length == 1 && WordReadings.PeriodEnd(cue, next) >= 0;
        return WordReadings.PeriodEnd(cue, index) >= 0 && next >= 0 && char.IsUpper(cue.Text[cue[next].Start]) && !nextInitial
            && (previous < 0 || !char.IsUpper(cue.Text[cue[previous].Start])) && !WordReadings.FollowsTitleOrInitial(cue, index)
            && (cue[index].Length > 1 || previous < 0 || cue.StartsSentence(index) || cue.Text[cue[index].Start] is not ('C' or 'D' or 'L' or 'M'));
    }

    /// <summary>
    ///     Tells whether a lone Roman letter after a ruler's name stands before a capitalized name (<c>Henry V Smith</c>, <c>Francis X Bushman</c>): the letter is an initial, no regnal number.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the Roman piece.</param>
    internal static bool IsInitialBeforeName(CueContext cue, int index)
    {
        var next = cue.Next(index);
        return cue[index].Length == 1 && WordReadings.IsNameWord(cue, next) && !cue.IsExact(CueGroup.NameSuffix, next);
    }

    /// <summary>
    ///     Tells whether a lower-case word of the letters i, v and x between parentheses is a subparagraph marker (<c>(iv)</c> in <c>(b)(5)(iv)</c>) that is read as a cardinal (R74):
    ///     a marker of two or more letters always is; a single letter is a numeral only in a chain of parenthesized groups (<c>(a)(i)</c>) or after a section word
    ///     (<c>paragraph (v)</c>), so the pronoun in <c>(i)</c> stays a word.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the word piece.</param>
    /// <param name="word">The word as written.</param>
    /// <param name="numeral">The value of the numeral.</param>
    internal static bool IsSubparagraphNumeral(CueContext cue, int index, string word, out int numeral)
    {
        numeral = 0;
        if (cue[index].Shape != PieceShape.Word || word.Length > 6 || index < 1 || index + 1 >= cue.Count || !word.All(c => c is 'i' or 'v' or 'x')
            || cue.SpanOf(index - 1)[0] != '(' || !cue.TouchesNext(index - 1) || cue.SpanOf(index + 1)[0] != ')' || !cue.TouchesNext(index) || !WordReadings.TryRoman(word, out numeral))
        {
            return false;
        }

        if (word.Length > 1)
        {
            return true;
        }

        var chained = (index >= 2 && cue.SpanOf(index - 2)[0] == ')' && cue.TouchesNext(index - 2)) || (index + 2 < cue.Count && cue.SpanOf(index + 2)[0] == '(' && cue.TouchesNext(index + 1));
        return chained || cue.PreviousIs(CueGroup.Section, index - 1);
    }

    /// <summary>
    ///     Tells whether the word before a numeral is a head word or series name whose numeral is a cardinal.
    /// </summary>
    internal static bool IsHeadNumeralBefore(CueContext cue, int index)
    {
        var before = index < 0 ? -1 : cue.Previous(index);
        return before >= 0 && cue[before].Shape == PieceShape.Roman && WordReadings.RomanContext(cue, before) is RomanContextKind.Head or RomanContextKind.Series;
    }

    /// <summary>
    ///     Tells whether a lower-case word is a Roman numeral after a head word or series name (<c>World War ii</c>); a lone <c>c</c>, <c>d</c>, <c>l</c> or <c>m</c> is a letter.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the word piece.</param>
    /// <param name="word">The word as written.</param>
    /// <param name="numeral">The value of the numeral.</param>
    internal static bool TryHeadNumeral(CueContext cue, int index, string word, out int numeral)
    {
        numeral = 0;
        return cue[index].Shape == PieceShape.Word && word.Length <= 8 && WordReadings.IsRomanLetters(word) && WordReadings.TryRoman(word, out numeral)
            && (word.Length > 1 || !"cdlmCDLM".Contains(word[0], StringComparison.Ordinal)) && WordReadings.RomanContext(cue, index) is RomanContextKind.Head or RomanContextKind.Series;
    }

    /// <summary>
    ///     Tells whether a length unit that counts a number is the piece <paramref name="before"/> a compass letter (<c>12 mi N</c>, <c>3 km S of</c>), which makes the letter a direction.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="before">The index of the piece before the letter; negative for none.</param>
    internal static bool IsDistanceBefore(CueContext cue, int before)
    {
        if (before < 0 || cue[before].Shape != PieceShape.Word || !cue.Data.GetUnits(cue.Word(before)).Any(unit => unit.Family == UnitFamily.Length))
        {
            return false;
        }

        var number = cue.Previous(before);
        return number >= 0 && char.IsAsciiDigit(cue.Text[cue[number].End - 1]);
    }

    /// <summary>
    ///     Tells whether a piece is a word-like piece that no sentence starts with: the noun a possessive owns (<c>NIST's Internet</c>, <c>NIST's post-quantum</c>, <c>EPA's 2016 finding</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece after the apostrophe s; negative for none.</param>
    internal static bool IsPossessedNoun(CueContext cue, int index) =>
        index >= 0 && cue[index].Shape is PieceShape.Word or PieceShape.Hyphenated or PieceShape.Camel or PieceShape.Capitals or PieceShape.Roman or PieceShape.Digits or PieceShape.Number or PieceShape.LetterDigit
        && !cue.StartsSentence(index);

    /// <summary>
    ///     Tells whether a piece is a city written in capitals (<c>GAITHERSBURG, Md.</c>, <c>SPRINGFIELD, IL 62704</c>): six or more capitals that no list names.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece; negative for none.</param>
    internal static bool IsShoutedCity(CueContext cue, int index) =>
        index >= 0 && cue[index].Shape == PieceShape.Capitals && cue[index].Length >= 6 && !cue.Data.TryGetAcronym(cue.Word(index), out _);

    /// <summary>
    ///     Tells whether a piece is a decimal number with exactly one fraction digit (<c>7.4</c>), as an earthquake magnitude is written.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    internal static bool IsOneDecimal(CueContext cue, int index)
    {
        var span = cue.SpanOf(index);
        return cue[index].Shape == PieceShape.Dotted && cue[index].PrefixLength == 0 && span.Length is 3 or 4 && span[^2] == '.' && span[..^2].IndexOfAnyExceptInRange('0', '9') < 0 && char.IsAsciiDigit(span[^1]);
    }

    /// <summary>
    ///     Tells whether the piece before a spaced dash is the one-decimal number after an <c>M</c> (<c>M 7.4 - 295 km</c>): the dash is a dash, no minus.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="number">The index of the piece before the dash; negative for none.</param>
    internal static bool IsMagnitudeBefore(CueContext cue, int number)
    {
        var letter = number < 0 ? -1 : cue.Previous(number);
        return letter >= 0 && IsOneDecimal(cue, number) && cue.Word(letter) == "M";
    }

    /// <summary>
    ///     Tells whether a piece is a lower-case Roman numeral of two or more letters (<c>xxiv</c>, <c>vi</c>), as the pages of a preface are numbered.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece; negative for none.</param>
    internal static bool IsLowerNumeral(CueContext cue, int index) =>
        index >= 0 && cue[index].Shape == PieceShape.Word && cue[index].Length >= 2 && char.IsAsciiLetterLower(cue.Text[cue[index].Start]) && WordReadings.TryRoman(cue.SpanOf(index), out _);

    /// <summary>
    ///     Tells whether "the" or a number (digits or a number word) stands before an ambiguous capital word, which makes it an initialism even in shouted text (R46).
    /// </summary>
    internal static bool IsLeadBefore(CueContext cue, int index)
    {
        var previous = cue.Previous(index);
        return previous >= 0 && (cue.Is(CueGroup.Article, previous) || cue.Is(CueGroup.NumberWord, previous) || char.IsAsciiDigit(cue.Text[cue[previous].Start]));
    }

    /// <summary>
    ///     Tells whether a word inside a shouted run is an ambiguous word of the acronym list that stays a word, unless "the" or a number precedes it (R46).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the word piece.</param>
    /// <param name="word">The word as written.</param>
    /// <param name="shouted">Whether the word stands inside a shouted run.</param>
    internal static bool IsShoutedAmbiguity(CueContext cue, int index, string word, bool shouted) =>
        shouted && cue.Data.TryGetAcronym(word, out var ambiguous) && ambiguous is { Ambiguous: true, Mode: AcronymMode.Letters } && !IsLeadBefore(cue, index);

    /// <summary>
    ///     Tells whether an all-capital word that is also a conjunction stands between two words (<c>tea OR coffee</c>, <c>A OR B</c>): the conjunction in capitals for emphasis, no state code or initialism.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the word piece.</param>
    /// <param name="word">The word as written.</param>
    internal static bool IsCapitalConjunction(CueContext cue, int index, string word) =>
        word.Length >= 2 && WordReadings.IsUpperLetters(word) && cue.Is(CueGroup.Conjunction, index) && cue.Previous(index) >= 0 && cue.Next(index) >= 0;

    /// <summary>
    ///     Tells whether a pair of capitals is an English function word that no list names as an initialism (<c>IN</c>, <c>ON</c>, <c>TO</c>), written in capitals for emphasis.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="word">The word as written.</param>
    internal static bool IsCapitalFunctionWord(CueContext cue, string word) =>
        word.Length == 2 && cue.Data.IsCue(CueGroup.FunctionWord, word, CuePosition.Either);

    /// <summary>
    ///     Tells whether a word of at most eight characters is on the chat list, read as letters in every case.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="word">The word as written.</param>
    /// <param name="chat">The list entry when the word is on the chat list.</param>
    internal static bool IsChatLetters(CueContext cue, string word, [NotNullWhen(true)] out AcronymInfo? chat)
    {
        chat = null;
        if (word.Length > 8 || !cue.Data.TryGetAcronym(word, out var found) || found is not { AnyCase: true, Mode: AcronymMode.Letters })
        {
            return false;
        }

        chat = found;
        return true;
    }

    /// <summary>
    ///     Tells whether a token is on the text-speak list and no identifier head stands before it (<c>gr8</c>, but not <c>Room 4U</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    /// <param name="word">The token as written.</param>
    /// <param name="speak">The list entry when the token is text-speak.</param>
    internal static bool IsTextSpeak(CueContext cue, int index, string word, [NotNullWhen(true)] out LetterCompoundInfo? speak)
    {
        speak = null;
        if (!cue.Data.TryGetLetterCompound(word, out var found) || found.Kind != LetterCompoundKind.Textspeak || cue.PreviousIs(CueGroup.LetterHead, index))
        {
            return false;
        }

        speak = found;
        return true;
    }

    /// <summary>
    ///     Tells whether a word is a lower-case unit symbol with no vowel (<c>kg</c>, <c>lb</c>, <c>kt</c>) that stands with no number: the unit's plural name,
    ///     or its singular name after <c>per</c> or an article (<c>per kg</c>, <c>the kg</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the word piece.</param>
    /// <param name="word">The word as written.</param>
    /// <param name="name">The name when the word is such a unit.</param>
    internal static bool IsBareUnit(CueContext cue, int index, string word, [NotNullWhen(true)] out string? name)
    {
        name = null;
        if (word.Length < 2 || !word.All(char.IsAsciiLetterLower) || word.AsSpan().IndexOfAny("aeiouy") >= 0 || !cue.Data.TryGetUnit(word, out var unit))
        {
            return false;
        }

        name = cue.PreviousIs(CueGroup.SingularUnit, index) ? unit.Singular : unit.Plural;
        return true;
    }

    /// <summary>
    ///     Tells whether a word is one letter outside ASCII (a Greek letter, <c>µ</c>) that the symbol table names.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="word">The word as written.</param>
    /// <param name="name">The name when the letter is listed.</param>
    internal static bool IsNamedLetterSymbol(CueContext cue, string word, [NotNullWhen(true)] out string? name)
    {
        name = null;
        return word.Length == 1 && !char.IsAscii(word[0]) && cue.Data.TryGetSymbol(word, SymbolContext.Any, out name);
    }

    // ---- Hyphens, marks and symbols (T-11, T-12) --------------------------------------------------------------------------

    /// <summary>
    ///     Tells whether a piece starts a line: the start of the text or a character after a line break.
    /// </summary>
    internal static bool StartsLine(CueContext cue, int index)
    {
        var piece = cue[index];
        return piece.Start == 0 || cue.Text[piece.Start - 1] == '\n';
    }

    /// <summary>
    ///     Tells whether a text is a bullet or heading marker: a run of hash signs, a star or a bullet.
    /// </summary>
    internal static bool IsBulletMarker(string text) =>
        text.All(c => c == '#') || text is "*" or "\u2022";

    /// <summary>
    ///     Tells whether the pieces on both sides of a hyphen end and start with a digit (<c>5 - 10</c>).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="before">The index of the piece before; negative for none.</param>
    /// <param name="after">The index of the piece after; negative for none.</param>
    internal static bool IsBetweenDigits(CueContext cue, int before, int after) =>
        before >= 0 && after >= 0 && char.IsAsciiDigit(cue.Text[cue[before].End - 1]) && char.IsAsciiDigit(cue.Text[cue[after].Start]);

    /// <summary>
    ///     Tells which row of the symbol table a lone <c>#</c> uses: after a number, before a number (or after an identifier head or before "of") or alone.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the <c>#</c> piece.</param>
    internal static SymbolContext HashContext(CueContext cue, int index)
    {
        var following = cue.Next(index);
        var before = cue.Previous(index);
        if (before >= 0 && char.IsAsciiDigit(cue.Text[cue[before].End - 1]))
        {
            return SymbolContext.AfterNumber;
        }

        var number = (following >= 0 && char.IsAsciiDigit(cue.Text[cue[following].Start])) || cue.PreviousIs(CueGroup.Identifier, index) || cue.Is(CueGroup.Of, index + 1);
        return number ? SymbolContext.BeforeNumber : SymbolContext.Alone;
    }

    /// <summary>
    ///     Tells whether a text is an emoji or other pictograph: every character is a symbol above the Latin range; a lone surrogate (enumerated as the replacement character) is malformed text, no pictograph.
    /// </summary>
    internal static bool IsPictograph(string text)
    {
        // The joiners, variation selectors, key cap marks and tag characters of an emoji sequence belong to it (R68)
        var pictograph = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (SpanClassifier.IsEmojiJoiner(rune.Value))
            {
                continue;
            }

            if (!(rune.Value is > 0xFF and not 0xFFFD && Rune.GetUnicodeCategory(rune) is UnicodeCategory.OtherSymbol or UnicodeCategory.ModifierSymbol))
            {
                return false;
            }

            pictograph = true;
        }

        return pictograph;
    }

    /// <summary>
    ///     Tells which row of the symbol table a spaced symbol uses: the operand row between numbers or single letters (and after a name before <c>≈</c>), the
    ///     before-number row before a number, the any row between words (<c>SELECT * FROM</c>), the alone row otherwise.
    /// </summary>
    internal static SymbolContext OperatorContext(CueContext cue, int index, string text)
    {
        var before = cue.Previous(index);
        var after = cue.Next(index);
        var operands = IsOperand(cue, before) && IsOperand(cue, after);
        var approximately = text == "\u2248" && before >= 0 && after >= 0 && !char.IsAsciiDigit(cue.Text[cue[before].Start]) && !(cue[before].Length > 1 && char.IsLower(cue.Text[cue[before].Start]));
        if (operands || approximately)
        {
            return SymbolContext.Operand;
        }

        if (after >= 0 && char.IsAsciiDigit(cue.Text[cue[after].Start]))
        {
            return SymbolContext.BeforeNumber;
        }

        // A symbol between words is spoken by its full name ("dollar sign") unless a noun that names it follows ("the $ sign", "the ¶ mark")
        if (before >= 0 && after >= 0)
        {
            return cue.Is(CueGroup.SymbolNoun, after) ? SymbolContext.Any : SymbolContext.Prose;
        }

        return SymbolContext.Alone;
    }

    /// <summary>Tells whether a piece is a number (also with a glued sign) or a single letter, an operand of an operator.</summary>
    internal static bool IsOperand(CueContext cue, int index) =>
        index >= 0 && (cue[index].PrefixLength > 0 || char.IsAsciiDigit(cue.Text[cue[index].Start]) || (cue[index].Length == 1 && char.IsLetter(cue.Text[cue[index].Start])));

    /// <summary>Tells whether the square bracket at an offset is one of a pair around one or two chunks with a letter and no link address after (<c>[RFC8446]</c>, <c>[ISO/ISC 10646]</c>), not a prose aside or a footnote number.</summary>
    internal static bool IsKeyBracket(string text, int offset)
    {
        var opening = text[offset] == '[';
        var open = opening ? offset : text.LastIndexOf('[', offset);
        var close = opening ? text.IndexOf(']', offset + 1) : offset;
        if (open < 0 || close < 0 || close - open > 60 || (close + 1 < text.Length && text[close + 1] == '('))
        {
            return false;
        }

        var inner = text.Substring(open + 1, close - open - 1);
        return inner.Length > 0 && inner.Any(char.IsLetter) && inner.Count(c => c == ' ') <= 1 && inner.IndexOfAny(['[', ']', '\n']) < 0 && !char.IsWhiteSpace(inner[0]) && !char.IsWhiteSpace(inner[^1]);
    }

    // ---- Dialects (T-14) --------------------------------------------------------------------------------------------------

    /// <summary>
    ///     Tells whether a mixed token is letters and periods with a run of periods in it or a leading period before capitals that are no listed code word (<c>.AVIATION</c>, <c>...said</c>; <c>.NET</c> is "dot net").
    /// </summary>
    internal static bool IsDottedProse(PieceShape shape, NormalizationData data, string text)
    {
        if (shape != PieceShape.Mixed || text.Length < 2 || !text.All(c => c == '.' || char.IsAsciiLetter(c)))
        {
            return false;
        }

        if (text.Contains("..", StringComparison.Ordinal))
        {
            return true;
        }

        return text[0] == '.' && WordReadings.IsUpperLetters(text.AsSpan(1)) && !data.TryGetCodeWord(text[1..], out _);
    }

    /// <summary>
    ///     Tells whether a text starts with a hyphen and a letter, a digit or another hyphen (<c>--force</c>, <c>-5</c>), as a flag does.
    /// </summary>
    internal static bool IsFlagText(string inner) =>
        inner.Length > 1 && inner[0] == '-' && (char.IsLetterOrDigit(inner[1]) || inner[1] == '-');

    /// <summary>
    ///     Tells whether a text starts with a digit or a vulgar fraction and contains a hyphen (<c>11-hour</c>, <c>2.5-inch</c>, <c>½-inch</c>).
    /// </summary>
    internal static bool IsNumberHyphenWord(string inner) =>
        (char.IsAsciiDigit(inner[0]) || NumericReadings.IsVulgar(inner[0]) || (inner.Length > 1 && inner[0] is 'v' && char.IsAsciiDigit(inner[1]))) && inner.Contains('-', StringComparison.Ordinal);

    // ---- Apostrophe s and letter-digit tokens (T-16, T-17) ----------------------------------------------------------------

    /// <summary>
    ///     Tells whether digits with an apostrophe s are a year from 1000 to 2099 (<c>1990's</c>).
    /// </summary>
    /// <param name="stem">The digits before the apostrophe.</param>
    internal static bool IsYearStem(string stem) =>
        stem.Length == 4 && int.TryParse(stem, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number is >= 1000 and <= 2099;

    /// <summary>
    ///     Tells whether digits are a decade: a two-digit tens number (<c>90</c>) or a year that ends in 0 (<c>1990</c>).
    /// </summary>
    /// <param name="stem">The digits before the apostrophe.</param>
    /// <param name="yearLike">Whether the digits are a year from 1000 to 2099.</param>
    internal static bool IsDecadeStem(string stem, bool yearLike) =>
        stem[^1] == '0' && ((stem.Length == 2 && stem[0] != '0') || yearLike);

    /// <summary>
    ///     Tells whether digits are a number of four or more digits with no leading zero that a possessive follows (<c>10000's</c>).
    /// </summary>
    /// <param name="stem">The digits before the apostrophe.</param>
    internal static bool IsPossessiveCardinal(string stem) =>
        stem.Length >= 4 && stem.Length <= Verbalizers.MaxCardinalDigits && stem[0] != '0';

    /// <summary>
    ///     Tells whether a standalone <c>--</c> is a typed em dash of prose: exactly two hyphens with a space on both sides and a word on each side, and no
    ///     command context (a backtick span, or a command name within three words before it as in <c>git checkout -- file.txt</c>, where it ends the options).
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the hyphen run.</param>
    /// <returns><see langword="true"/> for a dash that reads as a pause.</returns>
    internal static bool IsProseDash(CueContext cue, int index) =>
        cue[index].Length == 2 && index > 0 && index + 1 < cue.Count && !cue.TouchesNext(index - 1) && !cue.TouchesNext(index)
        && !IsInsideBackticks(cue, index) && !FollowsCommandWord(cue, index);

    /// <summary>
    ///     Tells whether an odd number of backticks stands before a piece in the preceding stretch of text, so the piece lies inside a code span.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    private static bool IsInsideBackticks(CueContext cue, int index)
    {
        const int BacktickWindow = 200;
        var start = Math.Max(0, cue[index].Start - BacktickWindow);
        return cue.Text.AsSpan(start, cue[index].Start - start).Count('`') % 2 == 1;
    }

    /// <summary>
    ///     Tells whether a command name stands within three words before a piece in the same sentence.
    /// </summary>
    /// <param name="cue">The context of the pass.</param>
    /// <param name="index">The index of the piece.</param>
    private static bool FollowsCommandWord(CueContext cue, int index)
    {
        var word = cue.Previous(index);
        for (var hops = 0; hops < 3 && word >= 0; hops++)
        {
            if (cue.Is(CueGroup.Command, word))
            {
                return true;
            }

            word = cue.StartsSentence(word) ? -1 : cue.Previous(word);
        }

        return false;
    }

    /// <summary>
    ///     Tells whether a token is a decade written with an apostrophe in front (<c>'90s</c>, <c>'60's</c>).
    /// </summary>
    internal static bool IsApostropheDecade(string token) =>
        token.Length >= 4 && token[0] is '\'' or '\u2019' or '\u2018' && char.IsAsciiDigit(token[1]) && char.IsAsciiDigit(token[2])
        && token[3..] is "s" or "S" or "'s" or "\u2019s";
}
