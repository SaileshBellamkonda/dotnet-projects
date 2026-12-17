// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace GoldBull.CodeTools.Logging;

public sealed partial class GeneratorDiagnosticsTests
{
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
}
