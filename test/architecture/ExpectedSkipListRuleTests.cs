// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Architecture;

/// <summary>
/// Guards the expected-skip list of the Berth tests, which the CI workflows compare with the skipped tests of a run, and
/// proves that the rule can fail. Only a run finds an unlisted skip; this rule finds a broken or outdated line, also one
/// for a host that the CI does not use.
/// </summary>
public class ExpectedSkipListRuleTests
{
	private const string LIST = "test/berth/expected-skips.txt";

	private const string SOURCE = """
		namespace GoldBull.Sample.Tests;

		public static class Outer
		{
			public sealed class Inner
			{
				[Theory]
				public async Task Method(bool row)
				{
				}
			}
		}
		""";

	private static readonly string[] _runtimes = ["docker", "nerdctl", "wslc", "wsl", "windows"];

	/// <summary>
	/// Verifies that every line of the list names a test of <c>test/berth/</c>, a runtime and a reason, and appears once.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExpectedSkips_ShouldNameATestARuntimeAndAReason()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		string[] lines = File.ReadAllLines(Path.Combine(root, LIST));
		List<string> sources =
		[
			.. RepositoryFiles
				.Enumerate(root, "test/berth")
				.Where(static path => path.EndsWith(".cs", StringComparison.Ordinal))
				.Select(path => RepositoryFiles.ReadText(root, path) ?? string.Empty)
		];

		// Act
		List<string> violations = FindProblems(lines, sources);

		// Assert
		Assert.NotEmpty(sources);
		Assert.Contains(lines, static line => line.Contains('|', StringComparison.Ordinal) && !line.StartsWith('#'));
		Assert.True(violations.Count == 0, ViolationMessage.Describe($"Broken lines of {LIST}", violations));
	}

	/// <summary>
	/// Control: comments, empty lines and a data row of a nested test are accepted.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ListRule_ShouldAcceptADeclaredTest()
	{
		// Arrange
		string[] lines = ["# comment", "", "GoldBull.Sample.Tests.Outer+Inner.Method(row: True) | wslc | Why."];

		// Act
		List<string> violations = FindProblems(lines, [SOURCE]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a line with a missing field, an unknown runtime or a test that is not declared is reported.
	/// </summary>
	/// <param name="line">The broken line.</param>
	[Theory]
	[InlineData("GoldBull.Sample.Tests.Outer+Inner.Method | docker")]
	[InlineData("GoldBull.Sample.Tests.Outer+Inner.Method | docker | ")]
	[InlineData("GoldBull.Sample.Tests.Outer+Inner.Method | podman | Why.")]
	[InlineData("GoldBull.Sample.Tests.Outer+Inner.Renamed | docker | Why.")]
	[InlineData("GoldBull.Sample.Tests.Outer+Gone.Method | docker | Why.")]
	[InlineData("GoldBull.Sample.Tests.Unit.Outer+Inner.Method | docker | Why.")]
	[InlineData("Method | docker | Why.")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ListRule_ShouldReportABrokenLine(string line)
	{
		// Act
		List<string> violations = FindProblems([line], [SOURCE]);

		// Assert
		Assert.Single(violations);
	}

	/// <summary>
	/// Control: a test listed twice for one runtime is reported.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ListRule_ShouldReportARepeatedLine()
	{
		// Arrange
		string line = "GoldBull.Sample.Tests.Outer+Inner.Method | docker | Why.";

		// Act
		List<string> violations = FindProblems([line, line], [SOURCE]);

		// Assert
		Assert.Single(violations);
	}

	private static List<string> FindProblems(string[] lines, List<string> sources)
	{
		List<string> problems = [];
		HashSet<string> seen = new(StringComparer.Ordinal);

		for (int index = 0; index < lines.Length; index++)
		{
			string line = lines[index];
			if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
			{
				continue;
			}

			string[] fields = line.Split('|', StringSplitOptions.TrimEntries);
			if (fields.Length != 3 || fields.Any(string.IsNullOrEmpty))
			{
				problems.Add($"line {index + 1}: not 'test name | runtime | reason'");
			}
			else if (!_runtimes.Contains(fields[1], StringComparer.Ordinal))
			{
				problems.Add($"line {index + 1}: unknown runtime '{fields[1]}'");
			}
			else if (!seen.Add($"{fields[0]}|{fields[1]}"))
			{
				problems.Add($"line {index + 1}: listed twice for '{fields[1]}'");
			}
			else if (!IsDeclared(fields[0], sources))
			{
				problems.Add($"line {index + 1}: no test '{fields[0]}'");
			}
		}

		return problems;
	}

	// A test name is 'namespace.Type+Nested.Method(arguments)'; one file has to declare all of its parts.
	private static bool IsDeclared(string testName, List<string> sources)
	{
		string[] parts = testName.Split('(')[0].Split('.');
		if (parts.Length < 3)
		{
			return false;
		}

		List<string> patterns =
		[
			$@"\bnamespace\s+{Regex.Escape(string.Join('.', parts[..^2]))}\s*[;{{\r\n]",
			.. parts[^2].Split('+').Select(static type => $@"\bclass\s+{Regex.Escape(type)}\b"),
			$@"\s{Regex.Escape(parts[^1])}\s*\("
		];

		return sources.Any(source => patterns.TrueForAll(
			pattern => Regex.IsMatch(source, pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5))));
	}
}
