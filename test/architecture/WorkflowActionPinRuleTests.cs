// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.RegularExpressions;

namespace GoldBull.Architecture;

/// <summary>
/// Guards that the workflows and composite actions name every third-party action by its commit.
/// </summary>
/// <remarks>
/// A tag or a branch can be moved to other code. A full commit cannot, and the version comment after it tells a reader
/// and Dependabot which release the commit is.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public partial class WorkflowActionPinRuleTests
{
	/// <summary>
	/// The expression for the text up to and including a <c>uses</c> key.
	/// </summary>
	private const string USES_KEY = @"((-\s+)?|.*[{,]\s*)(?<quote>[""']?)uses\k<quote>\s*:";

	/// <summary>
	/// The folders whose <c>.yml</c> and <c>.yaml</c> files run actions, relative to the repository root.
	/// </summary>
	private static readonly string[] SCANNED_FOLDERS = [".github/workflows", ".github/actions"];

	/// <summary>
	/// Verifies that every action of the real workflows and composite actions is pinned.
	/// </summary>
	[Fact]
	public void Actions_OfTheRealWorkflows_ArePinnedByCommit()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<string> files = [.. SCANNED_FOLDERS
			.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*", SearchOption.AllDirectories))
			.Where(IsYamlFile)
			// The packages an action installs for its own build are not committed.
			.Where(static file => !file.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
			.Order(StringComparer.Ordinal)];

		// Act
		List<string> violations = [.. files.SelectMany(file => FindViolations(File.ReadAllText(file), Path.GetRelativePath(root, file).Replace('\\', '/')))];

		// Assert
		Assert.NotEmpty(files);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Actions not pinned by a commit with a version comment", violations));
	}

	/// <summary>
	/// Verifies that a tag, a short commit and a commit without a version comment are reported, and that pinned and local
	/// actions are not.
	/// </summary>
	[Fact]
	public void Rule_ReportsOnlyTheUnpinnedLines()
	{
		// Arrange
		const string commit = "0123456789abcdef0123456789abcdef01234567";
		string yaml = string.Join(
			"\r\n",
			$"      - uses: actions/checkout@{commit} # v7",
			$"        uses: github/codeql-action/init@{commit} # v4.1.2",
			"      - uses: ./.github/actions/fetch-build",
			"      - uses: actions/cache@v6",
			$"      - uses: actions/cache@{commit[..7]} # v6",
			$"      - uses: actions/cache@{commit}");

		// Act
		List<string> violations = FindViolations(yaml, "w.yml");

		// Assert
		Assert.Equal(
			[
				"w.yml:4: - uses: actions/cache@v6",
				$"w.yml:5: - uses: actions/cache@{commit[..7]} # v6",
				$"w.yml:6: - uses: actions/cache@{commit}",
			],
			violations);
	}

	/// <summary>
	/// Verifies that the other ways YAML writes a <c>uses</c> key are checked like the usual one.
	/// </summary>
	[Fact]
	public void Rule_ChecksFlowStyleAndQuotedAndSpacedKeys()
	{
		// Arrange
		const string commit = "0123456789abcdef0123456789abcdef01234567";
		string yaml = string.Join(
			"\n",
			"      - { uses: actions/cache@v6 }",
			"      - { name: x, uses: actions/cache@v6 }",
			"      - \"uses\": actions/cache@v6",
			"      - 'uses': actions/cache@v6",
			"      - uses : actions/cache@v6",
			"      - uses: \"actions/cache@v6\"",
			$"      - {{ uses: actions/cache@{commit} }}",
			$"      - {{ uses: actions/cache@{commit}0 }} # v6",
			$"      - {{ uses: actions/cache@{commit} }} # v6",
			$"      - \"uses\": \"actions/cache@{commit}\" # v6",
			$"      - uses : actions/cache@{commit} # v6",
			"      - { uses: ./.github/actions/fetch-build }",
			"      # - { uses: actions/cache@v6 }");

		// Act
		List<string> violations = FindViolations(yaml, "w.yml");

		// Assert
		Assert.Equal(Enumerable.Range(1, 8), violations.Select(static violation => int.Parse(violation.Split(':')[1], CultureInfo.InvariantCulture)));
	}

	/// <summary>
	/// Verifies that both YAML extensions are scanned.
	/// </summary>
	/// <param name="path">A file path.</param>
	/// <param name="expected">Whether the rule reads the file.</param>
	[Theory]
	[InlineData("a/action.yml", true)]
	[InlineData("a/action.yaml", true)]
	[InlineData("a/readme.md", false)]
	public void Rule_ScansBothYamlExtensions(string path, bool expected)
	{
		ArgumentNullException.ThrowIfNull(path);
		Assert.Equal(expected, IsYamlFile(path));
	}

	/// <summary>
	/// Reports whether the rule reads a file.
	/// </summary>
	/// <param name="path">The file path.</param>
	/// <returns><see langword="true"/> for a YAML file.</returns>
	private static bool IsYamlFile(string path)
		=> path.EndsWith(".yml", StringComparison.Ordinal) || path.EndsWith(".yaml", StringComparison.Ordinal);

	/// <summary>
	/// Names the lines of a workflow or composite action that use an action without pinning it.
	/// </summary>
	/// <param name="yamlText">The content of the file.</param>
	/// <param name="path">The path to report.</param>
	/// <returns>One <c>path:line: text</c> entry for each unpinned line.</returns>
	private static List<string> FindViolations(string yamlText, string path)
		=> [.. yamlText.Split('\n')
			.Select(static (line, index) => (Text: line.Trim(), Number: index + 1))
			.Where(static line => UsesLine().IsMatch(line.Text) && !PinnedOrLocalLine().IsMatch(line.Text))
			.Select(line => $"{path}:{line.Number}: {line.Text}")];

	/// <summary>
	/// Matches a trimmed line that runs an action: a <c>uses</c> key, plain or quoted, at the start of a step or inside a
	/// flow mapping. A comment line does not match.
	/// </summary>
	/// <returns>The expression.</returns>
	[GeneratedRegex("^(?!#)" + USES_KEY, RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex UsesLine();

	/// <summary>
	/// Matches a local action, or an action named by 40 hex characters on a line that ends with <c># vN</c> or
	/// <c># vN.N.N</c>.
	/// </summary>
	/// <returns>The expression.</returns>
	[GeneratedRegex(
		"^(?!#)" + USES_KEY + @"\s*[""']?(\./|[^\s@""',{}]+@[0-9a-fA-F]{40}(?=[\s""',}])[""']?(\s*[,}][^#]*)?\s+#\s*v\d+(\.\d+\.\d+)?$)",
		RegexOptions.ExplicitCapture,
		matchTimeoutMilliseconds: 1000)]
	private static partial Regex PinnedOrLocalLine();
}
