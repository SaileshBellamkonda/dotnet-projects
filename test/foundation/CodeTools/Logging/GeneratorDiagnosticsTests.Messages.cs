// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace GoldBull.CodeTools.Logging;

public sealed partial class GeneratorDiagnosticsTests
{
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
}
