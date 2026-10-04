// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests of what the generated code renders when its texts come from resource files of every kind of name: translations in files
/// with arbitrary names, a neutral file for methods without a message, and misspelled cultures that must not translate anything.
/// </summary>
/// <remarks>
/// The output is compiled in memory and the generated method is called, so these tests see the rendered message and not only the
/// text of the generated code. The real project's own files are covered by the behavior tests; the cases here are the ones a
/// real project cannot contain because the generator would warn about them.
/// </remarks>
[Collection(LogCultureCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ResourceFileRulesTests
{
	private const string PENDING_SOURCE_BODY = "[LocalizedLoggerMessage(LogLevel.Information)]\npublic static partial void Hello(ILogger logger, string name);";
	private const string EXPLICIT_SOURCE_BODY = "[LocalizedLoggerMessage(LogLevel.Information, \"Hello {Name}.\")]\npublic static partial void Hello(ILogger logger, string name);";

	#region Misspelled cultures

	/// <summary>
	/// A file whose name ends in something shaped like a culture that is not one translates nothing: the generator warns once for
	/// the method's entry and the method renders its neutral message, also in German.
	/// </summary>
	[Theory]
	[InlineData("/src/Typo.deu-DE.resx")]
	[InlineData("/src/Typo.zz.resx")]
	[InlineData("/src/Typo.xx-YY.resx")]
	[InlineData("/src/Typo.app.resx")]
	public void Hello_WithAMisspelledCultureFile_WarnsOnceAndRendersTheNeutralMessage(string path)
	{
		// Arrange
		string source = LogSource.StaticClass(EXPLICIT_SOURCE_BODY);
		GeneratorRun run = GeneratorHarness.Run(source, (path, ResxText.Create(("Log.Hello", "Hallo {Name}."))));
		using CultureScope scope = new(culture: "de-DE", uiCulture: "de-DE");

		// Act
		CapturedLog entry = CompiledRun.Invoke(run, "Log", "Hello", "Ann");

		// Assert
		Assert.Equal(["GBLOG024"], run.GeneratorDiagnosticIds);
		Assert.Equal("Hello Ann.", entry.Message);
		Assert.Equal("Hello {Name}.", entry.OriginalFormat);
	}

	/// <summary>
	/// The same file under a real culture is a translation, which is what the misspelled name lost.
	/// </summary>
	[Fact]
	public void Hello_WithTheSameFileUnderARealCulture_RendersTheTranslation()
	{
		// Arrange
		string source = LogSource.StaticClass(EXPLICIT_SOURCE_BODY);
		GeneratorRun run = GeneratorHarness.Run(source, ("/src/Typo.de.resx", ResxText.Create(("Log.Hello", "Hallo {Name}."))));
		using CultureScope scope = new(culture: "de-DE", uiCulture: "de-DE");

		// Act
		CapturedLog entry = CompiledRun.Invoke(run, "Log", "Hello", "Ann");

		// Assert
		RunAssert.Clean(run);
		Assert.Equal("Hallo Ann.", entry.Message);
	}

	#endregion

	#region Texts from files of any name

	/// <summary>
	/// A method with no message renders from a neutral file, a translation and a regional fall-back, whatever the files are
	/// called and wherever they are.
	/// </summary>
	[Theory]
	[InlineData("en-US", "Hello Ann.")]
	[InlineData("ja-JP", "Hello Ann.")]
	[InlineData("de-DE", "Hallo Ann.")]
	[InlineData("de-AT", "Hallo Ann.")]
	[InlineData("fr-FR", "Bonjour Ann !")]
	public void Hello_WithoutAMessageInTheAttribute_RendersFromFilesOfAnyName(string uiCulture, string expected)
	{
		// Arrange
		string source = LogSource.StaticClass(PENDING_SOURCE_BODY);
		GeneratorRun run = GeneratorHarness.Run(
			source,
			("/anywhere/at/all/Texts.resx", ResxText.Create(("Button.Save", "Save"), ("Log.Hello", "Hello {Name}."))),
			("/some/other/folder/German.Strings.de.resx", ResxText.Create(("Log.Hello", "Hallo {name}."))),
			("/Whatever.fr-FR.resx", ResxText.Create(("Log.Hello", "Bonjour {Name} !"))));
		using CultureScope scope = new(culture: "en-US", uiCulture: uiCulture);

		// Act
		CapturedLog entry = CompiledRun.Invoke(run, "Log", "Hello", "Ann");

		// Assert
		RunAssert.Clean(run);
		Assert.Equal(expected, entry.Message);
	}

	/// <summary>
	/// The structured data of a method with no message comes from the neutral text, whatever language is rendered.
	/// </summary>
	[Fact]
	public void Hello_WithoutAMessageInTheAttribute_NamesTheStructuredDataAfterTheNeutralText()
	{
		// Arrange
		string source = LogSource.StaticClass("[LocalizedLoggerMessage(LogLevel.Information)]\npublic static partial void Hello(ILogger logger, string firstName);");
		GeneratorRun run = GeneratorHarness.Run(
			source,
			("/src/Texts.resx", ResxText.Create(("Log.Hello", "Hello {FIRSTNAME,8}."))),
			("/src/Texts.de.resx", ResxText.Create(("Log.Hello", "Hallo {firstname,-8}."))));
		using CultureScope scope = new(culture: "en-US", uiCulture: "de-DE");

		// Act
		CapturedLog entry = CompiledRun.Invoke(run, "Log", "Hello", "Ann");

		// Assert
		RunAssert.Clean(run);
		Assert.Equal("Hallo Ann     .", entry.Message);
		Assert.Equal("Hallo {FIRSTNAME,-8}.", entry.OriginalFormat);
		Assert.Equal("Ann", entry.Property("FIRSTNAME"));
	}

	#endregion
}
