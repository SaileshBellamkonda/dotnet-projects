// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
	/// The folders whose <c>.yml</c> files run actions, relative to the repository root.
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
			.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.yml", SearchOption.AllDirectories))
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
	/// Matches a trimmed line that runs an action.
	/// </summary>
	/// <returns>The expression.</returns>
	[GeneratedRegex(@"^(-\s+)?uses:", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex UsesLine();

	/// <summary>
	/// Matches a local action, or an action named by 40 hex characters and followed by <c># vN</c> or <c># vN.N.N</c>.
	/// </summary>
	/// <returns>The expression.</returns>
	[GeneratedRegex(@"^(-\s+)?uses:\s+(\./\S*|[^\s@]+@[0-9a-fA-F]{40}\s+#\s*v\d+(\.\d+\.\d+)?$)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
	private static partial Regex PinnedOrLocalLine();
}
