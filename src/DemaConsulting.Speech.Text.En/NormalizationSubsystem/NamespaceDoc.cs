namespace DemaConsulting.Speech.Text.En.NormalizationSubsystem;

/// <summary>
///     English text normalization for DemaConsulting.Speech: replacement-span descriptions that
///     say how a span of the original text is spoken (an abbreviation in full, a symbol as
///     words, an initialism letter by letter) without ever rewriting the text itself.
/// </summary>
/// <remarks>
///     The subsystem is internal apart from two small vocabularies,
///     <see cref="NormalizationKind"/> and <see cref="CliticKind"/>, which the public analysis
///     result reports. <c>EnglishTextAnalyzer</c> (in the analysis subsystem) drives it: it hands
///     the normalizer the tokens of the text and turns the aligned result into <c>en.norm</c>
///     annotations and reconciled sentence breaks. One pass reads the text: the prepare stage folds look-alike
///     characters, the span classifier gives every piece of text a shape, the cue context supplies the words around
///     it, and the decision table (the ordered rules of <c>data/normalization-examples/IDEAS.md</c>) decides the
///     reading, which the word lists and the verbalizers turn into spoken words. Numbers, dates and times, currency,
///     units, symbols, abbreviations, initialisms, Roman numerals, web addresses and code-like tokens are read this way
///     (heteronym readings are produced by the heteronym subsystem, not by normalization). Host-supplied pronunciation
///     overrides are resolved to per-token directives by the analysis subsystem and applied here
///     before every built-in rule; letter-name replacements (initialisms, initials, meridiems)
///     are marked spelled and become <c>en.spell</c> annotations.
/// </remarks>
internal static class NamespaceDoc
{
}
