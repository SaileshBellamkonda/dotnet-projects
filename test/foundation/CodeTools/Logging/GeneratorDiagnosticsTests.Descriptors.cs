// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace GoldBull.CodeTools.Logging;

public sealed partial class GeneratorDiagnosticsTests
{
	#region Descriptors and the release file

	/// <summary>
	/// Every descriptor is listed in the release file with the same severity, category and title.
	/// </summary>
	[Fact]
	public void Descriptors_AreAllListedInTheReleaseFile()
	{
		// Arrange
		Dictionary<string, ReleaseRow> rows = ReadReleaseRows().ToDictionary(row => row.Id, StringComparer.Ordinal);

		// Act & Assert
		foreach (DiagnosticDescriptor descriptor in Descriptors())
		{
			Assert.True(rows.ContainsKey(descriptor.Id), descriptor.Id + " is not in " + RELEASES_FILE);

			ReleaseRow row = rows[descriptor.Id];
			Assert.Equal(descriptor.DefaultSeverity.ToString(), row.Severity);
			Assert.Equal(descriptor.Category, row.Category);
			Assert.Equal(descriptor.Title.ToString(CultureInfo.InvariantCulture), row.Notes);
		}
	}

	/// <summary>
	/// Every descriptor links to the diagnostics section of the documentation and carries, as its description, the row of the table
	/// there without its code formatting, so the explanation in an IDE is the one in the documentation.
	/// </summary>
	[Fact]
	public void Descriptors_LinkToTheDocumentationAndRepeatItsRow()
	{
		// Arrange
		Dictionary<string, string> rows = RepositoryFiles.ReadAllText("docs/guide/logging.md")
			.Split('\n')
			.Select(line => System.Text.RegularExpressions.Regex.Match(line.TrimEnd('\r'), @"^\| (GBLOG\d{3}) \| \w+ \| (.*) \|$"))
			.Where(match => match.Success)
			.ToDictionary(match => match.Groups[1].Value, match => match.Groups[2].Value.Replace("`", string.Empty, StringComparison.Ordinal), StringComparer.Ordinal);

		// Act & Assert
		foreach (DiagnosticDescriptor descriptor in Descriptors())
		{
			Assert.Equal("https://saileshbellamkonda.github.io/dotnet-projects/logging.html#14-diagnostics", descriptor.HelpLinkUri);
			Assert.True(rows.ContainsKey(descriptor.Id), descriptor.Id + " has no row in docs/guide/logging.md");
			Assert.Equal(rows[descriptor.Id], descriptor.Description.ToString(CultureInfo.InvariantCulture));
		}

		Assert.Equal(Descriptors().ToList().Count, rows.Count);
	}

	/// <summary>
	/// Every row of the release file has a descriptor.
	/// </summary>
	[Fact]
	public void ReleaseFile_RowsAllHaveADescriptor()
	{
		// Arrange
		HashSet<string> descriptorIds = [.. Descriptors().Select(descriptor => descriptor.Id)];

		// Act
		List<string> orphans = [.. ReadReleaseRows().Select(row => row.Id).Where(id => !descriptorIds.Contains(id))];

		// Assert
		Assert.Empty(orphans);
	}

	/// <summary>
	/// Ids are unique, and the family is GBLOG followed by three digits.
	/// </summary>
	[Fact]
	public void Descriptors_HaveUniqueWellFormedIds()
	{
		// Arrange & Act
		List<string> ids = [.. Descriptors().Select(descriptor => descriptor.Id)];

		// Assert
		Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
		Assert.All(ids, id => Assert.Matches("^GBLOG[0-9]{3}$", id));
	}

	/// <summary>
	/// Every descriptor is enabled by default, belongs to one category, and has a message that takes the arguments it is given.
	/// </summary>
	[Fact]
	public void Descriptors_AreEnabledByDefaultInOneCategory()
	{
		// Arrange & Act
		List<DiagnosticDescriptor> descriptors = Descriptors();

		// Assert
		Assert.All(descriptors, descriptor => Assert.True(descriptor.IsEnabledByDefault, descriptor.Id));
		Assert.Single(descriptors.Select(descriptor => descriptor.Category).Distinct(StringComparer.Ordinal));
		Assert.All(descriptors, descriptor => Assert.False(string.IsNullOrWhiteSpace(descriptor.MessageFormat.ToString(CultureInfo.InvariantCulture)), descriptor.Id));
	}

	#endregion

	#region Severity decides what is generated

	/// <summary>
	/// A warning leaves the method usable: the code is still generated and compiles.
	/// </summary>
	[Theory]
	[MemberData(nameof(WarningIds))]
	public void Warning_StillGeneratesCodeThatCompiles(string id)
	{
		// Arrange
		DiagnosticCase diagnosticCase = Case(id);

		// Act
		List<GeneratorRun> runs = [.. diagnosticCase.Positives.Select(scenario => scenario.Run())];

		// Assert
		foreach (GeneratorRun run in runs)
		{
			Assert.Contains(id, run.GeneratorDiagnosticIds);
			Assert.NotEmpty(run.GeneratedSources);
			Assert.True(run.CompilationProblems.Count == 0, id + ": " + string.Join("; ", run.CompilationProblems.Select(problem => problem.ToString())));
		}
	}

	/// <summary>
	/// An error that makes the method unusable stops it from being written.
	/// </summary>
	[Theory]
	[MemberData(nameof(MethodRejectingIds))]
	public void Error_ThatMakesTheMethodUnusable_GeneratesNothingForIt(string id)
	{
		// Arrange
		DiagnosticCase diagnosticCase = Case(id);

		// Act
		List<GeneratorRun> runs = [.. diagnosticCase.Positives.Select(scenario => scenario.Run())];

		// Assert
		foreach (GeneratorRun run in runs)
		{
			Assert.Contains(id, run.GeneratorDiagnosticIds);
			Assert.Empty(run.GeneratedSources);
		}
	}

	/// <summary>
	/// A bad translation is an error, but the neutral message is still written and compiles; the translation is left out.
	/// </summary>
	[Theory]
	[InlineData("GBLOG022")]
	[InlineData("GBLOG027")]
	public void Error_InATranslation_StillWritesTheNeutralMessage(string id)
	{
		// Arrange
		DiagnosticCase diagnosticCase = Case(id);

		// Act
		GeneratorRun run = diagnosticCase.Positives[0].Run();

		// Assert
		Assert.Contains(id, run.GeneratorDiagnosticIds);
		string generated = RunAssert.OnlySource(run);
		Assert.DoesNotContain("Hallo", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("__ResolveLocalizedLogSlot", generated, StringComparison.Ordinal);
		RunAssert.Compiles(run);
	}

	/// <summary>
	/// A key defined twice for one culture is an error, but the methods are still written and compile.
	/// </summary>
	[Fact]
	public void Error_DuplicateKeyInACulture_StillWritesTheMethods()
	{
		// Arrange
		DiagnosticCase diagnosticCase = Case("GBLOG026");

		// Act
		List<GeneratorRun> runs = [.. diagnosticCase.Positives.Select(scenario => scenario.Run())];

		// Assert
		foreach (GeneratorRun run in runs)
		{
			Assert.Contains("GBLOG026", run.GeneratorDiagnosticIds);
			Assert.NotEmpty(run.GeneratedSources);
			RunAssert.Compiles(run);
		}
	}

	/// <summary>
	/// Methods that share a resource key are all written, but no translation is applied to them.
	/// </summary>
	[Fact]
	public void Error_DuplicateResourceKey_WritesBothMethodsWithoutTranslations()
	{
		// Arrange
		string source = Class("""
			[LocalizedLoggerMessage(LogLevel.Information, "A.")]
			public static partial void Hello(ILogger logger);

			[LocalizedLoggerMessage(LogLevel.Information, "B {Value}.")]
			public static partial void Hello(ILogger logger, int value);
			""");
		(string Path, string Text) german = (RESX_PATH, ResxText.Create(("Log.Hello", "Hallo.")));

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, german);

		// Assert
		Assert.Contains("GBLOG025", run.GeneratorDiagnosticIds);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("public static partial void Hello(global::Microsoft.Extensions.Logging.ILogger logger)", generated, StringComparison.Ordinal);
		Assert.Contains("int value)", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("Hallo", generated, StringComparison.Ordinal);
		RunAssert.Compiles(run);
	}

	/// <summary>
	/// A method with several problems is reported once for each, and one problem does not hide the others.
	/// </summary>
	[Fact]
	public void Report_MethodWithSeveralProblems_ReportsEachOnce()
	{
		// Arrange
		string source = Class(ATTR + "\npublic static int Hello<T>(ILogger logger, T name) { return 0; }");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		List<string> ids = [.. run.GeneratorDiagnosticIds.OrderBy(id => id, StringComparer.Ordinal)];
		Assert.Equal(["GBLOG001", "GBLOG002", "GBLOG005"], ids);
	}

	/// <summary>
	/// A good method next to a bad one is still written.
	/// </summary>
	[Fact]
	public void Report_BadMethodNextToAGoodOne_StillWritesTheGoodOne()
	{
		// Arrange
		string source = Class("""
			[LocalizedLoggerMessage(LogLevel.Information, "Good {Name}.")]
			public static partial void Good(ILogger logger, string name);

			[LocalizedLoggerMessage(LogLevel.Information, "Bad {Missing}.")]
			public static partial void Bad(ILogger logger);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.Equal(["GBLOG013"], run.GeneratorDiagnosticIds);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("public static partial void Good(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("void Bad(", generated, StringComparison.Ordinal);
	}

	#endregion
}
