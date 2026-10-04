// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests of every diagnostic of the generator: each one is reported for the source that deserves it, not reported for the
/// closest source that does not, carries the severity of its descriptor and points at the right file; and the descriptors
/// agree with <c>AnalyzerReleases.Unshipped.md</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GeneratorDiagnosticsTests
{
	private const string SOURCE_PATH = "/src/File0.cs";
	private const string RESX_PATH = "/src/LogMessages.de.resx";
	private const string NEUTRAL_PATH = "/src/Texts.resx";
	private const string PENDING_ATTR = "[LocalizedLoggerMessage(LogLevel.Information)]";
	private const string CULTURE_DATA_UNAVAILABLE = "GBLOG029";
	private const string ATTR = "[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]";
	private const string OWN_ATTRIBUTE_WITHOUT_LOGGING = """
		using System;

		namespace GoldBull.Logging
		{
			[AttributeUsage(AttributeTargets.Method)]
			public sealed class LocalizedLoggerMessageAttribute : Attribute
			{
				public LocalizedLoggerMessageAttribute(string message) { }
			}
		}

		public static partial class Log
		{
			[GoldBull.Logging.LocalizedLoggerMessage("Hello.")]
			public static partial void Hello();
		}
		""";
	private const string RELEASES_FILE = "src/foundation/CodeTools/AnalyzerReleases.Unshipped.md";

	private const string MINIMAL_CORE_LIBRARY = """
		namespace System
		{
			public class Object { }
			public abstract class ValueType { }
			public struct Void { }
			public struct Int32 { }
			public struct Boolean { }
			public class String { }
			public abstract class Enum : ValueType { }
			public abstract class Attribute { }
			public class Exception { }
			public class Type { }
			public class Array { }
			public struct Nullable<T> where T : struct { }
			public abstract class Delegate { }
			public abstract class MulticastDelegate : Delegate { }
		}

		namespace System.Globalization
		{
			public class CultureInfo { }
		}

		namespace System.Collections
		{
			public interface IEnumerable { }
		}

		namespace Microsoft.Extensions.Logging
		{
			public interface ILogger { }

			public enum LogLevel { Information = 2 }
		}

		namespace GoldBull.Logging
		{
			public sealed class LocalizedLoggerMessageAttribute : System.Attribute
			{
				public LocalizedLoggerMessageAttribute(Microsoft.Extensions.Logging.LogLevel level, string message) { }
			}
		}

		public static partial class Log
		{
			[GoldBull.Logging.LocalizedLoggerMessage(Microsoft.Extensions.Logging.LogLevel.Information, "Hello.")]
			public static partial void Hello(Microsoft.Extensions.Logging.ILogger logger);
		}
		""";

	private static readonly Lazy<Dictionary<string, DiagnosticCase>> _cases = new(BuildCases);

	/// <summary>
	/// Gets the id of every diagnostic the harness can provoke, as theory data. GBLOG029 is left out: it is reported only by a
	/// host that knows no cultures, and the harness runs on the real host, so the planner is tested directly instead.
	/// </summary>
	public static TheoryData<string> AllIds => ToTheoryData(Descriptors().Select(descriptor => descriptor.Id).Where(id => id != CULTURE_DATA_UNAVAILABLE));

	/// <summary>
	/// Gets the ids of the diagnostics that are warnings and that the harness can provoke.
	/// </summary>
	public static TheoryData<string> WarningIds => ToTheoryData(Descriptors().Where(descriptor => descriptor.DefaultSeverity == DiagnosticSeverity.Warning && descriptor.Id != CULTURE_DATA_UNAVAILABLE).Select(descriptor => descriptor.Id));

	/// <summary>
	/// Gets the ids of the errors after which the generator does not write the method.
	/// </summary>
	public static TheoryData<string> MethodRejectingIds => ToTheoryData(
		"GBLOG001", "GBLOG002", "GBLOG003", "GBLOG004", "GBLOG005", "GBLOG006", "GBLOG007", "GBLOG008", "GBLOG009", "GBLOG010", "GBLOG011",
		"GBLOG012", "GBLOG013", "GBLOG015", "GBLOG019", "GBLOG028", "GBLOG030", "GBLOG031", "GBLOG032", "GBLOG033");

	#region One table for every diagnostic

	/// <summary>
	/// The diagnostic is reported for the source that deserves it, with the descriptor's severity and a location in the right
	/// file, and is not reported for the nearest source that does not deserve it.
	/// </summary>
	[Theory]
	[MemberData(nameof(AllIds))]
	public void Report_PositiveAndNearMissSources_ReportOnlyThePositive(string id)
	{
		// Arrange
		DiagnosticCase diagnosticCase = Case(id);
		DiagnosticDescriptor descriptor = Descriptors().Single(candidate => candidate.Id == id);

		// Act
		List<GeneratorRun> positives = [.. diagnosticCase.Positives.Select(scenario => scenario.Run())];
		GeneratorRun nearMiss = diagnosticCase.NearMiss.Run();

		// Assert
		List<string> failures = [];

		for (int index = 0; index < positives.Count; index++)
		{
			GeneratorRun positive = positives[index];
			string where = id + " positive #" + index.ToString(CultureInfo.InvariantCulture) + " (reported " + string.Join(",", positive.GeneratorDiagnosticIds) + ")";
			Diagnostic? diagnostic = positive.GeneratorDiagnostics.FirstOrDefault(candidate => candidate.Id == id);

			if (diagnostic is null)
			{
				failures.Add(where + " does not report the diagnostic");
				continue;
			}

			if (diagnostic.Severity != descriptor.DefaultSeverity)
			{
				failures.Add(where + " reports severity " + diagnostic.Severity);
			}

			failures.AddRange(LocationProblems(diagnostic, positive, diagnosticCase, diagnosticCase.Positives[index]).Select(problem => where + " " + problem));
		}

		if (nearMiss.GeneratorDiagnosticIds.Any(reported => reported == id))
		{
			failures.Add(id + " near miss reports the diagnostic (" + string.Join(",", nearMiss.GeneratorDiagnosticIds) + ")");
		}

		Assert.Empty(failures);
	}

	/// <summary>
	/// The table has a row for every diagnostic in the release file but GBLOG029, which is tested through the planner, and for
	/// nothing else.
	/// </summary>
	[Fact]
	public void Table_CoversEveryDiagnosticOfTheReleaseFile()
	{
		// Arrange
		List<string> releaseIds = [.. ReadReleaseRows().Select(row => row.Id).Where(id => id != CULTURE_DATA_UNAVAILABLE)];

		// Act
		List<string> covered = [.. _cases.Value.Keys.OrderBy(id => id, StringComparer.Ordinal)];

		// Assert
		Assert.Equal(releaseIds.OrderBy(id => id, StringComparer.Ordinal), covered);
	}

	/// <summary>
	/// Asks for a diagnostic that has no row in the table, which is an error of the test and not a silent pass.
	/// </summary>
	[Fact]
	public void Case_UnknownId_Throws()
	{
		// Arrange & Act
		Exception? thrown = Record.Exception(() => Case("GBLOG999"));

		// Assert
		Assert.IsType<KeyNotFoundException>(thrown);
	}

	#endregion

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

	#region Locations

	/// <summary>
	/// A diagnostic in C# source points into the very syntax tree of the compilation, which is what lets
	/// <c>#pragma warning disable</c> silence it.
	/// </summary>
	[Fact]
	public void Report_SourceDiagnostic_PointsIntoATreeOfTheCompilation()
	{
		// Arrange
		string source = Class(ATTR + "\npublic static partial void Hello(ILogger logger, string name, int extra);");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Diagnostic diagnostic = Assert.Single(run.GeneratorDiagnostics);
		Assert.Equal("GBLOG014", diagnostic.Id);
		Assert.Contains(run.InputCompilation.SyntaxTrees, tree => ReferenceEquals(tree, diagnostic.Location.SourceTree));
		Assert.Equal("extra", diagnostic.GetMessage(CultureInfo.InvariantCulture).Split('\'')[1]);
	}

	/// <summary>
	/// <c>#pragma warning disable</c> around a method silences the warning about it, and only there: the same method without the
	/// pragma, and the same pragma lines for another id, leave the warning in force. The driver reports every diagnostic, so the
	/// pragma is applied the way the compiler applies it before it shows them.
	/// </summary>
	[Theory]
	[InlineData("#pragma warning disable GBLOG014\n", "\n#pragma warning restore GBLOG014", true)]
	[InlineData("", "", false)]
	[InlineData("#pragma warning disable GBLOG013\n", "\n#pragma warning restore GBLOG013", false)]
	public void Report_WarningInsideAPragma_IsSuppressedOnlyForItsOwnId(string before, string after, bool suppressed)
	{
		// Arrange
		string source = Class(before + ATTR + "\npublic static partial void Hello(ILogger logger, string name, int extra);" + after);

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);
		List<Diagnostic> effective = [.. CompilationWithAnalyzers.GetEffectiveDiagnostics(run.GeneratorDiagnostics, run.InputCompilation)];

		// Assert
		Diagnostic raised = Assert.Single(run.GeneratorDiagnostics);
		Assert.Equal("GBLOG014", raised.Id);
		Assert.Equal(suppressed, effective.All(diagnostic => diagnostic.Id != "GBLOG014" || diagnostic.IsSuppressed));
	}

	/// <summary>
	/// The diagnostic about a method points at the method's name.
	/// </summary>
	[Fact]
	public void Report_MethodDiagnostic_PointsAtTheMethodName()
	{
		// Arrange
		string source = Class(ATTR + "\npublic static partial int Hello(ILogger logger, string name);");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Diagnostic diagnostic = Assert.Single(run.GeneratorDiagnostics);
		Assert.Equal("GBLOG002", diagnostic.Id);
		Assert.Equal("Hello", diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan));
	}

	/// <summary>
	/// The diagnostic about a translation entry points at the line of the entry, counted from zero.
	/// </summary>
	[Fact]
	public void Report_TranslationEntryDiagnostic_PointsAtTheEntryLine()
	{
		// Arrange
		string source = Class("""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
			public static partial void Hello(ILogger logger, string name);

			[LocalizedLoggerMessage(LogLevel.Information, "Bye {Name}.")]
			public static partial void Bye(ILogger logger, string name);
			""");
		(string Path, string Text) german = (RESX_PATH, ResxText.Create(("Log.Hello", "Hallo {Name}."), ("Log.Bye", "Tschüss.")));

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, german);

		// Assert
		Diagnostic diagnostic = Assert.Single(run.GeneratorDiagnostics);
		Assert.Equal("GBLOG023", diagnostic.Id);
		FileLinePositionSpan span = diagnostic.Location.GetLineSpan();
		Assert.Equal(RESX_PATH, span.Path);
		Assert.Equal(3, span.StartLinePosition.Line);
	}

	/// <summary>
	/// The diagnostic about the neutral text of a pending method points at the line of its entry.
	/// </summary>
	[Fact]
	public void Report_NeutralEntryDiagnostic_PointsAtTheEntryLine()
	{
		// Arrange
		string source = Class(PENDING_ATTR + "\npublic static partial void Hello(ILogger logger, string name);");
		(string Path, string Text) neutral = (NEUTRAL_PATH, ResxText.Create(("Button.Save", "Save"), ("Log.Hello", "Hello {Name")));

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, neutral);

		// Assert
		Diagnostic diagnostic = Assert.Single(run.GeneratorDiagnostics);
		Assert.Equal("GBLOG027", diagnostic.Id);
		FileLinePositionSpan span = diagnostic.Location.GetLineSpan();
		Assert.Equal(NEUTRAL_PATH, span.Path);
		Assert.Equal(3, span.StartLinePosition.Line);
	}

	#endregion

	#region Methods without a message in the attribute

	/// <summary>
	/// An explicit empty message, in the constructor or as a named argument, is a message: the method is not pending and needs
	/// no file.
	/// </summary>
	[Theory]
	[InlineData("[LocalizedLoggerMessage(LogLevel.Information, \"\")]")]
	[InlineData("[LocalizedLoggerMessage(LogLevel.Information, Message = \"\")]")]
	[InlineData("[LocalizedLoggerMessage(Level = LogLevel.Information, Message = \"\")]")]
	public void Report_ExplicitEmptyMessage_IsNotPending(string attribute)
	{
		// Arrange
		string source = Hello(attribute, "ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("OriginalFormat => \"\";", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// A message argument that is the <see langword="null"/> constant is no message: the method is pending.
	/// </summary>
	[Theory]
	[InlineData("[LocalizedLoggerMessage(LogLevel.Information, null!)]")]
	[InlineData("[LocalizedLoggerMessage(LogLevel.Information, Message = null!)]")]
	public void Report_NullMessageConstant_CountsAsNotProvided(string attribute)
	{
		// Arrange
		string source = Hello(attribute, "ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.Equal(["GBLOG028"], run.GeneratorDiagnosticIds);
		Assert.Empty(run.GeneratedSources);
	}

	/// <summary>
	/// When the attribute has a message, a file without a culture is not even read: it cannot change the message, and a file that
	/// is not valid is not reported.
	/// </summary>
	[Fact]
	public void Report_AttributeMessageAndNeutralFiles_AttributeWinsAndTheFilesAreNotRead()
	{
		// Arrange
		string source = Hello("ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(
			source,
			(NEUTRAL_PATH, ResxText.Create(("Log.Hello", "RESX {Name}."))),
			("/src/Broken.resx", "<root><data"));

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("handler.AppendLiteral(\"Hello \");", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("RESX", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// The neutral text of a pending method is checked against its parameters like a message in the attribute is: a problem of the
	/// text (a placeholder without an argument, a malformed template, a repeated level word) is reported at its entry in the resource
	/// file, a problem of a parameter at the parameter.
	/// </summary>
	[Theory]
	[InlineData("Hello {Name}.", "", true, false)]
	[InlineData("Hello {Name} {Other}.", "GBLOG013", false, true)]
	[InlineData("Hello.", "GBLOG014", true, false)]
	[InlineData("Hello {Name} {Ex}.", "GBLOG016", true, false)]
	[InlineData("Hello {Name} {Logger}.", "GBLOG016", true, false)]
	[InlineData("INFO: Hello {Name}.", "GBLOG038", true, true)]
	[InlineData("Hello {Name", "GBLOG027", false, true)]
	public void Report_PendingMessage_IsCheckedLikeAnAttributeMessage(string text, string expectedId, bool generated, bool atTheEntry)
	{
		// Arrange
		string source = PendingHello("ILogger logger, string name, Exception ex");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, (NEUTRAL_PATH, ResxText.Create(("Log.Hello", text))));

		// Assert
		List<string> expected = string.IsNullOrEmpty(expectedId) ? [] : [expectedId];
		Assert.Equal(expected, run.GeneratorDiagnosticIds);
		Assert.Equal(generated, run.GeneratedSources.Count > 0);

		if (!string.IsNullOrEmpty(expectedId))
		{
			Diagnostic diagnostic = Assert.Single(run.GeneratorDiagnostics);
			Assert.Equal(atTheEntry, diagnostic.Location.Kind == LocationKind.ExternalFile);
			Assert.Equal(atTheEntry ? NEUTRAL_PATH : SOURCE_PATH, diagnostic.Location.GetLineSpan().Path);
		}
	}

	/// <summary>
	/// A pending method whose neutral text names the culture override is an error at the parameter, like the same text in the attribute.
	/// </summary>
	[Fact]
	public void Report_PendingMessageNamingTheCulture_IsAnErrorAtTheParameter()
	{
		// Arrange
		string source = PendingHello("ILogger logger, CultureInfo culture");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, (NEUTRAL_PATH, ResxText.Create(("Log.Hello", "Hello {Culture}."))));

		// Assert
		Diagnostic diagnostic = Assert.Single(run.GeneratorDiagnostics);
		Assert.Equal("GBLOG015", diagnostic.Id);
		Assert.Equal(SOURCE_PATH, diagnostic.Location.GetLineSpan().Path);
		Assert.Equal("culture", diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan));
		Assert.Empty(run.GeneratedSources);
	}

	/// <summary>
	/// A problem of the template is reported on the attribute, a problem of a parameter on the parameter: the squiggle lands on the
	/// thing that has to change, not on the method name.
	/// </summary>
	[Theory]
	[InlineData("Hello {Name} {Other}.", "ILogger logger, string name", "GBLOG013", "LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name} {Other}.\")")]
	[InlineData("ERROR: Hello {Name}.", "ILogger logger, string name", "GBLOG038", "LocalizedLoggerMessage(LogLevel.Information, \"ERROR: Hello {Name}.\")")]
	[InlineData("Hello.", "ILogger logger, string name", "GBLOG014", "name")]
	[InlineData("Failed {Ex}.", "ILogger logger, Exception ex", "GBLOG016", "ex")]
	[InlineData("Hello {Culture}.", "ILogger logger, CultureInfo culture", "GBLOG015", "culture")]
	[InlineData("Hello {Name:N2}.", "ILogger logger, [Secret] string name, IRedactorProvider? redactors", "GBLOG034", "LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name:N2}.\")")]
	public void Report_TemplateAndParameterProblems_PointAtTheThingThatIsWrong(string message, string signature, string id, string expectedText)
	{
		// Arrange
		string attribute = "[LocalizedLoggerMessage(LogLevel.Information, \"" + message + "\")]";
		string source = WithAttributes(ClassBody(attribute + "\npublic static partial void Hello(" + signature + ");"));

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Diagnostic diagnostic = Assert.Single(run.GeneratorDiagnostics, candidate => candidate.Id == id);
		Assert.Equal(expectedText, diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan));
	}

	/// <summary>
	/// Any file name without a culture can hold the neutral text: its name, folder and case do not matter, and a name such as
	/// <c>de.resx</c> or <c>Resources.Home.resx</c> is not a culture file.
	/// </summary>
	[Theory]
	[InlineData("/src/Texts.resx")]
	[InlineData("/src/TEXTS.RESX")]
	[InlineData("/src/de.resx")]
	[InlineData("/src/Resources.Home.resx")]
	[InlineData("/deep/er/folder/Whatever.resx")]
	[InlineData("C:\\project\\Strings.resx")]
	public void Report_PendingMethod_FindsItsTextInAnyNeutralFile(string path)
	{
		// Arrange
		string source = PendingHello("ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, (path, ResxText.Create(("Button.Save", "Save"), ("Log.Hello", "Hello {Name}."))));

		// Assert
		RunAssert.Clean(run);
		Assert.Contains("handler.AppendLiteral(\"Hello \");", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// Several neutral files may hold the texts of different methods; entries that are not the key of any method are ignored,
	/// duplicates of them included.
	/// </summary>
	[Fact]
	public void Report_PendingMethods_CanTakeTheirTextsFromSeveralNeutralFiles()
	{
		// Arrange
		string source = Class(PENDING_ATTR + "\npublic static partial void Hello(ILogger logger, string name);\n\n" + PENDING_ATTR + "\npublic static partial void Bye(ILogger logger, string name);");

		// Act
		GeneratorRun run = GeneratorHarness.Run(
			source,
			("/src/A/Hello.resx", ResxText.Create(("Log.Hello", "Hello {Name}."), ("Button.Save", "Save"))),
			("/src/B/Bye.resx", ResxText.Create(("Log.Bye", "Bye {Name}."), ("Button.Save", "Save again"))));

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("handler.AppendLiteral(\"Hello \");", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendLiteral(\"Bye \");", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Two neutral files with the key of a method are reported, and the file that sorts first by path supplies the text.
	/// </summary>
	[Fact]
	public void Report_DuplicateNeutralEntries_UseTheFirstFileByPath()
	{
		// Arrange
		string source = PendingHello("ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(
			source,
			("/src/B/More.resx", ResxText.Create(("Log.Hello", "Two {Name}."))),
			("/src/A/Texts.resx", ResxText.Create(("Log.Hello", "One {Name}."))));

		// Assert
		Assert.Equal(["GBLOG026"], run.GeneratorDiagnosticIds);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("handler.AppendLiteral(\"One \");", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("Two", generated, StringComparison.Ordinal);
		Assert.Equal("/src/B/More.resx", run.GeneratorDiagnostics[0].Location.GetLineSpan().Path);
	}

	/// <summary>
	/// A key that only a translation file has does not give a pending method its text: the neutral text must be in a file
	/// without a culture.
	/// </summary>
	[Fact]
	public void Report_PendingMethodWithOnlyATranslation_IsMissingItsMessage()
	{
		// Arrange
		string source = PendingHello("ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, (RESX_PATH, ResxText.Create(("Log.Hello", "Hallo {Name}."))));

		// Assert
		Assert.Equal(["GBLOG028"], run.GeneratorDiagnosticIds);
		Assert.Empty(run.GeneratedSources);
	}

	/// <summary>
	/// A key that only a misspelled culture file has does not give a pending method its text either, and the file is reported.
	/// </summary>
	[Fact]
	public void Report_PendingMethodWithOnlyAMisspelledFile_IsMissingItsMessageAndTheFileIsReported()
	{
		// Arrange
		string source = PendingHello("ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, ("/src/Texts.zz.resx", ResxText.Create(("Log.Hello", "Hello {Name}."))));

		// Assert
		List<string> ids = [.. run.GeneratorDiagnosticIds.OrderBy(id => id, StringComparer.Ordinal)];
		Assert.Equal(["GBLOG024", "GBLOG028"], ids);
		Assert.Empty(run.GeneratedSources);
	}

	/// <summary>
	/// A pending method is translated like any other, and the translation is checked against the text of the resx file.
	/// </summary>
	[Fact]
	public void Report_PendingMethodWithATranslation_BakesBothIn()
	{
		// Arrange
		string source = PendingHello("ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(
			source,
			(NEUTRAL_PATH, ResxText.Create(("Log.Hello", "Hello {Name}."))),
			(RESX_PATH, ResxText.Create(("Log.Hello", "Hallo {name}."))));

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("__LocalizedLogCultures = new string[] { \"de\" }", generated, StringComparison.Ordinal);
		Assert.Contains("handler.AppendLiteral(\"Hallo \");", generated, StringComparison.Ordinal);
		Assert.Contains("return \"Hello {Name}.\";", generated, StringComparison.Ordinal);
		Assert.Contains("return \"Hallo {Name}.\";", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// The missing message is reported at the method and names the key to add.
	/// </summary>
	[Fact]
	public void Report_MissingMessage_NamesTheMethodAndTheKey()
	{
		// Arrange
		string source = Hello("[LocalizedLoggerMessage(LogLevel.Information, ResourceKey = \"Custom.Key\")]", "ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Diagnostic diagnostic = Assert.Single(run.GeneratorDiagnostics);
		Assert.Equal("GBLOG028", diagnostic.Id);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		string message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
		Assert.Contains("'Hello'", message, StringComparison.Ordinal);
		Assert.Contains("'Custom.Key'", message, StringComparison.Ordinal);
	}

	/// <summary>
	/// A pending method that is dropped does not hide the others of its type.
	/// </summary>
	[Fact]
	public void Report_MissingMessageNextToAGoodMethod_StillWritesTheGoodOne()
	{
		// Arrange
		string source = Class(PENDING_ATTR + "\npublic static partial void Pending(ILogger logger);\n\n[LocalizedLoggerMessage(LogLevel.Information, \"Good.\")]\npublic static partial void Good(ILogger logger);");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.Equal(["GBLOG028"], run.GeneratorDiagnosticIds);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("void Good(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("void Pending(", generated, StringComparison.Ordinal);
	}

	#endregion

	#region Resource files that are not log messages

	/// <summary>
	/// Resource files full of text that is not a log message are ignored without a word: unrelated keys in a file without a
	/// culture, in a translation file, and the same key twice in two translation files of one culture.
	/// </summary>
	[Fact]
	public void Report_UnrelatedResourceFiles_ReportNothing()
	{
		// Arrange
		string source = Hello("ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(
			source,
			("/src/Ui/Labels.resx", ResxText.Create(("Button.Save", "Save"), ("Button.Cancel", "Cancel"))),
			("/src/Ui/Labels.de.resx", ResxText.Create(("Button.Save", "Speichern"), ("Button.Cancel", "Abbrechen"))),
			("/src/Ui/More.de.resx", ResxText.Create(("Button.Save", "Sichern"), ("Button.Save", "Sichern 2"))),
			("/src/Ui/Labels.fr-FR.resx", ResxText.Create(("Log.Nothing", "Rien"))),
			("/src/Ui/Broken.resx", "<root><data"));

		// Assert
		RunAssert.Clean(run);
		Assert.DoesNotContain("__LocalizedLogCultures", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// A key that is a method's key but is defined twice in one culture is reported, however many files there are.
	/// </summary>
	[Fact]
	public void Report_DuplicateOfAMethodKeyInTwoCultureFiles_IsReportedOnce()
	{
		// Arrange
		string source = Hello("ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(
			source,
			("/src/A/Ui.de.resx", ResxText.Create(("Log.Hello", "Eins {Name}."), ("Button.Save", "Speichern"))),
			("/src/B/Ui.de.resx", ResxText.Create(("Log.Hello", "Zwei {Name}."), ("Button.Save", "Sichern"))));

		// Assert
		Assert.Equal(["GBLOG026"], run.GeneratorDiagnosticIds);
	}

	/// <summary>
	/// The same method key in two different cultures is no duplicate.
	/// </summary>
	[Fact]
	public void Report_SameKeyInTwoCultures_IsNotADuplicate()
	{
		// Arrange
		string source = Hello("ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(
			source,
			("/src/Ui.de.resx", ResxText.Create(("Log.Hello", "Hallo {Name}."))),
			("/src/Ui.fr-FR.resx", ResxText.Create(("Log.Hello", "Bonjour {Name}."))));

		// Assert
		RunAssert.Clean(run);
	}

	/// <summary>
	/// A broken translation file that holds no message is still reported, since it may have held some.
	/// </summary>
	[Fact]
	public void Report_UnreadableCultureFile_IsReportedEvenWithoutAMessage()
	{
		// Arrange
		string source = Hello("ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, ("/src/Ui.de.resx", "<root><data"));

		// Assert
		Assert.Equal(["GBLOG020"], run.GeneratorDiagnosticIds);
	}

	/// <summary>
	/// A neutral file is read only for a pending method: a broken one is silent while nothing is pending, and reported as
	/// soon as a method is.
	/// </summary>
	[Fact]
	public void Report_UnreadableNeutralFile_IsReportedOnlyWhenAMethodIsPending()
	{
		// Arrange
		string explicitSource = Hello("ILogger logger, string name");
		string pendingSource = PendingHello("ILogger logger, string name");
		(string Path, string Text) broken = ("/src/Broken.resx", "<root><data");

		// Act
		GeneratorRun withoutPending = GeneratorHarness.Run(explicitSource, broken);
		GeneratorRun withPending = GeneratorHarness.Run(pendingSource, broken);

		// Assert
		RunAssert.Clean(withoutPending);
		List<string> ids = [.. withPending.GeneratorDiagnosticIds.OrderBy(id => id, StringComparer.Ordinal)];
		Assert.Equal(["GBLOG020", "GBLOG028"], ids);
	}

	#endregion

	#region Misspelled cultures

	/// <summary>
	/// A file whose name ends in something shaped like a culture that is not one is never a translation: each entry that is the
	/// key of a method is reported at the entry, entries with other keys are not, and the method renders its neutral message.
	/// </summary>
	[Theory]
	[InlineData("/src/Typo.zz.resx")]
	[InlineData("/src/Typo.deu-DE.resx")]
	[InlineData("/src/Typo.xx-YY.resx")]
	[InlineData("/src/Typo.app.resx")]
	public void Report_MisspelledCultureFile_ReportsEachMethodEntryOnce(string path)
	{
		// Arrange
		string source = Class("""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
			public static partial void Hello(ILogger logger, string name);

			[LocalizedLoggerMessage(LogLevel.Information, "Bye {Name}.")]
			public static partial void Bye(ILogger logger, string name);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, (path, ResxText.Create(("Button.Save", "Speichern"), ("Log.Hello", "Hallo {Name}."), ("Log.Bye", "Tschüss {Name}."))));

		// Assert
		Assert.Equal(["GBLOG024", "GBLOG024"], run.GeneratorDiagnosticIds);
		Assert.All(run.GeneratorDiagnostics, diagnostic => Assert.Equal(path, diagnostic.Location.GetLineSpan().Path));
		List<int> lines = [.. run.GeneratorDiagnostics.Select(diagnostic => diagnostic.Location.GetLineSpan().StartLinePosition.Line).OrderBy(line => line)];
		Assert.Equal([3, 4], lines);
		string generated = RunAssert.OnlySource(run);
		Assert.DoesNotContain("__LocalizedLogCultures", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("Hallo", generated, StringComparison.Ordinal);
		RunAssert.Compiles(run);
	}

	/// <summary>
	/// The warning names the file, the key and the segment that is not a culture.
	/// </summary>
	[Fact]
	public void Report_MisspelledCultureFile_NamesTheFileTheKeyAndTheSegment()
	{
		// Arrange
		string source = Hello("ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, ("/src/Resources/Typo.deu-DE.resx", ResxText.Create(("Log.Hello", "Hallo {Name}."))));

		// Assert
		Diagnostic diagnostic = Assert.Single(run.GeneratorDiagnostics);
		Assert.Equal("GBLOG024", diagnostic.Id);
		Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
		string message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
		Assert.Contains("'Typo.deu-DE.resx'", message, StringComparison.Ordinal);
		Assert.Contains("'Log.Hello'", message, StringComparison.Ordinal);
		Assert.Contains("'deu-DE'", message, StringComparison.Ordinal);
	}

	/// <summary>
	/// A misspelled culture file that cannot be read is silent: it may well be a resource file that is not about logging.
	/// </summary>
	[Fact]
	public void Report_UnreadableMisspelledCultureFile_IsSilent()
	{
		// Arrange
		string source = Hello("ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, ("/src/Typo.zz.resx", "<root><data"));

		// Assert
		RunAssert.Clean(run);
	}

	/// <summary>
	/// The same segment in a name that is not the last one is no culture at all, so there is nothing to misspell.
	/// </summary>
	[Fact]
	public void Report_NameWithTheShapedSegmentInTheMiddle_IsNeutralAndSilent()
	{
		// Arrange
		string source = Hello("ILogger logger, string name");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source, ("/src/Typo.zz.Home.resx", ResxText.Create(("Log.Hello", "Hallo {Name}."))));

		// Assert
		RunAssert.Clean(run);
	}

	#endregion

	#region GBLOG029: the host knows no cultures

	/// <summary>
	/// A culture file that was accepted on its shape alone, because the host knows no cultures, is reported once at that file.
	/// </summary>
	[Fact]
	public void Plan_UnverifiedCultureFile_ReportsGBLOG029AtTheFile()
	{
		// Arrange
		TranslationFileSpec file = CultureFile("/src/Messages.de.resx", unverified: true);

		// Act
		GenerationPlan plan = GenerationPlanner.Plan([MethodWithKey("Log.Hello")], [file], [], TestContext.Current.CancellationToken);

		// Assert
		DiagnosticInfo info = Assert.Single(plan.Diagnostics);
		Assert.Equal(CULTURE_DATA_UNAVAILABLE, info.Descriptor.Id);
		Assert.Equal(DiagnosticSeverity.Warning, info.Descriptor.DefaultSeverity);
		Assert.Equal("/src/Messages.de.resx", info.Location?.FilePath);
		Assert.Equal("Messages.de.resx", Assert.Single(info.Arguments));
	}

	/// <summary>
	/// A culture file the host verified, or a plan without culture files, reports nothing.
	/// </summary>
	[Fact]
	public void Plan_VerifiedCultureFile_DoesNotReportGBLOG029()
	{
		// Arrange
		TranslationFileSpec verified = CultureFile("/src/Messages.de.resx", unverified: false);

		// Act
		GenerationPlan withFile = GenerationPlanner.Plan([MethodWithKey("Log.Hello")], [verified], [], TestContext.Current.CancellationToken);
		GenerationPlan withoutFiles = GenerationPlanner.Plan([MethodWithKey("Log.Hello")], [], [], TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(withFile.Diagnostics);
		Assert.Empty(withoutFiles.Diagnostics);
	}

	/// <summary>
	/// A duplicate neutral entry is reported for the key of a pending method and only for that: the key of a method that has its
	/// message in the attribute is not read from the neutral files, so another method being pending cannot toggle the error.
	/// </summary>
	[Fact]
	public void Plan_DuplicateNeutralEntries_AreReportedOnlyForPendingKeys()
	{
		// Arrange
		LogMethodSpec withMessage = MethodWithKey("Log.Hello");
		_ = MessageTemplate.TryParse(string.Empty, out MessageTemplate empty, out _);
		LogMethodSpec pending = MethodWithKey("Log.Pending") with { Name = "Pending", Message = string.Empty, MessagePending = true, Template = empty };
		TranslationFileSpec first = NeutralFile("/src/A/Texts.resx", "Log.Pending", "Log.Hello");
		TranslationFileSpec second = NeutralFile("/src/B/Texts.resx", "Log.Pending", "Log.Hello");

		// Act
		GenerationPlan plan = GenerationPlanner.Plan([withMessage, pending], [], [first, second], TestContext.Current.CancellationToken);

		// Assert
		DiagnosticInfo info = Assert.Single(plan.Diagnostics);
		Assert.Equal("GBLOG026", info.Descriptor.Id);
		Assert.Equal("Log.Pending", info.Arguments[2]);
		Assert.Equal("/src/B/Texts.resx", info.Location?.FilePath);
	}

	/// <summary>
	/// A file whose culture could not be verified but holds no log message (a UI resource) reports nothing.
	/// </summary>
	[Fact]
	public void Plan_UnverifiedCultureFileWithoutLogMessages_DoesNotReportGBLOG029()
	{
		// Arrange
		TranslationFileSpec ui = CultureFile("/src/Pages.de.resx", unverified: true, key: "Page.Title");

		// Act
		GenerationPlan plan = GenerationPlanner.Plan([MethodWithKey("Log.Hello")], [ui], [], TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(plan.Diagnostics);
	}

	/// <summary>
	/// Several unverified files give one warning, at the file that sorts first by path, whatever order they come in.
	/// </summary>
	[Fact]
	public void Plan_SeveralUnverifiedFiles_ReportsGBLOG029OnceAtTheFirstByPath()
	{
		// Arrange
		TranslationFileSpec first = CultureFile("/src/A/Messages.de.resx", unverified: true);
		TranslationFileSpec second = CultureFile("/src/B/Messages.fr-FR.resx", unverified: true, culture: "fr-FR");
		TranslationFileSpec verified = CultureFile("/src/0/Messages.ja.resx", unverified: false, culture: "ja");

		// Act
		GenerationPlan forward = GenerationPlanner.Plan([MethodWithKey("Log.Hello")], [second, verified, first], [], TestContext.Current.CancellationToken);
		GenerationPlan backward = GenerationPlanner.Plan([MethodWithKey("Log.Hello")], [first, verified, second], [], TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(forward, backward);
		DiagnosticInfo info = Assert.Single(forward.Diagnostics);
		Assert.Equal(CULTURE_DATA_UNAVAILABLE, info.Descriptor.Id);
		Assert.Equal("/src/A/Messages.de.resx", info.Location?.FilePath);
	}

	/// <summary>
	/// The warning is a real diagnostic with a message that tells the user what the host lacks.
	/// </summary>
	[Fact]
	public void Plan_UnverifiedCultureFile_ProducesAReadableDiagnostic()
	{
		// Arrange
		GenerationPlan plan = GenerationPlanner.Plan([MethodWithKey("Log.Hello")], [CultureFile("/src/Messages.zz.resx", unverified: true)], [], TestContext.Current.CancellationToken);

		// Act
		Diagnostic diagnostic = Assert.Single(plan.Diagnostics).ToDiagnostic(new Dictionary<string, SyntaxTree>());

		// Assert
		Assert.Equal(CULTURE_DATA_UNAVAILABLE, diagnostic.Id);
		Assert.Equal(LocationKind.ExternalFile, diagnostic.Location.Kind);
		string message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
		Assert.Contains("'Messages.zz.resx'", message, StringComparison.Ordinal);
		Assert.Contains("invariant globalization", message, StringComparison.Ordinal);
	}

	#endregion

	#region Unusual input

	/// <summary>
	/// Source that does not compile is left alone: the generator reports nothing about a method whose types are missing.
	/// </summary>
	[Fact]
	public void Report_MethodWithAnUnknownParameterType_ReportsNothing()
	{
		// Arrange
		string source = Class(ATTR + "\npublic static partial void Hello(ILogger logger, DoesNotExist name);");

		// Act
		GeneratorRun run = GeneratorHarness.Run(source);

		// Assert
		Assert.Empty(run.GeneratorDiagnostics);
		Assert.Empty(run.GeneratedSources);
	}

	/// <summary>
	/// A compilation without the logging types cannot get the method written, and the generator says which type is missing instead of
	/// leaving the user with the compiler's complaint about a partial method that has no body.
	/// </summary>
	[Fact]
	public void Report_WithoutTheLoggingAbstractions_NamesTheMissingType()
	{
		// Arrange & Act
		GeneratorRun run = GeneratorHarness.RunFiles([(SOURCE_PATH, OWN_ATTRIBUTE_WITHOUT_LOGGING)], [], WithoutLoggingAssemblies);

		// Assert
		Diagnostic missing = Assert.Single(run.GeneratorDiagnostics);
		Assert.Equal("GBLOG036", missing.Id);
		Assert.Contains("Microsoft.Extensions.Logging.ILogger", missing.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
		Assert.Empty(run.GeneratedSources);
	}

	#endregion

	private static bool WithoutLoggingAssemblies(string name)
		=> !name.StartsWith("Microsoft.Extensions.Logging", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("GoldBull.Logging", StringComparison.OrdinalIgnoreCase);

	private static DiagnosticCase Case(string id)
		=> _cases.Value.TryGetValue(id, out DiagnosticCase? found) ? found : throw new KeyNotFoundException("The diagnostic table has no row for " + id + ".");

	private static List<DiagnosticDescriptor> Descriptors()
		=> [.. typeof(DiagnosticDescriptors)
			.GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(field => field.FieldType == typeof(DiagnosticDescriptor))
			.Select(field => (DiagnosticDescriptor)field.GetValue(null)!)
			.OrderBy(descriptor => descriptor.Id, StringComparer.Ordinal)];

	private static TheoryData<string> ToTheoryData(IEnumerable<string> ids)
	{
		TheoryData<string> data = [];

		foreach (string id in ids)
		{
			data.Add(id);
		}

		return data;
	}

	private static TheoryData<string> ToTheoryData(params string[] ids) => ToTheoryData((IEnumerable<string>)ids);

	private static List<string> LocationProblems(Diagnostic diagnostic, GeneratorRun run, DiagnosticCase diagnosticCase, Scenario scenario)
	{
		List<string> problems = [];

		if (diagnosticCase.InTranslationFile)
		{
			FileLinePositionSpan span = diagnostic.Location.GetLineSpan();

			if (diagnostic.Location.Kind != LocationKind.ExternalFile)
			{
				problems.Add("is located as " + diagnostic.Location.Kind + " instead of in a translation file");
			}

			if (!scenario.Files.Any(file => file.Path == span.Path))
			{
				problems.Add("points at " + span.Path + ", which is none of the translation files");
			}

			return problems;
		}

		if (!diagnostic.Location.IsInSource)
		{
			problems.Add("is located as " + diagnostic.Location.Kind + " instead of in C# source");
		}
		else if (diagnostic.Location.SourceTree!.FilePath != SOURCE_PATH)
		{
			problems.Add("points at " + diagnostic.Location.SourceTree.FilePath + " instead of " + SOURCE_PATH);
		}
		else if (!run.InputCompilation.SyntaxTrees.Any(tree => ReferenceEquals(tree, diagnostic.Location.SourceTree)))
		{
			problems.Add("points into a syntax tree that is not part of the compilation");
		}

		return problems;
	}

	private static List<ReleaseRow> ReadReleaseRows()
	{
		string root = AppContext.BaseDirectory;

		while (!File.Exists(Path.Combine(root, "dotnet-projects.slnx")))
		{
			DirectoryInfo? parent = Directory.GetParent(root);
			Assert.NotNull(parent);
			root = parent.FullName;
		}

		List<ReleaseRow> rows = [];

		foreach (string line in File.ReadAllLines(Path.Combine(root, RELEASES_FILE)))
		{
			string[] cells = [.. line.Split('|').Select(cell => cell.Trim())];

			if (cells.Length == 4 && cells[0].StartsWith("GBLOG", StringComparison.Ordinal))
			{
				rows.Add(new ReleaseRow(cells[0], cells[1], cells[2], cells[3]));
			}
		}

		return rows;
	}

	private static string Class(string members) => LogSource.StaticClass(members);

	private static string Hello(string signature) => Class(ATTR + "\npublic static partial void Hello(" + signature + ");");

	/// <summary>A culture file with one entry, by default the translation of <c>Log.Hello</c>.</summary>
	private static TranslationFileSpec CultureFile(string path, bool unverified, string key = "Log.Hello", string culture = "de")
		=> new(path, culture, null, unverified, new EquatableArray<TranslationEntry>(new List<TranslationEntry> { TranslationEntry.Create(key, "Hallo.", null) }), null);

	/// <summary>A file without a culture that defines each key with the text <c>Text.</c>.</summary>
	private static TranslationFileSpec NeutralFile(string path, params string[] keys)
		=> new(path, null, null, false, new EquatableArray<TranslationEntry>(keys.Select(key => TranslationEntry.Create(key, "Text.", new LocationInfo(path, default, default))).ToList()), null);

	/// <summary>A minimal, valid method with the given resource key and a message without placeholders.</summary>
	private static LogMethodSpec MethodWithKey(string resourceKey)
	{
		_ = MessageTemplate.TryParse("Hello.", out MessageTemplate template, out _);

		return new LogMethodSpec(
			new ContainerSpec("N", new EquatableArray<TypeNode>(new List<TypeNode> { new("class", "Log") }), "N.Log"),
			"Hello",
			"public static partial",
			false,
			"logger",
			null,
			2,
			null,
			1,
			false,
			null,
			false,
			"Hello.",
			false,
			template,
			resourceKey,
			null,
			null,
			EquatableArray<LogParameterSpec>.Empty,
			null,
			null,
			false);
	}

	private static string PendingHello(string signature) => Class(PENDING_ATTR + "\npublic static partial void Hello(" + signature + ");");

	private static string Service(string members) => LogSource.Wrap(ServiceBody(members));

	private static string ClassBody(string members) => "public static partial class Log\n{\n" + members + "\n}";

	private static string ServiceBody(string members) => "public sealed partial class Service\n{\n" + members + "\n}";

	private static string WithAttributes(string body) => LogSource.WithClassification(body);

	private static Scenario Cs(string source, params (string Path, string Text)[] files) => new([(SOURCE_PATH, source)], files);

	private static string Hello(string attribute, string signature) => Class(attribute + "\npublic static partial void Hello(" + signature + ");");

	private static Dictionary<string, DiagnosticCase> BuildCases()
	{
		Dictionary<string, DiagnosticCase> cases = new(StringComparer.Ordinal);

		void Add(string id, Scenario[] positives, Scenario nearMiss, bool inTranslationFile = false)
			=> cases.Add(id, new DiagnosticCase(id, positives, nearMiss, inTranslationFile));

		(string Path, string Text) valid = (RESX_PATH, ResxText.Create(("Log.Hello", "Hallo {Name}.")));
		Scenario helloWithTranslation(params (string Path, string Text)[] files) => Cs(Hello("ILogger logger, string name"), files);

		// ---- Method shape ----
		Add(
			"GBLOG001",
			[Cs(Class(ATTR + "\npublic static void Hello(ILogger logger, string name) { }"))],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG002",
			[Cs(Class(ATTR + "\npublic static partial int Hello(ILogger logger, string name);"))],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG003",
			[
				Cs(Class(ATTR + "\npublic static partial void Hello(ILogger logger, string name) { }")),
				Cs(Class(ATTR + "\npublic static partial void Hello(ILogger logger, string name) => Console.Write(name);")),
			],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG004",
			[Cs(Class(ATTR + "\npublic static partial void _Hello(ILogger logger, string name);"))],
			Cs(Class(ATTR + "\npublic static partial void Hello_(ILogger logger, string name);")));

		Add(
			"GBLOG005",
			[Cs(Class(ATTR + "\npublic static partial void Hello<T>(ILogger logger, T name);"))],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG006",
			[
				Cs(LogSource.Wrap("public static class Log\n{\n" + ATTR + "\npublic static partial void Hello(ILogger logger, string name);\n}")),
				Cs(LogSource.Wrap("public partial interface ILog\n{\n" + ATTR + "\nstatic partial void Hello(ILogger logger, string name);\n}")),
				Cs(LogSource.Wrap("public class Outer\n{\npublic static partial class Log\n{\n" + ATTR + "\npublic static partial void Hello(ILogger logger, string name);\n}\n}")),
			],
			Cs(LogSource.Wrap("public partial class Outer\n{\npublic static partial class Log\n{\n" + ATTR + "\npublic static partial void Hello(ILogger logger, string name);\n}\n}")));

		Add(
			"GBLOG007",
			[
				Cs(Hello("ILogger logger, out int name")),
				Cs(Hello("ILogger logger, params int[] name")),
				Cs(Hello("ILogger logger, ReadOnlySpan<char> name")),
				Cs(Hello("ILogger logger, scoped in int name")),
				Cs(Class(ATTR + "\npublic static unsafe partial void Hello(ILogger logger, int* name);")),
				Cs(Class(ATTR + "\npublic static unsafe partial void Hello(ILogger logger, int*[] name);")),
				Cs(Class(ATTR + "\npublic static unsafe partial void Hello(ILogger logger, delegate*<int, void> name);")),
			],
			Cs(Hello("ILogger logger, ref int name")));

		Add(
			"GBLOG008",
			[Cs(Hello("ILogger logger, string _name"))],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG009",
			[
				Cs(Hello("string name")),
				Cs(Service(ATTR + "\npublic partial void Hello(string name);")),
				Cs(LogSource.Wrap("public abstract class Base\n{\nprivate readonly ILogger _logger;\nprotected Base(ILogger logger)\n{\n_logger = logger;\n}\n}\n\npublic sealed partial class Service : Base\n{\npublic Service(ILogger logger) : base(logger)\n{\n}\n\n" + ATTR + "\npublic partial void Hello(string name);\n}")),
			],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG010",
			[
				Cs(Service("private readonly ILogger _first;\nprivate readonly ILogger _second;\n\npublic Service(ILogger first, ILogger second)\n{\n_first = first;\n_second = second;\n}\n\n" + ATTR + "\npublic partial void Hello(string name);")),
				Cs(LogSource.Wrap("public sealed partial class Service(ILogger first, ILogger second)\n{\n" + ATTR + "\npublic partial void Hello(string name);\n}")),
			],
			Cs(LogSource.Wrap("public sealed partial class Service(ILogger primary)\n{\nprivate readonly ILogger _field = primary;\n\n" + ATTR + "\npublic partial void Hello(string name);\n}")));

		Add(
			"GBLOG011",
			[
				Cs(Hello("[LocalizedLoggerMessage(\"Hello {Name}.\")]", "ILogger logger, string name")),
				Cs(Hello("[LocalizedLoggerMessage]", "ILogger logger")),
			],
			Cs(Hello("[LocalizedLoggerMessage(\"Hello {Name}.\")]", "ILogger logger, LogLevel level, string name")));

		// ---- Templates ----
		Add(
			"GBLOG012",
			[Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name\")]", "ILogger logger, string name"))],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG013",
			[Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Missing}.\")]", "ILogger logger"))],
			Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Missing}.\")]", "ILogger logger, string missing")));

		Add(
			"GBLOG014",
			[Cs(Hello("ILogger logger, string name, int extra"))],
			Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name} {Extra}.\")]", "ILogger logger, string name, int extra")));

		Add(
			"GBLOG015",
			[
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Culture}.\")]", "ILogger logger, CultureInfo culture")),
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Redactors}.\")]", "ILogger logger, IRedactorProvider redactors")),
			],
			Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Other}.\")]", "ILogger logger, CultureInfo culture, CultureInfo other")));

		Add(
			"GBLOG016",
			[
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Error, \"Failed {Ex}.\")]", "ILogger logger, Exception ex")),
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Logger}.\")]", "ILogger logger")),
				Cs(Hello("[LocalizedLoggerMessage(\"Hello {Level}.\")]", "ILogger logger, LogLevel level")),
			],
			Cs(Hello("[LocalizedLoggerMessage(LogLevel.Error, \"Failed.\")]", "ILogger logger, Exception ex")));

		Add(
			"GBLOG017",
			[Cs(Class("[LocalizedLoggerMessage(1, LogLevel.Information, \"A.\")]\npublic static partial void A(ILogger logger);\n\n[LocalizedLoggerMessage(1, LogLevel.Information, \"B.\")]\npublic static partial void B(ILogger logger);"))],
			Cs(Class("[LocalizedLoggerMessage(1, LogLevel.Information, \"A.\")]\npublic static partial void A(ILogger logger);\n\n[LocalizedLoggerMessage(2, LogLevel.Information, \"B.\")]\npublic static partial void B(ILogger logger);")));

		Add(
			"GBLOG018",
			[Cs(Class("[LocalizedLoggerMessage(LogLevel.Information, \"A.\", EventName = \"Same\")]\npublic static partial void A(ILogger logger);\n\n[LocalizedLoggerMessage(LogLevel.Information, \"B.\", EventName = \"Same\")]\npublic static partial void B(ILogger logger);"))],
			Cs(Class("[LocalizedLoggerMessage(LogLevel.Information, \"A.\", EventName = \"One\")]\npublic static partial void A(ILogger logger);\n\n[LocalizedLoggerMessage(LogLevel.Information, \"B.\", EventName = \"Two\")]\npublic static partial void B(ILogger logger);")));

		// A compilation that is its own core library, so that DefaultInterpolatedStringHandler is simply not there. (Declaring the type
		// in source next to the framework's does not work: the compiler prefers the type of the core library, and finds it.)
		Add(
			"GBLOG019",
			[new Scenario([(SOURCE_PATH, MINIMAL_CORE_LIBRARY)], [], _ => false)],
			new Scenario([(SOURCE_PATH, MINIMAL_CORE_LIBRARY + "\n\nnamespace System.Runtime.CompilerServices\n{\n\tpublic ref struct DefaultInterpolatedStringHandler { }\n}")], [], _ => false));

		// ---- Translations ----
		Add(
			"GBLOG020",
			[
				helloWithTranslation((RESX_PATH, "<root><data")),
				Cs(PendingHello("ILogger logger, string name"), (NEUTRAL_PATH, ResxText.Create(("Log.Hello", "Hello {Name}."))), ("/src/Broken.resx", "<root><data")),
			],
			Cs(Hello("ILogger logger, string name"), ("/src/Broken.resx", "<root><data")),
			inTranslationFile: true);

		Add(
			"GBLOG022",
			[
				helloWithTranslation((RESX_PATH, ResxText.Create(("Log.Hello", "Hallo {Other}.")))),
				Cs(PendingHello("ILogger logger, string name"), (NEUTRAL_PATH, ResxText.Create(("Log.Hello", "Hello {Name}."))), (RESX_PATH, ResxText.Create(("Log.Hello", "Hallo {Other}.")))),
			],
			helloWithTranslation(valid),
			inTranslationFile: true);

		Add(
			"GBLOG023",
			[
				helloWithTranslation((RESX_PATH, ResxText.Create(("Log.Hello", "Hallo.")))),
				Cs(PendingHello("ILogger logger, string name"), (NEUTRAL_PATH, ResxText.Create(("Log.Hello", "Hello {Name}."))), (RESX_PATH, ResxText.Create(("Log.Hello", "Hallo.")))),
			],
			helloWithTranslation(valid),
			inTranslationFile: true);

		Add(
			"GBLOG024",
			[
				helloWithTranslation(("/src/LogMessages.deu-DE.resx", ResxText.Create(("Log.Hello", "Hallo {Name}.")))),
				helloWithTranslation(("/src/Typo.zz.resx", ResxText.Create(("Log.Hello", "Hallo {Name}.")))),
				helloWithTranslation(("/src/Messages.app.resx", ResxText.Create(("Log.Hello", "Hallo {Name}.")))),
				helloWithTranslation(("/src/Messages.xx-YY.resx", ResxText.Create(("Log.Hello", "Hallo {Name}.")))),
			],
			helloWithTranslation(("/src/Labels.zz.resx", ResxText.Create(("Button.Save", "Speichern")))),
			inTranslationFile: true);

		Add(
			"GBLOG025",
			[Cs(Class("[LocalizedLoggerMessage(LogLevel.Information, \"A.\")]\npublic static partial void Hello(ILogger logger);\n\n[LocalizedLoggerMessage(LogLevel.Information, \"B {Value}.\")]\npublic static partial void Hello(ILogger logger, int value);"))],
			Cs(Class("[LocalizedLoggerMessage(LogLevel.Information, \"A.\", ResourceKey = \"Log.Hello.A\")]\npublic static partial void Hello(ILogger logger);\n\n[LocalizedLoggerMessage(LogLevel.Information, \"B {Value}.\", ResourceKey = \"Log.Hello.B\")]\npublic static partial void Hello(ILogger logger, int value);")));

		Add(
			"GBLOG026",
			[
				helloWithTranslation((RESX_PATH, ResxText.Create(("Log.Hello", "Eins {Name}."), ("Log.Hello", "Zwei {Name}.")))),
				helloWithTranslation(("/src/LogMessages.de.resx", ResxText.Create(("Log.Hello", "Eins {Name}."))), ("/src/more/Other.de.resx", ResxText.Create(("Log.Hello", "Zwei {Name}.")))),
				Cs(PendingHello("ILogger logger, string name"), ("/src/A/Texts.resx", ResxText.Create(("Log.Hello", "One {Name}."))), ("/src/B/More.resx", ResxText.Create(("Log.Hello", "Two {Name}.")))),
			],
			helloWithTranslation(valid, ("/src/UI.de.resx", ResxText.Create(("Button.Save", "Speichern"))), ("/src/more/UI2.de.resx", ResxText.Create(("Button.Save", "Sichern")))),
			inTranslationFile: true);

		Add(
			"GBLOG027",
			[
				helloWithTranslation((RESX_PATH, ResxText.Create(("Log.Hello", "Hallo {Name")))),
				Cs(PendingHello("ILogger logger, string name"), (NEUTRAL_PATH, ResxText.Create(("Log.Hello", "Hello {Name")))),
			],
			helloWithTranslation(valid),
			inTranslationFile: true);

		Add(
			"GBLOG028",
			[
				Cs(PendingHello("ILogger logger, string name")),
				Cs(Hello("[LocalizedLoggerMessage(Level = LogLevel.Information, EventId = 3)]", "ILogger logger, string name")),
				Cs(PendingHello("ILogger logger, string name"), (NEUTRAL_PATH, ResxText.Create(("Other.Key", "Hello {Name}.")))),
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, ResourceKey = \"Custom.Key\")]", "ILogger logger, string name"), (NEUTRAL_PATH, ResxText.Create(("Log.Hello", "Hello {Name}.")))),
				Cs(PendingHello("ILogger logger, string name"), (RESX_PATH, ResxText.Create(("Log.Hello", "Hallo {Name}.")))),
			],
			Cs(PendingHello("ILogger logger, string name"), (NEUTRAL_PATH, ResxText.Create(("Log.Hello", "Hello {Name}.")))));

		// ---- Classification ----
		Add(
			"GBLOG030",
			[Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, [Secret] string name);")))],
			Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, [Secret] string name, IRedactorProvider? redactors);"))));

		Add(
			"GBLOG031",
			[Cs(WithAttributes(ServiceBody("private readonly ILogger _logger;\nprivate readonly IRedactorProvider _first;\nprivate readonly IRedactorProvider _second;\n\npublic Service(ILogger logger, IRedactorProvider first, IRedactorProvider second)\n{\n_logger = logger;\n_first = first;\n_second = second;\n}\n\n" + ATTR + "\npublic partial void Hello([Secret] string name);")))],
			Cs(WithAttributes(ServiceBody("private readonly ILogger _logger;\nprivate readonly IRedactorProvider _redactors;\n\npublic Service(ILogger logger, IRedactorProvider redactors)\n{\n_logger = logger;\n_redactors = redactors;\n}\n\n" + ATTR + "\npublic partial void Hello([Secret] string name);"))));

		Add(
			"GBLOG032",
			[Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, [Secret] Exception ex, string name, IRedactorProvider? redactors);")))],
			Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, Exception ex, [Secret] string name, IRedactorProvider? redactors);"))));

		Add(
			"GBLOG033",
			[Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, [Named(Extra = 1)] string name, IRedactorProvider? redactors);")))],
			Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, [Secret] string name, IRedactorProvider? redactors);"))));

		Add(
			"GBLOG034",
			[Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name:N2}.\")]\npublic static partial void Hello(ILogger logger, [Secret] string name, IRedactorProvider? redactors);")))],
			Cs(WithAttributes(ClassBody("[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, [Secret] string name, IRedactorProvider? redactors);"))));

		Add(
			"GBLOG035",
			[
				Cs(LogSource.Wrap("public sealed partial class Service(ILogger logger)\n{\nprivate readonly object logger = logger;\n\n" + ATTR + "\npublic partial void Hello(string name);\n}")),
				Cs(LogSource.Wrap("public sealed partial class Service(ILogger logger)\n{\n[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name} on {Logger}.\")]\npublic partial void Hello(string name, string logger);\n}")),
			],
			Cs(LogSource.Wrap("public sealed partial class Service(ILogger logger)\n{\n" + ATTR + "\npublic partial void Hello(string name);\n}")));

		// The attribute is declared in the source itself and the compilation has no logging assemblies at all, so ILogger is simply missing.
		Add(
			"GBLOG036",
			[new Scenario([(SOURCE_PATH, OWN_ATTRIBUTE_WITHOUT_LOGGING)], [], WithoutLoggingAssemblies)],
			Cs(Hello("ILogger logger, string name")));

		Add(
			"GBLOG037",
			[new Scenario([(SOURCE_PATH, Hello("ILogger logger, string name"))], [], null, LanguageVersion.CSharp8)],
			new Scenario([(SOURCE_PATH, Hello("ILogger logger, string name"))], [], null, LanguageVersion.CSharp9));

		Add(
			"GBLOG038",
			[
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"ERROR: Hello {Name}.\")]", "ILogger logger, string name")),
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"info: Hello {Name}.\")]", "ILogger logger, string name")),
				Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Warning: Hello {Name}.\")]", "ILogger logger, string name")),
			],
			Cs(Hello("[LocalizedLoggerMessage(LogLevel.Information, \"Error code {Name}.\")]", "ILogger logger, string name")));

		Add(
			"GBLOG039",
			[
				Cs(LogSource.Wrap("public sealed class Plain { }\n" + ClassBody(ATTR + "\npublic static partial void Hello(ILogger logger, Plain name);"))),
				Cs(LogSource.Wrap("public struct PlainStruct { }\n" + ClassBody(ATTR + "\npublic static partial void Hello(ILogger logger, PlainStruct? name);"))),
				Cs(LogSource.Wrap(ClassBody(ATTR + "\npublic static partial void Hello(ILogger logger, Action name);"))),
			],
			Cs(LogSource.Wrap("public sealed class Named { public override string ToString() => \"named\"; }\n" + ClassBody(ATTR + "\npublic static partial void Hello(ILogger logger, Named name);"))));

		return cases;
	}

	private sealed record ReleaseRow(string Id, string Category, string Severity, string Notes);

	private sealed record Scenario(
		IReadOnlyList<(string Path, string Text)> Sources,
		IReadOnlyList<(string Path, string Text)> Files,
		Func<string, bool>? IncludeReference = null,
		LanguageVersion LanguageVersion = LanguageVersion.Latest)
	{
		public GeneratorRun Run() => GeneratorHarness.RunFiles(Sources, Files, IncludeReference, LanguageVersion);
	}

	private sealed record DiagnosticCase(string Id, IReadOnlyList<Scenario> Positives, Scenario NearMiss, bool InTranslationFile);
}
