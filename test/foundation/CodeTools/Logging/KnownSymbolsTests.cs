// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests of how the generator finds the framework types: once per compilation, also when a type is declared twice, and with a
/// message that names the type when it cannot be found.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KnownSymbolsTests
{
	private const string DUPLICATE_LOGGER = """
		namespace Microsoft.Extensions.Logging
		{
			public interface ILogger { }
		}
		""";

	/// <summary>
	/// The result is computed once for a compilation, so every logging method of it shares the lookups.
	/// </summary>
	[Fact]
	public void Lookup_OfTheSameCompilationTwice_ReturnsTheSameResult()
	{
		// Arrange
		CSharpCompilation compilation = GeneratorHarness.CreateCompilation([("/src/A.cs", "class A { }")]);

		// Act
		SymbolLookup first = KnownSymbols.Lookup(compilation);
		SymbolLookup second = KnownSymbols.Lookup(compilation);

		// Assert
		Assert.Same(first, second);
		Assert.NotNull(first.Symbols);
		Assert.Null(first.MissingType);
	}

	/// <summary>
	/// A new compilation, as an edit produces, is looked up again.
	/// </summary>
	[Fact]
	public void Lookup_OfAnotherCompilation_LooksTheTypesUpAgain()
	{
		// Arrange
		CSharpCompilation first = GeneratorHarness.CreateCompilation([("/src/A.cs", "class A { }")]);
		CSharpCompilation second = GeneratorHarness.CreateCompilation([("/src/A.cs", "class A { }")]);

		// Act & Assert
		Assert.NotSame(KnownSymbols.Lookup(first), KnownSymbols.Lookup(second));
	}

	/// <summary>
	/// The language version is the one the sources are parsed with.
	/// </summary>
	[Theory]
	[InlineData(LanguageVersion.CSharp8)]
	[InlineData(LanguageVersion.CSharp11)]
	public void Lookup_ReportsTheLanguageVersionOfTheCompilation(LanguageVersion version)
	{
		// Arrange
		CSharpCompilation compilation = GeneratorHarness.CreateCompilation([("/src/A.cs", "class A { }")], languageVersion: version);

		// Act
		SymbolLookup lookup = KnownSymbols.Lookup(compilation);

		// Assert
		Assert.Equal(version, lookup.LanguageVersion);
	}

	/// <summary>
	/// A type that two referenced assemblies both declare cannot be told apart, so it counts as missing and the diagnostic says so
	/// instead of the generator doing nothing.
	/// </summary>
	[Fact]
	public void Lookup_WithALoggerTypeInTwoReferences_NamesItAsMissing()
	{
		// Arrange
		MetadataReference duplicate = GeneratorHarness.CompileReference("DuplicateLogging", DUPLICATE_LOGGER);
		CSharpCompilation compilation = GeneratorHarness.CreateCompilation([("/src/A.cs", "class A { }")], extraReferences: [duplicate]);

		// Act
		SymbolLookup lookup = KnownSymbols.Lookup(compilation);

		// Assert
		Assert.Null(lookup.Symbols);
		Assert.Equal("Microsoft.Extensions.Logging.ILogger", lookup.MissingType);
	}

	/// <summary>
	/// The diagnostic names the type and tells that a type declared more than once is the other way to miss it.
	/// </summary>
	[Fact]
	public void Run_WithALoggerTypeInTwoReferences_ReportsGBLOG036()
	{
		// Arrange
		MetadataReference duplicate = GeneratorHarness.CompileReference("DuplicateLogging", DUPLICATE_LOGGER);
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}.")]
			public static partial void Hello(Microsoft.Extensions.Logging.ILogger logger, string name);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.RunFiles([("/src/Log.cs", source)], [], extraReferences: [duplicate]);

		// Assert
		Diagnostic missing = Assert.Single(run.GeneratorDiagnostics, diagnostic => diagnostic.Id == "GBLOG036");
		Assert.Contains("Microsoft.Extensions.Logging.ILogger", missing.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
		Assert.Contains("more than once", missing.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
	}

	/// <summary>
	/// A type the project declares itself is the one the project uses, even when a reference declares the same name: it is found, and the
	/// generator goes on.
	/// </summary>
	[Fact]
	public void Lookup_WithALoggerTypeInTheProjectAndInAReference_FindsTheProjectsOwn()
	{
		// Arrange
		CSharpCompilation compilation = GeneratorHarness.CreateCompilation([("/src/Own.cs", DUPLICATE_LOGGER)]);

		// Act
		SymbolLookup lookup = KnownSymbols.Lookup(compilation);

		// Assert
		Assert.NotNull(lookup.Symbols);
		Assert.Equal(compilation.Assembly.Name, lookup.Symbols.Logger.ContainingAssembly.Name);
	}
}
