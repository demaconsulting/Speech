using System.Text.RegularExpressions;

namespace DemaConsulting.Speech.Text.En.Tests.NormalizationSubsystem;

/// <summary>
///     Keeps the specification (<c>data/normalization-examples/IDEAS.md</c>) and the code of the normalizer from drifting apart: every rule of the
///     decision table of IDEAS.md exists in the code, every rule id the code uses exists in IDEAS.md, and every idea id that the code or the
///     examples corpus names exists in IDEAS.md.
/// </summary>
public sealed partial class SpecConsistencyTests
{
    /// <summary>The path of the specification folder below the repository root.</summary>
    private static readonly string[] SpecPath = ["data", "normalization-examples"];

    /// <summary>The path of the normalizer source folder below the repository root.</summary>
    private static readonly string[] SourcePath = ["src", "DemaConsulting.Speech.Text.En", "NormalizationSubsystem"];

    /// <summary>The ids the code uses that are no rule of the decision table: the prepare stage (<c>P-nn</c>) and a directive (<c>D-0</c>).</summary>
    private static readonly string[] NonTableRuleIds = ["D-0"];

    /// <summary>Proves every numbered rule of the decision table of IDEAS.md (and every group's default) is written in the code as a rule id.</summary>
    [Fact]
    public void SpecConsistency_DecisionTable_EveryRuleOfIdeasExistsInTheCode()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var specRules = ReadSpecRules(Path.Combine([root, .. SpecPath, "IDEAS.md"]));
        var specDefaults = specRules.Where(rule => rule.EndsWith(".default", StringComparison.Ordinal)).Select(rule => (Default: rule, Numbered: LastRuleOf(specRules, rule))).ToList();
        var codeIds = ReadCodeRuleIds(root);

        // Act
        // The last rule of a group is its default: the code may write it as <c>T-nn.default</c> or with its number
        var missing = specRules.Where(rule => !codeIds.Contains(rule) && !specDefaults.Any(pair => pair.Numbered == rule && codeIds.Contains(pair.Default))).ToList();

        // Assert
        Assert.True(specRules.Count >= 130, $"IDEAS.md lists only {specRules.Count} rule ids");
        missing.RemoveAll(rule => rule.EndsWith(".default", StringComparison.Ordinal) && specDefaults.Any(pair => pair.Default == rule && codeIds.Contains(pair.Numbered)));
        Assert.True(missing.Count == 0, "rules of IDEAS.md that no code mentions: " + string.Join(' ', missing));
    }

    /// <summary>Proves every decision-table rule id that the code writes (a comment or a string) is a rule of IDEAS.md.</summary>
    [Fact]
    public void SpecConsistency_DecisionTable_EveryRuleIdOfTheCodeIsARuleOfIdeas()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var specRules = ReadSpecRules(Path.Combine([root, .. SpecPath, "IDEAS.md"]));

        // Act
        var unknown = ReadCodeRuleIds(root).Where(id => !specRules.Contains(id) && !NonTableRuleIds.Contains(id) && !id.StartsWith("P-", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();

        // Assert
        Assert.True(unknown.Count == 0, "rule ids of the code that IDEAS.md does not list: " + string.Join(' ', unknown));
    }

    /// <summary>Proves every idea id named by the code or by the <c>ideas</c> column of the examples corpus is an idea of IDEAS.md.</summary>
    [Fact]
    public void SpecConsistency_Ideas_EveryIdeaIdOfTheCodeAndTheCorpusIsAnIdeaOfIdeas()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var ideas = IdeaHeading().Matches(File.ReadAllText(Path.Combine([root, .. SpecPath, "IDEAS.md"]))).Select(match => match.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Path.Combine([root, .. SourcePath]), "*.cs"))
        {
            named.UnionWith(IdeaId().Matches(File.ReadAllText(file)).Select(match => match.Value));
        }

        foreach (var line in File.ReadLines(Path.Combine([root, .. SpecPath, "examples.tsv"])).Skip(1))
        {
            named.UnionWith(IdeaId().Matches(line.Split('\t')[9]).Select(match => match.Value));
        }

        // Act
        var unknown = named.Where(id => !ideas.Contains(id) && id != "I-00").Order(StringComparer.Ordinal).ToList();

        // Assert
        Assert.True(ideas.Count >= 67, $"IDEAS.md lists only {ideas.Count} ideas");
        Assert.True(unknown.Count == 0, "idea ids that IDEAS.md does not define: " + string.Join(' ', unknown));
    }

    /// <summary>Proves the holdout file lists existing, unique example ids and about ten percent of the corpus (rows kept out of tuning).</summary>
    [Fact]
    public void SpecConsistency_Holdout_IdsAreUniqueExistingExamplesOfAboutTenPercent()
    {
        // Arrange
        var root = FindRepositoryRoot();
        var ids = File.ReadLines(Path.Combine([root, .. SpecPath, "examples.tsv"])).Skip(1).Where(line => line.Length > 0).Select(line => line.Split('\t')[0]).ToHashSet(StringComparer.Ordinal);
        var holdout = File.ReadAllLines(Path.Combine([root, .. SpecPath, "holdout.tsv"])).Where(line => line.Length > 0 && line[0] != '#' && line != "id").ToList();

        // Assert
        Assert.Equal(holdout.Count, holdout.Distinct(StringComparer.Ordinal).Count());
        Assert.All(holdout, id => Assert.Contains(id, ids));
        Assert.InRange(holdout.Count * 100.0 / ids.Count, 9.5, 10.5);
    }

    /// <summary>Reads the rule ids of the decision table of IDEAS.md: <c>T-gg.n</c> for each numbered rule of a group, and <c>T-gg.default</c> for its last rule.</summary>
    /// <param name="path">The path of IDEAS.md.</param>
    /// <returns>The rule ids.</returns>
    private static HashSet<string> ReadSpecRules(string path)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        string? group = null;
        var last = 0;
        foreach (var line in File.ReadLines(path))
        {
            var heading = GroupHeading().Match(line);
            if (heading.Success || line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (group is not null && last > 0)
                {
                    ids.Add($"{group}.default");
                }

                group = heading.Success ? heading.Groups[1].Value : null;
                last = 0;
                continue;
            }

            var rule = group is null ? Match.Empty : NumberedRule().Match(line);
            if (rule.Success)
            {
                last = int.Parse(rule.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                ids.Add($"{group}.{last}");
            }
        }

        if (group is not null && last > 0)
        {
            ids.Add($"{group}.default");
        }

        return ids;
    }

    /// <summary>Gets the numbered id of the last rule of the group that a default id (<c>T-03.default</c>) names.</summary>
    /// <param name="specRules">The rule ids of the specification.</param>
    /// <param name="defaultId">The default id.</param>
    /// <returns>The id with the highest number in the group.</returns>
    private static string LastRuleOf(HashSet<string> specRules, string defaultId)
    {
        var group = defaultId[..defaultId.IndexOf('.', StringComparison.Ordinal)];
        return specRules.Where(rule => rule.StartsWith(group + ".", StringComparison.Ordinal) && !rule.EndsWith(".default", StringComparison.Ordinal))
            .MaxBy(rule => int.Parse(rule[(group.Length + 1)..], System.Globalization.CultureInfo.InvariantCulture))!;
    }

    /// <summary>Reads every decision-table rule id the normalizer source mentions (comments and strings).</summary>
    /// <param name="root">The repository root.</param>
    /// <returns>The ids, such as <c>T-03.6</c> and <c>T-10.default</c>.</returns>
    private static HashSet<string> ReadCodeRuleIds(string root)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Path.Combine([root, .. SourcePath]), "*.cs"))
        {
            ids.UnionWith(RuleId().Matches(File.ReadAllText(file)).Select(match => match.Value));
        }

        return ids;
    }

    /// <summary>Finds the repository root by walking up from the test assembly's folder to the specification folder.</summary>
    /// <returns>The repository root.</returns>
    /// <exception cref="FileNotFoundException">No parent folder holds the specification.</exception>
    private static string FindRepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine([folder.FullName, .. SpecPath, "IDEAS.md"])))
            {
                return folder.FullName;
            }
        }

        throw new FileNotFoundException("IDEAS.md was not found above " + AppContext.BaseDirectory);
    }

    /// <summary>Matches a group heading of the decision table, <c>### T-03 Dotted digit groups</c>.</summary>
    /// <returns>The pattern; group 1 is the group id.</returns>
    [GeneratedRegex(@"^### (T-\d\d) ", RegexOptions.CultureInvariant)]
    private static partial Regex GroupHeading();

    /// <summary>Matches a numbered rule line, <c>6. Three groups ...</c>.</summary>
    /// <returns>The pattern; group 1 is the rule number.</returns>
    [GeneratedRegex(@"^(\d+)\. ", RegexOptions.CultureInvariant)]
    private static partial Regex NumberedRule();

    /// <summary>Matches an idea heading, <c>### I-19 Version</c>.</summary>
    /// <returns>The pattern; group 1 is the idea id.</returns>
    [GeneratedRegex(@"^### (I-\d\d) ", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex IdeaHeading();

    /// <summary>Matches a decision-table rule id written in the code.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"\bT-\d\d\.(\d+|default)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RuleId();

    /// <summary>Matches an idea id.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"\bI-\d\d\b", RegexOptions.CultureInvariant)]
    private static partial Regex IdeaId();
}
