// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Tests of the oldest C# language version the generated code compiles with, and of the diagnostic below it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LanguageVersionTests
{
	private const string PORTABLE_METHODS = """
		namespace Portable
		{
			public static partial class Log
			{
				[LocalizedLoggerMessage(LogLevel.Information, "Hello {Name}, {Age,3} and {Score:N1}.")]
				public static partial void Greeted(ILogger logger, string name, int age, double score);

				[LocalizedLoggerMessage("Dynamic {Value}.")]
				public static partial void Dynamic(ILogger logger, LogLevel level, Exception exception, int value);

				[LocalizedLoggerMessage(LogLevel.Information, "Nullables {Count} {Text}.")]
				public static partial void Nullables(ILogger? logger, int? count, string? text);

				[LocalizedLoggerMessage(LogLevel.Information, "Items {Items}.")]
				public static partial void Items(ILogger logger, IEnumerable<int> items);

				[LocalizedLoggerMessage(LogLevel.Information, "In {Value} and ref {Count}.")]
				public static partial void Refs(ILogger logger, in DateTime value, ref int count);

				[LocalizedLoggerMessage(LogLevel.Information, "Price {Price:C}.")]
				public static partial void Price(ILogger logger, decimal price, CultureInfo culture);
			}

			public sealed partial class Service
			{
				private readonly ILogger _logger;

				public Service(ILogger logger)
				{
					_logger = logger;
				}

				[LocalizedLoggerMessage(LogLevel.Information, "Written {Value}.")]
				public partial void Write(int value);
			}
		}
		""";

	private static readonly (string Path, string Text)[] _translations =
	[
		("/src/LogMessages.de.resx", ResxText.Create(("Log.Greeted", "Hallo {Name}, {Age,3} und {Score:N1}."))),
	];

	/// <summary>
	/// The code written for every kind of method compiles without a warning from the oldest language version the generator supports
	/// to the newest one.
	/// </summary>
	[Theory]
	[InlineData(LanguageVersion.CSharp9)]
	[InlineData(LanguageVersion.CSharp10)]
	[InlineData(LanguageVersion.CSharp11)]
	[InlineData(LanguageVersion.CSharp12)]
	[InlineData(LanguageVersion.Latest)]
	public void Generate_AtASupportedLanguageVersion_CompilesWithoutWarnings(LanguageVersion version)
	{
		// Arrange & Act
		GeneratorRun run = GeneratorHarness.RunFiles([("/src/Portable.cs", LogSource.Wrap(PORTABLE_METHODS))], _translations, languageVersion: version);

		// Assert
		RunAssert.Clean(run);
		Assert.Equal(2, run.GeneratedSources.Count);
	}

	/// <summary>
	/// Below the oldest supported version the generator says so once per method, naming both versions, and writes nothing, instead of
	/// leaving the user with errors in a file they did not write.
	/// </summary>
	[Theory]
	[InlineData(LanguageVersion.CSharp7_3, "7.3")]
	[InlineData(LanguageVersion.CSharp8, "8.0")]
	public void Generate_BelowTheOldestSupportedLanguageVersion_ReportsItAndWritesNothing(LanguageVersion version, string shown)
	{
		// Arrange & Act
		GeneratorRun run = GeneratorHarness.RunFiles([("/src/Portable.cs", LogSource.Wrap(PORTABLE_METHODS))], _translations, languageVersion: version);

		// Assert
		List<Diagnostic> reported = [.. run.GeneratorDiagnostics.Where(diagnostic => diagnostic.Id == "GBLOG037")];
		Assert.Equal(7, reported.Count);
		string message = reported[0].GetMessage(CultureInfo.InvariantCulture);
		Assert.Contains("9.0", message, StringComparison.Ordinal);
		Assert.Contains(shown, message, StringComparison.Ordinal);
		Assert.Empty(run.GeneratedSources);
	}
}
