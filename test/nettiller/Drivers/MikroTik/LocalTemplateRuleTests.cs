// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.MikroTik;

/// <summary>
/// The rule about the vendored templates that were changed by hand after their conversion. Such a template says so in the second line of its header, with the words <c>modified for</c>, and <c>templates/LOCAL_TEMPLATES</c>
/// lists it. A re-sync writes the converted file over it, header and all, so a listed template without the words is a change that has to be applied again.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LocalTemplateRuleTests
{
	private const string LIST_FILE = "LOCAL_TEMPLATES";

	private const string MARKER = "modified for";

	private const string SOLUTION_FILE = "dotnet-projects.slnx";

	private const string TEMPLATES_FOLDER = "src/nettiller/Drivers/MikroTik/templates";

	private const string CHANGED = "# Changed: converted to the TextExtract template syntax; modified for RouterOS 7.23 (the date).";

	private const string CONVERTED = "# Changed: converted to the TextExtract template syntax; otherwise unmodified.";

	/// <summary>
	/// Verifies that the MikroTik templates and their list agree.
	/// </summary>
	[Fact]
	public void TheMikroTikTemplates_AndTheListOfTheChangedOnes_Agree()
	{
		// Arrange
		string folder = Path.Combine(RepositoryRoot(), TEMPLATES_FOLDER);
		(string Name, string HeaderLine)[] templates = [.. Directory.GetFiles(folder, "*.textextract").Select(static path => (Path.GetFileName(path), File.ReadLines(path).ElementAtOrDefault(1) ?? string.Empty))];

		// Act
		List<string> violations = Violations(templates, ListedNames(File.ReadLines(Path.Combine(folder, LIST_FILE))));

		// Assert
		Assert.NotEmpty(templates);
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the list holds the name before the first number sign of each line, and that blank lines and comment lines name nothing.
	/// </summary>
	[Fact]
	public void TheList_IsReadWithoutItsCommentsAndReasons()
	{
		// Act
		string[] names = ListedNames(["# A comment.", string.Empty, "a.textextract  # the date", "   ", "b.textextract"]);

		// Assert
		Assert.Equal(["a.textextract", "b.textextract"], names);
	}

	/// <summary>
	/// Verifies that a template that says it was changed and is not listed breaks the rule.
	/// </summary>
	[Fact]
	public void TheRule_FindsAChangedTemplateThatIsNotListed()
	{
		// Act
		List<string> violations = Violations([("a.textextract", CHANGED), ("b.textextract", CONVERTED)], []);

		// Assert
		Assert.StartsWith("a.textextract: its header says it was changed", Assert.Single(violations), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a listed template whose header is the one of the converter again, as after a re-sync, breaks the rule.
	/// </summary>
	[Fact]
	public void TheRule_FindsAListedTemplateThatLostItsChange()
	{
		// Act
		List<string> violations = Violations([("a.textextract", CONVERTED)], ["a.textextract"]);

		// Assert
		Assert.StartsWith("a.textextract: listed, and its header has no change notice", Assert.Single(violations), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a listed name without a template breaks the rule.
	/// </summary>
	[Fact]
	public void TheRule_FindsAListedNameWithoutATemplate()
	{
		// Act
		List<string> violations = Violations([("a.textextract", CHANGED)], ["a.textextract", "gone.textextract"]);

		// Assert
		Assert.StartsWith("gone.textextract: listed, and the folder holds no such template", Assert.Single(violations), StringComparison.Ordinal);
	}

	private static string[] ListedNames(IEnumerable<string> lines) =>
		[.. lines.Select(static line => line.Split('#')[0].Trim()).Where(static name => name.Length > 0)];

	private static List<string> Violations(IReadOnlyCollection<(string Name, string HeaderLine)> templates, IReadOnlyCollection<string> listed)
	{
		List<string> violations = [];

		foreach ((string name, string headerLine) in templates)
		{
			bool changed = headerLine.Contains(MARKER, StringComparison.Ordinal);

			if (changed && !listed.Contains(name))
			{
				violations.Add($"{name}: its header says it was changed, and {LIST_FILE} does not list it.");
			}
			else if (!changed && listed.Contains(name))
			{
				violations.Add($"{name}: listed, and its header has no change notice. A re-sync wrote the converted file over it: apply the change again from the git history.");
			}
		}

		violations.AddRange(listed.Where(name => !templates.Any(template => template.Name == name)).Select(static name => $"{name}: listed, and the folder holds no such template."));
		return violations;
	}

	private static string RepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, SOLUTION_FILE)))
			{
				return directory.FullName;
			}
		}

		throw new InvalidOperationException($"The repository root ({SOLUTION_FILE}) was not found above the test binaries.");
	}
}
